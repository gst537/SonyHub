# Windows port: phase log

Branch `windows-integration`. Each phase lists what shipped, how it is tested, and what could **not** be tested.
Test loop: CI builds x64 + ARM64 → delta zip → Win11 ARM64 VM in `--mock` mode (no real Bluetooth there).

## Phase 1: quick wins (done, commits c6a4c7f, e8009e0, 584ef7e)

| Item | Where | Tested by |
|---|---|---|
| Paired devices classified computer / phone / other from the Bluetooth Class of Device (major class = bits 8–12) | `SonyHub.Logic/Models.cs` (`DeviceKind`) | `DeviceKindTests` (theory incl. `-1`, `0xFFFFFF`, `0`) |
| Multipoint rows show a device icon (Segoe Fluent Icons glyph, accent colour when playing) | `MainWindow.xaml.cs` | **Not tested**: view code, glyph shapes unverified until seen in the VM |
| Delete a saved EQ profile (button only when a custom profile is active; confirm dialog; a custom profile shadowing a built-in name reveals the built-in again) | `HeadphonesViewModel.CanDeleteActiveEqProfile`, `MainWindow.xaml(.cs)` | `EqProfileTests` (persists across a JSON round-trip of the settings store, built-ins not deletable). Dialog/button: **not tested** |
| Friendly errors: "No Bluetooth radios" and "RFCOMM" failures are rewritten in plain language; the raw WSA codes are kept | `HeadphonesViewModel.FormatErrorMessage` / `ShowError` | `DiagnosticsTests` |
| "Copy diagnostics": app version, OS, device, protocol, firmware, codec, features, last raw link error, protocol log, multipoint diagnostics; omits the headset's own MAC and warns the log can hold other devices' addresses | `HeadphonesViewModel.BuildDiagnosticsReport`, button in the error banner | `DiagnosticsTests`. Clipboard wiring: **not tested** |
| Shift+click on the tray icon cycles noise control (when connected); "Open Bluetooth settings" link on the disconnected card | `MainWindow.xaml(.cs)` | **Not tested**: needs a tray click and the Shift key in the VM |

Moved out of Phase 1: connect timeout → Phase 2; tray icon showing the playback device → Phase 4 (needs designed icons).

Check in the VM: icons render as real symbols, Delete button + dialog, error wording, pasted diagnostics, Shift+click.

## Phase 2: link robustness (in progress)

| Item | Status |
|---|---|
| Connect timeout: RFCOMM connect is now non-blocking + `select()` with an 8 s limit per protocol attempt (worst case ~16 s instead of an unbounded stall that blocks the command queue) | Code only. `WindowsBluetoothConnector.cpp` is compiled by CI but can't run without a headset; **not tested** |
| Real-headset gate: 1 s recv timeout vs capability probes, sleep/wake, adapter unplug, phone preemption | **Blocked** on a USB Bluetooth adapter or a borrowed Windows PC |
