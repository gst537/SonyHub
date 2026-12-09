#ifdef _WIN32
	#ifndef WIN32_LEAN_AND_MEAN
		#define WIN32_LEAN_AND_MEAN
	#endif
	#ifndef NOMINMAX
		#define NOMINMAX
	#endif
	#include <winsock2.h>
	#include <ws2bth.h>
	#include <bluetoothapis.h>
	#include <windows.h>
#endif

#include "WindowsBluetoothConnector.h"

#include <algorithm>
#include <array>
#include <cctype>
#include <cstdio>
#include <cstring>
#include <stdexcept>

namespace WindowsBtUtil
{
bool parseMacAddress(const std::string& addr, uint64_t& outBthAddr)
{
	if (addr.size() != 17) return false;
	uint64_t result = 0;
	char expectedSep = '\0';
	for (int i = 0; i < 6; i++)
	{
		size_t pos = static_cast<size_t>(i * 3);
		char c0 = addr[pos];
		char c1 = addr[pos + 1];
		auto hexVal = [](char c) -> int {
			if (c >= '0' && c <= '9') return c - '0';
			if (c >= 'a' && c <= 'f') return 10 + (c - 'a');
			if (c >= 'A' && c <= 'F') return 10 + (c - 'A');
			return -1;
		};
		int h0 = hexVal(c0);
		int h1 = hexVal(c1);
		if (h0 < 0 || h1 < 0) return false;
		if (i < 5)
		{
			char sep = addr[pos + 2];
			if (sep != ':' && sep != '-') return false;
			if (expectedSep == '\0') expectedSep = sep;
			else if (sep != expectedSep) return false;
		}
		result = (result << 8) | static_cast<uint64_t>((h0 << 4) | h1);
	}
	outBthAddr = result;
	return true;
}

std::string formatMacAddress(const uint8_t bytesLE[6])
{
	char buf[18] = {};
	std::snprintf(buf, sizeof(buf), "%02X:%02X:%02X:%02X:%02X:%02X",
		bytesLE[5], bytesLE[4], bytesLE[3], bytesLE[2], bytesLE[1], bytesLE[0]);
	return std::string(buf);
}

std::string formatMacAddressBE(uint64_t bthAddr)
{
	char buf[18] = {};
	std::snprintf(buf, sizeof(buf), "%02X:%02X:%02X:%02X:%02X:%02X",
		static_cast<unsigned>((bthAddr >> 40) & 0xFF),
		static_cast<unsigned>((bthAddr >> 32) & 0xFF),
		static_cast<unsigned>((bthAddr >> 24) & 0xFF),
		static_cast<unsigned>((bthAddr >> 16) & 0xFF),
		static_cast<unsigned>((bthAddr >> 8) & 0xFF),
		static_cast<unsigned>(bthAddr & 0xFF));
	return std::string(buf);
}

std::string normalizeMacAddress(const std::string& addr)
{
	uint64_t parsed = 0;
	if (parseMacAddress(addr, parsed))
	{
		return formatMacAddressBE(parsed);
	}
	std::string out = addr;
	for (char& ch : out)
	{
		if (ch == '-') ch = ':';
		else ch = static_cast<char>(std::toupper(static_cast<unsigned char>(ch)));
	}
	return out;
}

bool looksLikeSonyHeadset(const std::string& name)
{
	if (name.empty()) return false;
	std::string lower;
	lower.reserve(name.size());
	for (char ch : name) lower.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(ch))));

	static constexpr const char* kKeywords[] = {
		"wh-", "wf-", "wi-", "mdr-", "xb", "linkbuds", "ult", "sony", "xm6", "xm5", "xm4", "xm3", "1000x"
	};
	for (const char* kw : kKeywords)
	{
		if (lower.find(kw) != std::string::npos) return true;
	}
	return false;
}
} // namespace WindowsBtUtil

#ifdef _WIN32

