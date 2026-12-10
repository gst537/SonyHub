#include "SonyHubCoreBridge.h"
#include "WindowsBluetoothConnector.h"
#include "MockBluetoothConnector.h"

#include "../../BluetoothWrapper.h"
#include "../../Constants.h"
#include "../../Exceptions.h"
#include "../../Headphones.h"

#include <algorithm>
#include <atomic>
#include <condition_variable>
#include <cstring>
#include <deque>
#include <functional>
#include <memory>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

namespace
{
constexpr unsigned kBatteryPollEveryNTicks = 15;

void copyFixedString(char* dst, size_t dstSize, const std::string& src)
{
	if (dstSize == 0) return;
	size_t n = std::min(src.size(), dstSize - 1);
	if (n > 0) std::memcpy(dst, src.data(), n);
	dst[n] = '\0';
}

const char* sourceSwitchError(int result)
{
	switch (result)
	{
	case V2Table2Command::RESULT_SUCCESS: return nullptr;
	case V2Table2Command::RESULT_FAIL_CALLING: return "The headset refused: a call is in progress.";
	case V2Table2Command::RESULT_FAIL_A2DP_NOT_CONNECTED: return "The headset refused: that device isn't connected for audio.";
	case V2Table2Command::RESULT_FAIL_VOICE_ASSISTANT: return "The headset refused: the voice assistant has priority.";
	case V2Table2Command::RESULT_NO_CONFIRMATION: return "The headset didn't confirm the change. Showing the state it reports now.";
	default: return "The headset refused the source switch request.";
	}
}
} // namespace

struct SonyHubHandle
{
	explicit SonyHubHandle(bool useMock)
		: _useMock(useMock)
	{
		if (useMock)
		{
			auto mock = std::make_unique<MockBluetoothConnector>();
			_mock = mock.get();
			_bt = std::make_unique<BluetoothWrapper>(std::move(mock));
		}
		else
		{
			_bt = std::make_unique<BluetoothWrapper>(std::make_unique<WindowsBluetoothConnector>());
		}
		_snapshot.max_ambient_level = 20;
		_snapshot.battery_level = -1;
		_snapshot.battery_left = -1;
		_snapshot.battery_right = -1;
		_snapshot.battery_case = -1;
		_snapshot.equalizer_band_count = 5;
		_snapshot.bgm_room_size = 1;

		_worker = std::thread([this] { workerLoop(); });
	}

	~SonyHubHandle()
	{
		{
			std::lock_guard<std::mutex> g(_queueMtx);
			_stopping = true;
		}
		_queueCv.notify_all();
		if (_bt) _bt->disconnect();
		if (_worker.joinable()) _worker.join();
	}

	uint64_t enqueue(std::function<void(uint64_t reqId)> fn)
	{
		uint64_t reqId = _nextRequestId.fetch_add(1);
		{
			std::lock_guard<std::mutex> g(_queueMtx);
			if (_stopping) return 0;
			_queue.emplace_back(reqId, std::move(fn));
		}
		_queueCv.notify_one();
		return reqId;
	}

	void notifyCallback(uint64_t reqId, bool ok, const std::string& error)
	{
		SonyHubCallback cb = nullptr;
		void* userData = nullptr;
		{
			std::lock_guard<std::mutex> g(_cbMtx);
			cb = _callback;
			userData = _callbackUserData;
		}
		if (cb)
		{
			cb(reqId, ok, error.empty() ? nullptr : error.c_str(), userData);
		}
	}

