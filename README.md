<div align="center">

<img src="docs/app-icon.png" alt="Sony Hub app icon" width="76" height="76" />

<h1>Sony Hub for macOS</h1>

<p>
  Native SwiftUI menu bar and desktop controller for Sony wireless headphones and earbuds.<br />
  Speaks Sony's Bluetooth RFCOMM protocol directly in C++ and Objective-C++ — no Electron, no Android VM, no phone required.
</p>

<p>
  <a href="https://gst537.github.io/SonyHub/">Download Page</a> &nbsp;&middot;&nbsp;
  <a href="#install">Install</a> &nbsp;&middot;&nbsp;
  <a href="#windows-beta">Windows (Beta)</a> &nbsp;&middot;&nbsp;
  <a href="#features">Features</a> &nbsp;&middot;&nbsp;
  <a href="#supported-models">Supported Models</a> &nbsp;&middot;&nbsp;
  <a href="#keyboard-shortcuts">Shortcuts</a> &nbsp;&middot;&nbsp;
  <a href="#build--test">Build &amp; Test</a>
</p>

<br />

<img src="docs/hero-studio-graphite.png" alt="Sony Hub main window running in Midnight Blue theme" width="840" />

</div>

---

<p align="center">
  <img src="docs/demo.gif" alt="Sony Hub walkthrough across the Connection HUD, Menu Bar Quick Controls, and Main Console" width="760" />
</p>

Sony Hub brings Sony Sound Connect hardware controls natively to macOS 12+ with zero background bloat. Connect over standard macOS Bluetooth, switch noise canceling modes with a global shortcut, dial in a hardware 10-band or 5-band EQ curve, toggle Sony V2 Listening Modes (`Background Music` and `Cinema`), or switch active multipoint playback devices straight from your menu bar.

---

## Install

### Homebrew (Recommended)

Skips macOS Gatekeeper quarantine prompts cleanly and supports `brew upgrade` (on Homebrew 7+, run `brew trust gst537/tap` once when prompted):

```bash
brew install --cask --no-quarantine gst537/tap/sony-hub
```

### Download DMG (Drag &amp; Drop)

