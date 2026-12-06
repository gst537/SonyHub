//
//  QuickControlsView.swift
//  The menu-bar panel: the everyday controls without opening the window.
//

import SwiftUI

private struct QuickControlsHeightKey: PreferenceKey {
    static var defaultValue: CGFloat = 0
    static func reduce(value: inout CGFloat, nextValue: () -> CGFloat) {
        value = max(value, nextValue())
    }
}

private enum QuickExpandSection: Equatable {
    case listeningMode
    case bgmRoom
    case equalizer
}

struct QuickControlsView: View {
    let openWindow: () -> Void
    let quit: () -> Void
    var onPreferredHeightChange: ((CGFloat) -> Void)? = nil

    @ObservedObject private var model = HeadphonesModel.shared
    @ObservedObject private var eqManager = EQPresetManager.shared
    @State private var expandedSection: QuickExpandSection?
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
        .fixedSize(horizontal: false, vertical: true)
        .background(
            GeometryReader { geo in
                Color.clear.preference(key: QuickControlsHeightKey.self, value: geo.size.height)
            }
        )
        .onPreferenceChange(QuickControlsHeightKey.self) { height in
            if height > 0 {
                onPreferredHeightChange?(height)
            }
        }
        .background(palette.background)
        .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 12, style: .continuous)
                .strokeBorder(palette.cardStroke.opacity(0.9), lineWidth: 1)
        )
        .environment(\.appTheme, theme)
        .onChange(of: model.connected) { connected in
            if !connected { expandedSection = nil }
        }
        .onChange(of: model.listeningMode) { mode in
            if mode != .standard && expandedSection == .equalizer {
                expandedSection = nil
            }
            if mode != .bgm && expandedSection == .bgmRoom {
                expandedSection = nil
            }
        }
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
                dropdownTrigger(
                    title: model.listeningMode.rawValue,
                    isExpanded: expandedSection == .listeningMode,
                    minWidth: 120
                ) {
                    toggleSection(.listeningMode)
                }
            }
            if expandedSection == .listeningMode {
                inlineOptionGrid(
                    items: model.availableListeningModes.map { ($0.rawValue, $0 == model.listeningMode) },
                    columns: 2
                ) { index in
                    model.setListeningMode(model.availableListeningModes[index])
                    expandedSection = nil
                }
            }
            if model.listeningMode == .bgm && model.hasBgm {
                HStack {
                    Text("Room")
                        .font(.system(size: 11))
                        .foregroundColor(palette.secondary)
                    Spacer()
                    dropdownTrigger(
                        title: model.bgmRoomSize.label,
                        isExpanded: expandedSection == .bgmRoom,
                        minWidth: 120
                    ) {
                        toggleSection(.bgmRoom)
                    }
                }
                if expandedSection == .bgmRoom {
                    inlineOptionGrid(
                        items: BGMRoomSize.allCases.map { ($0.label, $0 == model.bgmRoomSize) },
                        columns: 3
                    ) { index in
                        model.setBgmRoomSize(BGMRoomSize.allCases[index])
                        expandedSection = nil
                    }
                }
            }
        }
    }

    private var equalizerRow: some View {
        let eqDisabled = model.listeningMode != .standard
        return VStack(alignment: .leading, spacing: 8) {
            HStack {
                VStack(alignment: .leading, spacing: 1) {
                    Text("Equalizer")
                        .font(.system(size: 13, weight: .medium))
                        .foregroundColor(palette.primary)
                    if eqDisabled {
                        Text("Disabled in \(model.listeningMode.rawValue)")
                            .font(.system(size: 10.5))
                            .foregroundColor(palette.secondary)
                    }
                }
                Spacer()
                dropdownTrigger(
                    title: currentEqualizerLabel,
                    isExpanded: expandedSection == .equalizer && !eqDisabled,
                    minWidth: 110
                ) {
                    toggleSection(.equalizer)
                }
                .disabled(eqDisabled)
            }
            .opacity(eqDisabled ? 0.5 : 1.0)

            if expandedSection == .equalizer && !eqDisabled {
                equalizerOptionsGrid
            }
        }
    }

    private var currentEqualizerLabel: String {
        if model.tenBandEqualizer {
            if model.eqPreset == 0x00 { return "Off" }
            if let match = eqManager.profiles.first(where: { $0.name == eqManager.activeProfileName }) {
                return match.name
            }
            return "Custom"
        }
        return EQPresets.fiveBand.first(where: { $0.1 == model.eqPreset })?.0 ?? "Manual"
    }

    @ViewBuilder
    private var equalizerOptionsGrid: some View {
        if model.tenBandEqualizer {
            let options: [(String, Bool, () -> Void)] =
                [("Off", model.eqPreset == 0x00, {
                    eqManager.activeProfileName = "Off"
                    model.setEqualizer(0x00)
                }),
                 ("Custom", model.eqPreset == 0xA0 && !eqManager.profiles.contains(where: { $0.name == eqManager.activeProfileName }), {
                    eqManager.activeProfileName = "Custom"
                    model.setEqualizer(0xA0)
                })]
                + eqManager.profiles.map { profile in
                    (profile.name, model.eqPreset == 0xA0 && eqManager.activeProfileName == profile.name, {
                        eqManager.applyProfile(profile, to: model)
                    })
                }
            ScrollView {
                inlineOptionGrid(
                    items: options.map { ($0.0, $0.1) },
                    columns: 2
                ) { index in
                    options[index].2()
                    expandedSection = nil
                }
            }
            .frame(maxHeight: options.count > 8 ? 148 : nil)
        } else {
            inlineOptionGrid(
                items: EQPresets.fiveBand.map { ($0.0, model.eqPreset == $0.1) },
                columns: 2
            ) { index in
                model.setEqualizer(EQPresets.fiveBand[index].1)
                expandedSection = nil
            }
        }
    }

    private func toggleSection(_ section: QuickExpandSection) {
        expandedSection = expandedSection == section ? nil : section
    }

    // Inline SwiftUI trigger & grid avoid NSMenu popups that fail in non-activating panels and Full Screen Spaces.
    @ViewBuilder
    private func dropdownTrigger(title: String, isExpanded: Bool, minWidth: CGFloat, action: @escaping () -> Void) -> some View {
        let label = HStack(spacing: 6) {
            Text(title)
                .font(.system(size: 12, weight: .medium))
                .foregroundColor(palette.primary)
                .lineLimit(1)
                .truncationMode(.tail)
            Spacer(minLength: 2)
            Image(systemName: isExpanded ? "chevron.up" : "chevron.down")
                .font(.system(size: 9.5, weight: .semibold))
                .foregroundColor(palette.secondary)
        }
        .padding(.horizontal, 9)
        .padding(.vertical, 5)
        .frame(minWidth: minWidth, maxWidth: 145, alignment: .leading)

        if theme.isSignature {
            Button(action: action) {
                label
                    .background(palette.raised, in: Capsule())
                    .overlay(Capsule().strokeBorder(isExpanded ? palette.accent : palette.cardStroke, lineWidth: 1))
                    .contentShape(Capsule())
            }
            .buttonStyle(PlainButtonStyle())
        } else {
            let shape = RoundedRectangle(cornerRadius: 7, style: .continuous)
            Button(action: action) {
                label
                    .background(palette.raised, in: shape)
                    .overlay(shape.strokeBorder(isExpanded ? palette.accent : palette.cardStroke, lineWidth: 1))
                    .contentShape(shape)
            }
            .buttonStyle(PlainButtonStyle())
        }
    }

    private func inlineOptionGrid(items: [(String, Bool)], columns: Int, onSelect: @escaping (Int) -> Void) -> some View {
        let gridColumns = Array(repeating: GridItem(.flexible(), spacing: 6), count: columns)
        return LazyVGrid(columns: gridColumns, spacing: 6) {
            ForEach(Array(items.enumerated()), id: \.offset) { index, item in
                Button(action: { onSelect(index) }) {
                    Text(item.0)
                        .font(.system(size: 11.5, weight: item.1 ? .semibold : .medium))
                        .lineLimit(1)
                        .truncationMode(.tail)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 6)
                        .frame(maxWidth: .infinity)
                        .selectable(item.1, filledWhenIdle: true)
                }
                .buttonStyle(PlainButtonStyle())
            }
        }
        .padding(.top, 2)
        .padding(.horizontal, 1)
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
