#pragma once

#include "../../IBluetoothConnector.h"
#include "../../Constants.h"

#include <atomic>
#include <cstdint>
#include <mutex>
#include <string>
#include <vector>

struct WindowsBluetoothDeviceInfo
{
	std::string name;
	std::string mac;
	bool connected = false;
};

// Pure helpers kept platform-independent so they are covered by unit tests on all platforms.
namespace WindowsBtUtil
{
	bool parseMacAddress(const std::string& addr, uint64_t& outBthAddr);
	std::string formatMacAddress(const uint8_t bytesLE[6]);
	std::string formatMacAddressBE(uint64_t bthAddr);
	std::string normalizeMacAddress(const std::string& addr);
	bool looksLikeSonyHeadset(const std::string& name);
}

class WindowsBluetoothConnector final : public IBluetoothConnector
{
public:
	WindowsBluetoothConnector();
	~WindowsBluetoothConnector() override;

	int send(char* buf, size_t length) noexcept(false) override;
	int recv(char* buf, size_t length) noexcept(false) override;
	void connect(const std::string& addrStr) noexcept(false) override;
	void disconnect() noexcept override;
	bool isConnected() noexcept override;
	std::vector<BluetoothDevice> getConnectedDevices() noexcept(false) override;
	SonyProtocolVersion getProtocolVersion() noexcept override;

	static std::vector<WindowsBluetoothDeviceInfo> enumeratePairedDevices();
	static std::string getLocalAdapterMac();

private:
	std::atomic<bool> _connected{ false };
	std::atomic<SonyProtocolVersion> _protocolVersion{ SonyProtocolVersion::V1 };
#ifdef _WIN32
	std::mutex _socketMtx;
	uintptr_t _socket = ~uintptr_t(0); // INVALID_SOCKET without leaking WinSock headers here.
#endif
};
