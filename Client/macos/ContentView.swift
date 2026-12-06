//
//  ContentView.swift
//  Sony Sound Connect-style SwiftUI interface.
//

import SwiftUI
import AppKit
import ServiceManagement

struct ContentView: View {
    @StateObject private var model = HeadphonesModel.shared
    @StateObject private var eqManager = EQPresetManager.shared
    @StateObject private var launchManager = LaunchAtLoginManager.shared
    @StateObject private var colorManager = HeadphoneColorwayManager.shared
    @StateObject private var updater = AppUpdateChecker()
    @State private var showAbout = false
    @State private var showingSavePresetAlert = false
    @State private var newPresetName = ""
    @AppStorage(AppTheme.storageKey) private var theme = AppTheme.refinedDark
    @Environment(\.colorScheme) private var colorScheme

    private var palette: Palette { theme.palette(colorScheme) }

    var body: some View {
        ZStack {
            if model.connected {
                connectedView
            } else {
                disconnectedView
            }
        }
        .frame(minWidth: 360, minHeight: 500)
        .background(palette.background)
        .environment(\.appTheme, theme)
        .onAppear { theme.applyToApp() }
        .onChange(of: theme) { $0.applyToApp() }
        .sheet(isPresented: $showingSavePresetAlert) {
            SavePresetSheet(
                isPresented: $showingSavePresetAlert,
                presetName: $newPresetName,
                palette: palette
            ) { name in
                eqManager.saveCurrentAsProfile(name: name, bands: model.eqBands, clearBass: model.clearBass)
            }
        }
    }

    // MARK: - Disconnected

    private var disconnectedView: some View {
        VStack(spacing: 20) {
            Spacer()
            let isPhoneControl = model.errorMessage?.contains("Sound Connect") == true
            ZStack {
                HeroBackdrop()
                if isPhoneControl {
                    Image(systemName: "iphone.and.arrow.forward")
                        .font(.system(size: 52, weight: .thin))
                        .foregroundColor(palette.accent)
                } else {
                    AcousticBridgeMark(
                        primaryColor: palette.primary.opacity(0.85),
                        secondaryColor: palette.secondary.opacity(0.65),
                        accentColor: palette.accent
                    )
                    .frame(width: 68, height: 68)
                }
            }
            .frame(height: 150)

            VStack(spacing: 6) {
                Text(isPhoneControl ? "Active on iPhone" : "No headphones connected")
                    .font(.system(size: 16, weight: .bold))
                    .foregroundColor(palette.primary)

                if let error = model.errorMessage {
                    Text(error)
                        .font(.system(size: 12))
                        .foregroundColor(palette.secondary)
                        .multilineTextAlignment(.center)
                        .padding(.horizontal, 32)
                }
            }

            ConnectButton(model: model)
                .frame(maxWidth: 440)
                .padding(.horizontal, 40)

            DisconnectedSetupCard(errorMessage: model.errorMessage)
                .frame(maxWidth: 480)
                .padding(.horizontal, 40)
            Spacer()
        }
    }

    // MARK: - Connected

    // Two independently scrolling columns once the window is wide enough, otherwise one. The pair is capped
    // and centered so cards don't stretch on a very wide window.
    private var connectedView: some View {
        GeometryReader { proxy in
            if proxy.size.width >= 720 {
                HStack(alignment: .top, spacing: 0) {
                    column { primaryCards }
                        .frame(width: 380)
                    column(padding: [.vertical, .trailing]) { secondaryCards }
                        .frame(maxWidth: 580)
                }
                .frame(maxWidth: .infinity)
            } else {
                column {
                    primaryCards
                    secondaryCards
                }
            }
        }
    }

    private func column<Content: View>(padding edges: Edge.Set = .all,
                                       @ViewBuilder _ content: () -> Content) -> some View {
        ScrollView(showsIndicators: false) {
            VStack(spacing: 16, content: content)
                .padding(edges, 20)
                .animation(.spring(response: 0.32, dampingFraction: 0.82), value: model.mode)
        }
    }

    @ViewBuilder
    private var primaryCards: some View {
        deviceHero
        ambientCard
        if model.mode == .ambientSound {
            ambientLevelCard
                .transition(.asymmetric(
                    insertion: .opacity.combined(with: .move(edge: .top)),
                    removal: .opacity
                ))
        }
        if model.supportsListeningMode {
            listeningModeCard
        }
    }

    @ViewBuilder
    private var secondaryCards: some View {
        if model.multipointLoading || model.hasPairedDevices || model.hasPlaybackPinState {
            devicesCard
        }
        if model.supportsEqualizer {
            equalizerCard
        }
        if model.supportsDsee {
            dseeCard
        }
        settingsCard
        if let error = model.errorMessage {
            Text(error)
                .font(.system(size: 12))
                .foregroundColor(palette.danger)
        }
    }

    private var deviceHero: some View {
        VStack(spacing: 12) {
            HStack(spacing: 10) {
                Spacer()
                Button(action: { showAbout = true }) {
                    roundIcon("ellipsis", size: 15)
                }
                .buttonStyle(PlainButtonStyle())
                .accessibilityLabel("About Sony Hub and Device Information")
                .popover(isPresented: $showAbout, arrowEdge: .bottom) { aboutView }
                Button(action: model.disconnect) {
                    roundIcon("power", size: 14)
                }
                .buttonStyle(PlainButtonStyle())
                .accessibilityLabel("Disconnect Headphones")
            }
            .padding(.top, 4)

            // Product acoustic stage
            ZStack {
                HeroBackdrop()
                ProductImage(deviceName: model.deviceName, size: 190)
            }

            VStack(spacing: 4) {
                Text(model.deviceName)
                    .font(.system(size: 20, weight: .semibold))
                    .foregroundColor(palette.primary)

                Text("Wireless Noise Canceling Stereo Headset")
                    .font(.system(size: 11, weight: .regular))
                    .foregroundColor(palette.secondary)
            }

            StatusChips(model: model)

            // Headphone finish colorway swatches
            let resolvedModel = SonyHeadphoneModel.resolve(from: model.deviceName)
            let available = HeadphoneColorway.availableColors(for: model.deviceName)
            if !available.isEmpty {
                HStack(spacing: 8) {
                    ForEach(available) { color in
                        let selected = colorManager.selectedColor(for: model.deviceName) == color
                        let label = color.displayName(for: resolvedModel)
                        Button(action: {
                            withAnimation(.spring(response: 0.25, dampingFraction: 0.75)) {
                                colorManager.setColor(color, for: model.deviceName)
                            }
                        }) {
                            Circle()
                                .fill(color.swatchColor(for: resolvedModel))
                                .frame(width: 16, height: 16)
                                .overlay(
                                    Circle()
                                        .strokeBorder(selected ? palette.accent : Color.white.opacity(0.18), lineWidth: selected ? 2 : 1)
                                )
                                .scaleEffect(selected ? 1.2 : 1.0)
                        }
                        .buttonStyle(PlainButtonStyle())
                        .help(label)
                        .accessibilityLabel("Select \(label) finish")
                    }
                }
                .padding(.top, 2)
            }
        }
        .padding(.bottom, 6)
    }

    private func roundIcon(_ symbol: String, size: CGFloat) -> some View {
        Image(systemName: symbol)
            .font(.system(size: size, weight: .semibold))
            .foregroundColor(palette.secondary)
            .frame(width: 32, height: 32)
            .background(palette.raised, in: Circle())
            .overlay(Circle().strokeBorder(palette.cardStroke, lineWidth: 1))
    }

