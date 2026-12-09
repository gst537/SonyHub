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

## Phase 3: packaging (code done, release path untested)

| Item | Where | Tested by |
|---|---|---|
| Per-user installer (no admin; upgrades in place; asks to close a running app), x64 + ARM64 | `installer/SonyHub.iss`, built by the `Package portable zip + installer` CI step on every build (artifact `sonyhub-windows-release-<arch>`) | CI proves it compiles. **Not tested**: running the installer, upgrade-over-existing, uninstall (do these in the VM) |
| Portable zip, same artifact | CI | Same: contents not launched |
| Attach installer + zip to the GitHub release on a `v*` tag (create-or-upload, safe when the macOS job creates the release at the same moment) | `ci.yml` step `Attach to GitHub release` | **Not tested**: only runs on a tag; I did not cut a release |
| Winget manifests (x64 + arm64) generated from the release installers and attached as `winget-manifests-<tag>.zip` | `installer/New-WingetManifest.ps1`, job `Winget manifest` | **Not tested**: tag-only, and the script was never run (no PowerShell here). Submit to microsoft/winget-pkgs by hand; `winget validate` it first |
| Version stamped from the tag (`/p:Version`); dev builds stay `0.0.0` | `ci.yml`, `SonyHub.WinUI.csproj` | A tag build is the only proof |
| In-app banner when GitHub's latest stable release is newer than the running build; no banner on dev builds, drafts, prereleases, non-project links, offline or garbage replies | `SonyHub.Logic/UpdateChecker.cs`, `HeadphonesViewModel.CheckForUpdateAsync`, `MainWindow` | `UpdateCheckerTests` (15 cases, each rule mutation-checked). Banner rendering and the live HTTPS call: **not tested** |

Decisions and limits
- **Unsigned**: Windows SmartScreen will warn on first run ("More info → Run anyway"). Signing is still an open decision.
- **Update check phones GitHub** on every launch (one anonymous API call, 5 s timeout). No opt-out setting yet.
- **No Store/MSIX**: untested with Winsock Bluetooth.
- A banner link only opens `https://github.com/gst537/SonyHub/...` URLs; it never downloads or runs anything.

## Phase 4: premium polish (partial, by decision)

Done: **screen-reader names**. The app had no `AutomationProperties` at all. Now every slider, combo box, toggle, button, text box and image in `MainWindow.xaml` and `TrayFlyoutWindow.xaml` has an accessible name or is marked decorative; the code-built EQ band sliders are named "<freq> equalizer band"; the device-row icons are decorative.
- Tested by `AccessibilityTests`, which parses both XAML files as XML and fails on any unnamed input control or unnamed non-decorative image (it failed on 7 real gaps before the fix).
- **Not tested**: what Narrator actually says, and that the code-built names/flags take effect (test sees XAML only). Known gap: the ten-band EQ sliders run 0–12 internally, so Narrator reads "6" for 0 dB.

Deliberately **not done**, with reasons:
- **Follow system light/dark**: the brand is a fixed Midnight Blue matching the headphones (DESIGN.md); a light theme is a second design that cannot be reviewed without seeing it. Needs a decision, not code.
- **Mica backdrop**: only visible if the window background becomes translucent, which changes the solid navy look; unverifiable without the VM.
- **High-contrast mode, keyboard-navigation pass, extra themes on restart, first-run "pin the tray icon" tip, connection banner window**: each needs visual judgement in the VM; not built blind.
