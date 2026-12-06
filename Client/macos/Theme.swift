//
//  Theme.swift
//  The app's three looks: palettes, the shared card and control styles, and the theme-specific drawings.
//

import SwiftUI
import AppKit

enum AppTheme: String, CaseIterable, Identifiable {
    case refinedDark, nativeGlass, sonySignature

    var id: String { rawValue }

    var displayName: String {
        switch self {
        case .refinedDark: return "Midnight Blue"
        case .nativeGlass: return "Native Glass"
        case .sonySignature: return "Sony Signature"
        }
    }

    // Native Glass follows the system appearance; the other two are designed dark-only.
    var colorScheme: ColorScheme? { self == .nativeGlass ? nil : .dark }

    static let storageKey = "appTheme"

    static var stored: AppTheme {
        UserDefaults.standard.string(forKey: storageKey).flatMap(AppTheme.init(rawValue:)) ?? .refinedDark
    }

    // Applied app-wide so the window, its popovers and the menu-bar panel all follow the theme. Not
    // .preferredColorScheme: on macOS, once it has forced a window dark, setting it back to nil doesn't
    // return the window to the system appearance, so Native Glass would stay dark until relaunch.
    func applyToApp() {
        NSApp.appearance = colorScheme == .dark ? NSAppearance(named: .darkAqua) : nil
    }

    // Sony Signature changes shapes as well as colors: pill buttons, uppercase tracked labels,
    // monospaced numbers, EQ as bars and rings behind the product.
    var isSignature: Bool { self == .sonySignature }

    func palette(_ scheme: ColorScheme) -> Palette {
        switch self {
        case .refinedDark: return .refinedDark
        case .nativeGlass: return scheme == .dark ? .glassDark : .glassLight
        case .sonySignature: return .sonySignature
        }
    }
}

struct Palette {
    let background: AnyShapeStyle
    let card: AnyShapeStyle
    let cardStroke: Color
    let raised: AnyShapeStyle   // status chips and round icon buttons
    let track: Color            // recessed fill behind mode segments and idle EQ presets
    let primary: Color
    let secondary: Color
    let accent: Color
    let accentText: Color
    let onAccent: Color
    let danger: Color
    let selectedFill: Color
    let selectedText: Color
    let selectedStroke: Color
    let selectedShadow: Color
    let glow: Color             // light behind the product image
}

extension Palette {
    static let refinedDark: Palette = {
        let electricBlue = Color(hex: 0x38bdf8)
        let cobaltBlue = Color(hex: 0x2563eb)
        return Palette(
            background: AnyShapeStyle(Color(hex: 0x141415)),
            card: AnyShapeStyle(Color(hex: 0x19191b)),
            cardStroke: Color.white.opacity(0.08),
            raised: AnyShapeStyle(Color(hex: 0x232325)),
            track: Color.black.opacity(0.35),
            primary: Color(hex: 0xededed),
            secondary: Color(hex: 0xa1a1a6),
            accent: electricBlue,
            accentText: electricBlue,
            onAccent: .white,
            danger: Color(hex: 0xe5484d),
            selectedFill: cobaltBlue,
            selectedText: .white,
            selectedStroke: Color.white.opacity(0.14),
            selectedShadow: .clear,
            glow: Color.white.opacity(0.04)
        )
    }()

    static let glassLight = glass(dark: false)
    static let glassDark = glass(dark: true)

    private static func glass(dark: Bool) -> Palette {
        let accent = Color(NSColor.controlAccentColor)
        return Palette(
            background: AnyShapeStyle(dark ? Color(hex: 0x141415) : Color(hex: 0xf5f5f7)),
            card: AnyShapeStyle(.regularMaterial),
            cardStroke: Color.white.opacity(dark ? 0.08 : 0.4),
            raised: AnyShapeStyle(.thinMaterial),
            track: dark ? Color.black.opacity(0.25) : Color.gray.opacity(0.12),
            primary: .primary,
            secondary: .secondary,
            accent: accent,
            accentText: accent,
            onAccent: .white,
            danger: Color(hex: 0xe5484d),
            selectedFill: dark ? Color.white.opacity(0.16) : Color.black.opacity(0.08),
            selectedText: dark ? .primary : accent,
            selectedStroke: Color.white.opacity(dark ? 0.12 : 0.2),
            selectedShadow: .clear,
            glow: Color.white.opacity(dark ? 0.04 : 0.4)
        )
    }