namespace
{
// 96CC203E-5068-46ad-B32D-E316F5E069BA
constexpr GUID kSonyServiceGuidV1 = {
	0x96CC203E, 0x5068, 0x46AD, { 0xB3, 0x2D, 0xE3, 0x16, 0xF5, 0xE0, 0x69, 0xBA }
};
// 956C7B26-D49A-4BA8-B03F-B17D393CB6E2
constexpr GUID kSonyServiceGuidV2 = {
	0x956C7B26, 0xD49A, 0x4BA8, { 0xB0, 0x3F, 0xB1, 0x7D, 0x39, 0x3C, 0xB6, 0xE2 }
};

class WinsockSession
{
public:
	static void ensureInitialized()
	{
		static WinsockSession instance;
		if (!instance._ok)
		{
			throw std::runtime_error("WSAStartup failed with error " + std::to_string(instance._err));
		}
	}

private:
	WinsockSession()
	{
		WSADATA wsa{};
		_err = ::WSAStartup(MAKEWORD(2, 2), &wsa);
		_ok = (_err == 0);
	}
	~WinsockSession()
	{
		if (_ok) ::WSACleanup();
	}
	bool _ok = false;
	int _err = 0;
};

std::string wideToUtf8(const wchar_t* wstr)
{
	if (!wstr || !*wstr) return {};
	int len = ::WideCharToMultiByte(CP_UTF8, 0, wstr, -1, nullptr, 0, nullptr, nullptr);
	if (len <= 1) return {};
	std::string out(static_cast<size_t>(len - 1), '\0');
	::WideCharToMultiByte(CP_UTF8, 0, wstr, -1, out.data(), len, nullptr, nullptr);
	return out;
}

bool hasLocalBluetoothRadio()
{
	BLUETOOTH_FIND_RADIO_PARAMS params{ sizeof(BLUETOOTH_FIND_RADIO_PARAMS) };
	HANDLE hRadio = nullptr;
	HBLUETOOTH_RADIO_FIND hFind = ::BluetoothFindFirstRadio(&params, &hRadio);
	if (!hFind) return false;
	::CloseHandle(hRadio);
	::BluetoothFindRadioClose(hFind);
	return true;
}

constexpr long kConnectTimeoutSec = 8;

SOCKET tryConnectRfcomm(uint64_t bthAddr, const GUID& serviceGuid, int& outWsaError)
{
	SOCKET sock = ::socket(AF_BTH, SOCK_STREAM, BTHPROTO_RFCOMM);
	if (sock == INVALID_SOCKET)
	{
		outWsaError = ::WSAGetLastError();
		return INVALID_SOCKET;
	}

	DWORD rcvTimeoutMs = 1000;
	DWORD sndTimeoutMs = 4000;
	::setsockopt(sock, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&rcvTimeoutMs), sizeof(rcvTimeoutMs));
	::setsockopt(sock, SOL_SOCKET, SO_SNDTIMEO, reinterpret_cast<const char*>(&sndTimeoutMs), sizeof(sndTimeoutMs));

	SOCKADDR_BTH addr{};
	addr.addressFamily = AF_BTH;
	addr.btAddr = static_cast<BTH_ADDR>(bthAddr);
	addr.serviceClassId = serviceGuid;
	addr.port = 0;

	// Winsock's blocking connect has no timeout (an unreachable headset can stall for ~30 s and
	// the worker thread with it), so connect non-blocking and wait with select().
	u_long nonBlocking = 1;
	::ioctlsocket(sock, FIONBIO, &nonBlocking);

	int rc = ::connect(sock, reinterpret_cast<const sockaddr*>(&addr), sizeof(addr));
	int err = (rc == SOCKET_ERROR) ? ::WSAGetLastError() : 0;
	if (rc == SOCKET_ERROR && err == WSAEWOULDBLOCK)
	{
		fd_set writeSet, exceptSet;
		FD_ZERO(&writeSet);
		FD_ZERO(&exceptSet);
		FD_SET(sock, &writeSet);
		FD_SET(sock, &exceptSet);
		timeval tv{ kConnectTimeoutSec, 0 };
		int ready = ::select(0, nullptr, &writeSet, &exceptSet, &tv);
		if (ready == 0)
		{
			err = WSAETIMEDOUT;
		}
		else if (ready == SOCKET_ERROR)
		{
			err = ::WSAGetLastError();
		}
		else if (FD_ISSET(sock, &exceptSet))
		{
			int soErr = 0;
			int len = sizeof(soErr);
			::getsockopt(sock, SOL_SOCKET, SO_ERROR, reinterpret_cast<char*>(&soErr), &len);
			err = soErr != 0 ? soErr : WSAECONNREFUSED;
		}
		else
		{
			err = 0;
		}
	}
	if (err != 0)
	{
		outWsaError = err;
		::closesocket(sock);
		return INVALID_SOCKET;
	}

	nonBlocking = 0;
	::ioctlsocket(sock, FIONBIO, &nonBlocking);
	outWsaError = 0;
	return sock;
}
} // namespace

