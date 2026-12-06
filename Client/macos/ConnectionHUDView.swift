//
//  ConnectionHUDView.swift
//  Dynamic Notch / Top-Center Island Connection HUD for Sony Headphones.
//

import SwiftUI
import AppKit

struct ConnectionHUDView: View {
    @ObservedObject var model: HeadphonesModel = .shared
    @AppStorage(AppTheme.storageKey) private var theme = AppTheme.refinedDark
    @Environment(\.colorScheme) private var colorScheme
    @State private var isHovered = false

    var onHoverChanged: ((Bool) -> Void)?
    var onDismiss: (() -> Void)?
    var onOpenWindow: (() -> Void)?

    private var palette: Palette { theme.palette(colorScheme) }

    var body: some View {
        VStack(spacing: 0) {
            ZStack {
                if isHovered {
                    expandedContent
                } else {
                    compactContent
                }
            }
            .padding(.horizontal, isHovered ? 14 : 12)
            .padding(.vertical, isHovered ? 12 : 8)
            .frame(width: isHovered ? 340 : 270)
            .background(
                RoundedRectangle(cornerRadius: isHovered ? 18 : 22, style: .continuous)
                    .fill(theme.isSignature ? palette.card : AnyShapeStyle(.ultraThinMaterial))
            )
            .overlay(
                RoundedRectangle(cornerRadius: isHovered ? 18 : 22, style: .continuous)
                    .strokeBorder(palette.cardStroke.opacity(0.8), lineWidth: 1)
            )
            .shadow(color: Color.black.opacity(0.35), radius: 14, x: 0, y: 6)

            Spacer(minLength: 0)
        }
        .frame(width: 360, height: 140, alignment: .top)
        .onHover { hovering in
            withAnimation(.spring(response: 0.32, dampingFraction: 0.8)) {
                isHovered = hovering
            }
            onHoverChanged?(hovering)
        }
        .environment(\.appTheme, theme)
        .animation(.spring(response: 0.32, dampingFraction: 0.8), value: isHovered)
    }

    // MARK: - Compact State

    private var compactContent: some View {
        HStack(spacing: 10) {
            ProductImage(deviceName: model.deviceName, size: 28)
                .frame(width: 28, height: 28)

            VStack(alignment: .leading, spacing: 1) {
                Text(model.deviceName.isEmpty ? "WH-1000XM6" : model.deviceName)
                    .font(.system(size: 12, weight: .bold))
                    .foregroundColor(palette.primary)
                    .lineLimit(1)

                HStack(spacing: 4) {
                    Circle()
                        .fill(Color(hex: 0x4cc38a))
                        .frame(width: 5, height: 5)
                    Text("Connected")
                        .font(.system(size: 10, weight: .medium))
                        .foregroundColor(palette.secondary)
                }
            }

            Spacer()

            if model.batteryLevel >= 0 {
                HStack(spacing: 4) {
                    Image(systemName: model.batteryCharging ? "bolt.fill" : batterySymbol(level: model.batteryLevel))
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(model.batteryCharging ? palette.accent : (model.batteryLevel <= 20 ? palette.danger : palette.accentText))
                    Text("\(model.batteryLevel)%")
                        .font(.system(size: 11, weight: .semibold, design: .monospaced))
                        .foregroundColor(palette.primary)
                }
                .padding(.horizontal, 7)
                .padding(.vertical, 3.5)
                .background(palette.raised, in: RoundedRectangle(cornerRadius: 6, style: .continuous))
                .overlay(RoundedRectangle(cornerRadius: 6, style: .continuous).strokeBorder(palette.cardStroke, lineWidth: 1))
            }
        }
    }

    // MARK: - Expanded State

