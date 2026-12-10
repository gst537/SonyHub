#include "SonyHubCoreBridge.h"
#include "WindowsBluetoothConnector.h"
#include "MockBluetoothConnector.h"
#include "../../CommandSerializer.h"

#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstring>
#include <future>
#include <iostream>
#include <mutex>
#include <stdexcept>
#include <string>
#include <thread>
#include <vector>

static_assert(sizeof(SonyHubPairedDevice) == 172, "SonyHubPairedDevice ABI size must match C# P/Invoke");
static_assert(sizeof(SonyHubStateSnapshot) == 1784, "SonyHubStateSnapshot ABI size must match C# P/Invoke");

namespace
{
void require(bool condition, const char* message)
{
	if (!condition) throw std::runtime_error(message);
}

struct CallbackWaiter
{
	std::mutex mtx;
	std::condition_variable cv;
	std::vector<std::tuple<uint64_t, bool, std::string>> events;

	static void onEvent(uint64_t requestId, bool ok, const char* errorUtf8, void* userData)
	{
		auto* self = static_cast<CallbackWaiter*>(userData);
		std::lock_guard<std::mutex> g(self->mtx);
		self->events.emplace_back(requestId, ok, errorUtf8 ? errorUtf8 : "");
		self->cv.notify_all();
	}