    static let sonySignature: Palette = {
        let gold = Color(hex: 0xd4af37)
        let goldText = Color(hex: 0xe5a93c)
        return Palette(
            background: AnyShapeStyle(Color(hex: 0x101012)),
            card: AnyShapeStyle(Color(hex: 0x171719)),
            cardStroke: Color.white.opacity(0.08),
            raised: AnyShapeStyle(Color(hex: 0x202023)),
            track: Color.black.opacity(0.35),
            primary: Color(hex: 0xededed),
            secondary: Color(hex: 0x9a9a9f),
            accent: gold,
            accentText: goldText,
            onAccent: .black,
            danger: Color(hex: 0xe5484d),
            selectedFill: gold.opacity(0.16),
            selectedText: goldText,
            selectedStroke: gold.opacity(0.6),
            selectedShadow: .clear,
            glow: Color.white.opacity(0.04)
        )
    }()
}

private struct AppThemeKey: EnvironmentKey {
    static let defaultValue = AppTheme.refinedDark
}

extension EnvironmentValues {
    var appTheme: AppTheme {
        get { self[AppThemeKey.self] }
        set { self[AppThemeKey.self] = newValue }
    }
}

private struct ThemedCard: ViewModifier {
    let compact: Bool

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    func body(content: Content) -> some View {
        let palette = theme.palette(colorScheme)
        let shape = RoundedRectangle(cornerRadius: compact ? 10 : 14, style: .continuous)
        return content
            .padding(compact ? 12 : 16)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(palette.card, in: shape)
            .overlay(shape.strokeBorder(palette.cardStroke, lineWidth: 1))
            .shadow(color: Color.black.opacity(colorScheme == .dark ? 0.22 : 0.05), radius: compact ? 4 : 8, x: 0, y: compact ? 1 : 2)
    }
}

// Selected/idle look shared by the mode control and the EQ presets: pills in Sony Signature, rounded
// segments otherwise. Pills must be a real Capsule: a continuous RoundedRectangle with a radius near half
// the height has no room for its corner curves and renders flat-sided ends.
private struct Selectable: ViewModifier {
    let selected: Bool
    let filledWhenIdle: Bool

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    @ViewBuilder
    func body(content: Content) -> some View {
        if theme.isSignature {
            chrome(content, in: Capsule())
        } else {
            chrome(content, in: RoundedRectangle(cornerRadius: 8, style: .continuous))
        }
    }

    // The content shape keeps clear (idle) segments clickable.
    private func chrome<S: InsettableShape>(_ content: Content, in shape: S) -> some View {
        let palette = theme.palette(colorScheme)
        return content
            .foregroundColor(selected ? palette.selectedText : palette.secondary)
            .background(selected ? palette.selectedFill : (filledWhenIdle ? palette.track : .clear), in: shape)
            .overlay(shape.strokeBorder(selected ? palette.selectedStroke
                                        : (theme.isSignature ? palette.cardStroke : .clear), lineWidth: 1))
            .contentShape(shape)
    }
}

extension View {
    // compact: the menu-bar panel's tighter card.
    func themedCard(compact: Bool = false) -> some View { modifier(ThemedCard(compact: compact)) }

    func selectable(_ selected: Bool, filledWhenIdle: Bool = false) -> some View {
        modifier(Selectable(selected: selected, filledWhenIdle: filledWhenIdle))
    }
}

// Label on the left, switch on the trailing edge, so every switch lines up.
// The title stays on the hidden Toggle label for VoiceOver.
struct SwitchRow<Label: View>: View {
    private let title: String
    private let isOn: Binding<Bool>
    private let label: Label

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    init(_ title: String, isOn: Binding<Bool>, @ViewBuilder label: () -> Label) {
        self.title = title
        self.isOn = isOn
        self.label = label()
    }

    var body: some View {
        HStack {
            label
            Spacer()
            Toggle(title, isOn: isOn)
                .labelsHidden()
                .toggleStyle(SwitchToggleStyle(tint: theme.palette(colorScheme).accent))
        }
    }
}