    private func cardTitle(_ title: String) -> some View {
        Text(theme.isSignature ? title.uppercased() : title)
            .font(.system(size: theme.isSignature ? 11 : 15, weight: .semibold))
            .tracking(theme.isSignature ? 1.2 : 0)
            .foregroundColor(theme.isSignature ? palette.secondary : palette.primary)
    }

    private var ambientCard: some View {
        VStack(alignment: .leading, spacing: 16) {
            cardTitle("Ambient Sound Control")
            AmbientModeControl(model: model)
        }
        .themedCard()
    }

    private var ambientLevelCard: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: .firstTextBaseline) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("Ambient Sound Level")
                        .font(.system(size: 13, weight: .medium))
                        .foregroundColor(palette.primary)
                    Text("Calibrated microphone passthrough")
                        .font(.system(size: 11))
                        .foregroundColor(palette.secondary)
                }
                Spacer()
                HStack(alignment: .firstTextBaseline, spacing: 3) {
                    Text("\(model.ambientLevel)")
                        .font(.system(size: 22, weight: .bold, design: .monospaced))
                        .foregroundColor(palette.accentText)
                    Text("/ \(model.maxAmbientLevel)")
                        .font(.system(size: 12, weight: .medium, design: .monospaced))
                        .foregroundColor(palette.secondary.opacity(0.7))
                }
            }
            AmbientLevelSlider(model: model)

            if model.focusOnVoiceAvailable {
                Divider().background(palette.cardStroke)
                FocusOnVoiceSwitch(model: model)
            }
        }
        .themedCard()
    }

    private var listeningModeCard: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: .center) {
                cardTitle("Listening Mode")
                Spacer()
            }

            Text("Hardware spatial DSP controlled directly on your Sony headphones.")
                .font(.system(size: 11))
                .foregroundColor(palette.secondary)
                .fixedSize(horizontal: false, vertical: true)

            ListeningModeControl(model: model)
        }
        .themedCard()
    }

    private let eqBandLabels = ["400", "1k", "2.5k", "6.3k", "16k"]
    private let tenBandEqLabels = ["31", "63", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"]

    private var equalizerCard: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: .center) {
                HStack(spacing: 6) {
                    cardTitle("Equalizer")
                    Text(model.tenBandEqualizer ? "10-band" : "5-band")
                        .font(.system(size: 9.5, weight: .medium, design: .monospaced))
                        .padding(.horizontal, 5)
                        .padding(.vertical, 2)
                        .background(palette.raised, in: RoundedRectangle(cornerRadius: 4, style: .continuous))
                        .foregroundColor(palette.secondary)
                }
                Spacer()
                if model.tenBandEqualizer && model.eqPreset == 0xA0 && model.listeningMode == .standard {
                    Button(action: {
                        newPresetName = ""
                        showingSavePresetAlert = true
                    }) {
                        HStack(spacing: 4) {
                            Image(systemName: "plus.circle")
                            Text("Save Preset")
                        }
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(palette.accent)
                    }
                    .buttonStyle(PlainButtonStyle())
                    .accessibilityLabel("Save current equalizer curve as custom preset")
                }
            }

            if model.listeningMode != .standard {
                Text("Unavailable in \(model.listeningMode.rawValue) mode — switch to Standard to adjust EQ.")
                    .font(.system(size: 11))
                    .foregroundColor(palette.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }

            Group {
                EQPreview(bands: model.effectiveEqBands, range: model.tenBandEqualizer ? 0...12 : -10...10)

            if model.tenBandEqualizer {
                LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible()), GridItem(.flexible())], spacing: 8) {
                    Button(action: {
                        eqManager.activeProfileName = "Off"
                        model.setEqualizer(0x00)
                    }) {
                        Text("Off")
                            .font(.system(size: 12, weight: .medium))
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 7)
                            .selectable(model.eqPreset == 0x00, filledWhenIdle: true)
                    }
                    .buttonStyle(PlainButtonStyle())
                    .accessibilityLabel("Equalizer Off")

                    Button(action: {
                        eqManager.activeProfileName = "Custom"
                        model.setEqualizer(0xA0)
                    }) {
                        Text("Custom")
                            .font(.system(size: 12, weight: .medium))
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 7)
                            .selectable(model.eqPreset == 0xA0 && (eqManager.activeProfileName == "Custom" || eqManager.activeProfileName.isEmpty || !eqManager.profiles.contains(where: { $0.name == eqManager.activeProfileName })), filledWhenIdle: true)
                    }
                    .buttonStyle(PlainButtonStyle())
                    .accessibilityLabel("Custom Equalizer")

                    ForEach(eqManager.profiles) { profile in
                        HStack(spacing: 2) {
                            Button(action: {
                                eqManager.applyProfile(profile, to: model)
                            }) {
                                Text(profile.name)
                                    .font(.system(size: 12, weight: .medium))
                                    .lineLimit(1)
                                    .frame(maxWidth: .infinity)
                                    .padding(.vertical, 7)
                            }
                            .buttonStyle(PlainButtonStyle())

                            if !profile.isBuiltIn {
                                Button(action: { eqManager.deleteProfile(id: profile.id) }) {
                                    Image(systemName: "xmark.circle.fill")
                                        .font(.system(size: 11))
                                        .foregroundColor(palette.secondary.opacity(0.7))
                                        .padding(.trailing, 4)
                                }
                                .buttonStyle(PlainButtonStyle())
                                .accessibilityLabel("Delete preset \(profile.name)")
                            }
                        }
                        .selectable(model.eqPreset == 0xA0 && eqManager.activeProfileName == profile.name, filledWhenIdle: true)
                    }
                }
            } else {
                LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible()), GridItem(.flexible())], spacing: 10) {
                    ForEach(EQPresets.fiveBand, id: \.1) { preset in
                        eqChip(preset.0, preset.1)
                    }
                }
            }

            if model.eqPreset == 0xA0 {
                Divider().background(palette.cardStroke)
                let labels = model.tenBandEqualizer ? tenBandEqLabels : eqBandLabels
                if model.tenBandEqualizer {
                    // Studio-Grade 10-Band Graphic Equalizer Mixer Rack
                    VStack(alignment: .leading, spacing: 8) {
                        HStack {
                            Text("Frequency Response")
                                .font(.system(size: 11, weight: .semibold))
                                .foregroundColor(palette.primary)
                            Spacer()
                            Button(action: {
                                if let flat = eqManager.profiles.first(where: { $0.name == "Flat" }) {
                                    eqManager.applyProfile(flat, to: model)
                                } else {
                                    model.eqBands = [6, 6, 6, 6, 6, 6, 6, 6, 6, 6]
                                    model.applyCustomEq()
                                }
                            }) {
                                HStack(spacing: 4) {
                                    Image(systemName: "arrow.counterclockwise")
                                    Text("Reset Flat")
                                }
                                .font(.system(size: 10, weight: .medium))
                                .foregroundColor(palette.secondary)
                            }
                            .buttonStyle(PlainButtonStyle())
                        }
                        .padding(.horizontal, 2)

                        HStack(spacing: 2) {
                            ForEach(0..<min(model.eqBands.count, labels.count), id: \.self) { i in
                                StudioFader(
                                    label: labels[i],
                                    value: Binding(
                                        get: { Double(model.eqBands[i]) },
                                        set: {
                                            model.eqBands[i] = Int($0.rounded())
                                            eqManager.activeProfileName = "Custom"
                                            model.applyCustomEq(debounce: true)
                                        }
                                    ),
                                    range: 0...12,
                                    step: 1,
                                    raw: true,
                                    accentColor: palette.accent,
                                    palette: palette,
                                    onCommit: {
                                        model.applyCustomEq(debounce: false)
                                    }
                                )
                            }
                        }
                        .padding(.vertical, 8)
                        .padding(.horizontal, 6)
                        .background(
                            RoundedRectangle(cornerRadius: 10, style: .continuous)
                                .fill(Color.black.opacity(0.35))
                                .overlay(
                                    RoundedRectangle(cornerRadius: 10, style: .continuous)
                                        .strokeBorder(palette.cardStroke, lineWidth: 1)
                                )
                        )
                    }

                    clearBassControl
                } else {
                    VStack(spacing: 8) {
                        ForEach(0..<min(model.eqBands.count, labels.count), id: \.self) { i in
                            eqBandRow(labels[i], value: Binding(
                                get: { Double(model.eqBands[i]) },
                                set: {
                                    model.eqBands[i] = Int($0.rounded())
                                    eqManager.activeProfileName = "Custom"
                                    model.applyCustomEq(debounce: true)
                                }
                            ), display: model.eqBands[i], raw: false)
                        }
                        eqBandRow("Bass", value: Binding(
                            get: { Double(model.clearBass) },
                            set: {
                                model.clearBass = Int($0.rounded())
                                eqManager.activeProfileName = "Custom"
                                model.applyCustomEq(debounce: true)
                            }
                        ), display: model.clearBass, accent: true)
                    }
                }
            }
            }
            .opacity(model.listeningMode == .standard ? 1.0 : 0.45)
            .disabled(model.listeningMode != .standard)
        }
        .themedCard()
    }

    private var clearBassControl: some View {
        HStack(spacing: 12) {
            HStack(spacing: 6) {
                Image(systemName: "waveform.badge.plus")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(palette.accent)
                Text("Clear Bass")
                    .font(.system(size: 11, weight: .medium))
                    .foregroundColor(palette.primary)
            }
            .frame(width: 95, alignment: .leading)

            StudioSlider(
                value: Binding(
                    get: { Double(model.clearBass) },
                    set: {
                        model.clearBass = Int($0.rounded())
                        eqManager.activeProfileName = "Custom"
                        model.applyCustomEq(debounce: true)
                    }
                ),
                range: -10...10,
                step: 1,
                accentColor: palette.accent,
                palette: palette
            )
            .accessibilityLabel("Clear Bass Level")
            .accessibilityValue("\(model.clearBass > 0 ? "+" : "")\(model.clearBass)")

            HStack(spacing: 4) {
                Text("\(model.clearBass > 0 ? "+" : "")\(model.clearBass)")
                    .font(.system(size: 11, weight: .bold, design: .monospaced))
                    .foregroundColor(model.clearBass != 0 ? palette.accent : palette.secondary)
                    .frame(width: 28, alignment: .trailing)

                Button(action: {
                    model.clearBass = 0
                    eqManager.activeProfileName = "Custom"
                    model.applyCustomEq(debounce: false)
                }) {
                    Image(systemName: "arrow.counterclockwise")
                        .font(.system(size: 9, weight: .medium))
                        .foregroundColor(model.clearBass != 0 ? palette.secondary : palette.secondary.opacity(0.3))
                }
                .buttonStyle(PlainButtonStyle())
                .disabled(model.clearBass == 0)
                .help("Reset Clear Bass to 0")
            }
        }
        .padding(.vertical, 8)
        .padding(.horizontal, 10)
        .background(
            RoundedRectangle(cornerRadius: 10, style: .continuous)
                .fill(Color.black.opacity(0.35))
                .overlay(
                    RoundedRectangle(cornerRadius: 10, style: .continuous)
                        .strokeBorder(palette.cardStroke, lineWidth: 1)
                )
        )
    }

    // raw: the ten-band layout's 0...12 device steps (no dB mapping is known yet), shown unsigned.
    private func eqBandRow(_ label: String, value: Binding<Double>, display: Int, accent: Bool = false, raw: Bool = false) -> some View {
        let displayString = raw ? "\(display)" : "\(display > 0 ? "+" : "")\(display) dB"
        return HStack(spacing: 12) {
            Text(label)
                .font(.system(size: 11, weight: .bold, design: .monospaced))
                .foregroundColor(accent ? palette.accentText : palette.secondary)
                .frame(width: 38, alignment: .leading)
            StudioSlider(
                value: value,
                range: raw ? 0...12 : -10...10,
                step: 1,
                accentColor: accent ? palette.accentText : palette.accent,
                palette: palette
            )
            .accessibilityLabel(accent ? "Clear Bass Level" : "\(label) Hertz Frequency Band")
            .accessibilityValue(displayString)
            Text(raw ? "\(display)" : "\(display > 0 ? "+" : "")\(display)")
                .font(.system(size: 11, weight: .semibold, design: .monospaced))
                .foregroundColor(palette.primary)
                .frame(width: 28, alignment: .trailing)
        }
    }

    private var dseeCard: some View {
        SwitchRow("DSEE", isOn: Binding(get: { model.dsee }, set: { model.setDsee($0) })) {
            VStack(alignment: .leading, spacing: 2) {
                Text("DSEE").font(.system(size: 14, weight: .semibold)).foregroundColor(palette.primary)
                Text("Upscale compressed audio").font(.system(size: 11)).foregroundColor(palette.secondary)
            }
        }
        .themedCard()
    }

    private func eqChip(_ name: String, _ code: Int) -> some View {
        let selected = model.eqPreset == code
        return Button(action: { model.setEqualizer(code) }) {
            Text(name)
                .font(.system(size: 12, weight: .medium))
                .frame(maxWidth: .infinity)
                .padding(.vertical, 8)
                .selectable(selected, filledWhenIdle: true)
        }
        .buttonStyle(PlainButtonStyle())
    }

    private let apoOptions = ["Off", "5 min", "30 min", "1 hour", "3 hours", "When taken off"]

    private var settingsCard: some View {
        VStack(alignment: .leading, spacing: 14) {
            cardTitle("Settings")
            if model.hasAdaptiveVolume {
                settingToggle("Adaptive Volume", "Auto-adjust volume by surroundings",
                              on: model.adaptiveVolume) { model.setAdaptiveVolume($0) }
            }
            if model.hasSpeakToChat {
                settingToggle("Speak-to-Chat", "Pause music when you talk",
                              on: model.speakToChat) { model.setSpeakToChat($0) }
                SwitchRow("Keep off on connect", isOn: $model.keepSpeakToChatOff) {
                    Text("Keep off on connect")
                        .font(.system(size: 11))
                        .foregroundColor(palette.secondary)
                }
                .controlSize(.small)
                .padding(.leading, 12)
            }
            if model.hasMultipointSetting {
                settingToggle("Connect to 2 devices", "Stay paired to two devices at once",
                              on: model.multipointEnabled) { model.setMultipoint($0) }
            }
            if model.hasAutoPowerOff {
                HStack {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Auto Power-Off").font(.system(size: 14, weight: .semibold)).foregroundColor(palette.primary)
                        Text("Turn off when idle").font(.system(size: 11)).foregroundColor(palette.secondary)
                    }
                    Spacer()
                    Picker("", selection: Binding(
                        get: { model.autoPowerOff },
                        set: { model.setAutoPowerOff($0) }
                    )) {
                        ForEach(0..<apoOptions.count, id: \.self) { i in Text(apoOptions[i]).tag(i) }
                    }
                    .pickerStyle(MenuPickerStyle())
                    .frame(width: 130)
                    .accentColor(palette.accent)
                }
            }

            Divider().background(palette.cardStroke)

            SwitchRow("Launch at Login", isOn: Binding(
                get: { launchManager.isEnabled },
                set: { launchManager.setEnabled($0) }
            )) {
                VStack(alignment: .leading, spacing: 2) {
                    Text("Launch at Login").font(.system(size: 14, weight: .semibold)).foregroundColor(palette.primary)
                    Text("Automatically start in menu bar when your Mac turns on").font(.system(size: 11)).foregroundColor(palette.secondary)
                }
            }

            Divider().background(palette.cardStroke)

            VStack(alignment: .leading, spacing: 6) {
                SwitchRow("Connection Banner", isOn: Binding(
                    get: { ConnectionHUDController.shared.isEnabled },
                    set: { ConnectionHUDController.shared.isEnabled = $0 }
                )) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Connection Banner").font(.system(size: 14, weight: .semibold)).foregroundColor(palette.primary)
                        Text("Show AirPods-style Dynamic Island when headphones connect").font(.system(size: 11)).foregroundColor(palette.secondary)
                    }
                }

                HStack {
                    Spacer()
                    Button(action: {
                        ConnectionHUDController.shared.preview()
                    }) {
                        HStack(spacing: 4) {
                            Image(systemName: "sparkles")
                            Text("Preview Banner")
                        }
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(palette.accent)
                    }
                    .buttonStyle(PlainButtonStyle())
                    .accessibilityLabel("Preview Connection Banner")
                }
                .padding(.top, 2)
            }
        }
        .themedCard()
    }

    private func settingToggle(_ title: String, _ subtitle: String, on: Bool, action: @escaping (Bool) -> Void) -> some View {
        SwitchRow(title, isOn: Binding(get: { on }, set: { action($0) })) {
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(.system(size: 14, weight: .semibold)).foregroundColor(palette.primary)
                Text(subtitle).font(.system(size: 11)).foregroundColor(palette.secondary)
            }
        }
    }

    // Multipoint device list. Read-only for now: nothing here sends a command that changes the headset.
    private var devicesCard: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                cardTitle("Devices")
                Spacer()
                if model.multipointLoading || model.refreshingMultipoint || model.multipointBusy {
                    ProgressView()
                        .scaleEffect(0.5)
                        .frame(width: 16, height: 16)
                } else {
                    Button(action: model.refreshMultipoint) {
                        Image(systemName: "arrow.clockwise")
                            .font(.system(size: 12, weight: .semibold))
                            .foregroundColor(palette.secondary)
                    }
                    .buttonStyle(PlainButtonStyle())
                    .accessibilityLabel("Refresh connected devices")
                }
            }
            if model.multipointLoading {
                HStack(spacing: 10) {
                    ProgressView()
                        .scaleEffect(0.6)
                        .frame(width: 18, height: 18)
                    Text("Reading devices from the headset…")
                        .font(.system(size: 12))
                        .foregroundColor(palette.secondary)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.vertical, 6)
            }
            if model.hasPlaybackPinState {
                HStack {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("Playback device").font(.system(size: 13, weight: .medium)).foregroundColor(palette.primary)
                        Text(model.playbackPinned ? "Fixed" : "Switches automatically")
                            .font(.system(size: 11)).foregroundColor(palette.secondary)
                    }
                    Spacer()
                    CapsuleButton(model.playbackPinned ? "Unfix" : "Fix") {
                        model.setPlaybackPinned(!model.playbackPinned)
                    }
                    .disabled(model.multipointBusy)
                }
            }
            if model.hasPairedDevices {
                let connected = model.pairedDevices.filter { $0.connected }.sorted { $0.slot < $1.slot }
                let paired = model.pairedDevices.filter { !$0.connected }
                if !connected.isEmpty {
                    sectionLabel("Connected")
                    ForEach(connected) { deviceRow($0) }
                }
                if !paired.isEmpty {
                    sectionLabel("Paired")
                    ForEach(paired) { deviceRow($0) }
                }
            } else if !model.multipointLoading {
                Text("This headset didn't return a device list.")
                    .font(.system(size: 12))
                    .foregroundColor(palette.secondary)
            }
            if !model.multipointLoading {
                devicesFooter
            }
        }
        .themedCard()
    }

    private var devicesFooter: some View {
        VStack(alignment: .leading, spacing: 14) {
            Divider().background(palette.cardStroke)
            HStack {
                Text(model.multipointBusy ? "Sending…" : "Switching and fixing are experimental")
                    .font(.system(size: 11))
                    .foregroundColor(palette.secondary.opacity(0.7))
                Spacer()
                Button(action: copyMultipointDiagnostics) {
                    Text("Copy diagnostics")
                        .font(.system(size: 11, weight: .medium))
                        .foregroundColor(palette.accentText)
                }
                .buttonStyle(PlainButtonStyle())
            }
        }
    }

    private func sectionLabel(_ text: String) -> some View {
        Text(text.uppercased())
            .font(.system(size: 10, weight: .semibold))
            .tracking(0.8)
            .foregroundColor(palette.secondary.opacity(0.8))
            .padding(.top, 2)
    }

    private func deviceRow(_ device: PairedDeviceInfo) -> some View {
        HStack(spacing: 12) {
            Image(systemName: deviceSymbol(device.classOfDevice))
                .font(.system(size: 15))
                .foregroundColor(device.connected ? palette.primary : palette.secondary)
                .frame(width: 22)
            VStack(alignment: .leading, spacing: 2) {
                Text(device.name.isEmpty ? device.address : device.name)
                    .font(.system(size: 13, weight: .medium))
                    .foregroundColor(device.connected ? palette.primary : palette.secondary)
                    .lineLimit(1)
                if device.isThisMac {
                    Text("This Mac").font(.system(size: 11)).foregroundColor(palette.accentText)
                }
            }
            Spacer()
            if device.playback {
                if model.playbackPinned {
                    Image(systemName: "lock.fill")
                        .font(.system(size: 11))
                        .foregroundColor(palette.accent)
                }
                Image(systemName: "speaker.wave.2.fill")
                    .font(.system(size: 12))
                    .foregroundColor(palette.accent)
            }
            if device.connected && model.hasPlaybackPinState {
                Menu {
                    Button("Switch playback device and fix") { model.switchPlayback(to: device, fix: true) }
                    if !device.playback {
                        Button("Switch playback device") { model.switchPlayback(to: device, fix: false) }
                    }
                } label: {
                    Image(systemName: "ellipsis")
                }
                .menuStyle(BorderlessButtonMenuStyle())
                .fixedSize()
                .accessibilityLabel("Options for \(device.name.isEmpty ? device.address : device.name)")
                .disabled(model.multipointBusy)
            }
        }
    }

    // Major device class lives in bits 8-12 of the class of device (1 = computer, 2 = phone).
    private func deviceSymbol(_ classOfDevice: Int) -> String {
        guard classOfDevice >= 0, classOfDevice != 0xFFFFFF else { return "dot.radiowaves.left.and.right" }
        switch (classOfDevice >> 8) & 0x1F {
        case 1: return "laptopcomputer"
        case 2: return "iphone"
        default: return "dot.radiowaves.left.and.right"
        }
    }

    private func copyMultipointDiagnostics() {
        let header = "\(model.deviceName) · fw \(model.firmware) · \(model.protocolVersion)\n"
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(header + model.multipointDiagnostics, forType: .string)
    }

    // ⋯ About / device info popover.
    private var aboutView: some View {
        VStack(alignment: .leading, spacing: 0) {
            Text(model.deviceName)
                .font(.system(size: 15, weight: .bold))
                .foregroundColor(palette.primary)
                .padding(.bottom, 10)
            aboutRow("Status", model.connected ? "Connected" : "Disconnected")
            if model.hasDualBattery {
                aboutRow("Battery L", batteryText(model.batteryLeft, model.batteryLeftCharging))
                aboutRow("Battery R", batteryText(model.batteryRight, model.batteryRightCharging))
                if model.batteryCase >= 0 {
                    aboutRow("Case", batteryText(model.batteryCase, model.batteryCaseCharging))
                }
            } else if model.batteryLevel >= 0 {
                aboutRow("Battery", "\(model.batteryLevel)%\(model.batteryCharging ? " (charging)" : "")")
            }
            if !model.codec.isEmpty { aboutRow("Codec", model.codec) }
            if !model.firmware.isEmpty { aboutRow("Firmware", model.firmware) }
            if !model.protocolVersion.isEmpty { aboutRow("Protocol", model.protocolVersion) }
            if !model.deviceMac.isEmpty { aboutRow("Bluetooth", model.deviceMac) }
            sectionLabel("Appearance")
                .padding(.top, 12)
                .padding(.bottom, 8)
            HStack(spacing: 6) {
                ForEach(AppTheme.allCases) { option in
                    themeOption(option)
                }
            }

            sectionLabel("Headphone Finish")
                .padding(.top, 12)
                .padding(.bottom, 6)
            let resolvedModel = SonyHeadphoneModel.resolve(from: model.deviceName)
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 118), spacing: 6)], alignment: .leading, spacing: 6) {
                ForEach(HeadphoneColorway.availableColors(for: model.deviceName)) { color in
                    let selected = colorManager.selectedColor(for: model.deviceName) == color
                    Button(action: {
                        colorManager.setColor(color, for: model.deviceName)
                    }) {
                        HStack(spacing: 5) {
                            Circle()
                                .fill(color.swatchColor(for: resolvedModel))
                                .frame(width: 10, height: 10)
                                .overlay(Circle().strokeBorder(Color.white.opacity(0.22), lineWidth: 0.5))
                            Text(color.displayName(for: resolvedModel))
                                .font(.system(size: 10.5, weight: selected ? .semibold : .regular))
                                .foregroundColor(selected ? palette.primary : palette.secondary)
                                .lineLimit(1)
                            Spacer(minLength: 0)
                        }
                        .padding(.horizontal, 7)
                        .padding(.vertical, 5)
                        .background(selected ? palette.accent.opacity(0.18) : Color(white: 1.0, opacity: 0.05))
                        .clipShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
                    }
                    .buttonStyle(PlainButtonStyle())
                }
            }
            Divider().background(palette.cardStroke).padding(.vertical, 10)
            HStack {
                Text("Version \(AppUpdateChecker.currentVersion)")
                    .font(.system(size: 11))
                    .foregroundColor(palette.secondary)
                Spacer()
                updateControl
            }
            .padding(.bottom, 8)
            HStack(spacing: 8) {
                if let appIcon = NSApp.applicationIconImage {
                    Image(nsImage: appIcon)
                        .resizable()
                        .interpolation(.high)
                        .frame(width: 20, height: 20)
                }
                Text("Sony Hub · not affiliated with Sony")
                    .font(.system(size: 10))
                    .foregroundColor(palette.secondary.opacity(0.7))
            }
        }
        .padding(18)
        .frame(width: 290)
        .background(palette.card)
    }

    @ViewBuilder
    private var updateControl: some View {
        switch updater.status {
        case .idle:
            Button("Check for updates") { updater.checkForUpdates() }
                .buttonStyle(PlainButtonStyle())
                .font(.system(size: 11, weight: .medium))
                .foregroundColor(palette.accentText)
        case .checking:
            Text("Checking…")
                .font(.system(size: 11))
                .foregroundColor(palette.secondary)
        case .upToDate:
            Text("Up to date")
                .font(.system(size: 11, weight: .medium))
                .foregroundColor(palette.secondary)
        case .available(let version, let url):
            Button("Update v\(version) ↗") { NSWorkspace.shared.open(url) }
                .buttonStyle(PlainButtonStyle())
                .font(.system(size: 11, weight: .semibold))
                .foregroundColor(palette.accentText)
        case .failed:
            Button("Retry check") { updater.checkForUpdates() }
                .buttonStyle(PlainButtonStyle())
                .font(.system(size: 11, weight: .medium))
                .foregroundColor(palette.secondary)
        }
    }

    private func themeOption(_ option: AppTheme) -> some View {
        let selected = option == theme
        return Button(action: { theme = option }) {
            VStack(spacing: 5) {
                ThemeSwatch(theme: option)
                Text(option.displayName)
                    .font(.system(size: 10.5, weight: .medium))
                    .foregroundColor(selected ? palette.primary : palette.secondary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
            }
            .padding(5)
            .overlay(RoundedRectangle(cornerRadius: 10, style: .continuous)
                .strokeBorder(selected ? palette.accent : .clear, lineWidth: 2))
            .contentShape(Rectangle())
        }
        .buttonStyle(PlainButtonStyle())
    }

    private func batteryText(_ level: Int, _ charging: Bool) -> String {
        guard level >= 0 else { return "—" }
        return "\(level)%\(charging ? " (charging)" : "")"
    }

    private func aboutRow(_ label: String, _ value: String) -> some View {
        HStack {
            Text(label).font(.system(size: 12)).foregroundColor(palette.secondary)
            Spacer()
            Text(value).font(.system(size: 12, weight: .medium)).foregroundColor(palette.primary)
        }
        .padding(.vertical, 3)
    }
}

