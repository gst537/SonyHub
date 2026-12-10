#pragma once

#include "../../IBluetoothConnector.h"
#include "../../Constants.h"

#include <atomic>
#include <cstdint>
#include <deque>
#include <mutex>
#include <string>
#include <vector>

// In-memory Sony V2 (WH-1000XM6-like) headset simulator for offline tests and `--mock` UI mode.
class MockBluetoothConnector final : public IBluetoothConnector
{
public:
	MockBluetoothConnector();

	int send(char* buf, size_t length) noexcept(false) override;
	int recv(char* buf, size_t length) noexcept(false) override;
	void connect(const std::string& addrStr) noexcept(false) override;
	void disconnect() noexcept override;
	bool isConnected() noexcept override;
	std::vector<BluetoothDevice> getConnectedDevices() noexcept(false) override;
	SonyProtocolVersion getProtocolVersion() noexcept override;

	// Test hooks for simulating transient RFCOMM drops or phone preemption.
	void setFailNextSends(int count, bool shouldDisconnect = true);
	void simulateRemoteDisconnect();
	// Makes connect() take this long, like a real RFCOMM connect, so tests can observe a reconnect in progress.
	void setConnectDelayMs(int ms) { _connectDelayMs.store(ms); }
	static const char* defaultMockMac() { return "AA:BB:CC:DD:EE:01"; }
	static const char* defaultMockName() { return "WH-1000XM6 (Mock)"; }
	static const char* localHostMac() { return "10:20:30:40:50:60"; }

private:
	void queue(const Buffer& payload, DATA_TYPE type, unsigned char seq);
	void handleMdrCommand(const Buffer& req);
	void handleTable2Command(const Buffer& req);

	std::mutex _mtx;
	std::atomic<bool> _connected{ false };
	std::atomic<int> _connectDelayMs{ 0 };
	std::deque<Buffer> _incoming;
	int _failNextSends = 0;
	bool _failDisconnect = true;

	// Simulated hardware state (persists across reconnects within the same connector instance).
	bool _asmEnabled = true;
	int _asmLevel = 0; // 0 = NC, 1..20 = Ambient
	bool _focusOnVoice = false;
	int _batteryLevel = 84;
	bool _batteryCharging = false;
	int _eqPreset = 0x00; // OFF
	std::vector<int> _eqBands = { 6, 6, 7, 6, 6, 6, 6, 7, 6, 6 };
	bool _dsee = false;
	bool _bgmEnabled = false;
	int _bgmRoomSize = 1; // Living Room
	bool _cinemaEnabled = false;
	int _autoPowerOff = 1; // 5m
	bool _speakToChat = true;
	bool _adaptiveVolume = false;
	bool _multipointEnabled = true;
	bool _playbackPinned = false;
	std::string _playbackMac = "10:20:30:40:50:60";
};