	std::pair<bool, std::string> waitFor(uint64_t targetId)
	{
		std::unique_lock<std::mutex> lk(mtx);
		bool ready = cv.wait_for(lk, std::chrono::seconds(5), [&] {
			for (const auto& ev : events)
			{
				if (std::get<0>(ev) == targetId) return true;
			}
			return false;
		});
		require(ready, "timed out waiting for SonyHub async callback");
		for (const auto& ev : events)
		{
			if (std::get<0>(ev) == targetId)
			{
				return { std::get<1>(ev), std::get<2>(ev) };
			}
		}
		throw std::runtime_error("unreachable");
	}
};

void testMacAndNameHelpers()
{
	uint64_t addr = 0;
	require(WindowsBtUtil::parseMacAddress("AA:BB:CC:DD:EE:FF", addr), "colon MAC parse failed");
	require(WindowsBtUtil::formatMacAddressBE(addr) == "AA:BB:CC:DD:EE:FF", "BE MAC format mismatch");

	uint64_t dashAddr = 0;
	require(WindowsBtUtil::parseMacAddress("aa-bb-cc-dd-ee-ff", dashAddr), "dash MAC parse failed");
	require(dashAddr == addr, "case/separator MAC mismatch");

	const uint8_t leBytes[6] = { 0xFF, 0xEE, 0xDD, 0xCC, 0xBB, 0xAA };
	require(WindowsBtUtil::formatMacAddress(leBytes) == "AA:BB:CC:DD:EE:FF", "LE MAC format mismatch");

	uint64_t bad = 0;
	require(!WindowsBtUtil::parseMacAddress("not-a-mac", bad), "invalid MAC unexpectedly parsed");
	require(!WindowsBtUtil::parseMacAddress("AA:BB:CC:DD:EE:GG", bad), "non-hex MAC unexpectedly parsed");

	require(WindowsBtUtil::looksLikeSonyHeadset("WH-1000XM6"), "WH-1000XM6 not recognized");
	require(WindowsBtUtil::looksLikeSonyHeadset("LE_WF-1000XM5"), "WF-1000XM5 not recognized");
	require(WindowsBtUtil::looksLikeSonyHeadset("LinkBuds Fit"), "LinkBuds Fit not recognized");
	require(WindowsBtUtil::looksLikeSonyHeadset("ULT WEAR"), "ULT WEAR not recognized");
	require(!WindowsBtUtil::looksLikeSonyHeadset("AirPods Pro"), "AirPods falsely matched Sony");
}

void testMockBridgeEndToEnd()
{
	SonyHubHandle* handle = sonyhub_create(1);
	require(handle != nullptr, "sonyhub_create(mock) returned null");

	CallbackWaiter waiter;
	sonyhub_set_callback(handle, &CallbackWaiter::onEvent, &waiter);

	SonyHubDeviceEntry devices[8] = {};
	int32_t devCount = sonyhub_get_devices(handle, devices, 8);
	require(devCount == 1, "mock device count should be 1");
	require(std::string(devices[0].mac) == MockBluetoothConnector::defaultMockMac(), "mock MAC mismatch");
	require(devices[0].looks_like_sony, "mock device should match Sony heuristic");

	uint64_t req = sonyhub_connect_preferred(handle);
	auto [connOk, connErr] = waiter.waitFor(req);
	require(connOk && connErr.empty(), "mock connect failed");
	require(sonyhub_is_connected(handle), "sonyhub_is_connected should be true");

	req = sonyhub_refresh_status(handle);
	auto [refOk, refErr] = waiter.waitFor(req);
	require(refOk && refErr.empty(), "mock refresh_status failed");

	SonyHubStateSnapshot st{};
	sonyhub_get_state(handle, &st);
	require(st.connected, "snapshot connected should be true");
	require(std::string(st.protocol_version) == "v2", "mock protocol should be v2");
	require(st.ten_band_equalizer && st.equalizer_band_count == 10, "mock should expose 10-band EQ");
	require(st.battery_level == 84, "mock battery should be 84");
	require(std::string(st.codec) == "LDAC", "mock codec should be LDAC");
	require(st.supports_listening_mode && st.has_bgm && st.has_cinema, "mock should support BGM + Cinema");
	require(st.has_paired_devices && st.paired_device_count == 2, "mock should expose 2 paired devices");
	require(st.paired_devices[0].is_this_pc && st.paired_devices[0].playback, "first mock device should be this PC with playback");

	SonyHubPairedDevice pd0{};
	require(sonyhub_get_paired_device(handle, 0, &pd0) && pd0.is_this_pc && pd0.playback, "sonyhub_get_paired_device(0) mismatch");

	// Ambient Sound + Focus on Voice
	req = sonyhub_apply_mode(handle, SONYHUB_AMBIENT_SOUND, 14, true);
	auto [ambOk, ambErr] = waiter.waitFor(req);
	require(ambOk && ambErr.empty(), "apply_mode ambient failed");
	sonyhub_get_state(handle, &st);
	require(st.mode == SONYHUB_AMBIENT_SOUND && st.ambient_level == 14 && st.focus_on_voice, "ambient state mismatch");

	// Custom 10-band EQ
	const int32_t customBands[10] = { 8, 7, 6, 5, 6, 7, 8, 7, 6, 8 };
	req = sonyhub_set_custom_eq(handle, 0, customBands, 10);
	auto [eqOk, eqErr] = waiter.waitFor(req);
	require(eqOk && eqErr.empty(), "set_custom_eq failed");
	sonyhub_get_state(handle, &st);
	require(st.eq_preset == 0xA0 && st.eq_bands[0] == 8 && st.eq_bands[9] == 8, "custom EQ readback mismatch");

	// Listening Mode: BGM Living Room -> Cinema -> Standard
	req = sonyhub_set_listening_mode(handle, true, false, 2);
	auto [lmOk, lmErr] = waiter.waitFor(req);
	require(lmOk && lmErr.empty(), "set_listening_mode BGM failed");
	sonyhub_get_state(handle, &st);
	require(st.bgm_enabled && !st.cinema_enabled && st.bgm_room_size == 2, "BGM state mismatch");

	// Multipoint switch and pin
	req = sonyhub_switch_playback(handle, st.paired_devices[1].address, true);
	auto [swOk, swErr] = waiter.waitFor(req);
	require(swOk && swErr.empty(), "switch_playback with fix failed");
	sonyhub_get_state(handle, &st);
	require(st.playback_pinned && st.paired_devices[1].playback, "playback should now be pinned to device 1");

	char diag[2048] = {};
	int32_t diagLen = sonyhub_get_multipoint_diagnostics(handle, diag, sizeof(diag));
	require(diagLen > 0, "multipoint diagnostics should be non-empty");

	sonyhub_disconnect(handle);
	require(!sonyhub_is_connected(handle), "disconnect should clear connected state");
	sonyhub_destroy(handle);
}

// A dropped link is worth a reconnect and retry; a failure that leaves the link up (a recv timeout, an
// unsupported feature) is not: it must fail fast, report the error, and keep the session.
void testRetryOnlyOnDeadLink()
{
	SonyHubHandle* handle = sonyhub_create(1);
	CallbackWaiter waiter;
	sonyhub_set_callback(handle, &CallbackWaiter::onEvent, &waiter);
	require(waiter.waitFor(sonyhub_connect_preferred(handle)).first, "mock connect failed");
	require(waiter.waitFor(sonyhub_refresh_status(handle)).first, "mock refresh_status failed");

	sonyhub_debug_mock_fail_next_sends(handle, 1, /*should_disconnect=*/false);
	auto [softOk, softErr] = waiter.waitFor(sonyhub_set_dsee(handle, true));
	require(!softOk && softErr.find("Simulated") != std::string::npos,
		"a non-disconnecting failure must be reported, not reconnected and retried");
	require(sonyhub_is_connected(handle), "a non-disconnecting failure must keep the link up");

	sonyhub_debug_mock_fail_next_sends(handle, 1, /*should_disconnect=*/true);
	auto [hardOk, hardErr] = waiter.waitFor(sonyhub_set_dsee(handle, true));
	require(hardOk && hardErr.empty(), "a dropped link must reconnect and retry the command");
	require(sonyhub_is_connected(handle), "the retry must leave the link connected");
	SonyHubStateSnapshot st{};
	sonyhub_get_state(handle, &st);
	require(st.dsee, "the retried DSEE write did not land");

	sonyhub_destroy(handle);
}

// While a failed command reconnects, the link is briefly down. The UI polls sonyhub_is_connected, and a
// poll that lands in that gap would show "Headphones disconnected" and cancel the retry.
void testStaysConnectedWhileReconnecting()
{
	SonyHubHandle* handle = sonyhub_create(1);
	CallbackWaiter waiter;
	sonyhub_set_callback(handle, &CallbackWaiter::onEvent, &waiter);
	require(waiter.waitFor(sonyhub_connect_preferred(handle)).first, "mock connect failed");
	require(waiter.waitFor(sonyhub_refresh_status(handle)).first, "mock refresh_status failed");

	sonyhub_debug_mock_set_connect_delay_ms(handle, 400);
	sonyhub_debug_mock_fail_next_sends(handle, 1, /*should_disconnect=*/true);

	std::atomic<bool> stop{ false };
	std::atomic<bool> sawDisconnected{ false };
	std::thread poller([&] {
		while (!stop.load())
		{
			if (!sonyhub_is_connected(handle)) sawDisconnected = true;
			std::this_thread::sleep_for(std::chrono::milliseconds(2));
		}
	});
	auto [ok, err] = waiter.waitFor(sonyhub_set_dsee(handle, true));
	stop = true;
	poller.join();

	require(ok && err.empty(), "the command should succeed after the reconnect");
	require(!sawDisconnected.load(), "sonyhub_is_connected reported a disconnect while a command was reconnecting");
	sonyhub_destroy(handle);
}

void testMockConnectorTransientDrop()
{
	auto mock = std::make_unique<MockBluetoothConnector>();
	auto* raw = mock.get();
	mock->connect(MockBluetoothConnector::defaultMockMac());
	raw->setFailNextSends(1, true);

	auto frame = CommandSerializer::packageDataForBt({ 0x00, 0x00 }, DATA_TYPE::DATA_MDR, 0);
	bool caught = false;
	try
	{
		raw->send(frame.data(), frame.size());
	}
	catch (const RecoverableException& exc)
	{
		caught = exc.shouldDisconnect;
	}
	require(caught && !raw->isConnected(), "transient send failure did not disconnect mock link");

	// Reconnecting should restore transport without losing simulated device state.
	raw->connect(MockBluetoothConnector::defaultMockMac());
	require(raw->isConnected(), "mock reconnect failed");
}
}

int main()
{
	testMacAndNameHelpers();
	testMockBridgeEndToEnd();
	testMockConnectorTransientDrop();
	testRetryOnlyOnDeadLink();
	testStaysConnectedWhileReconnecting();
	std::cout << "Windows core & C-ABI bridge tests passed" << std::endl;
	return 0;
}