// MARK: - Shared with the menu-bar panel

struct CustomEQProfile: Identifiable, Codable, Equatable {
    var id: UUID = UUID()
    var name: String
    var bands: [Int] // 10 values in 0...12
    var isBuiltIn: Bool = false
    var clearBass: Int? = 0
}

final class EQPresetManager: ObservableObject {
    static let shared = EQPresetManager()

    @Published var profiles: [CustomEQProfile] = []
    @Published var activeProfileName: String = ""

    static let defaultXM6Profiles: [CustomEQProfile] = [
        CustomEQProfile(name: "Flat", bands: [6, 6, 6, 6, 6, 6, 6, 6, 6, 6], isBuiltIn: true, clearBass: 0),
        CustomEQProfile(name: "Cinema", bands: [10, 9, 8, 6, 6, 7, 8, 8, 7, 7], isBuiltIn: true, clearBass: 4),
        CustomEQProfile(name: "BGM Focus", bands: [6, 6, 7, 7, 6, 6, 5, 5, 4, 3], isBuiltIn: true, clearBass: 0),
        CustomEQProfile(name: "Concert Hall", bands: [7, 7, 8, 6, 6, 6, 7, 8, 9, 8], isBuiltIn: true, clearBass: 3),
        CustomEQProfile(name: "Voice & Speech", bands: [3, 4, 5, 6, 8, 9, 9, 8, 6, 5], isBuiltIn: true, clearBass: -2),
        CustomEQProfile(name: "Bass Boost", bands: [10, 9, 8, 7, 6, 6, 6, 7, 7, 7], isBuiltIn: true, clearBass: 6),
        CustomEQProfile(name: "Excited", bands: [9, 8, 7, 6, 5, 5, 6, 8, 9, 10], isBuiltIn: true, clearBass: 4),
        CustomEQProfile(name: "Vocal", bands: [4, 5, 5, 6, 8, 9, 8, 7, 6, 5], isBuiltIn: true, clearBass: -1),
        CustomEQProfile(name: "Treble", bands: [5, 5, 6, 6, 6, 7, 8, 9, 10, 10], isBuiltIn: true, clearBass: -2),
        CustomEQProfile(name: "Warm", bands: [8, 8, 7, 6, 6, 6, 5, 5, 4, 4], isBuiltIn: true, clearBass: 2),
    ]

