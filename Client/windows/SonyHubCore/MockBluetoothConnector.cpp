#include "MockBluetoothConnector.h"
#include "../../CommandSerializer.h"
#include "../../Exceptions.h"

#include <algorithm>
#include <chrono>
#include <cstring>
#include <stdexcept>
#include <thread>

namespace
{
Buffer makeBytes(std::initializer_list<int> vals)
{
	Buffer out;
	out.reserve(vals.size());
	for (int v : vals) out.push_back(static_cast<char>(v));
	return out;
}
} // namespace

MockBluetoothConnector::MockBluetoothConnector() = default;

void MockBluetoothConnector::setFailNextSends(int count, bool shouldDisconnect)
{
	std::lock_guard<std::mutex> g(_mtx);
	_failNextSends = count;
	_failDisconnect = shouldDisconnect;
}

void MockBluetoothConnector::simulateRemoteDisconnect()
{
	_connected.store(false);
}

void MockBluetoothConnector::connect(const std::string&)
{
	if (int delay = _connectDelayMs.load(); delay > 0) std::this_thread::sleep_for(std::chrono::milliseconds(delay));
	std::lock_guard<std::mutex> g(_mtx);
	_incoming.clear();
	_connected.store(true);
}

void MockBluetoothConnector::disconnect() noexcept
{
	_connected.store(false);
	std::lock_guard<std::mutex> g(_mtx);
	_incoming.clear();
}

bool MockBluetoothConnector::isConnected() noexcept
{
	return _connected.load();
}

SonyProtocolVersion MockBluetoothConnector::getProtocolVersion() noexcept
{
	return SonyProtocolVersion::V2;
}

std::vector<BluetoothDevice> MockBluetoothConnector::getConnectedDevices()
{
	return { BluetoothDevice{ defaultMockName(), defaultMockMac() } };
}

void MockBluetoothConnector::queue(const Buffer& payload, DATA_TYPE type, unsigned char seq)
{
	_incoming.push_back(CommandSerializer::packageDataForBt(payload, type, seq));
}

int MockBluetoothConnector::send(char* buf, size_t length)
{
	if (!_connected.load())
	{
		throw RecoverableException("Mock Bluetooth connection is closed", true);
	}

	Buffer frame(buf, buf + length);
	if (frame.size() < 2 || frame.front() != START_MARKER || frame.back() != END_MARKER)
	{
		throw std::runtime_error("MockBluetoothConnector received invalid outbound frame");
	}
	Buffer body(frame.begin() + 1, frame.end() - 1);
	auto msg = CommandSerializer::unpackBtMessage(body);

	std::lock_guard<std::mutex> g(_mtx);
	if (_failNextSends > 0)
	{
		_failNextSends--;
		if (_failDisconnect) _connected.store(false);
		throw RecoverableException("Simulated transient RFCOMM send failure", _failDisconnect);
	}

	if (msg.dataType == DATA_TYPE::ACK)
	{
		return static_cast<int>(length);
	}

	queue({}, DATA_TYPE::ACK, static_cast<unsigned char>(1 - msg.seqNumber));

	if (msg.dataType == DATA_TYPE::DATA_MDR)
	{
		handleMdrCommand(msg.payload);
	}
	else if (msg.dataType == DATA_TYPE::DATA_MDR_NO2)
	{
		handleTable2Command(msg.payload);
	}

	return static_cast<int>(length);
}

int MockBluetoothConnector::recv(char* buf, size_t length)
{
	if (!_connected.load())
	{
		throw RecoverableException("Mock Bluetooth connection is closed", true);
	}

	std::lock_guard<std::mutex> g(_mtx);
	if (_incoming.empty())
	{
		throw RecoverableException("recv timed out", false);
	}
	Buffer frame = std::move(_incoming.front());
	_incoming.pop_front();

	size_t copied = std::min(length, frame.size());
	std::memcpy(buf, frame.data(), copied);
	if (frame.size() > copied)
	{
		frame.erase(frame.begin(), frame.begin() + static_cast<ptrdiff_t>(copied));
		_incoming.push_front(std::move(frame));
	}
	return static_cast<int>(copied);
}