// Small secondary action, e.g. Fix / Unfix playback.
struct CapsuleButton: View {
    private let title: String
    private let action: () -> Void

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    init(_ title: String, action: @escaping () -> Void) {
        self.title = title
        self.action = action
    }

    var body: some View {
        let palette = theme.palette(colorScheme)
        Button(action: action) {
            Text(title)
                .font(.system(size: 12, weight: .semibold))
                .foregroundColor(palette.primary)
                .padding(.horizontal, 12)
                .padding(.vertical, 5)
                .background(palette.raised, in: Capsule())
                .overlay(Capsule().strokeBorder(palette.cardStroke, lineWidth: 1))
        }
        .buttonStyle(PlainButtonStyle())
    }
}

// Precision acoustic stage backplate for the product showcase.
struct HeroBackdrop: View {
    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    var body: some View {
        let palette = theme.palette(colorScheme)
        ZStack {
            Circle()
                .fill(Color(hex: 0x161618))
            Circle()
                .strokeBorder(palette.cardStroke, lineWidth: 1)
            Circle()
                .strokeBorder(Color.white.opacity(0.04), lineWidth: 1)
                .frame(width: 170, height: 170)
        }
        .frame(width: 210, height: 210)
    }
}

// Visual spectrum display: calibrated frequency grid with luminous curve and band nodes, or VU meter bars in Signature.
struct EQPreview: View {
    let bands: [Int]
    let range: ClosedRange<Double>

    @Environment(\.appTheme) private var theme
    @Environment(\.colorScheme) private var colorScheme

    var body: some View {
        let accent = theme.palette(colorScheme).accent
        let span = max(range.upperBound - range.lowerBound, 1)
        let levels = bands.map { min(max((Double($0) - range.lowerBound) / span, 0), 1) }

        Group {
            if theme.isSignature {
                HStack(alignment: .bottom, spacing: 6) {
                    ForEach(levels.indices, id: \.self) { i in
                        RoundedRectangle(cornerRadius: 3, style: .continuous)
                            .fill(accent.opacity(0.5 + 0.45 * levels[i]))
                            .frame(maxWidth: 34)
                            .frame(height: max(6, 6 + 46 * levels[i]))
                            .frame(maxWidth: .infinity)
                            .animation(.spring(response: 0.3, dampingFraction: 0.8), value: levels[i])
                    }
                }
            } else {
                ZStack {
                    // Spectrum analyzer reference grid
                    GeometryReader { geo in
                        let w = geo.size.width
                        let h = geo.size.height

                        // 0 dB reference line (mid-scale)
                        Path { p in
                            p.move(to: CGPoint(x: 0, y: h / 2))
                            p.addLine(to: CGPoint(x: w, y: h / 2))
                        }
                        .stroke(style: StrokeStyle(lineWidth: 1, dash: [3, 4]))
                        .foregroundColor(Color.white.opacity(0.1))

                        // Vertical frequency guidelines (at 25%, 50%, 75%)
                        ForEach([0.25, 0.5, 0.75], id: \.self) { frac in
                            Path { p in
                                p.move(to: CGPoint(x: w * frac, y: 0))
                                p.addLine(to: CGPoint(x: w * frac, y: h))
                            }
                            .stroke(Color.white.opacity(0.06), lineWidth: 1)
                        }
                    }

                    // Area under curve
                    EQCurve(levels: levels, closed: true)
                        .fill(
                            LinearGradient(
                                colors: [accent.opacity(0.12), accent.opacity(0.01)],
                                startPoint: .top,
                                endPoint: .bottom
                            )
                        )

                    // Precision smooth curve stroke
                    EQCurve(levels: levels, closed: false)
                        .stroke(accent, style: StrokeStyle(lineWidth: 1.5, lineCap: .round, lineJoin: .round))

                    // Frequency band node markers
                    GeometryReader { geo in
                        let w = geo.size.width
                        let h = geo.size.height
                        let inset: CGFloat = 4
                        let step = levels.count > 1 ? (w - 2 * inset) / CGFloat(levels.count - 1) : 0
                        ForEach(levels.indices, id: \.self) { i in
                            let x = inset + CGFloat(i) * step
                            let y = h - inset - CGFloat(levels[i]) * (h - 2 * inset)
                            Circle()
                                .fill(Color.white)
                                .frame(width: 3.5, height: 3.5)
                                .position(x: x, y: y)
                        }
                    }
                }
            }
        }
        .frame(height: 56, alignment: .bottom)
        .padding(.horizontal, 6)
        .padding(.vertical, 4)
        .background(
            RoundedRectangle(cornerRadius: 8, style: .continuous)
                .fill(Color.black.opacity(0.3))
                .overlay(
                    RoundedRectangle(cornerRadius: 8, style: .continuous)
                        .strokeBorder(Color.white.opacity(0.06), lineWidth: 1)
                )
        )
    }
}

