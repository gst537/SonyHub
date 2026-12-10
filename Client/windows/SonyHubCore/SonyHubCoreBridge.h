#pragma once

#include <stdbool.h>
#include <stdint.h>

#ifdef _WIN32
	#ifdef SONYHUB_CORE_EXPORTS
		#define SONYHUB_API __declspec(dllexport)
	#else
		#define SONYHUB_API __declspec(dllimport)
	#endif
#else
	#define SONYHUB_API __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
extern "C" {
#endif

typedef struct SonyHubHandle SonyHubHandle;

typedef enum SonyHubAmbientMode
{
	SONYHUB_AMBIENT_OFF = 0,
	SONYHUB_AMBIENT_NOISE_CANCELING = 1,
	SONYHUB_AMBIENT_SOUND = 2,
} SonyHubAmbientMode;

typedef struct SonyHubDeviceEntry
{
	char name[128];
	char mac[32];
	bool connected;
	bool looks_like_sony;
} SonyHubDeviceEntry;

typedef struct SonyHubPairedDevice
{
	char name[128];
	char address[32];
	int32_t slot;            // 0 = paired only, 1/2 = connected
	int32_t class_of_device; // -1 if not reported
	bool playback;
	bool is_this_pc;
} SonyHubPairedDevice;

typedef struct SonyHubStateSnapshot
{
	bool connected;
	char device_name[128];
	char device_mac[32];
	char protocol_version[8]; // "v1" / "v2" / ""

	bool supports_vpt;
	int32_t vpt_preset;
	int32_t max_ambient_level;

	SonyHubAmbientMode mode;
	int32_t ambient_level;
	bool focus_on_voice;
	bool focus_on_voice_available;

	int32_t battery_level;
	bool battery_charging;
	bool has_dual_battery;
	int32_t battery_left;
	int32_t battery_right;
	int32_t battery_case;
	bool battery_left_charging;
	bool battery_right_charging;
	bool battery_case_charging;

	int32_t eq_preset;
	bool supports_equalizer;
	int32_t clear_bass;
	int32_t equalizer_band_count;
	bool ten_band_equalizer;
	int32_t eq_bands[10];

	bool supports_dsee;
	bool dsee;

	bool supports_listening_mode;
	bool has_bgm;
	bool bgm_enabled;
	int32_t bgm_room_size;
	bool has_cinema;
	bool cinema_enabled;

	bool has_auto_power_off;
	int32_t auto_power_off;
	bool has_firmware;
	char firmware[64];
	bool has_codec;
	char codec[32];
	bool has_speak_to_chat;
	bool speak_to_chat;
	bool has_adaptive_volume;
	bool adaptive_volume;

	bool has_paired_devices;
	int32_t paired_device_count;
	SonyHubPairedDevice paired_devices[8];
	bool has_playback_pin_state;
	bool playback_pinned;
	bool has_multipoint_setting;
	bool multipoint_enabled;
} SonyHubStateSnapshot;

// request_id == 0 denotes an intermediate progress update (e.g. fast status pass before capability probes).
typedef void (*SonyHubCallback)(uint64_t request_id, bool ok, const char* error_utf8, void* user_data);

SONYHUB_API SonyHubHandle* sonyhub_create(int32_t use_mock);
SONYHUB_API void sonyhub_destroy(SonyHubHandle* handle);
SONYHUB_API void sonyhub_set_callback(SonyHubHandle* handle, SonyHubCallback cb, void* user_data);

SONYHUB_API bool sonyhub_is_connected(SonyHubHandle* handle);
SONYHUB_API bool sonyhub_is_system_sony_connected(SonyHubHandle* handle);
SONYHUB_API int32_t sonyhub_get_devices(SonyHubHandle* handle, SonyHubDeviceEntry* out_devices, int32_t max_count);
SONYHUB_API void sonyhub_get_state(SonyHubHandle* handle, SonyHubStateSnapshot* out_state);
SONYHUB_API bool sonyhub_get_paired_device(SonyHubHandle* handle, int32_t index, SonyHubPairedDevice* out_device);
SONYHUB_API int32_t sonyhub_get_multipoint_diagnostics(SonyHubHandle* handle, char* out_buf, int32_t buf_len);

SONYHUB_API uint64_t sonyhub_connect_preferred(SonyHubHandle* handle);
SONYHUB_API uint64_t sonyhub_connect_device(SonyHubHandle* handle, const char* mac_utf8, const char* name_utf8);
SONYHUB_API void sonyhub_disconnect(SonyHubHandle* handle);

SONYHUB_API uint64_t sonyhub_refresh_status(SonyHubHandle* handle);
SONYHUB_API uint64_t sonyhub_refresh_dynamic(SonyHubHandle* handle);
SONYHUB_API uint64_t sonyhub_refresh_multipoint(SonyHubHandle* handle);
SONYHUB_API uint64_t sonyhub_refresh_listening_mode(SonyHubHandle* handle);

SONYHUB_API uint64_t sonyhub_apply_mode(SonyHubHandle* handle, SonyHubAmbientMode mode, int32_t level, bool focus_voice);
SONYHUB_API uint64_t sonyhub_set_eq_preset(SonyHubHandle* handle, int32_t preset);
SONYHUB_API uint64_t sonyhub_set_custom_eq(SonyHubHandle* handle, int32_t clear_bass, const int32_t* bands, int32_t band_count);
SONYHUB_API uint64_t sonyhub_set_dsee(SonyHubHandle* handle, bool enabled);
SONYHUB_API uint64_t sonyhub_set_vpt_preset(SonyHubHandle* handle, int32_t preset);
SONYHUB_API uint64_t sonyhub_set_listening_mode(SonyHubHandle* handle, bool bgm_enabled, bool cinema_enabled, int32_t room_size);
SONYHUB_API uint64_t sonyhub_set_auto_power_off(SonyHubHandle* handle, int32_t index);
SONYHUB_API uint64_t sonyhub_set_speak_to_chat(SonyHubHandle* handle, bool enabled);
SONYHUB_API uint64_t sonyhub_set_adaptive_volume(SonyHubHandle* handle, bool enabled);
SONYHUB_API uint64_t sonyhub_set_multipoint(SonyHubHandle* handle, bool enabled);
SONYHUB_API uint64_t sonyhub_switch_playback(SonyHubHandle* handle, const char* address_utf8, bool fix);
SONYHUB_API uint64_t sonyhub_set_playback_pinned(SonyHubHandle* handle, bool pinned);

// Test hook, mock handles only (no-op on a live handle): the next `count` sends fail with a RecoverableException
// whose shouldDisconnect flag is `should_disconnect`, to exercise the bridge's reconnect-and-retry policy.
SONYHUB_API void sonyhub_debug_mock_fail_next_sends(SonyHubHandle* handle, int32_t count, bool should_disconnect);
// Test hook, mock handles only: connect() takes `ms` milliseconds, so a reconnect can be observed while it runs.
SONYHUB_API void sonyhub_debug_mock_set_connect_delay_ms(SonyHubHandle* handle, int32_t ms);

#ifdef __cplusplus
}
#endif