    private let storageKey = "XM6Hub_CustomEQProfiles"

    init() {
        loadProfiles()
    }

    func loadProfiles() {
        if let data = UserDefaults.standard.data(forKey: storageKey),
           let saved = try? JSONDecoder().decode([CustomEQProfile].self, from: data),
           !saved.isEmpty {
            var merged = saved
            for def in Self.defaultXM6Profiles {
                if !merged.contains(where: { $0.name.lowercased() == def.name.lowercased() }) {
                    merged.append(def)
                }
            }
            profiles = merged
        } else {
            profiles = Self.defaultXM6Profiles
            saveProfiles()
        }
    }

    func saveProfiles() {
        if let data = try? JSONEncoder().encode(profiles) {
            UserDefaults.standard.set(data, forKey: storageKey)
        }
    }

    func saveCurrentAsProfile(name: String, bands: [Int], clearBass: Int = 0) {
        let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        if let index = profiles.firstIndex(where: { $0.name.lowercased() == trimmed.lowercased() }) {
            profiles[index].bands = bands
            profiles[index].clearBass = clearBass
        } else {
            profiles.append(CustomEQProfile(name: trimmed, bands: bands, isBuiltIn: false, clearBass: clearBass))
        }
        activeProfileName = trimmed
        saveProfiles()
    }