WindowsBluetoothConnector::WindowsBluetoothConnector()
{
	WinsockSession::ensureInitialized();
}

WindowsBluetoothConnector::~WindowsBluetoothConnector()
{
	disconnect();
}

void WindowsBluetoothConnector::connect(const std::string& addrStr)
{
	WinsockSession::ensureInitialized();
	disconnect();

	uint64_t bthAddr = 0;
	if (!WindowsBtUtil::parseMacAddress(addrStr, bthAddr))
	{
		throw RecoverableException("Invalid Bluetooth MAC address: " + addrStr, false);
	}

	if (!hasLocalBluetoothRadio())
	{
		throw std::runtime_error(NO_BLUETOOTH_DEVICES_ERROR);
	}

	int errV1 = 0;
	SOCKET sock = tryConnectRfcomm(bthAddr, kSonyServiceGuidV1, errV1);
	SonyProtocolVersion proto = SonyProtocolVersion::V1;

	if (sock == INVALID_SOCKET)
	{
		int errV2 = 0;
		sock = tryConnectRfcomm(bthAddr, kSonyServiceGuidV2, errV2);
		proto = SonyProtocolVersion::V2;
		if (sock == INVALID_SOCKET)
		{
			throw RecoverableException(
				"Failed to open Sony RFCOMM channel (v1=" + std::to_string(errV1) +
				", v2=" + std::to_string(errV2) + "). Ensure headphones are connected and no phone companion app holds the control channel.",
				false);
		}
	}

	{
		std::lock_guard<std::mutex> g(_socketMtx);
		_socket = static_cast<uintptr_t>(sock);
	}
	_protocolVersion.store(proto);
	_connected.store(true);
}

int WindowsBluetoothConnector::send(char* buf, size_t length)
{
	SOCKET sock = INVALID_SOCKET;
	{
		std::lock_guard<std::mutex> g(_socketMtx);
		sock = static_cast<SOCKET>(_socket);
	}
	if (sock == INVALID_SOCKET || !_connected.load())
	{
		throw RecoverableException("Bluetooth connection is closed", true);
	}

	size_t totalSent = 0;
	while (totalSent < length)
	{
		int chunk = ::send(sock, buf + totalSent, static_cast<int>(length - totalSent), 0);
		if (chunk == SOCKET_ERROR || chunk <= 0)
		{
			int err = ::WSAGetLastError();
			disconnect();
			throw RecoverableException("Bluetooth send failed (WSA " + std::to_string(err) + ")", true);
		}
		totalSent += static_cast<size_t>(chunk);
	}
	return static_cast<int>(totalSent);
}

int WindowsBluetoothConnector::recv(char* buf, size_t length)
{
	SOCKET sock = INVALID_SOCKET;
	{
		std::lock_guard<std::mutex> g(_socketMtx);
		sock = static_cast<SOCKET>(_socket);
	}
	if (sock == INVALID_SOCKET || !_connected.load())
	{
		throw RecoverableException("Bluetooth connection is closed", true);
	}

	int received = ::recv(sock, buf, static_cast<int>(length), 0);
	if (received == 0)
	{
		disconnect();
		return 0;
	}
	if (received == SOCKET_ERROR)
	{
		int err = ::WSAGetLastError();
		if (err == WSAETIMEDOUT)
		{
			// Keep connection alive: probeCapabilities() relies on non-fatal recv timeouts for unsupported GETs.
			throw RecoverableException("recv timed out", false);
		}
		disconnect();
		throw RecoverableException("Bluetooth connection closed (WSA " + std::to_string(err) + ")", true);
	}
	return received;
}

void WindowsBluetoothConnector::disconnect() noexcept
{
	// Never block on an in-flight recv(): close the socket immediately to wake any blocked reader thread.
	SOCKET sock = INVALID_SOCKET;
	{
		std::lock_guard<std::mutex> g(_socketMtx);
		sock = static_cast<SOCKET>(_socket);
		_socket = static_cast<uintptr_t>(INVALID_SOCKET);
		_connected.store(false);
	}
	if (sock != INVALID_SOCKET)
	{
		::shutdown(sock, SD_BOTH);
		::closesocket(sock);
	}
}

bool WindowsBluetoothConnector::isConnected() noexcept
{
	return _connected.load();
}

SonyProtocolVersion WindowsBluetoothConnector::getProtocolVersion() noexcept
{
	return _protocolVersion.load();
}

