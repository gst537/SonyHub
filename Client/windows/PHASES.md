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

## Phase 4: premium polish (code done; looks unverified)

| Item | Where | Tested by |
|---|---|---|
| Screen-reader names on every control; decorative icons/images hidden from Narrator | XAML + `MainWindow.xaml.cs` | `AccessibilityTests` (XML parse; failed on 7 real gaps before the fix). Narrator output: **not tested**. Known gap: ten-band EQ sliders read 0–12, so 0 dB is announced "6" |
| Five themes (Midnight Blue, Sony Signature, Studio Graphite, Light, Follow Windows), chosen at launch | `SonyHub.Logic/Palette.cs`, `Services/ThemeService.cs` (recolours the Midnight resources by value), Settings → Appearance | `PaletteTests`: contrast (WCAG) for text, secondary text, accent text and the selected-fill label on every palette; theme resolution. `ThemeResourceTests`: no colour literals in views, every theme colour has a palette slot, every `StaticResource` resolves. **Not tested: how any non-Midnight theme looks** |
| High contrast: detected at launch, switches to a black/white/yellow palette | `ThemeService.Choose` | Palette contrast (7:1 text) tested. **Not tested** with Windows contrast themes. It is a fixed approximation and ignores the user's own contrast colours |
| Mica window material (optional, default Solid; tints the page background so Mica shows through) | `MainWindow.ApplyMaterial` | **Not tested**: needs Windows 11 to look at |
| Toast when headphones connect (opt-in) instead of a banner window (a window would steal focus) | `Services/ConnectionToastService.cs` | **Not tested**: needs the app registered for notifications; falls back to doing nothing if it cannot |
| First-run tip about the tray overflow arrow, dismissible, remembered | `HeadphonesViewModel.ShowTrayTip` | `TrayTipTests` (persists across a JSON round trip). Banner look: not tested |
| Keyboard: Esc closes the tray flyout | `TrayFlyoutWindow` | **Not tested**. Wider keyboard pass (tab order, focus visuals) not done |

## Phase 5: launch prep

| Item | Status |
|---|---|
| README Windows (Beta) section, honest about the no-real-hardware status | Done |
| Windows bug-report issue template (asks for diagnostics, model, arch) | Done |
| Pre-release tags (`vX.Y.Z-beta.N`) published as GitHub pre-releases so they never become "latest" | In `ci.yml`; **untested** until a tag is pushed |
| Landing page | **Not done**: the existing Download Page is not in this branch, and a Windows page needs real Windows screenshots, which do not exist yet |
| Pre-release tag | **Not cut**: a tag also runs the macOS release job from this branch; needs the owner's go |

## Phase 6: crisp, Fluent, responsive (code done; looks unverified)

A startup crash (`0xc000027b` in `Microsoft.UI.Xaml.dll`, no managed trace) hit the Phase 4/5 build. Two suspects were reverted together (`RequestedTheme` set in code before `InitializeComponent`, and `UISettings` created in the `App` constructor), so the exact cause is **not confirmed**.

| Item | Where | Check |
|---|---|---|
| One type scale (12/14/16/20), 4px spacing grid, radii 4/8 (999 for circles) | all view XAML, the theme file, the C# that builds UI | `UiScaleTests` fails on any value off the scale; mutation-checked |
| Flat surfaces: solid card fill, no gradient, no hairline on tracks and chips, 40px segment and capsule buttons | `MidnightBlueTheme.xaml` | Look: **not tested** |
| "Follow Windows" is the default theme (Windows 11 neutrals, stock blue accent; the system accent colour is not read) | `Palette.FluentDark/FluentLight`, `Palette.Resolve` | `PaletteTests` contrast for both. Look: **not tested**. Anyone whose saved settings say `midnight` keeps it |
| Mica is the default material, solid fallback | `AppSettingsData.Material` | **Not tested** |
| Two columns at 800px or wider, one column below | `MainWindow.ApplyLayout` | **Not tested**. The window was already resizable; no minimum size is enforced |
| Hero glow disc removed | `MainWindow.xaml` | Look: **not tested** |
| Tray flyout: segmented control like the main window, height measured from content | `TrayFlyoutWindow` | **Not tested**: falls back to the old fixed heights before first layout |

Not done: settings regrouping (they already have Appearance and Global hotkeys headings; hotkey registration already reports failure), sharper hero art (the PNGs are 270 to 409px tall shown at 154 DIP, so sharp up to about 175% scale; larger needs new source art), the system accent colour.