    func deleteProfile(id: UUID) {
        profiles.removeAll { $0.id == id && !$0.isBuiltIn }
        saveProfiles()
    }

    func applyProfile(_ profile: CustomEQProfile, to model: HeadphonesModel) {
        activeProfileName = profile.name
        model.eqPreset = 0xA0
        model.eqBands = profile.bands
        model.clearBass = profile.clearBass ?? 0
        model.applyCustomEq()
    }
}

final class LaunchAtLoginManager: ObservableObject {
    static let shared = LaunchAtLoginManager()

    @Published var isEnabled: Bool = false

    init() {
        refresh()
    }

    func refresh() {
        if #available(macOS 13.0, *) {
            isEnabled = SMAppService.mainApp.status == .enabled
        } else {
            isEnabled = UserDefaults.standard.bool(forKey: "XM6Hub_LaunchAtLoginFallback")
        }
    }

    func setEnabled(_ enable: Bool) {
        if #available(macOS 13.0, *) {
            do {
                if enable {
                    if SMAppService.mainApp.status != .enabled {
                        try SMAppService.mainApp.register()
                    }
                } else {
                    if SMAppService.mainApp.status == .enabled {
                        try SMAppService.mainApp.unregister()
                    }
                }
            } catch {
                NSLog("SMAppService registration failed: %@", error.localizedDescription)
            }
            isEnabled = SMAppService.mainApp.status == .enabled
        } else {
            UserDefaults.standard.set(enable, forKey: "XM6Hub_LaunchAtLoginFallback")
            isEnabled = enable
        }
    }
}