// Levels are 0...1, spread evenly left to right. Horizontal tangents at each band keep the curve
// from overshooting between them.
private struct EQCurve: Shape {
    let levels: [Double]
    let closed: Bool

    func path(in rect: CGRect) -> Path {
        var path = Path()
        let levels = self.levels.count == 1 ? self.levels + self.levels : self.levels
        guard levels.count > 1 else { return path }
        let inset: CGFloat = 4
        let step = (rect.width - 2 * inset) / CGFloat(levels.count - 1)
        let points = levels.enumerated().map { i, level in
            CGPoint(x: rect.minX + inset + CGFloat(i) * step,
                    y: rect.maxY - inset - CGFloat(level) * (rect.height - 2 * inset))
        }
        path.move(to: points[0])
        for (from, to) in zip(points, points.dropFirst()) {
            let midX = (from.x + to.x) / 2
            path.addCurve(to: to, control1: CGPoint(x: midX, y: from.y), control2: CGPoint(x: midX, y: to.y))
        }
        if closed {
            path.addLine(to: CGPoint(x: rect.maxX - inset, y: rect.maxY))
            path.addLine(to: CGPoint(x: rect.minX + inset, y: rect.maxY))
            path.closeSubpath()
        }
        return path
    }
}

// MARK: - Studio Grade Hardware Controls

/// Vertical studio fader channel strip for multi-band graphic equalizers.
struct StudioFader: View {
    let label: String
    @Binding var value: Double
    let range: ClosedRange<Double>
    let step: Double
    let raw: Bool
    let accentColor: Color
    let palette: Palette
    var onCommit: (() -> Void)? = nil

    @State private var isDragging = false
    @State private var isHovered = false

    private var normalizedValue: Double {
        let span = max(range.upperBound - range.lowerBound, 1)
        return min(max((value - range.lowerBound) / span, 0), 1)
    }

    private var centerNormalized: Double {
        let centerVal = raw ? 6.0 : 0.0
        let span = max(range.upperBound - range.lowerBound, 1)
        return (centerVal - range.lowerBound) / span
    }