std::vector<BluetoothDevice> WindowsBluetoothConnector::getConnectedDevices()
{
	auto paired = enumeratePairedDevices();
	std::vector<BluetoothDevice> out;
	out.reserve(paired.size());
	for (const auto& d : paired)
	{
		out.push_back(BluetoothDevice{ d.name, d.mac });
	}
	return out;
}

std::vector<WindowsBluetoothDeviceInfo> WindowsBluetoothConnector::enumeratePairedDevices()
{
	WinsockSession::ensureInitialized();
	if (!hasLocalBluetoothRadio())
	{
		throw std::runtime_error(NO_BLUETOOTH_DEVICES_ERROR);
	}

	BLUETOOTH_DEVICE_SEARCH_PARAMS search{};
	search.dwSize = sizeof(search);
	search.fReturnAuthenticated = TRUE;
	search.fReturnRemembered = TRUE;
	search.fReturnUnknown = FALSE;
	search.fReturnConnected = TRUE;
	search.fIssueInquiry = FALSE;
	search.cTimeoutMultiplier = 0;

	BLUETOOTH_DEVICE_INFO info{};
	info.dwSize = sizeof(info);

	std::vector<WindowsBluetoothDeviceInfo> connectedList;
	std::vector<WindowsBluetoothDeviceInfo> rememberedList;

	HBLUETOOTH_DEVICE_FIND hFind = ::BluetoothFindFirstDevice(&search, &info);
	if (hFind)
	{
		do
		{
			WindowsBluetoothDeviceInfo entry;
			entry.name = wideToUtf8(info.szName);
			if (entry.name.empty()) entry.name = "Unknown Device";
			entry.mac = WindowsBtUtil::formatMacAddress(info.Address.rgBytes);
			entry.connected = (info.fConnected != FALSE);
			if (entry.connected) connectedList.push_back(std::move(entry));
			else rememberedList.push_back(std::move(entry));
			info.dwSize = sizeof(info);
		} while (::BluetoothFindNextDevice(hFind, &info));
		::BluetoothFindDeviceClose(hFind);
	}

	connectedList.insert(connectedList.end(),
		std::make_move_iterator(rememberedList.begin()),
		std::make_move_iterator(rememberedList.end()));
	return connectedList;
}

std::string WindowsBluetoothConnector::getLocalAdapterMac()
{
	BLUETOOTH_FIND_RADIO_PARAMS params{ sizeof(BLUETOOTH_FIND_RADIO_PARAMS) };
	HANDLE hRadio = nullptr;
	HBLUETOOTH_RADIO_FIND hFind = ::BluetoothFindFirstRadio(&params, &hRadio);
	if (!hFind) return {};

	BLUETOOTH_RADIO_INFO radioInfo{};
	radioInfo.dwSize = sizeof(radioInfo);
	std::string mac;
	if (::BluetoothGetRadioInfo(hRadio, &radioInfo) == ERROR_SUCCESS)
	{
		mac = WindowsBtUtil::formatMacAddress(radioInfo.address.rgBytes);
	}
	::CloseHandle(hRadio);
	::BluetoothFindRadioClose(hFind);
	return mac;
}

#else

// Non-Windows stubs allow offline bridge & utility tests to compile and run on macOS/Linux.
WindowsBluetoothConnector::WindowsBluetoothConnector() = default;
WindowsBluetoothConnector::~WindowsBluetoothConnector() { disconnect(); }
void WindowsBluetoothConnector::connect(const std::string&) { throw std::runtime_error("Live Windows Bluetooth is only available on Windows."); }
int WindowsBluetoothConnector::send(char*, size_t) { throw std::runtime_error("Live Windows Bluetooth is only available on Windows."); }
int WindowsBluetoothConnector::recv(char*, size_t) { throw std::runtime_error("Live Windows Bluetooth is only available on Windows."); }
void WindowsBluetoothConnector::disconnect() noexcept { _connected.store(false); }
bool WindowsBluetoothConnector::isConnected() noexcept { return _connected.load(); }
SonyProtocolVersion WindowsBluetoothConnector::getProtocolVersion() noexcept { return _protocolVersion.load(); }
std::vector<BluetoothDevice> WindowsBluetoothConnector::getConnectedDevices() { return {}; }
std::vector<WindowsBluetoothDeviceInfo> WindowsBluetoothConnector::enumeratePairedDevices() { return {}; }
std::string WindowsBluetoothConnector::getLocalAdapterMac() { return {}; }

#endif