struct SavePresetSheet: View {
    @Binding var isPresented: Bool
    @Binding var presetName: String
    let palette: Palette
    let onSave: (String) -> Void

    var body: some View {
        VStack(spacing: 16) {
            Text("Save 10-Band EQ Preset")
                .font(.system(size: 14, weight: .bold))
                .foregroundColor(palette.primary)

            TextField("Preset Name (e.g. Bass Punch, Jazz)", text: $presetName)
                .textFieldStyle(RoundedBorderTextFieldStyle())
                .frame(width: 240)

            HStack(spacing: 12) {
                Button("Cancel") { isPresented = false }
                Button("Save") {
                    onSave(presetName)
                    isPresented = false
                }
                .disabled(presetName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
            }
        }
        .padding(20)
        .frame(width: 280)
        .background(palette.card)
    }
}

enum EQPresets {
    static let fiveBand: [(String, Int)] = [
        ("Off", 0x00), ("Bright", 0x10), ("Excited", 0x11),
        ("Mellow", 0x12), ("Relaxed", 0x13), ("Vocal", 0x14),
        ("Treble", 0x15), ("Bass", 0x16), ("Speech", 0x17),
        ("Manual", 0xA0)
    ]
    // WH-1000XM6: only Off and Custom have confirmed preset codes on the ten-band layout; its other preset
    // bytes (0x20, 0x30-0x33, 0xa1-0xa2) are unnamed, and the 5-band codes above don't apply to it.
    static let tenBand: [(String, Int)] = [("Off", 0x00), ("Custom", 0xA0)]

    static func list(tenBand: Bool) -> [(String, Int)] { tenBand ? Self.tenBand : fiveBand }
}

extension SHCAmbientMode {
    var displayName: String {
        switch self {
        case .noiseCanceling: return "Noise Canceling"
        case .ambientSound: return "Ambient"
        default: return "Off"
        }
    }
}

// The bundled product cutout matching the device name (e.g. "WH-CH720N" -> "wh-ch720n"), or a generic
// headphones glyph for models without one.
struct ProductImage: View {
    let deviceName: String
    let size: CGFloat

    @ObservedObject private var colorManager = HeadphoneColorwayManager.shared
    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    private var resolvedImageName: String? {
        HeadphoneColorwayManager.resolveImageName(
            for: deviceName,
            color: colorManager.selectedColor(for: deviceName)
        )
    }

    var body: some View {
        if let name = resolvedImageName, let image = NSImage(named: name) {
            Image(nsImage: image)
                .resizable()
                .aspectRatio(contentMode: .fit)
                .frame(width: size, height: size)
                .id("\(name)_\(colorManager.selectedColor(for: deviceName).rawValue)")
        } else {
            Image(systemName: "headphones")
                .font(.system(size: size * 0.48, weight: .thin))
                .foregroundColor(theme.palette(colorScheme).primary)
                .frame(width: size, height: size)
        }
    }
}

// Battery, codec and (optionally) the current mode as capsule chips.
struct DualBatteryBar: View {
    @ObservedObject var model: HeadphonesModel

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    private var palette: Palette { theme.palette(colorScheme) }

    var body: some View {
        HStack(spacing: 6) {
            batteryCell("L", level: model.batteryLeft, charging: model.batteryLeftCharging)
            batteryCell("R", level: model.batteryRight, charging: model.batteryRightCharging)
            if model.batteryCase >= 0 {
                batteryCell("Case", level: model.batteryCase, charging: model.batteryCaseCharging)
            }
        }
        .frame(maxWidth: .infinity)
    }