    var body: some View {
        VStack(spacing: 5) {
            // Frequency label at top
            Text(label)
                .font(.system(size: 9.5, weight: .bold, design: .monospaced))
                .foregroundColor(isDragging ? accentColor : palette.secondary)
                .lineLimit(1)
                .minimumScaleFactor(0.75)

            // Fader channel track & thumb
            GeometryReader { geo in
                let trackHeight = geo.size.height
                let trackWidth = geo.size.width
                let thumbHeight: CGFloat = 14
                let thumbWidth = min(max(trackWidth - 2, 16), 26)
                let availableTravel = max(trackHeight - thumbHeight, 1)
                let thumbY = (1.0 - normalizedValue) * availableTravel
                let centerY = (1.0 - centerNormalized) * availableTravel + thumbHeight / 2

                ZStack(alignment: .top) {
                    // Recessed channel slot
                    RoundedRectangle(cornerRadius: 2.5, style: .continuous)
                        .fill(Color.black.opacity(0.55))
                        .frame(width: 5, height: trackHeight)
                        .overlay(
                            RoundedRectangle(cornerRadius: 2.5, style: .continuous)
                                .strokeBorder(Color.white.opacity(0.08), lineWidth: 0.5)
                        )

                    // Center reference notch (0 dB / Step 6)
                    Rectangle()
                        .fill(palette.secondary.opacity(0.45))
                        .frame(width: 12, height: 1)
                        .position(x: trackWidth / 2, y: centerY)

                    // Active illuminated level strip (bi-directional from center)
                    let barTop = min(centerY, thumbY + thumbHeight / 2)
                    let barHeight = abs(centerY - (thumbY + thumbHeight / 2))
                    RoundedRectangle(cornerRadius: 1.5)
                        .fill(accentColor.opacity(isDragging ? 0.95 : 0.7))
                        .frame(width: 3, height: max(barHeight, 0))
                        .position(x: trackWidth / 2, y: barTop + barHeight / 2)

                    // Studio Fader Cap / Thumb
                    ZStack {
                        // Machined aluminum cap body
                        RoundedRectangle(cornerRadius: 3, style: .continuous)
                            .fill(
                                LinearGradient(
                                    colors: [
                                        isDragging ? Color(hex: 0x3e3e42) : (isHovered ? Color(hex: 0x333336) : Color(hex: 0x28282a)),
                                        Color(hex: 0x18181a)
                                    ],
                                    startPoint: .top,
                                    endPoint: .bottom
                                )
                            )
                            .shadow(color: Color.black.opacity(0.4), radius: 2, x: 0, y: 1)

                        // Hairline specular border
                        RoundedRectangle(cornerRadius: 3, style: .continuous)
                            .strokeBorder(
                                isDragging ? accentColor.opacity(0.8) : (isHovered ? Color.white.opacity(0.25) : Color.white.opacity(0.12)),
                                lineWidth: 1
                            )

                        // Center hairline indicator
                        Rectangle()
                            .fill(isDragging ? accentColor : Color.white.opacity(0.85))
                            .frame(width: max(thumbWidth - 6, 8), height: 1)
                    }
                    .frame(width: thumbWidth, height: thumbHeight)
                    .position(x: trackWidth / 2, y: thumbY + thumbHeight / 2)
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .contentShape(Rectangle())
                .gesture(
                    DragGesture(minimumDistance: 0)
                        .onChanged { gesture in
                            isDragging = true
                            let clampedY = min(max(thumbHeight / 2, gesture.location.y), trackHeight - thumbHeight / 2)
                            let travelY = clampedY - thumbHeight / 2
                            let progress = availableTravel > 0 ? 1.0 - (travelY / availableTravel) : 0.5
                            let rawVal = range.lowerBound + progress * (range.upperBound - range.lowerBound)
                            let stepped = (rawVal / step).rounded() * step
                            let clamped = min(max(range.lowerBound, stepped), range.upperBound)
                            if value != clamped {
                                value = clamped
                                onCommit?()
                            }
                        }
                        .onEnded { _ in
                            isDragging = false
                            onCommit?()
                        }
                )
                .onTapGesture(count: 2) {
                    let centerVal = raw ? 6.0 : 0.0
                    value = centerVal
                    onCommit?()
                }
                .onHover { hovering in
                    isHovered = hovering
                }
            }
            .frame(height: 105)

            // Live value readout at bottom
            let intVal = Int(value.rounded())
            let displayVal = raw ? "\(intVal)" : "\(intVal > 0 ? "+" : "")\(intVal)"
            Text(displayVal)
                .font(.system(size: 9.5, weight: .semibold, design: .monospaced))
                .foregroundColor(isDragging ? accentColor : (intVal == (raw ? 6 : 0) ? palette.secondary.opacity(0.65) : palette.primary))
                .frame(height: 13)
        }
        .frame(maxWidth: .infinity)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("\(label) frequency band")
        .accessibilityValue(raw ? "\(Int(value.rounded()))" : "\(Int(value.rounded())) decibels")
        .accessibilityAdjustableAction { direction in
            let centerVal = raw ? 6.0 : 0.0
            switch direction {
            case .increment:
                value = min(value + step, range.upperBound)
            case .decrement:
                value = max(value - step, range.lowerBound)
            @unknown default:
                value = centerVal
            }
            onCommit?()
        }
    }
}

/// Horizontal hardware-calibrated slider with recessed track, optional step ticks, and tactile thumb.
struct StudioSlider: View {
    @Binding var value: Double
    let range: ClosedRange<Double>
    let step: Double
    let accentColor: Color
    let palette: Palette
    var showsTicks: Bool = false
    var totalTicks: Int = 20
    var onCommit: (() -> Void)? = nil

