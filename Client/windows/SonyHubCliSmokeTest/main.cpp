#include "SonyHubCoreBridge.h"

#include <chrono>
#include <condition_variable>
#include <cstring>
#include <iostream>
#include <mutex>
#include <string>

namespace
{
struct Waiter
{
	std::mutex mtx;
	std::condition_variable cv;
	uint64_t doneId = 0;
	bool ok = false;
	std::string error;

	static void onCallback(uint64_t reqId, bool ok, const char* err, void* userData)
	{
		if (reqId == 0) return; // Ignore intermediate fast-pass update; wait for final completion.
		auto* self = static_cast<Waiter*>(userData);
		std::lock_guard<std::mutex> g(self->mtx);
		self->doneId = reqId;
		self->ok = ok;
		self->error = err ? err : "";
		self->cv.notify_all();
	}

	bool wait(uint64_t reqId, std::string& outError)
	{
		std::unique_lock<std::mutex> lk(mtx);
		bool ready = cv.wait_for(lk, std::chrono::seconds(15), [&] { return doneId == reqId; });
		if (!ready)
		{
			outError = "Timed out waiting for request " + std::to_string(reqId);
			return false;
		}
		outError = error;
		return ok;
	}
};

const char* ambientModeLabel(SonyHubAmbientMode mode)
{
	switch (mode)
	{
	case SONYHUB_AMBIENT_OFF: return "Off";
	case SONYHUB_AMBIENT_NOISE_CANCELING: return "Noise Canceling";
	case SONYHUB_AMBIENT_SOUND: return "Ambient Sound";
	default: return "Unknown";
	}
}
} // namespace

int main(int argc, char** argv)
{
	bool useMock = false;
	bool cycleAnc = false;
	std::string explicitMac;

	for (int i = 1; i < argc; i++)
	{
		std::string arg = argv[i];
		if (arg == "--mock") useMock = true;
		else if (arg == "--cycle-anc") cycleAnc = true;
		else if (arg == "--mac" && i + 1 < argc) explicitMac = argv[++i];
		else if (arg == "--help" || arg == "-h")
		{
			std::cout << "Usage: SonyHubCliSmokeTest [--mock] [--mac AA:BB:CC:DD:EE:FF] [--cycle-anc]\n";
			return 0;
		}
	}

	SonyHubHandle* handle = sonyhub_create(useMock ? 1 : 0);
	Waiter waiter;
	sonyhub_set_callback(handle, &Waiter::onCallback, &waiter);

	SonyHubDeviceEntry devices[16] = {};
	int32_t count = sonyhub_get_devices(handle, devices, 16);
	std::cout << "Paired Bluetooth devices (" << count << "):\n";
	for (int32_t i = 0; i < count; i++)
	{
		std::cout << "  [" << i << "] " << devices[i].name
			<< " (" << devices[i].mac << ")"
			<< (devices[i].connected ? " [connected]" : "")
			<< (devices[i].looks_like_sony ? " [Sony]" : "") << "\n";
	}

	std::string err;
	uint64_t req = explicitMac.empty()
		? sonyhub_connect_preferred(handle)
		: sonyhub_connect_device(handle, explicitMac.c_str(), "");
	if (!waiter.wait(req, err))
	{
		std::cerr << "Connect failed: " << err << "\n";
		sonyhub_destroy(handle);
		return 1;
	}

	req = sonyhub_refresh_status(handle);
	waiter.wait(req, err);

	SonyHubStateSnapshot st{};
	sonyhub_get_state(handle, &st);
	std::cout << "\nConnected: " << st.device_name << " (" << st.device_mac << ") proto=" << st.protocol_version << "\n";
	if (st.has_firmware) std::cout << "Firmware : " << st.firmware << "\n";
	if (st.has_codec) std::cout << "Codec    : " << st.codec << "\n";
	std::cout << "Battery  : " << st.battery_level << "% (charging=" << (st.battery_charging ? "yes" : "no") << ")\n";
	std::cout << "Ambient  : " << ambientModeLabel(st.mode) << " (level=" << st.ambient_level
		<< ", voice=" << (st.focus_on_voice ? "on" : "off") << ")\n";
	std::cout << "EQ       : preset=0x" << std::hex << st.eq_preset << std::dec
		<< " bands=" << st.equalizer_band_count << (st.ten_band_equalizer ? " (10-band)" : " (5-band)") << "\n";
	if (st.supports_listening_mode)
	{
		std::cout << "Listening: BGM=" << (st.bgm_enabled ? "on" : "off")
			<< " room=" << st.bgm_room_size
			<< " Cinema=" << (st.cinema_enabled ? "on" : "off") << "\n";
	}
	if (st.has_paired_devices)
	{
		std::cout << "Multipoint (" << st.paired_device_count << " devices, pinned="
			<< (st.playback_pinned ? "yes" : "no") << "):\n";
		for (int32_t i = 0; i < st.paired_device_count; i++)
		{
			const auto& d = st.paired_devices[i];
			std::cout << "  - " << d.name << " (" << d.address << ") slot=" << d.slot
				<< (d.playback ? " [PLAYBACK]" : "")
				<< (d.is_this_pc ? " [THIS PC]" : "") << "\n";
		}
	}

	if (cycleAnc)
	{
		std::cout << "\nCycling Ambient Sound Control...\n";
		waiter.wait(sonyhub_apply_mode(handle, SONYHUB_AMBIENT_SOUND, 10, false), err);
		waiter.wait(sonyhub_apply_mode(handle, SONYHUB_AMBIENT_OFF, 0, false), err);
		waiter.wait(sonyhub_apply_mode(handle, st.mode, st.ambient_level, st.focus_on_voice), err);
		std::cout << "Restored original Ambient Sound Control state.\n";
	}

	sonyhub_disconnect(handle);
	sonyhub_destroy(handle);
	return 0;
}