    private var expandedContent: some View {
        VStack(alignment: .leading, spacing: 10) {
            // Header
            HStack(spacing: 10) {
                ProductImage(deviceName: model.deviceName, size: 36)
                    .frame(width: 36, height: 36)

                VStack(alignment: .leading, spacing: 2) {
                    Text(model.deviceName.isEmpty ? "WH-1000XM6" : model.deviceName)
                        .font(.system(size: 13, weight: .bold))
                        .foregroundColor(palette.primary)
                        .lineLimit(1)

                    HStack(spacing: 5) {
                        Circle()
                            .fill(Color.green)
                            .frame(width: 5, height: 5)
                        Text("Connected")
                            .font(.system(size: 10, weight: .medium))
                            .foregroundColor(palette.secondary)

                        if model.hasDualBattery {
                            Text("•")
                                .font(.system(size: 9))
                                .foregroundColor(palette.secondary)
                            Text(dualBatterySummary)
                                .font(.system(size: 10, weight: .semibold, design: .rounded))
                                .foregroundColor(palette.primary)
                                .lineLimit(1)
                        } else if model.batteryLevel >= 0 {
                            Text("•")
                                .font(.system(size: 9))
                                .foregroundColor(palette.secondary)
                            Image(systemName: model.batteryCharging ? "bolt.fill" : batterySymbol(level: model.batteryLevel))
                                .font(.system(size: 9, weight: .semibold))
                                .foregroundColor(model.batteryCharging ? palette.accent : palette.accentText)
                            Text("\(model.batteryLevel)%")
                                .font(.system(size: 10.5, weight: .semibold, design: .rounded))
                                .foregroundColor(palette.primary)
                        }
                    }
                }

                Spacer()

                Button(action: { onDismiss?() }) {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 14))
                        .foregroundColor(palette.secondary.opacity(0.8))
                }
                .buttonStyle(PlainButtonStyle())
                .accessibilityLabel("Dismiss connection banner")
            }

            Divider().background(palette.cardStroke)

            // ANC Quick Modes
            HStack(spacing: 6) {
                ancButton(title: "Noise Canceling", icon: "waveform.badge.minus", mode: .noiseCanceling)
                ancButton(title: "Ambient", icon: "ear", mode: .ambientSound)
                ancButton(title: "Off", icon: "power", mode: .off)
            }

            // Footer info & Open Hub
            HStack {
                if model.supportsListeningMode {
                    HStack(spacing: 4) {
                        Image(systemName: model.listeningMode.icon)
                            .font(.system(size: 10, weight: .semibold))
                            .foregroundColor(palette.accent)
                        Text(model.listeningMode.rawValue)
                            .font(.system(size: 10.5, weight: .medium))
                            .foregroundColor(palette.secondary)
                    }
                } else if !model.codec.isEmpty {
                    Text(model.codec)
                        .font(.system(size: 10.5, weight: .medium, design: .monospaced))
                        .foregroundColor(palette.secondary)
                }

                Spacer()

                Button(action: { onDismiss?(); onOpenWindow?() }) {
                    HStack(spacing: 3) {
                        Text("Open Sony Hub")
                        Image(systemName: "arrow.up.right")
                    }
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundColor(palette.accentText)
                }
                .buttonStyle(PlainButtonStyle())
            }
        }
    }

    private func ancButton(title: String, icon: String, mode: SHCAmbientMode) -> some View {
        let isSelected = model.mode == mode
        return Button(action: {
            withAnimation(.spring(response: 0.28, dampingFraction: 0.82)) {
                model.setMode(mode)
            }
        }) {
            HStack(spacing: 4) {
                Image(systemName: icon)
                    .font(.system(size: 10, weight: .semibold))
                Text(title)
                    .font(.system(size: 10.5, weight: .semibold))
                    .lineLimit(1)
                    .minimumScaleFactor(0.75)
                    .allowsTightening(true)
            }
            .foregroundColor(isSelected ? palette.selectedText : palette.secondary)
            .padding(.vertical, 6)
            .padding(.horizontal, 5)
            .frame(maxWidth: .infinity)
            .background(
                RoundedRectangle(cornerRadius: 7, style: .continuous)
                    .fill(isSelected ? palette.selectedFill : palette.track)
            )
            .overlay(
                RoundedRectangle(cornerRadius: 7, style: .continuous)
                    .strokeBorder(isSelected ? palette.selectedStroke : palette.cardStroke.opacity(0.4), lineWidth: 1)
            )
        }
        .buttonStyle(PlainButtonStyle())
        .accessibilityLabel(title)
    }

    private var dualBatterySummary: String {
        let left = model.batteryLeft >= 0 ? "L \(model.batteryLeft)%" : "L --"
        let right = model.batteryRight >= 0 ? "R \(model.batteryRight)%" : "R --"
        if model.batteryCase >= 0 {
            return "\(left) · \(right) · Case \(model.batteryCase)%"
        }
        return "\(left) · \(right)"
    }

    private func batterySymbol(level: Int) -> String {
        switch level {
        case ...10: return "battery.0"
        case ...25: return "battery.25"
        case ...50: return "battery.50"
        case ...75: return "battery.75"
        default: return "battery.100"
        }
    }
}