	void syncSnapshotFromCore()
	{
		SonyHubStateSnapshot next{};
		next.max_ambient_level = 20;
		next.battery_level = -1;
		next.battery_left = -1;
		next.battery_right = -1;
		next.battery_case = -1;
		next.equalizer_band_count = 5;
		next.bgm_room_size = 1;

		std::string diag;
		const bool isConn = _bt && _bt->isConnected();
		next.connected = isConn;

		if (isConn && _hp)
		{
			copyFixedString(next.device_name, sizeof(next.device_name), _deviceName);
			copyFixedString(next.device_mac, sizeof(next.device_mac), _deviceMac);
			const bool isV2 = _bt->getProtocolVersion() == SonyProtocolVersion::V2;
			copyFixedString(next.protocol_version, sizeof(next.protocol_version), isV2 ? "v2" : "v1");

			next.supports_vpt = !isV2;
			next.vpt_preset = _hp->getVptType();

			if (!_hp->getAmbientSoundControl()) next.mode = SONYHUB_AMBIENT_OFF;
			else if (_hp->getAsmLevel() > 0) next.mode = SONYHUB_AMBIENT_SOUND;
			else next.mode = SONYHUB_AMBIENT_NOISE_CANCELING;

			next.ambient_level = _hp->getAsmLevel();
			next.focus_on_voice = _hp->getFocusOnVoice();
			next.focus_on_voice_available = _hp->isFocusOnVoiceAvailable();

			next.battery_level = _hp->getBatteryLevel();
			next.battery_charging = _hp->isBatteryCharging();
			next.has_dual_battery = _hp->hasDualBattery();
			next.battery_left = _hp->getBatteryLeft();
			next.battery_right = _hp->getBatteryRight();
			next.battery_case = _hp->getBatteryCase();
			next.battery_left_charging = _hp->isBatteryLeftCharging();
			next.battery_right_charging = _hp->isBatteryRightCharging();
			next.battery_case_charging = _hp->isBatteryCaseCharging();

			next.eq_preset = static_cast<int32_t>(static_cast<unsigned char>(_hp->getEqualizerPreset()));
			next.supports_equalizer = _hp->hasEqualizer() || _hp->isTenBandEqualizer();
			next.clear_bass = _hp->getClearBass();
			next.ten_band_equalizer = _hp->isTenBandEqualizer();
			next.equalizer_band_count = std::min(_hp->getEqualizerBandCount(), 10);
			for (int i = 0; i < next.equalizer_band_count; i++)
			{
				next.eq_bands[i] = _hp->getEqualizerBand(i);
			}

			next.supports_dsee = _hp->hasDsee();
			next.dsee = _hp->getDsee();

			next.has_bgm = _hp->hasBgm();
			next.bgm_enabled = _hp->getBgmEnabled();
			next.bgm_room_size = _hp->getBgmRoomSize();
			next.has_cinema = _hp->hasCinema();
			next.cinema_enabled = _hp->getCinemaEnabled();
			next.supports_listening_mode = next.has_bgm || next.has_cinema;

			next.has_auto_power_off = _hp->hasAutoPowerOff();
			next.auto_power_off = _hp->getAutoPowerOff();
			next.has_firmware = _hp->hasFirmware();
			if (next.has_firmware) copyFixedString(next.firmware, sizeof(next.firmware), _hp->getFirmware());
			next.has_codec = _hp->hasCodec();
			if (next.has_codec) copyFixedString(next.codec, sizeof(next.codec), _hp->getCodec());
			next.has_speak_to_chat = _hp->hasSpeakToChat();
			next.speak_to_chat = _hp->getSpeakToChat();
			next.has_adaptive_volume = _hp->hasAdaptiveVolume();
			next.adaptive_volume = _hp->getAdaptiveVolume();

			next.has_paired_devices = _hp->hasPairedDevices();
			const std::string hostMac = WindowsBtUtil::normalizeMacAddress(
				_useMock ? std::string(MockBluetoothConnector::localHostMac()) : WindowsBluetoothConnector::getLocalAdapterMac());
			auto paired = _hp->getPairedDevices();
			next.paired_device_count = static_cast<int32_t>(std::min<size_t>(paired.size(), 8));
			for (int32_t i = 0; i < next.paired_device_count; i++)
			{
				const auto& src = paired[static_cast<size_t>(i)];
				auto& dst = next.paired_devices[i];
				copyFixedString(dst.name, sizeof(dst.name), src.name);
				std::string normAddr = WindowsBtUtil::normalizeMacAddress(src.address);
				copyFixedString(dst.address, sizeof(dst.address), normAddr);
				dst.slot = src.slot;
				dst.class_of_device = src.classOfDevice;
				dst.playback = src.playback;
				dst.is_this_pc = !hostMac.empty() && normAddr == hostMac;
			}
			next.has_playback_pin_state = _hp->hasPlaybackPinState();
			next.playback_pinned = _hp->isPlaybackPinned();
			next.has_multipoint_setting = _hp->hasMultipointSetting();
			next.multipoint_enabled = _hp->getMultipointEnabled();
			diag = _hp->getMultipointDiagnostics();
		}

		std::lock_guard<std::mutex> g(_stateMtx);
		_snapshot = next;
		_multipointDiagnostics = std::move(diag);
	}