void MockBluetoothConnector::handleMdrCommand(const Buffer& req)
{
	if (req.empty()) return;
	const unsigned char cmd = static_cast<unsigned char>(req[0]);
	const unsigned char sub = req.size() >= 2 ? static_cast<unsigned char>(req[1]) : 0;

	switch (cmd)
	{
	case V2Command::INIT_REQUEST:
		// Byte 7 = 0x00 advertises command table 2 (multipoint).
		queue(makeBytes({ V2Command::INIT_REPLY, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00 }), DATA_TYPE::DATA_MDR, 0);
		break;

	case V2Command::BATTERY_GET:
		if (sub == V2Command::BATTERY_SUB_SINGLE)
		{
			queue(makeBytes({ V2Command::BATTERY_RET, V2Command::BATTERY_SUB_SINGLE, _batteryLevel, _batteryCharging ? 1 : 0 }), DATA_TYPE::DATA_MDR, 0);
		}
		break;

	case V2Command::FW_GET:
		queue({ static_cast<char>(V2Command::FW_RET), 0x02, 0x05, '3', '.', '1', '.', '5' }, DATA_TYPE::DATA_MDR, 0);
		break;

	case V2Command::CODEC_GET:
		queue(makeBytes({ V2Command::CODEC_RET, 0x02, 0x10 }), DATA_TYPE::DATA_MDR, 0); // LDAC
		break;

	case V2Command::APO_GET:
		{
			static constexpr std::pair<unsigned char, unsigned char> kApoCodes[] = {
				{ 0x00, 0x00 }, { 0x01, 0x00 }, { 0x01, 0x01 },
				{ 0x01, 0x02 }, { 0x01, 0x03 }, { 0x02, 0x00 }
			};
			int idx = std::clamp(_autoPowerOff, 0, 5);
			queue(makeBytes({ V2Command::APO_RET, 0x05, kApoCodes[idx].first, kApoCodes[idx].second }), DATA_TYPE::DATA_MDR, 0);
		}
		break;

	case V2Command::APO_SET:
		if (req.size() >= 4)
		{
			const unsigned char c0 = static_cast<unsigned char>(req[2]);
			const unsigned char c1 = static_cast<unsigned char>(req[3]);
			if (c0 == 0x00) _autoPowerOff = 0;
			else if (c0 == 0x02) _autoPowerOff = 5;
			else if (c0 == 0x01 && c1 <= 3) _autoPowerOff = 1 + c1;
		}
		break;

	case V2Command::EQ_GET:
		if (sub == V2Command::EQ_TEN_BAND)
		{
			Buffer resp = makeBytes({ V2Command::EQ_RET, V2Command::EQ_TEN_BAND, _eqPreset, 10 });
			for (int b : _eqBands) resp.push_back(static_cast<char>(b));
			queue(resp, DATA_TYPE::DATA_MDR, 0);
		}
		break;

	case V2Command::EQ_SET:
		if (sub == V2Command::EQ_TEN_BAND && req.size() >= 3)
		{
			_eqPreset = static_cast<unsigned char>(req[2]);
			if (_eqPreset == static_cast<int>(EQ_PRESET::MANUAL) && req.size() >= 14)
			{
				for (size_t i = 0; i < 10; i++)
				{
					_eqBands[i] = std::clamp(static_cast<int>(static_cast<unsigned char>(req[4 + i])), 0, 12);
				}
			}
			else if (_eqPreset == static_cast<int>(EQ_PRESET::OFF))
			{
				_eqBands = { 6, 6, 6, 6, 6, 6, 6, 6, 6, 6 };
			}
			else if (_eqPreset == static_cast<int>(EQ_PRESET::BASS_BOOST))
			{
				_eqBands = { 10, 9, 8, 7, 6, 6, 6, 7, 7, 7 };
			}
			else if (_eqPreset == static_cast<int>(EQ_PRESET::BRIGHT))
			{
				_eqBands = { 5, 5, 6, 6, 7, 7, 8, 9, 10, 10 };
			}
			else if (_eqPreset == static_cast<int>(EQ_PRESET::EXCITED))
			{
				_eqBands = { 9, 8, 7, 6, 5, 5, 6, 8, 9, 10 };
			}
			else if (_eqPreset == static_cast<int>(EQ_PRESET::VOCAL))
			{
				_eqBands = { 4, 5, 5, 6, 8, 9, 8, 7, 6, 5 };
			}
			else if (_eqPreset == static_cast<int>(EQ_PRESET::SPEECH))
			{
				_eqBands = { 3, 4, 5, 6, 8, 9, 9, 8, 6, 5 };
			}
		}
		break;

	case V2Command::AUDIO_GET:
		if (sub == 0x01) // DSEE
		{
			queue(makeBytes({ V2Command::AUDIO_RET, 0x01, _dsee ? 1 : 0 }), DATA_TYPE::DATA_MDR, 0);
		}
		else if (sub == V2Command::AUDIO_SUB_BGM)
		{
			queue(makeBytes({ V2Command::AUDIO_RET, V2Command::AUDIO_SUB_BGM, _bgmEnabled ? 0x00 : 0x01, _bgmRoomSize }), DATA_TYPE::DATA_MDR, 0);
		}
		else if (sub == V2Command::AUDIO_SUB_CINEMA)
		{
			queue(makeBytes({ V2Command::AUDIO_RET, V2Command::AUDIO_SUB_CINEMA, _cinemaEnabled ? 0x00 : 0x01 }), DATA_TYPE::DATA_MDR, 0);
		}
		break;

	case V2Command::AUDIO_SET:
		if (sub == 0x01 && req.size() >= 3)
		{
			_dsee = (req[2] != 0);
		}
		else if (sub == V2Command::AUDIO_SUB_BGM && req.size() >= 4)
		{
			_bgmEnabled = (req[2] == 0x00);
			_bgmRoomSize = static_cast<unsigned char>(req[3]);
		}
		else if (sub == V2Command::AUDIO_SUB_CINEMA && req.size() >= 3)
		{
			_cinemaEnabled = (req[2] == 0x00);
		}
		break;

	case V1Command::AMBIENT_GET: // 0x66 (same opcode in v2)
		if (sub == V2Command::NCASM_TYPE_XM6)
		{
			// 67 19 01 <effect> <settingType 0=NC/1=Ambient> <voice> <level> <00> <00>
			const int asmOn = _asmLevel > 0 ? 1 : 0;
			queue(makeBytes({
				V1Command::AMBIENT_RET, V2Command::NCASM_TYPE_XM6,
				0x01, _asmEnabled ? 1 : 0, asmOn, _focusOnVoice ? 1 : 0, _asmLevel, 0x00, 0x00
			}), DATA_TYPE::DATA_MDR, 0);
		}
		break;

	case V1Command::AMBIENT_SET: // 0x68
		if (sub == V2Command::NCASM_TYPE_XM6 && req.size() >= 7)
		{
			// 68 19 01 <effect> <settingType 0=NC/1=Ambient> <voice> <level>
			_asmEnabled = (req[3] != 0);
			if (_asmEnabled)
			{
				const bool isAsm = (req[4] == 1);
				_focusOnVoice = isAsm ? (req[5] != 0) : false;
				_asmLevel = isAsm ? static_cast<unsigned char>(req[6]) : 0;
			}
		}
		break;

	case V2Command::BTNMODE_GET:
		if (sub == V2Command::SUB_ADAPTIVE_VOLUME)
		{
			queue(makeBytes({ V2Command::BTNMODE_RET, V2Command::SUB_ADAPTIVE_VOLUME, _adaptiveVolume ? 0x00 : 0x01 }), DATA_TYPE::DATA_MDR, 0);
		}
		else if (sub == V2Command::SUB_SPEAK_TO_CHAT)
		{
			queue(makeBytes({ V2Command::BTNMODE_RET, V2Command::SUB_SPEAK_TO_CHAT, _speakToChat ? 0x00 : 0x01 }), DATA_TYPE::DATA_MDR, 0);
		}
		break;

	case V2Command::BTNMODE_SET:
		if (sub == V2Command::SUB_ADAPTIVE_VOLUME && req.size() >= 3)
		{
			_adaptiveVolume = (req[2] == 0x00);
		}
		else if (sub == V2Command::SUB_SPEAK_TO_CHAT && req.size() >= 3)
		{
			_speakToChat = (req[2] == 0x00);
		}
		break;

	case V2Command::GS_GET_CAPABILITY:
		if (sub == V2Command::GS_SLOT_FIRST)
		{
			const std::string name = "MULTIPOINT_SETTING";
			Buffer resp = makeBytes({ V2Command::GS_RET_CAPABILITY, V2Command::GS_SLOT_FIRST, 0x00, 0x00, static_cast<int>(name.size()) });
			resp.insert(resp.end(), name.begin(), name.end());
			resp.push_back(0x00);
			queue(resp, DATA_TYPE::DATA_MDR, 0);
		}
		break;

	case V2Command::GS_GET_PARAM:
		if (sub == V2Command::GS_SLOT_FIRST)
		{
			queue(makeBytes({ V2Command::GS_RET_PARAM, V2Command::GS_SLOT_FIRST, 0x00, _multipointEnabled ? 0x00 : 0x01 }), DATA_TYPE::DATA_MDR, 0);
		}
		break;

	case V2Command::GS_SET_PARAM:
		if (sub == V2Command::GS_SLOT_FIRST && req.size() >= 4)
		{
			_multipointEnabled = (req[3] == 0x00);
		}
		break;

	default:
		break;
	}
}