Download the latest Universal `.dmg` from **[GitHub Releases](https://github.com/gst537/SonyHub/releases/latest)** (or the [Sony Hub landing page](https://gst537.github.io/SonyHub/)) and drag `Sony Hub.app` into **Applications**.

> **First launch (free ad-hoc build):** Since Sony Hub is free open-source software without a paid Apple Developer ID certificate yet, macOS may ask for confirmation on your first DMG launch. Open **System Settings &rarr; Privacy &amp; Security**, scroll down, and click **Open Anyway**.

### One-command script

Installs the latest release to `/Applications/Sony Hub.app` (or compiles locally from source if Xcode Command Line Tools are available):

```bash
curl -fsSL https://raw.githubusercontent.com/gst537/SonyHub/main/install.sh | bash
```

### Build from source

```bash
git clone https://github.com/gst537/SonyHub.git
cd SonyHub
./install.sh
```

> **Requirements:** macOS 12.0 (Monterey) or later, Apple Silicon or Intel Mac. Building from source requires Xcode (14+). Ensure your Sony headphones or earbuds are paired in macOS System Settings > Bluetooth before opening the app.

---

## Windows (Beta)

Sony Hub also runs on Windows 10 (1809+) and Windows 11 as a native WinUI 3 app, on the same C++ protocol core as the Mac app.

> **Beta status — testers wanted.** The Windows build is covered by automated tests and CI on x64 and ARM64, and has been run end to end only against a built-in simulator of a WH-1000XM6. It has **not yet been verified against real headphones**. If you try it, please open a [Windows bug report](https://github.com/gst537/SonyHub/issues/new?template=windows_bug_report.md) and tell us the model, even when it works.

### Install

Download from **[GitHub Releases](https://github.com/gst537/SonyHub/releases)** (the beta is listed as a *pre-release*):

| File | Use it for |
| --- | --- |
| `Sony-Hub-v<version>-Windows-x64-Setup.exe` | Most PCs. Per-user install, no administrator prompt, upgrades in place. |
| `Sony-Hub-v<version>-Windows-arm64-Setup.exe` | Windows on ARM (Snapdragon PCs, Parallels/VMware on Apple silicon). |
| `Sony-Hub-v<version>-Windows-<arch>-Portable.zip` | No installer: unzip anywhere and run `SonyHub.exe`. |

> **SmartScreen:** the build is not code-signed yet, so Windows shows "Windows protected your PC" on first run. Click **More info → Run anyway**.

### Before you connect

1. Pair the headphones in **Windows Settings → Bluetooth & devices**.
2. Close **Sony Sound Connect** on your phone. The headphones accept only one control app at a time; if a phone holds the channel, Sony Hub shows "Couldn't open the control channel".

### Using it

- Sony Hub lives in the system tray. Click the icon for quick controls; **Shift + click** cycles noise control. Windows 11 may hide new tray icons under the **^** arrow: drag it out to keep it visible.
- Global hotkeys (changeable in Settings): `Ctrl` `Shift` `Alt` `A` cycles noise control, `Ctrl` `Shift` `Alt` `V` toggles Voice Focus.
- Settings has five themes (Midnight Blue, Sony Signature, Studio Graphite, Light, Follow Windows), an optional Mica window material, and an optional toast when the headphones connect. Theme and material apply the next time the app starts. Windows high-contrast mode is detected automatically.
- Something wrong? Click **Copy diagnostics** (in the red error banner) and paste it into your bug report.

Differences from the Mac app: no Connection Notch HUD (use the connect toast instead), and the quick controls are a tray flyout instead of a menu-bar popover.

### Build from source (Windows)

Requires Visual Studio 2022 (C++ desktop workload, Windows SDK), CMake and the .NET 8 SDK:

```powershell
cmake -S Client/windows -B build-win-x64 -A x64
cmake --build build-win-x64 --config Release
ctest --test-dir build-win-x64 -C Release --output-on-failure
dotnet test Client/windows/SonyHub.Tests/SonyHub.Tests.csproj -c Release
```

`.github/workflows/ci.yml` has the full WinUI publish command, and `Client/windows/PHASES.md` records what is and is not tested.

---

## Features

### Connection Notch HUD

<p align="center">
  <img src="docs/feature-hud-notch.png" alt="Compact and expanded Connection Notch HUD states" width="720" />
</p>

- **Top-center pill banner** docks cleanly beneath the MacBook notch or top screen edge whenever headphones connect (`ConnectionHUDController`).
- **Hover expansion** reveals **Noise Canceling**, **Ambient**, and **Off** quick toggles, battery status, active **Listening Mode** (or Bluetooth codec), a dismiss button, and a direct **Open Sony Hub** action.
- **Auto-dismissal** after 4.5 seconds (or 2.2 seconds after leaving hover), with an on/off toggle and **Preview Banner** button in Settings.

### Menu Bar Quick Controls

<p align="center">
  <img src="docs/feature-quick-controls.png" alt="Menu Bar Quick Controls panel" width="360" />
</p>

- **Single-click floating panel** works over standard Desktop spaces **and macOS Full Screen apps** without kicking you out of Full Screen, exposing Ambient Sound Control, Listening Mode (`Room` selector when Background Music is active), Equalizer preset picker, battery, codec badge, and active playback routing.
- **Dynamic menu bar icon** reflects the active playback device (`Mac`, `iPhone`, or headset) so you know which multipoint host owns audio before hitting play.
- **Option-click (`⌥` + Left Click)** on the menu bar icon cycles **Noise Canceling &rarr; Ambient &rarr; Off** immediately; **Right-click** opens quick pin/connect/quit actions.

### Hardware 10-Band &amp; 5-Band Equalizer

<p align="center">
  <img src="docs/feature-10band-eq.png" alt="10-band graphic equalizer curve, Clear Bass slider, and Quick Controls" width="780" />
</p>

- **Direct onboard DSP tuning:** curves write straight into headphone flash/DSP via Sony's Bluetooth protocol, so EQ persists even when switching to your phone.
- **10-band (`31 Hz`–`16 kHz`)** and **5-band (`400 Hz`–`16 kHz`)** vertical faders plus a dedicated **Clear Bass** (`-10` to `+10`) control, adapting automatically to the connected model's capability handshake.
- **Live smooth spline preview**, **10 built-in profiles** (`Flat`, `Cinema`, `BGM Focus`, `Concert Hall`, `Voice & Speech`, `Bass Boost`, `Excited`, `Vocal`, `Treble`, `Warm`), **Reset Flat**, and **custom saved user profiles**.

### Hardware Listening Modes (Sony V2)

- Reads firmware-advertised listening mode capabilities over Sony V2 (`0xE6` / `0xE7` / `0xE8`) on supported hardware:
  - **Standard** — direct playback with full 10-band EQ enabled.
  - **Background Music** — ambient room spatialization with **My Room**, **Living Room**, and **Cafe** room-size presets.
  - **Cinema** — 360 Spatial Sound Upmix for film and video.
- Automatically locks and dims the EQ controls while **Background Music** or **Cinema** is active to mirror Sony's DSP constraints, with state rollback if a write is rejected.

### Multipoint &amp; Audio Routing

- **Playback switching &amp; pinning** on Sony multipoint headphones lets you move or lock active audio routing (`Switch playback device`, `Switch playback device and fix`, `Fix` / `Unfix`) between your Mac, iPhone, or other connected hosts from the Devices card or menu bar.
- **Connected &amp; paired device list** displays active playback indicators, lock state, device class icons, and one-click multipoint diagnostics export.
- Hardware capability checks automatically hide multipoint controls on single-point models (such as original LinkBuds).

### Official Colorway Finishes

- Includes transparent stock colorway assets across **24 Sony models (81 official variants)** — covering WH-1000XM6/XM5/XM4/XM3/XM2, WH-CH730N/720N/530/520, WH-ULT900N, WH-XB910N/900N, MDR-XB950BT, WF-1000XM6/XM5/XM4, WF-C710N/C700N, and the LinkBuds lineup.
- Pick your exact hardware finish right below the product image in the console (for example, WH-1000XM6 in *Black*, *Platinum Silver*, *Midnight Blue*, *Smoky Pink*, *Sand Pink*, or *Deep Green*).

### Smart Hardware Controls &amp; Telemetry

- **Dual-battery &amp; case telemetry:** displays Left bud, Right bud, and Charging Case percentages with individual charging indicators on true-wireless earbuds, alongside single-pack level and charging state on over-ear headphones.
- **Active codec &amp; firmware readout:** reports `LDAC`, `AAC`, `SBC`, or `LC3` and device firmware version.
- **DSEE** toggle (DSEE Extreme / DSEE HX / DSEE depending on hardware).
- **Speak-to-Chat** with a **Keep off on connect** safeguard enabled by default so macOS dictation (`Fn` / microphone activation) never triggers accidental playback pauses after reconnecting.
- **Adaptive Volume**, **Auto Power-Off** timer (`Off`, `5 min`, `30 min`, `1 hour`, `3 hours`, `When taken off`), **Launch at Login**, **Connection Banner** toggle, and **Low-Power App Nap**.
- **Self-healing RFCOMM channel:** detects dropped Classic Bluetooth RFCOMM sockets and tears down/reconnects cleanly with protocol re-probing.

### Three Native Themes

<p align="center">
  <img src="docs/themes-showcase.png" alt="Midnight Blue, Sony Signature, and Native Glass themes side by side" width="840" />
</p>

| Theme | Aesthetic | Highlights |
| --- | --- | --- |
| **Midnight Blue** *(Default)* | Matte `#141415` obsidian surfaces | Crisp `#38BDF8` sky-blue hardware telemetry and subtle 1px borders |
| **Sony Signature** | Deep `#101012` anodized chassis | Warm champagne gold (`#D4AF37`) accents, pill buttons, and metallic bar EQ |
| **Native Glass** | Translucent `NSVisualEffectView` | Adapts to macOS Light and Dark Mode with system accent vibrancy |

---

## Supported Models

Device capabilities (10-band vs. 5-band EQ, V2 Listening Modes, 20-step Ambient Sound, Multipoint, DSEE) are discovered dynamically from headphone firmware at connection time.

| Lineup | Supported Models &amp; Stock Finishes |
| --- | --- |
| **Flagship Over-Ear** | `WH-1000XM6` (6), `WH-1000XM5` (4), `WH-1000XM4` (3), `WH-1000XM4C` (3), `WH-1000XM3` (2), `WH-1000XM2` (2) |
| **Mainstream &amp; Bass Over-Ear** | `WH-CH730N` (5), `WH-CH720N` (4), `WH-CH530` (6), `WH-CH520` (6), `ULT WEAR / WH-ULT900N` (3), `WH-XB910N` (2), `WH-XB900N` (2), `MDR-XB950BT` (2) |
| **True Wireless Earbuds** | `WF-1000XM6` (2), `WF-1000XM5` (3), `WF-1000XM4` (2), `WF-C710N` (4), `WF-C700N` (4) |
| **LinkBuds Series** | `LinkBuds` (2), `LinkBuds S` (4), `LinkBuds Open` (2), `LinkBuds Fit` (4), `LinkBuds Clip` (4) |

*Note: Sony's audio protocol is designed for Classic Bluetooth (`IOBluetoothRFCOMMChannel`) on macOS. Older V1 models (`WH-1000XM2`/`XM3`) expose 5-band EQ and Ambient Sound without V2 multipoint or hardware Listening Modes.*

---

## Keyboard Shortcuts

Global Carbon hotkeys work anywhere in macOS while Sony Hub is running:

| Shortcut | Action |
| --- | --- |
| `⌃` `⌥` `⌘` `A` | Cycle Ambient Sound Control (`Noise Canceling` &rarr; `Ambient Sound` &rarr; `Off`) |
| `⌃` `⌥` `⌘` `V` | Toggle **Voice Focus** while in Ambient Sound mode |
| `⌥` + Click menu bar icon | Cycle Ambient Sound Control directly from the menu bar |

---

## Architecture

```mermaid
flowchart LR
    UI["SwiftUI + AppKit<br/>Window, Menu Bar Panel, Notch HUD"]
    Model["HeadphonesModel<br/>Reactive State & Debounce"]
    Bridge["HeadphonesBridge (.mm)<br/>Serial Queue & IOBluetooth RFCOMM"]
    Core["Headphones (.cpp)<br/>Sony V1/V2 Protocol Codec"]
    BT(["Sony Headset"])

    UI <--> Model
    Model <--> Bridge
    Bridge <--> Core
    Core <--> BT
```

| Layer | Responsibility | Key Files |
| --- | --- | --- |
| **UI & Surfaces** | Main window, Full Screen-safe menu bar `NSPanel`, Notch HUD, global hotkeys | `ContentView.swift`, `MenuBarController.swift`, `QuickControlsView.swift`, `ConnectionHUDView.swift` |
| **App State** | Observable device state, presets, colorways, command debouncing | `HeadphonesModel.swift`, `HeadphoneColorway.swift`, `Theme.swift` |
| **macOS Bluetooth Bridge** | Serial command queue, automatic RFCOMM reconnect, `IOBluetooth` framing | `HeadphonesBridge.mm`, `MacOSBluetoothConnector.mm` |
| **Protocol Engine** | Portable C++ V1/V2 packet encoding, capability probe, Listening Mode (`0xE6/0xE7/0xE8`) | `Client/Headphones.cpp`, `Client/Constants.h` |

---

## Build &amp; Test

### Run offline protocol &amp; connector tests

The C++ protocol engine, V1/V2 frame parser, golden conformance vectors, metamorphic checks, Listening Mode (`0xE6`/`0xE7`/`0xE8`) codecs, and macOS RFCOMM receive-buffer framing can be verified offline without physical headphones:

```bash
bash Client/tests/run-macos.sh
```

### Build with Xcode

Open `Client/macos/SonyHeadphonesClient.xcodeproj` in Xcode, or build a Release archive directly:

```bash
xcodebuild -project Client/macos/SonyHeadphonesClient.xcodeproj \
           -scheme SonyHeadphonesClient \
           -configuration Release \
           build
```

---

## License &amp; Acknowledgements

Released under the [MIT License](LICENSE).

- Built on top of the open-source Sony V1/V2 Bluetooth protocol work from [SonyHeadphonesClient](https://github.com/Plutoberth/SonyHeadphonesClient) (Nir Harel, Mor Gal, Sem Visscher, `jimzrt`, `guilhermealbm`) and [SonyBridge](https://github.com/AmitRajput-Dev/SonyBridge), and extended for macOS with V2 Hardware Listening Modes (`0xE6/0xE7/0xE8`), Full Screen Spaces `NSPanel` Quick Controls, Connection Notch HUD, 81 official colorway finishes, global Carbon hotkeys, custom saved EQ profiles, dictation Speak-to-Chat protection, and non-blocking `IOBluetooth` launch.
- Sony, WH-1000XM6, WF-1000XM6, LinkBuds, Clear Bass, DSEE, and 360 Spatial Sound are trademarks of Sony Corporation. This project is an independent open-source utility and is not affiliated with Sony.