	bool reconnectAndRetryLocked(const std::function<void(Headphones*)>& action)
	{
		if (_deviceMac.empty() || !_bt) return false;
		try
		{
			_bt->disconnect();
			_bt->connect(_deviceMac);
			_hp = std::make_shared<Headphones>(*_bt);
			_hp->setDeviceName(_deviceName);
			_initialized = false;
			_hp->initDevice();
			_initialized = true;
			try { _hp->requestEqualizer(); } catch (...) {}
			try { _hp->requestDsee(); } catch (...) {}
			try { _hp->probeCapabilities(); } catch (...) {}
			action(_hp.get());
			return true;
		}
		catch (...)
		{
			return false;
		}
	}

	void runWithRetry(uint64_t reqId, const std::function<void(Headphones*)>& action, bool rollbackAmbientOnFailure = false)
	{
		if (!_hp || !_bt || !_bt->isConnected())
		{
			notifyCallback(reqId, false, "Not connected.");
			return;
		}

		// The link is down for a moment while a failed command reconnects and retries (it can even drop inside
		// the failing send itself). Report "connected" for the whole command so the UI's disconnect check does
		// not read that moment as the headphones going away.
		_commandActive = true;
		struct Clear { std::atomic<bool>& flag; ~Clear() { flag = false; } } clearActive{ _commandActive };

		bool ok = true;
		std::string err;
		try
		{
			action(_hp.get());
		}
		catch (const RecoverableException& exc)
		{
			if (rollbackAmbientOnFailure && _hp) _hp->discardAmbientChanges();
			// Only a dead link earns a reconnect. A recv timeout (1 s on Windows) or an "unsupported" refusal
			// leaves the link up, and tearing it down for one cost a full reconnect plus a capability re-probe
			// (about a second per unsupported feature) before the same command was simply sent again.
			if (!exc.shouldDisconnect || !reconnectAndRetryLocked(action))
			{
				ok = false;
				err = exc.what();
			}
		}
		catch (const std::exception& exc)
		{
			ok = false;
			err = exc.what();
		}

		if (!ok && rollbackAmbientOnFailure && _hp) _hp->discardAmbientChanges();
		syncSnapshotFromCore();
		notifyCallback(reqId, ok, err);
	}

	void workerLoop()
	{
		for (;;)
		{
			std::pair<uint64_t, std::function<void(uint64_t)>> item;
			{
				std::unique_lock<std::mutex> lk(_queueMtx);
				_queueCv.wait(lk, [this] { return _stopping || !_queue.empty(); });
				if (_stopping) return;
				item = std::move(_queue.front());
				_queue.pop_front();
			}
			item.second(item.first);
		}
	}

	const bool _useMock;
	MockBluetoothConnector* _mock = nullptr; // owned by _bt; set only for mock handles
	std::unique_ptr<BluetoothWrapper> _bt;
	std::shared_ptr<Headphones> _hp;
	std::string _deviceName;
	std::string _deviceMac;
	std::atomic<bool> _initialized{ false };
	std::atomic<bool> _commandActive{ false };
	unsigned _dynamicTick = 0;

	std::mutex _stateMtx;
	SonyHubStateSnapshot _snapshot{};
	std::string _multipointDiagnostics;

	std::mutex _cbMtx;
	SonyHubCallback _callback = nullptr;
	void* _callbackUserData = nullptr;