    @State private var isDragging = false
    @State private var isHovered = false

    private var normalized: Double {
        let span = max(range.upperBound - range.lowerBound, 1)
        return min(max((value - range.lowerBound) / span, 0), 1)
    }

    var body: some View {
        GeometryReader { geo in
            let trackWidth = geo.size.width
            let trackHeight = geo.size.height
            let thumbWidth: CGFloat = 16
            let availableTravel = max(trackWidth - thumbWidth, 1)
            let thumbX = normalized * availableTravel + thumbWidth / 2

            ZStack(alignment: .leading) {
                // Background Track Groove
                RoundedRectangle(cornerRadius: 3.5, style: .continuous)
                    .fill(Color.black.opacity(0.45))
                    .frame(height: 6)
                    .overlay(
                        RoundedRectangle(cornerRadius: 3.5, style: .continuous)
                            .strokeBorder(Color.white.opacity(0.08), lineWidth: 0.5)
                    )

                // Optional Step Ticks
                if showsTicks && totalTicks > 1 {
                    HStack(spacing: 0) {
                        ForEach(0..<totalTicks, id: \.self) { i in
                            if i > 0 { Spacer() }
                            let isMajor = (i + 1) % 5 == 0 || i == 0
                            Rectangle()
                                .fill(Color.white.opacity(isMajor ? 0.25 : 0.08))
                                .frame(width: 1, height: isMajor ? 8 : 4)
                        }
                    }
                    .frame(width: trackWidth, height: trackHeight)
                }

                // Active Filled Track
                RoundedRectangle(cornerRadius: 3.5, style: .continuous)
                    .fill(accentColor)
                    .frame(width: max(thumbX, 3), height: 6)

                // Tactile Draggable Thumb
                ZStack {
                    RoundedRectangle(cornerRadius: 3.5, style: .continuous)
                        .fill(
                            LinearGradient(
                                colors: [
                                    isDragging ? Color(hex: 0x3e3e42) : (isHovered ? Color(hex: 0x333336) : Color(hex: 0x28282a)),
                                    Color(hex: 0x18181a)
                                ],
                                startPoint: .top,
                                endPoint: .bottom
                            )
                        )
                        .shadow(color: Color.black.opacity(0.4), radius: 2, x: 0, y: 1)

                    RoundedRectangle(cornerRadius: 3.5, style: .continuous)
                        .strokeBorder(
                            isDragging ? accentColor.opacity(0.8) : (isHovered ? Color.white.opacity(0.25) : Color.white.opacity(0.12)),
                            lineWidth: 1
                        )

                    // Vertical center grip line
                    Rectangle()
                        .fill(isDragging ? accentColor : Color.white.opacity(0.85))
                        .frame(width: 1, height: 10)
                }
                .frame(width: thumbWidth, height: 18)
                .position(x: thumbX, y: trackHeight / 2)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .contentShape(Rectangle())
            .gesture(
                DragGesture(minimumDistance: 0)
                    .onChanged { gesture in
                        isDragging = true
                        let clampedX = min(max(thumbWidth / 2, gesture.location.x), trackWidth - thumbWidth / 2)
                        let travelX = clampedX - thumbWidth / 2
                        let progress = availableTravel > 0 ? travelX / availableTravel : 0.0
                        let rawVal = range.lowerBound + progress * (range.upperBound - range.lowerBound)
                        let stepped = (rawVal / step).rounded() * step
                        let clamped = min(max(range.lowerBound, stepped), range.upperBound)
                        if value != clamped {
                            value = clamped
                            onCommit?()
                        }
                    }
                    .onEnded { _ in
                        isDragging = false
                        onCommit?()
                    }
            )
            .onHover { hovering in
                isHovered = hovering
            }
        }
        .frame(height: 22)
    }
}

// Mini preview for the theme picker. Native Glass is shown in its light look.
struct ThemeSwatch: View {
    let theme: AppTheme

