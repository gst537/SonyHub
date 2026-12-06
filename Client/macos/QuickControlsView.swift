//
//  QuickControlsView.swift
//  The menu-bar panel: the everyday controls without opening the window.
//

import SwiftUI

struct QuickControlsView: View {
    let openWindow: () -> Void
    let quit: () -> Void

    @ObservedObject private var model = HeadphonesModel.shared
    @AppStorage(AppTheme.storageKey) private var theme = AppTheme.refinedDark
    @Environment(\.colorScheme) private var colorScheme

    private var palette: Palette { theme.palette(colorScheme) }

    // 356pt gives full room for dual-battery + case cells and an untruncated "Noise Canceling" segment.
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            if model.connected {
                connectedContent
            } else {
                disconnectedContent
            }
            Divider().background(palette.cardStroke)
            footer
        }
        .padding(14)
        .frame(width: 356)
        .background(palette.background)
        .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 12, style: .continuous)
                .strokeBorder(palette.cardStroke.opacity(0.9), lineWidth: 1)
        )
        .environment(\.appTheme, theme)
        .animation(.spring(response: 0.32, dampingFraction: 0.82), value: model.mode)
    }

    private var disconnectedContent: some View {
        VStack(spacing: 12) {
            AcousticBridgeMark(
                primaryColor: palette.primary.opacity(0.85),
                secondaryColor: palette.secondary.opacity(0.65),
                accentColor: palette.accent
            )
            .frame(width: 36, height: 36)
            Text("No headphones connected")
                .font(.system(size: 13, weight: .medium))
                .foregroundColor(palette.secondary)
            errorText
            ConnectButton(model: model)
            BluetoothHelpLinks(errorMessage: model.errorMessage)
        }
        .frame(maxWidth: .infinity)
        .padding(.top, 6)
    }

    @ViewBuilder
    private var connectedContent: some View {
        HStack(spacing: 12) {
            ProductImage(deviceName: model.deviceName, size: 52)
            VStack(alignment: .leading, spacing: 5) {
                Text(model.deviceName)
                    .font(.system(size: 15, weight: .bold))
                    .foregroundColor(palette.primary)
                    .lineLimit(1)
                if model.hasDualBattery {
                    if !model.codec.isEmpty {
                        StatusChips(model: model, showsBattery: false, showsMode: false, alignment: .leading)
                    }
                } else {
                    StatusChips(model: model, showsMode: false, alignment: .leading)
                }
            }
            Spacer(minLength: 0)
        }

        if model.hasDualBattery {
            DualBatteryBar(model: model)
        }

        AmbientModeControl(model: model)

        if model.mode == .ambientSound {
            HStack(spacing: 10) {
                Text("Level")
                    .font(.system(size: 11, weight: .medium))
                    .foregroundColor(palette.secondary)
                AmbientLevelSlider(model: model)
                Text("\(model.ambientLevel)")
                    .font(.system(size: 12, weight: .semibold, design: theme.isSignature ? .monospaced : .rounded))
                    .foregroundColor(palette.accentText)
                    .frame(width: 22, alignment: .trailing)
            }
            .transition(.asymmetric(
                insertion: .opacity.combined(with: .move(edge: .top)),
                removal: .opacity
            ))
            if model.focusOnVoiceAvailable {
                FocusOnVoiceSwitch(model: model)
                    .transition(.opacity)
            }
        }

        if model.supportsListeningMode || model.supportsEqualizer || model.hasPlaybackPinState {
            VStack(alignment: .leading, spacing: 12) {
                if model.supportsListeningMode {
                    listeningModeRow
                }
                if model.supportsEqualizer {
                    if model.supportsListeningMode {
                        Divider().background(palette.cardStroke)
                    }
                    equalizerRow
                }
                if model.hasPlaybackPinState {
                    if model.supportsListeningMode || model.supportsEqualizer {
                        Divider().background(palette.cardStroke)
                    }
                    playbackRow
                }
            }
            .themedCard(compact: true)
        }

        errorText
    }

    private var listeningModeRow: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Image(systemName: model.listeningMode.icon)
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundColor(palette.accent)
                    .frame(width: 18)
                VStack(alignment: .leading, spacing: 1) {
                    Text("Listening Mode")
                        .font(.system(size: 11))
                        .foregroundColor(palette.secondary)
                    Text(model.listeningMode.rawValue)
                        .font(.system(size: 13, weight: .medium))
                        .foregroundColor(palette.primary)
                }
                Spacer()
                Picker("Listening Mode", selection: Binding(
                    get: { model.listeningMode },
                    set: { model.setListeningMode($0) }
                )) {
                    ForEach(model.availableListeningModes) { mode in
                        Text(mode.rawValue).tag(mode)
                    }
                }
                .pickerStyle(MenuPickerStyle())
                .labelsHidden()
                .frame(width: 140)
                .accentColor(palette.accent)
            }
            if model.listeningMode == .bgm && model.hasBgm {
                HStack {
                    Text("Room")
                        .font(.system(size: 11))
                        .foregroundColor(palette.secondary)
                    Spacer()
                    Picker("Room", selection: Binding(
                        get: { model.bgmRoomSize },
                        set: { model.setBgmRoomSize($0) }
                    )) {
                        ForEach(BGMRoomSize.allCases) { room in
                            Text(room.label).tag(room)
                        }
                    }
                    .pickerStyle(MenuPickerStyle())
                    .labelsHidden()
                    .frame(width: 140)
                    .accentColor(palette.accent)
                }
            }
        }
    }

    private var equalizerRow: some View {
        HStack {
            VStack(alignment: .leading, spacing: 1) {
                Text("Equalizer")
                    .font(.system(size: 13, weight: .medium))
                    .foregroundColor(palette.primary)
                if model.listeningMode != .standard {
                    Text("Disabled in \(model.listeningMode.rawValue)")
                        .font(.system(size: 10.5))
                        .foregroundColor(palette.secondary)
                }
            }
            Spacer()
            if model.tenBandEqualizer {
                Picker("Equalizer", selection: Binding(
                    get: {
                        if model.eqPreset == 0x00 { return "Off" }
                        if let match = EQPresetManager.shared.profiles.first(where: { $0.name == EQPresetManager.shared.activeProfileName }) {
                            return match.name
                        }
                        return "Custom"
                    },
                    set: { name in
                        if name == "Off" {
                            EQPresetManager.shared.activeProfileName = "Off"
                            model.setEqualizer(0x00)
                        } else if let profile = EQPresetManager.shared.profiles.first(where: { $0.name == name }) {
                            EQPresetManager.shared.applyProfile(profile, to: model)
                        } else if name == "Custom" {
                            EQPresetManager.shared.activeProfileName = "Custom"
                            model.setEqualizer(0xA0)
                        }
                    }
                )) {
                    Text("Off").tag("Off")
                    Text("Custom").tag("Custom")
                    Divider()
                    ForEach(EQPresetManager.shared.profiles) { profile in
                        Text(profile.name).tag(profile.name)
                    }
                }
                .pickerStyle(MenuPickerStyle())
                .labelsHidden()
                .frame(width: 130)
                .accentColor(palette.accent)
                .disabled(model.listeningMode != .standard)
            } else {
                Picker("Equalizer", selection: Binding(
                    get: { model.eqPreset },
                    set: { model.setEqualizer($0) }
                )) {
                    ForEach(EQPresets.fiveBand, id: \.1) { preset in
                        Text(preset.0).tag(preset.1)
                    }
                }
                .pickerStyle(MenuPickerStyle())
                .labelsHidden()
                .frame(width: 120)
                .accentColor(palette.accent)
                .disabled(model.listeningMode != .standard)
            }
        }
        .opacity(model.listeningMode == .standard ? 1.0 : 0.5)
    }

    private var playbackRow: some View {
        let canPin = model.thisMac != nil && !model.playbackPinnedToThisMac
        return VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 10) {
                Image(systemName: "speaker.wave.2.fill")
                    .font(.system(size: 12))
                    .foregroundColor(palette.accent)
                    .frame(width: 18)
                VStack(alignment: .leading, spacing: 2) {
                    Text(model.playbackPinned ? "Playback fixed to" : "Playing on")
                        .font(.system(size: 11))
                        .foregroundColor(palette.secondary)
                    Text(model.playbackDevice.map { $0.name.isEmpty ? $0.address : $0.name } ?? "No playback device")
                        .font(.system(size: 13, weight: .medium))
                        .foregroundColor(palette.primary)
                        .lineLimit(1)
                }
            }
            if canPin || model.playbackPinned {
                HStack(spacing: 8) {
                    if canPin {
                        CapsuleButton("Pin to this Mac", action: model.pinPlaybackToThisMac)
                            .accessibilityLabel("Pin audio playback to this Mac")
                    }
                    if model.playbackPinned {
                        CapsuleButton("Unfix") { model.setPlaybackPinned(false) }
                            .accessibilityLabel("Unfix playback from this Mac")
                    }
                }
                .disabled(model.multipointBusy)
            }
        }
    }

    @ViewBuilder
    private var errorText: some View {
        if let error = model.errorMessage {
            Text(error)
                .font(.system(size: 11))
                .foregroundColor(palette.danger)
                .multilineTextAlignment(.center)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: .infinity)
        }
    }

    private var footer: some View {
        HStack {
            Button(action: openWindow) {
                Text("Open Sony Hub")
                    .font(.system(size: 12, weight: .medium))
                    .foregroundColor(palette.accentText)
            }
            .accessibilityLabel("Open full Sony Hub window")
            Spacer()
            Button(action: quit) {
                Text("Quit")
                    .font(.system(size: 12, weight: .medium))
                    .foregroundColor(palette.secondary)
            }
            .accessibilityLabel("Quit Sony Hub")
        }
        .buttonStyle(PlainButtonStyle())
    }
}