	std::atomic<uint64_t> _nextRequestId{ 1 };
	std::mutex _queueMtx;
	std::condition_variable _queueCv;
	std::deque<std::pair<uint64_t, std::function<void(uint64_t)>>> _queue;
	bool _stopping = false;
	std::thread _worker;
};

extern "C" {

SONYHUB_API SonyHubHandle* sonyhub_create(int32_t use_mock)
{
	return new SonyHubHandle(use_mock != 0);
}

SONYHUB_API void sonyhub_destroy(SonyHubHandle* handle)
{
	delete handle;
}

SONYHUB_API void sonyhub_set_callback(SonyHubHandle* handle, SonyHubCallback cb, void* user_data)
{
	if (!handle) return;
	std::lock_guard<std::mutex> g(handle->_cbMtx);
	handle->_callback = cb;
	handle->_callbackUserData = user_data;
}

SONYHUB_API bool sonyhub_is_connected(SonyHubHandle* handle)
{
	return handle && handle->_bt && (handle->_commandActive.load() || handle->_bt->isConnected());
}

SONYHUB_API bool sonyhub_is_system_sony_connected(SonyHubHandle* handle)
{
	if (!handle) return false;
	if (handle->_useMock) return true;
	try
	{
		for (const auto& d : WindowsBluetoothConnector::enumeratePairedDevices())
		{
			if (d.connected && WindowsBtUtil::looksLikeSonyHeadset(d.name)) return true;
		}
	}
	catch (...) {}
	return false;
}

SONYHUB_API int32_t sonyhub_get_devices(SonyHubHandle* handle, SonyHubDeviceEntry* out_devices, int32_t max_count)
{
	if (!handle || !out_devices || max_count <= 0) return 0;
	try
	{
		if (handle->_useMock)
		{
			SonyHubDeviceEntry entry{};
			copyFixedString(entry.name, sizeof(entry.name), MockBluetoothConnector::defaultMockName());
			copyFixedString(entry.mac, sizeof(entry.mac), MockBluetoothConnector::defaultMockMac());
			entry.connected = true;
			entry.looks_like_sony = true;
			out_devices[0] = entry;
			return 1;
		}

		auto list = WindowsBluetoothConnector::enumeratePairedDevices();
		int32_t count = static_cast<int32_t>(std::min<size_t>(list.size(), static_cast<size_t>(max_count)));
		for (int32_t i = 0; i < count; i++)
		{
			const auto& src = list[static_cast<size_t>(i)];
			SonyHubDeviceEntry entry{};
			copyFixedString(entry.name, sizeof(entry.name), src.name);
			copyFixedString(entry.mac, sizeof(entry.mac), src.mac);
			entry.connected = src.connected;
			entry.looks_like_sony = WindowsBtUtil::looksLikeSonyHeadset(src.name);
			out_devices[i] = entry;
		}
		return count;
	}
	catch (...)
	{
		return 0;
	}
}

SONYHUB_API void sonyhub_get_state(SonyHubHandle* handle, SonyHubStateSnapshot* out_state)
{
	if (!handle || !out_state) return;
	std::lock_guard<std::mutex> g(handle->_stateMtx);
	*out_state = handle->_snapshot;
}

SONYHUB_API bool sonyhub_get_paired_device(SonyHubHandle* handle, int32_t index, SonyHubPairedDevice* out_device)
{
	if (!handle || !out_device || index < 0) return false;
	std::lock_guard<std::mutex> g(handle->_stateMtx);
	if (index >= handle->_snapshot.paired_device_count || index >= 8) return false;
	*out_device = handle->_snapshot.paired_devices[index];
	return true;
}

SONYHUB_API int32_t sonyhub_get_multipoint_diagnostics(SonyHubHandle* handle, char* out_buf, int32_t buf_len)
{
	if (!handle || !out_buf || buf_len <= 0) return 0;
	std::lock_guard<std::mutex> g(handle->_stateMtx);
	copyFixedString(out_buf, static_cast<size_t>(buf_len), handle->_multipointDiagnostics);
	return static_cast<int32_t>(std::strlen(out_buf));
}

SONYHUB_API uint64_t sonyhub_connect_preferred(SonyHubHandle* handle)
{
	if (!handle) return 0;
	return handle->enqueue([handle](uint64_t reqId) {
		std::string targetMac;
		std::string targetName;
		try
		{
			if (handle->_useMock)
			{
				targetMac = MockBluetoothConnector::defaultMockMac();
				targetName = MockBluetoothConnector::defaultMockName();
			}
			else
			{
				auto devices = WindowsBluetoothConnector::enumeratePairedDevices();
				for (const auto& d : devices)
				{
					if (d.connected && WindowsBtUtil::looksLikeSonyHeadset(d.name))
					{
						targetMac = d.mac;
						targetName = d.name;
						break;
					}
				}
				if (targetMac.empty())
				{
					for (const auto& d : devices)
					{
						if (WindowsBtUtil::looksLikeSonyHeadset(d.name))
						{
							targetMac = d.mac;
							targetName = d.name;
							break;
						}
					}
				}
			}
		}
		catch (const std::exception& exc)
		{
			handle->notifyCallback(reqId, false, exc.what());
			return;
		}

		if (targetMac.empty())
		{
			handle->notifyCallback(reqId, false, "No paired Sony headset found. Pair your headphones in Windows Bluetooth settings first.");
			return;
		}

		try
		{
			handle->_bt->connect(targetMac);
			handle->_deviceMac = targetMac;
			handle->_deviceName = targetName;
			handle->_hp = std::make_shared<Headphones>(*handle->_bt);
			handle->_hp->setDeviceName(targetName);
			handle->_initialized = false;
			handle->_dynamicTick = 0;
			handle->syncSnapshotFromCore();
			handle->notifyCallback(reqId, true, "");
		}
		catch (const std::exception& exc)
		{
			handle->_hp.reset();
			handle->syncSnapshotFromCore();
			handle->notifyCallback(reqId, false, exc.what());
		}
	});
}

SONYHUB_API uint64_t sonyhub_connect_device(SonyHubHandle* handle, const char* mac_utf8, const char* name_utf8)
{
	if (!handle || !mac_utf8) return 0;
	std::string mac = mac_utf8;
	std::string name = name_utf8 ? name_utf8 : "";
	return handle->enqueue([handle, mac, name](uint64_t reqId) {
		try
		{
			handle->_bt->connect(mac);
			handle->_deviceMac = mac;
			handle->_deviceName = name.empty() ? mac : name;
			handle->_hp = std::make_shared<Headphones>(*handle->_bt);
			handle->_hp->setDeviceName(handle->_deviceName);
			handle->_initialized = false;
			handle->_dynamicTick = 0;
			handle->syncSnapshotFromCore();
			handle->notifyCallback(reqId, true, "");
		}
		catch (const std::exception& exc)
		{
			handle->_hp.reset();
			handle->syncSnapshotFromCore();
			handle->notifyCallback(reqId, false, exc.what());
		}
	});
}

SONYHUB_API void sonyhub_disconnect(SonyHubHandle* handle)
{
	if (!handle) return;
	if (handle->_bt) handle->_bt->disconnect();
	handle->enqueue([handle](uint64_t) {
		handle->_hp.reset();
		handle->_deviceName.clear();
		handle->_deviceMac.clear();
		handle->_initialized = false;
		handle->syncSnapshotFromCore();
	});
	// Also clear cached snapshot immediately for synchronous callers after disconnect().
	std::lock_guard<std::mutex> g(handle->_stateMtx);
	handle->_snapshot.connected = false;
	handle->_snapshot.device_name[0] = '\0';
	handle->_snapshot.device_mac[0] = '\0';
	handle->_multipointDiagnostics.clear();
}

SONYHUB_API uint64_t sonyhub_refresh_status(SonyHubHandle* handle)
{
	if (!handle) return 0;
	return handle->enqueue([handle](uint64_t reqId) {
		if (!handle->_hp || !handle->_bt || !handle->_bt->isConnected())
		{
			handle->notifyCallback(reqId, false, "Not connected.");
			return;
		}
		auto hp = handle->_hp;
		if (!handle->_initialized.load())
		{
			try { hp->initDevice(); handle->_initialized = true; } catch (...) {}
		}
		try { hp->requestAmbientState(); } catch (...) {}
		try { hp->requestBattery(); } catch (...) {}
		try { hp->requestEqualizer(); } catch (...) {}
		try { hp->requestDsee(); } catch (...) {}
		handle->syncSnapshotFromCore();
		handle->notifyCallback(0, true, "");

		try { hp->probeCapabilities(); } catch (...) {}
		try { hp->requestMultipoint(); } catch (...) {}
		handle->syncSnapshotFromCore();
		handle->notifyCallback(reqId, true, "");
	});
}

SONYHUB_API uint64_t sonyhub_refresh_dynamic(SonyHubHandle* handle)
{
	if (!handle) return 0;
	return handle->enqueue([handle](uint64_t reqId) {
		if (!handle->_hp || !handle->_bt || !handle->_bt->isConnected())
		{
			handle->notifyCallback(reqId, true, "");
			return;
		}
		auto hp = handle->_hp;
		const bool isV2 = handle->_bt->getProtocolVersion() == SonyProtocolVersion::V2;
		try { hp->requestAmbientState(); } catch (...) {}
		// Poll battery every Nth tick on V2 only: 0x22 is POWER_OFF on V1.
		if (isV2 && (handle->_dynamicTick++ % kBatteryPollEveryNTicks) == 0)
		{
			try { hp->requestBattery(); } catch (...) {}
		}
		handle->syncSnapshotFromCore();
		handle->notifyCallback(reqId, true, "");
	});
}

SONYHUB_API uint64_t sonyhub_refresh_multipoint(SonyHubHandle* handle)
{
	if (!handle) return 0;
	return handle->enqueue([handle](uint64_t reqId) {
		if (!handle->_hp || !handle->_bt || !handle->_bt->isConnected()
			|| handle->_bt->getProtocolVersion() != SonyProtocolVersion::V2
			|| !handle->_initialized.load())
		{
			handle->notifyCallback(reqId, true, "");
			return;
		}
		try { handle->_hp->requestMultipoint(); } catch (...) {}
		handle->syncSnapshotFromCore();
		handle->notifyCallback(reqId, true, "");
	});
}

SONYHUB_API uint64_t sonyhub_refresh_listening_mode(SonyHubHandle* handle)
{
	if (!handle) return 0;
	return handle->enqueue([handle](uint64_t reqId) {
		if (!handle->_hp || !handle->_bt || !handle->_bt->isConnected()
			|| handle->_bt->getProtocolVersion() != SonyProtocolVersion::V2
			|| !handle->_initialized.load())
		{
			handle->notifyCallback(reqId, true, "");
			return;
		}
		try { handle->_hp->requestListeningMode(); } catch (...) {}
		handle->syncSnapshotFromCore();
		handle->notifyCallback(reqId, true, "");
	});
}

SONYHUB_API uint64_t sonyhub_apply_mode(SonyHubHandle* handle, SonyHubAmbientMode mode, int32_t level, bool focus_voice)
{
	if (!handle) return 0;
	return handle->enqueue([handle, mode, level, focus_voice](uint64_t reqId) {
		handle->runWithRetry(reqId, [=](Headphones* hp) {
			switch (mode)
			{
			case SONYHUB_AMBIENT_OFF:
				hp->setAmbientSoundControl(false);
				break;
			case SONYHUB_AMBIENT_NOISE_CANCELING:
				hp->setAmbientSoundControl(true);
				hp->setAsmLevel(0);
				hp->setFocusOnVoice(false);
				break;
			case SONYHUB_AMBIENT_SOUND:
				hp->setAmbientSoundControl(true);
				hp->setAsmLevel(std::max<int>(level, 1));
				hp->setFocusOnVoice(focus_voice);
				break;
			}
			if (hp->isChanged()) hp->setChanges();
		}, /*rollbackAmbientOnFailure=*/true);
	});
}

SONYHUB_API uint64_t sonyhub_set_eq_preset(SonyHubHandle* handle, int32_t preset)
{
	if (!handle) return 0;
	return handle->enqueue([handle, preset](uint64_t reqId) {
		handle->runWithRetry(reqId, [preset](Headphones* hp) {
			if (!hp->hasEqualizer()) { try { hp->requestEqualizer(); } catch (...) {} }
			hp->setEqualizerPreset(static_cast<EQ_PRESET>(static_cast<unsigned char>(preset)));
		});
	});
}

SONYHUB_API uint64_t sonyhub_set_custom_eq(SonyHubHandle* handle, int32_t clear_bass, const int32_t* bands, int32_t band_count)
{
	if (!handle || !bands || band_count <= 0) return 0;
	std::vector<int> copyBands(bands, bands + band_count);
	return handle->enqueue([handle, clear_bass, copyBands = std::move(copyBands)](uint64_t reqId) {
		handle->runWithRetry(reqId, [clear_bass, &copyBands](Headphones* hp) {
			if (!hp->hasEqualizer()) { try { hp->requestEqualizer(); } catch (...) {} }
			hp->setEqualizerCustom(clear_bass, copyBands);
		});
	});
}

SONYHUB_API uint64_t sonyhub_set_dsee(SonyHubHandle* handle, bool enabled)
{
	if (!handle) return 0;
	return handle->enqueue([handle, enabled](uint64_t reqId) {
		if (!handle->_hp || !handle->_hp->hasDsee())
		{
			handle->notifyCallback(reqId, false, "Not supported on this device.");
			return;
		}
		handle->runWithRetry(reqId, [enabled](Headphones* hp) { hp->setDsee(enabled); });
	});
}

SONYHUB_API uint64_t sonyhub_set_vpt_preset(SonyHubHandle* handle, int32_t preset)
{
	if (!handle) return 0;
	return handle->enqueue([handle, preset](uint64_t reqId) {
		if (!handle->_bt || handle->_bt->getProtocolVersion() != SonyProtocolVersion::V1)
		{
			handle->notifyCallback(reqId, false, "Surround VPT is not supported on this device.");
			return;
		}
		handle->runWithRetry(reqId, [preset](Headphones* hp) {
			hp->setVptType(preset);
			if (hp->isChanged()) hp->setChanges();
		});
	});
}

SONYHUB_API uint64_t sonyhub_set_listening_mode(SonyHubHandle* handle, bool bgm_enabled, bool cinema_enabled, int32_t room_size)
{
	if (!handle) return 0;
	return handle->enqueue([handle, bgm_enabled, cinema_enabled, room_size](uint64_t reqId) {
		handle->runWithRetry(reqId, [=](Headphones* hp) {
			if (!hp->hasBgm() && !hp->hasCinema()) hp->requestListeningMode();
			hp->setListeningMode(bgm_enabled, cinema_enabled, room_size);
		});
	});
}

SONYHUB_API uint64_t sonyhub_set_auto_power_off(SonyHubHandle* handle, int32_t index)
{
	if (!handle) return 0;
	return handle->enqueue([handle, index](uint64_t reqId) {
		handle->runWithRetry(reqId, [index](Headphones* hp) { hp->setAutoPowerOff(index); });
	});
}

SONYHUB_API uint64_t sonyhub_set_speak_to_chat(SonyHubHandle* handle, bool enabled)
{
	if (!handle) return 0;
	return handle->enqueue([handle, enabled](uint64_t reqId) {
		handle->runWithRetry(reqId, [enabled](Headphones* hp) { hp->setSpeakToChat(enabled); });
	});
}

SONYHUB_API uint64_t sonyhub_set_adaptive_volume(SonyHubHandle* handle, bool enabled)
{
	if (!handle) return 0;
	return handle->enqueue([handle, enabled](uint64_t reqId) {
		handle->runWithRetry(reqId, [enabled](Headphones* hp) { hp->setAdaptiveVolume(enabled); });
	});
}

SONYHUB_API uint64_t sonyhub_set_multipoint(SonyHubHandle* handle, bool enabled)
{
	if (!handle) return 0;
	return handle->enqueue([handle, enabled](uint64_t reqId) {
		handle->runWithRetry(reqId, [enabled](Headphones* hp) { hp->setMultipoint(enabled); });
	});
}

SONYHUB_API uint64_t sonyhub_switch_playback(SonyHubHandle* handle, const char* address_utf8, bool fix)
{
	if (!handle || !address_utf8) return 0;
	std::string target = address_utf8;
	return handle->enqueue([handle, target, fix](uint64_t reqId) {
		if (!handle->_hp || !handle->_bt || !handle->_bt->isConnected()
			|| handle->_bt->getProtocolVersion() != SonyProtocolVersion::V2
			|| !handle->_initialized.load())
		{
			handle->notifyCallback(reqId, false, "Not connected.");
			return;
		}
		std::string err;
		try
		{
			bool alreadyPlaying = false;
			const std::string normTarget = WindowsBtUtil::normalizeMacAddress(target);
			for (const auto& device : handle->_hp->getPairedDevices())
			{
				if (device.playback && WindowsBtUtil::normalizeMacAddress(device.address) == normTarget)
				{
					alreadyPlaying = true;
				}
			}
			const bool pinned = handle->_hp->isPlaybackPinned();
			int result = V2Table2Command::RESULT_SUCCESS;
			if (!fix)
			{
				result = handle->_hp->switchPlaybackDevice(target);
				if (result == V2Table2Command::RESULT_SUCCESS && pinned)
				{
					result = handle->_hp->setPlaybackPinned(false);
				}
			}
			else
			{
				bool unfixed = false;
				if (pinned && !alreadyPlaying)
				{
					result = handle->_hp->setPlaybackPinned(false);
					if (result == V2Table2Command::RESULT_SUCCESS) unfixed = true;
				}
				if (result == V2Table2Command::RESULT_SUCCESS && !alreadyPlaying)
				{
					result = handle->_hp->switchPlaybackDevice(target);
					if (result != V2Table2Command::RESULT_SUCCESS && unfixed)
					{
						handle->_hp->setPlaybackPinned(true);
					}
				}
				if (result == V2Table2Command::RESULT_SUCCESS)
				{
					result = handle->_hp->setPlaybackPinned(true);
				}
			}
			if (const char* msg = sourceSwitchError(result)) err = msg;
		}
		catch (const std::exception& exc)
		{
			err = exc.what();
		}
		try { handle->_hp->requestMultipoint(); } catch (...) {}
		handle->syncSnapshotFromCore();
		handle->notifyCallback(reqId, err.empty(), err);
	});
}

SONYHUB_API uint64_t sonyhub_set_playback_pinned(SonyHubHandle* handle, bool pinned)
{
	if (!handle) return 0;
	return handle->enqueue([handle, pinned](uint64_t reqId) {
		if (!handle->_hp || !handle->_bt || !handle->_bt->isConnected()
			|| handle->_bt->getProtocolVersion() != SonyProtocolVersion::V2
			|| !handle->_initialized.load())
		{
			handle->notifyCallback(reqId, false, "Not connected.");
			return;
		}
		std::string err;
		try
		{
			const int result = handle->_hp->setPlaybackPinned(pinned);
			if (const char* msg = sourceSwitchError(result)) err = msg;
		}
		catch (const std::exception& exc)
		{
			err = exc.what();
		}
		try { handle->_hp->requestMultipoint(); } catch (...) {}
		handle->syncSnapshotFromCore();
		handle->notifyCallback(reqId, err.empty(), err);
	});
}

SONYHUB_API void sonyhub_debug_mock_set_connect_delay_ms(SonyHubHandle* handle, int32_t ms)
{
	if (!handle || !handle->_mock) return;
	handle->_mock->setConnectDelayMs(ms);
}

SONYHUB_API void sonyhub_debug_mock_fail_next_sends(SonyHubHandle* handle, int32_t count, bool should_disconnect)
{
	if (!handle || !handle->_mock) return;
	handle->_mock->setFailNextSends(count, should_disconnect);
}

} // extern "C"