    var body: some View {
        let palette = theme.palette(.light)
        let bar = RoundedRectangle(cornerRadius: 3, style: .continuous)
        VStack(alignment: .leading, spacing: 6) {
            bar.fill(palette.cardStroke).frame(height: 8)
            bar.fill(palette.accent).frame(width: 24, height: 8)
            bar.fill(palette.cardStroke).frame(height: 8)
        }
        .padding(8)
        .frame(height: 56)
        .background(palette.background, in: RoundedRectangle(cornerRadius: 7, style: .continuous))
    }
}

extension Color {
    init(hex: UInt32) {
        self.init(.sRGB,
                  red: Double((hex >> 16) & 0xFF) / 255,
                  green: Double((hex >> 8) & 0xFF) / 255,
                  blue: Double(hex & 0xFF) / 255)
    }
}

/// Shared Acoustic Bridge brand mark rendered across the menu bar, disconnected hero, and About popover.
enum SonyHubBrandMark {
    static func menuBarImage(pinned: Bool) -> NSImage {
        let size = NSSize(width: 17, height: 15)
        let image = NSImage(size: size, flipped: false) { rect in
            if pinned {
                NSColor.black.withAlphaComponent(0.22).setFill()
                NSBezierPath(roundedRect: rect.insetBy(dx: 0.2, dy: 0.2), xRadius: 3.5, yRadius: 3.5).fill()
            }

            // Scaled from the 440x461 Acoustic Bridge bounding box into 17x15 AppKit coords (y=0 bottom).
            let arch = NSBezierPath()
            arch.lineWidth = 1.65
            arch.lineCapStyle = .round
            arch.move(to: NSPoint(x: 3.1, y: 7.4))
            arch.curve(to: NSPoint(x: 8.5, y: 13.4),
                       controlPoint1: NSPoint(x: 3.1, y: 11.7),
                       controlPoint2: NSPoint(x: 5.4, y: 13.4))
            arch.curve(to: NSPoint(x: 13.9, y: 7.4),
                       controlPoint1: NSPoint(x: 11.6, y: 13.4),
                       controlPoint2: NSPoint(x: 13.9, y: 11.7))
            NSColor.black.setStroke()
            arch.stroke()

            // Outer acoustic cup pillars
            NSColor.black.setFill()
            NSBezierPath(roundedRect: NSRect(x: 2.0, y: 1.8, width: 2.3, height: 6.8), xRadius: 1.15, yRadius: 1.15).fill()
            NSBezierPath(roundedRect: NSRect(x: 12.7, y: 1.8, width: 2.3, height: 6.8), xRadius: 1.15, yRadius: 1.15).fill()

            // Three center equalizer bars (alpha steps preserve hierarchy in macOS template tinting)
            NSColor.black.withAlphaComponent(0.55).setFill()
            NSBezierPath(roundedRect: NSRect(x: 5.6, y: 3.5, width: 1.35, height: 3.4), xRadius: 0.675, yRadius: 0.675).fill()
            NSBezierPath(roundedRect: NSRect(x: 10.05, y: 3.8, width: 1.35, height: 2.8), xRadius: 0.675, yRadius: 0.675).fill()

            NSColor.black.setFill()
            NSBezierPath(roundedRect: NSRect(x: 7.825, y: 2.2, width: 1.35, height: 6.0), xRadius: 0.675, yRadius: 0.675).fill()
            return true
        }
        image.isTemplate = true
        image.accessibilityDescription = "Sony Hub"
        return image
    }
}

struct AcousticBridgeMark: View {
    var primaryColor: Color = .primary
    var secondaryColor: Color = .secondary
    var accentColor: Color = .accentColor