    private func batteryCell(_ label: String, level: Int, charging: Bool) -> some View {
        let reporting = level >= 0
        let tint: Color = !reporting
            ? palette.secondary.opacity(0.45)
            : (level <= 20 && !charging ? palette.danger : palette.accent)
        let titleText = theme.isSignature ? label.uppercased() : label

        return HStack(spacing: 4) {
            Image(systemName: !reporting ? "battery.0" : (charging ? "bolt.fill" : batterySymbol(level)))
                .font(.system(size: 10.5, weight: .semibold))
                .foregroundColor(tint)
            Text(titleText)
                .font(.system(size: theme.isSignature ? 10 : 11, weight: .medium))
                .foregroundColor(palette.secondary)
            Text(reporting ? "\(level)%" : "--")
                .font(.system(size: theme.isSignature ? 10.5 : 11, weight: .semibold, design: theme.isSignature ? .monospaced : .rounded))
                .foregroundColor(reporting ? palette.primary : palette.secondary.opacity(0.6))
        }
        .lineLimit(1)
        .fixedSize(horizontal: true, vertical: false)
        .frame(maxWidth: .infinity)
        .padding(.vertical, 5)
        .padding(.horizontal, 6)
        .background(palette.raised, in: RoundedRectangle(cornerRadius: theme.isSignature ? 99 : 8, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: theme.isSignature ? 99 : 8, style: .continuous)
                .strokeBorder(palette.cardStroke, lineWidth: 1)
        )
    }
}

private func batterySymbol(_ level: Int) -> String {
    switch level {
    case ...15: return "battery.0"
    case ...50: return "battery.25"
    default: return "battery.100"
    }
}

struct StatusChips: View {
    @ObservedObject var model: HeadphonesModel
    var showsBattery = true
    var showsMode = true
    var alignment: HorizontalAlignment = .center

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    private var palette: Palette { theme.palette(colorScheme) }

    private func modeIcon(_ mode: SHCAmbientMode) -> String {
        switch mode {
        case .noiseCanceling: return "waveform.badge.minus"
        case .ambientSound: return "ear"
        default: return "power"
        }
    }

    var body: some View {
        VStack(alignment: alignment, spacing: 6) {
            if showsBattery && model.hasDualBattery {
                DualBatteryBar(model: model)
            }
            HStack(spacing: 6) {
                if showsBattery && !model.hasDualBattery {
                    chip {
                        if model.batteryLevel >= 0 {
                            Image(systemName: model.batteryCharging ? "bolt.fill" : batterySymbol(model.batteryLevel))
                                .foregroundColor(model.batteryLevel <= 20 ? palette.danger : palette.accent)
                            chipText("\(model.batteryLevel)%")
                        } else {
                            Circle().fill(palette.accent).frame(width: 6, height: 6)
                            chipText("Connected")
                        }
                    }
                }
                if !model.codec.isEmpty {
                    chip {
                        if model.codec.uppercased().contains("LDAC") {
                            HStack(spacing: 3) {
                                Text("HI-RES")
                                    .font(.system(size: 7.5, weight: .black))
                                    .padding(.horizontal, 3)
                                    .padding(.vertical, 1)
                                    .background(theme.isSignature ? Color(hex: 0xd4af37) : palette.accent, in: RoundedRectangle(cornerRadius: 2))
                                    .foregroundColor(.black)
                                chipText("LDAC")
                            }
                        } else {
                            chipText(model.codec)
                        }
                    }
                }
                if showsMode {
                    chip {
                        HStack(spacing: 4) {
                            Image(systemName: modeIcon(model.mode))
                                .font(.system(size: 9.5, weight: .semibold))
                                .foregroundColor(palette.accent)
                            chipText(model.mode.displayName)
                        }
                    }
                }
            }
        }
    }

    private func chip<Content: View>(@ViewBuilder _ content: () -> Content) -> some View {
        HStack(spacing: 4, content: content)
            .font(.system(size: theme.isSignature ? 10 : 11, weight: .semibold))
            .foregroundColor(palette.secondary)
            .lineLimit(1)
            .fixedSize(horizontal: true, vertical: false)
            .padding(.horizontal, 9)
            .padding(.vertical, 4)
            .background(palette.raised, in: Capsule())
            .overlay(Capsule().strokeBorder(palette.cardStroke, lineWidth: 1))
    }

    private func chipText(_ text: String) -> Text {
        Text(theme.isSignature ? text.uppercased() : text).tracking(theme.isSignature ? 0.8 : 0)
    }
}

// Noise Canceling / Ambient / Off: segments in a recessed track, or separate pills in Sony Signature.
struct AmbientModeControl: View {
    @ObservedObject var model: HeadphonesModel

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.accessibilityReduceMotion) private var reduceMotion
    @Namespace private var modeNamespace

    private var palette: Palette { theme.palette(colorScheme) }

    private func modeIcon(_ mode: SHCAmbientMode) -> String {
        switch mode {
        case .noiseCanceling: return "waveform.badge.minus"
        case .ambientSound: return "ear"
        default: return "power"
        }
    }

    var body: some View {
        let track = RoundedRectangle(cornerRadius: 11, style: .continuous)
        HStack(spacing: theme.isSignature ? 6 : 0) {
            modeButton(.noiseCanceling)
            modeButton(.ambientSound)
            modeButton(.off)
        }
        .padding(theme.isSignature ? 0 : 3)
        .background(palette.track, in: track)
        .overlay(track.strokeBorder(theme.isSignature ? .clear : palette.cardStroke, lineWidth: 1))
    }

    private func modeButton(_ mode: SHCAmbientMode) -> some View {
        let selected = model.mode == mode
        return Button(action: {
            if reduceMotion {
                model.setMode(mode)
            } else {
                withAnimation(.spring(response: 0.28, dampingFraction: 0.78)) {
                    model.setMode(mode)
                }
            }
        }) {
            ZStack {
                if selected {
                    if theme.isSignature {
                        Capsule()
                            .fill(palette.selectedFill)
                            .overlay(Capsule().strokeBorder(palette.selectedStroke, lineWidth: 1))
                            .matchedGeometryEffect(id: "activeAmbientMode", in: modeNamespace)
                    } else {
                        RoundedRectangle(cornerRadius: 8, style: .continuous)
                            .fill(palette.selectedFill)
                            .overlay(
                                RoundedRectangle(cornerRadius: 8, style: .continuous)
                                    .strokeBorder(palette.selectedStroke, lineWidth: 1)
                            )
                            .shadow(color: palette.selectedShadow, radius: 8)
                            .matchedGeometryEffect(id: "activeAmbientMode", in: modeNamespace)
                    }
                } else if theme.isSignature {
                    Capsule()
                        .strokeBorder(palette.cardStroke, lineWidth: 1)
                }

                HStack(spacing: 4) {
                    Image(systemName: modeIcon(mode))
                        .font(.system(size: 10.5, weight: .semibold))
                    Text(mode.displayName)
                        .font(.system(size: 11, weight: .semibold))
                        .lineLimit(1)
                        .minimumScaleFactor(0.72)
                        .allowsTightening(true)
                }
                .foregroundColor(selected ? palette.selectedText : palette.secondary)
                .padding(.horizontal, 5)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 8)
            }
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(mode.displayName)
        .accessibilityAddTraits(selected ? [.isSelected] : [])
    }
}