void MockBluetoothConnector::handleTable2Command(const Buffer& req)
{
	if (req.empty()) return;
	const unsigned char cmd = static_cast<unsigned char>(req[0]);
	const unsigned char sub = req.size() >= 2 ? static_cast<unsigned char>(req[1]) : 0;

	if (cmd == V2Table2Command::SUPPORT_FUNCTION_GET)
	{
		queue(makeBytes({
			V2Table2Command::SUPPORT_FUNCTION_RET, 0x00, 0x02,
			V2Table2Command::FN_DEVICES_WITH_COD, 0x01,
			V2Table2Command::FN_SOURCE_SWITCH, 0x01
		}), DATA_TYPE::DATA_MDR_NO2, 0);
	}
	else if (cmd == V2Table2Command::PERI_GET_PARAM && sub == V2Table2Command::PERI_DEVICES_WITH_COD)
	{
		const std::string pcMac = localHostMac();
		const std::string pcName = "Windows PC";
		const std::string phoneMac = "20:30:40:50:60:70";
		const std::string phoneName = "iPhone 16 Pro";

		Buffer resp = makeBytes({ V2Table2Command::PERI_RET_PARAM, V2Table2Command::PERI_DEVICES_WITH_COD, 0x02 });
		auto appendDev = [&](const std::string& mac, int slot, int cod0, int cod1, int cod2, const std::string& name) {
			resp.insert(resp.end(), mac.begin(), mac.end());
			resp.push_back(static_cast<char>(slot));
			resp.push_back(static_cast<char>(cod0));
			resp.push_back(static_cast<char>(cod1));
			resp.push_back(static_cast<char>(cod2));
			resp.push_back(static_cast<char>(name.size()));
			resp.insert(resp.end(), name.begin(), name.end());
		};
		appendDev(pcMac, 1, 0x00, 0x01, 0x0c, pcName);
		appendDev(phoneMac, 2, 0x00, 0x02, 0x0c, phoneName);
		resp.push_back(static_cast<char>(_playbackMac == pcMac ? 1 : 2));
		queue(resp, DATA_TYPE::DATA_MDR_NO2, 0);
	}
	else if (cmd == V2Table2Command::PERI_GET_PARAM && sub == V2Table2Command::PERI_SOURCE_SWITCH)
	{
		queue(makeBytes({
			V2Table2Command::PERI_RET_PARAM, V2Table2Command::PERI_SOURCE_SWITCH,
			_playbackPinned ? 0x00 : 0x01
		}), DATA_TYPE::DATA_MDR_NO2, 0);
	}
	else if (cmd == V2Table2Command::PERI_SET_PARAM && sub == V2Table2Command::PERI_SOURCE_SWITCH && req.size() >= 3)
	{
		_playbackPinned = (req[2] == 0x00);
		queue(makeBytes({
			V2Table2Command::PERI_NTFY_PARAM, V2Table2Command::PERI_SOURCE_SWITCH,
			static_cast<unsigned char>(req[2]), V2Table2Command::RESULT_SUCCESS
		}), DATA_TYPE::DATA_MDR_NO2, 0);
	}
	else if (cmd == V2Table2Command::PERI_SET_EXTENDED_PARAM && sub == V2Table2Command::PERI_SOURCE_SWITCH
		&& req.size() >= 2 + V2Table2Command::BT_ADDRESS_LENGTH)
	{
		std::string target(req.begin() + 2, req.begin() + 2 + V2Table2Command::BT_ADDRESS_LENGTH);
		_playbackMac = target;
		Buffer ntfy = makeBytes({
			V2Table2Command::PERI_NTFY_EXTENDED_PARAM, V2Table2Command::PERI_SOURCE_SWITCH,
			V2Table2Command::RESULT_SUCCESS
		});
		ntfy.insert(ntfy.end(), target.begin(), target.end());
		queue(ntfy, DATA_TYPE::DATA_MDR_NO2, 0);
	}
}