    var body: some View {
        Canvas { context, size in
            let s = min(size.width, size.height)
            let ox = (size.width - s) / 2
            let oy = (size.height - s) / 2
            func pt(_ nx: CGFloat, _ ny: CGFloat) -> CGPoint {
                CGPoint(x: ox + nx * s, y: oy + ny * s)
            }
            func rect(_ nx: CGFloat, _ ny: CGFloat, _ nw: CGFloat, _ nh: CGFloat) -> CGRect {
                CGRect(x: ox + nx * s, y: oy + ny * s, width: nw * s, height: nh * s)
            }

            var arch = Path()
            arch.move(to: pt(0.21, 0.48))
            arch.addCurve(to: pt(0.50, 0.14),
                          control1: pt(0.21, 0.24),
                          control2: pt(0.32, 0.14))
            arch.addCurve(to: pt(0.79, 0.48),
                          control1: pt(0.68, 0.14),
                          control2: pt(0.79, 0.24))
            context.stroke(arch,
                           with: .color(primaryColor),
                           style: StrokeStyle(lineWidth: max(2, s * 0.068), lineCap: .round))

            let cupW: CGFloat = 0.145
            let cupR = cupW * s * 0.5
            context.fill(Path(roundedRect: rect(0.138, 0.45, cupW, 0.43), cornerRadius: cupR),
                         with: .color(primaryColor))
            context.fill(Path(roundedRect: rect(0.717, 0.45, cupW, 0.43), cornerRadius: cupR),
                         with: .color(primaryColor))

            let barW: CGFloat = 0.068
            let barR = barW * s * 0.5
            context.fill(Path(roundedRect: rect(0.362, 0.55, barW, 0.21), cornerRadius: barR),
                         with: .color(secondaryColor))
            context.fill(Path(roundedRect: rect(0.466, 0.46, barW, 0.39), cornerRadius: barR),
                         with: .color(accentColor))
            context.fill(Path(roundedRect: rect(0.570, 0.58, barW, 0.17), cornerRadius: barR),
                         with: .color(secondaryColor))
        }
    }
}

/// Opens macOS System Settings panes relevant to pairing or Bluetooth permissions.
enum SystemSettingsLinks {
    static func openBluetoothSettings() {
        openURL("x-apple.systempreferences:com.apple.BluetoothSettings")
    }

    static func openBluetoothPrivacy() {
        openURL("x-apple.systempreferences:com.apple.preference.security?Privacy_Bluetooth")
    }

    private static func openURL(_ string: String) {
        guard let url = URL(string: string) else { return }
        NSWorkspace.shared.open(url)
    }
}

/// Checks GitHub Releases only when manually triggered by the user in About/Settings.
@MainActor
final class AppUpdateChecker: ObservableObject {
    enum Status: Equatable {
        case idle
        case checking
        case upToDate(String)
        case available(version: String, url: URL)
        case failed
    }

    @Published private(set) var status: Status = .idle

    nonisolated static var currentVersion: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "1.0.0"
    }

    func checkForUpdates() {
        guard status != .checking,
              let apiURL = URL(string: "https://api.github.com/repos/gst537/SonyHub/releases/latest") else { return }
        status = .checking
        var request = URLRequest(url: apiURL, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 10)
        request.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        URLSession.shared.dataTask(with: request) { [weak self] data, response, error in
            let nextStatus = Self.parseResponse(data: data, response: response, error: error)
            DispatchQueue.main.async {
                self?.status = nextStatus
            }
        }.resume()
    }

    nonisolated private static func parseResponse(data: Data?, response: URLResponse?, error: Error?) -> Status {
        guard error == nil,
              let http = response as? HTTPURLResponse,
              (200...299).contains(http.statusCode),
              let data = data,
              let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let tag = json["tag_name"] as? String else {
            return .failed
        }
        let remote = tag.trimmingCharacters(in: CharacterSet(charactersIn: "vV "))
        let local = currentVersion.trimmingCharacters(in: CharacterSet(charactersIn: "vV "))
        if isVersion(remote, newerThan: local),
           let urlString = json["html_url"] as? String,
           let releaseURL = URL(string: urlString) {
            return .available(version: remote, url: releaseURL)
        }
        return .upToDate(local)
    }

    nonisolated private static func isVersion(_ lhs: String, newerThan rhs: String) -> Bool {
        let a = lhs.split(separator: ".").map { Int($0) ?? 0 }
        let b = rhs.split(separator: ".").map { Int($0) ?? 0 }
        let count = max(a.count, b.count)
        for i in 0..<count {
            let av = i < a.count ? a[i] : 0
            let bv = i < b.count ? b[i] : 0
            if av != bv { return av > bv }
        }
        return false
    }
}