struct AmbientLevelSlider: View {
    @ObservedObject var model: HeadphonesModel

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    var body: some View {
        let palette = theme.palette(colorScheme)
        StudioSlider(
            value: Binding(
                get: { Double(model.ambientLevel) },
                set: { model.setLevel(Int($0.rounded())) }
            ),
            range: 1...Double(model.maxAmbientLevel),
            step: 1,
            accentColor: palette.accent,
            palette: palette,
            showsTicks: true,
            totalTicks: model.maxAmbientLevel
        )
        .accessibilityLabel("Ambient Sound Level")
        .accessibilityValue("\(model.ambientLevel) of \(model.maxAmbientLevel)")
    }
}

struct FocusOnVoiceSwitch: View {
    @ObservedObject var model: HeadphonesModel

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    var body: some View {
        SwitchRow("Focus on Voice", isOn: Binding(
            get: { model.focusOnVoice },
            set: { model.setFocusOnVoice($0) }
        )) {
            Text("Focus on Voice")
                .font(.system(size: 13, weight: .medium))
                .foregroundColor(theme.palette(colorScheme).primary)
        }
    }
}

struct ListeningModeControl: View {
    @ObservedObject var model: HeadphonesModel

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    private var palette: Palette { theme.palette(colorScheme) }

    var body: some View {
        VStack(spacing: 6) {
            ForEach(model.availableListeningModes) { mode in
                modeRow(mode)
                if mode == .bgm && model.listeningMode == .bgm && model.hasBgm {
                    roomSizeRow
                }
            }
        }
    }

    private var roomSizeRow: some View {
        HStack(spacing: 6) {
            ForEach(BGMRoomSize.allCases) { room in
                let isSelected = model.bgmRoomSize == room
                Button(action: { model.setBgmRoomSize(room) }) {
                    Text(room.label)
                        .font(.system(size: 11, weight: isSelected ? .semibold : .medium))
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 6)
                        .selectable(isSelected, filledWhenIdle: true)
                }
                .buttonStyle(PlainButtonStyle())
                .accessibilityLabel("Background Music room size \(room.label)")
            }
        }
        .padding(.leading, 12)
        .padding(.top, 2)
    }

    private func modeRow(_ mode: ListeningMode) -> some View {
        let isSelected = model.listeningMode == mode
        return Button(action: {
            if reduceMotion {
                model.setListeningMode(mode)
            } else {
                withAnimation(.spring(response: 0.28, dampingFraction: 0.82)) {
                    model.setListeningMode(mode)
                }
            }
        }) {
            HStack(spacing: 12) {
                Image(systemName: mode.icon)
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundColor(isSelected ? palette.accentText : palette.secondary)
                    .frame(width: 28, height: 28)
                    .background(
                        RoundedRectangle(cornerRadius: 7, style: .continuous)
                            .fill(isSelected ? AnyShapeStyle(palette.accent.opacity(0.18)) : palette.raised)
                    )
                    .overlay(
                        RoundedRectangle(cornerRadius: 7, style: .continuous)
                            .strokeBorder(isSelected ? palette.accent.opacity(0.4) : palette.cardStroke.opacity(0.5), lineWidth: 1)
                    )

                VStack(alignment: .leading, spacing: 2) {
                    Text(mode.rawValue)
                        .font(.system(size: 12.5, weight: isSelected ? .bold : .medium))
                        .foregroundColor(isSelected ? palette.primary : palette.primary.opacity(0.85))
                    Text(mode.subtitle)
                        .font(.system(size: 10.5))
                        .foregroundColor(palette.secondary)
                        .lineLimit(1)
                }

                Spacer()

                if isSelected {
                    Circle()
                        .fill(palette.accent)
                        .frame(width: 5, height: 5)
                }
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 8)
            .background(
                RoundedRectangle(cornerRadius: 8, style: .continuous)
                    .fill(isSelected ? palette.raised : AnyShapeStyle(Color.clear))
            )
            .overlay(
                RoundedRectangle(cornerRadius: 8, style: .continuous)
                    .strokeBorder(isSelected ? Color.white.opacity(0.12) : palette.cardStroke.opacity(0.4), lineWidth: 1)
            )
        }
        .buttonStyle(PlainButtonStyle())
        .accessibilityLabel("\(mode.rawValue) listening mode, \(mode.subtitle)")
    }
}

struct ConnectButton: View {
    @ObservedObject var model: HeadphonesModel

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    var body: some View {
        let palette = theme.palette(colorScheme)
        let isPhoneControl = model.errorMessage?.contains("Sound Connect") == true
        // Activate first: from the menu-bar panel the app isn't frontmost, and the device picker the
        // connect shows would open behind other apps.
        Button(action: { NSApp.activate(ignoringOtherApps: true); model.connect() }) {
            Text(model.connecting ? "Connecting…" : (isPhoneControl ? "Reconnect to Mac" : "Connect headphones"))
                .font(.system(size: 14, weight: .semibold))
                .foregroundColor(palette.onAccent)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 12)
                .background(palette.accent)
                .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
        }
        .buttonStyle(PlainButtonStyle())
        .disabled(model.connecting)
    }
}

struct BluetoothHelpLinks: View {
    var errorMessage: String?

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    var body: some View {
        let palette = theme.palette(colorScheme)
        let showPrivacy = Self.looksLikePermissionIssue(errorMessage)
        HStack(spacing: 12) {
            Button(action: SystemSettingsLinks.openBluetoothSettings) {
                Label("Bluetooth Settings", systemImage: "gearshape")
                    .font(.system(size: 11, weight: .medium))
                    .foregroundColor(palette.secondary)
            }
            if showPrivacy {
                Button(action: SystemSettingsLinks.openBluetoothPrivacy) {
                    Label("Bluetooth Privacy", systemImage: "hand.raised")
                        .font(.system(size: 11, weight: .medium))
                        .foregroundColor(palette.accentText)
                }
            }
        }
        .buttonStyle(PlainButtonStyle())
    }

    static func looksLikePermissionIssue(_ error: String?) -> Bool {
        guard let lower = error?.lowercased() else { return false }
        return lower.contains("permission") || lower.contains("denied") || lower.contains("privacy") || lower.contains("not authorized")
    }
}

struct DisconnectedSetupCard: View {
    var errorMessage: String?

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    private static let tips: [(String, String)] = [
        ("dot.radiowaves.left.and.right", "Pair headphones in macOS Bluetooth Settings first."),
        ("iphone.slash", "Close Sony Sound Connect on your phone if busy."),
        ("keyboard", "Cycle ANC anytime with Control-Option-Command-A.")
    ]

    var body: some View {
        let palette = theme.palette(colorScheme)
        VStack(alignment: .leading, spacing: 10) {
            ForEach(Self.tips, id: \.1) { symbol, text in
                HStack(alignment: .top, spacing: 8) {
                    Image(systemName: symbol)
                        .font(.system(size: 11))
                        .foregroundColor(palette.accentText)
                        .frame(width: 14, alignment: .center)
                        .padding(.top, 1)
                    Text(text)
                        .font(.system(size: 11.5))
                        .foregroundColor(palette.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            Divider().background(palette.cardStroke)
            BluetoothHelpLinks(errorMessage: errorMessage)
        }
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(palette.card)
        .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 12, style: .continuous)
                .strokeBorder(palette.cardStroke, lineWidth: 1)
        )
    }
}

// Factory so the Obj-C++ ViewController can instantiate the SwiftUI hierarchy.
@objc final class HeadphonesUIFactory: NSObject {
    @objc static func makeViewController() -> NSViewController {
        return NSHostingController(rootView: ContentView())
    }
}
