//
//  MenuBarController.swift
//  Status-bar item: a click opens the quick-controls panel, a right-click (or control-click) the menu.
//

import AppKit
import Combine
import SwiftUI
import Carbon

// Global system-wide hotkeys:
// ⌃ ⌥ ⌘ A : Cycle ANC Modes (Noise Cancelling -> Ambient Sound -> Off)
// ⌃ ⌥ ⌘ V : Toggle Focus on Voice (when in Ambient mode)
final class GlobalHotkeyManager {
    static let shared = GlobalHotkeyManager()

    private var hotKeyRefs: [EventHotKeyRef] = []
    private let kHotKeyCycleANC: UInt32 = 101
    private let kHotKeyToggleVoice: UInt32 = 102

    func setup() {
        var eventType = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { (_, inEvent, _) -> OSStatus in
            var hotKeyID = EventHotKeyID()
            let status = GetEventParameter(
                inEvent,
                EventParamName(kEventParamDirectObject),
                EventParamType(typeEventHotKeyID),
                nil,
                MemoryLayout<EventHotKeyID>.size,
                nil,
                &hotKeyID
            )
            if status == noErr {
                GlobalHotkeyManager.shared.handleHotKey(id: hotKeyID.id)
            }
            return noErr
        }, 1, &eventType, nil, nil)

        // 0x00 is 'A' (kVK_ANSI_A) with ⌃ ⌥ ⌘
        registerHotKey(id: kHotKeyCycleANC, keyCode: 0x00, modifiers: UInt32(controlKey | optionKey | cmdKey))
        // 0x09 is 'V' (kVK_ANSI_V) with ⌃ ⌥ ⌘
        registerHotKey(id: kHotKeyToggleVoice, keyCode: 0x09, modifiers: UInt32(controlKey | optionKey | cmdKey))
    }

    private func registerHotKey(id: UInt32, keyCode: UInt32, modifiers: UInt32) {
        let hotKeyID = EventHotKeyID(signature: OSType(0x584D3648), id: id) // 'XM6H'
        var hotKeyRef: EventHotKeyRef?
        let err = RegisterEventHotKey(keyCode, modifiers, hotKeyID, GetApplicationEventTarget(), 0, &hotKeyRef)
        if err == noErr, let ref = hotKeyRef {
            hotKeyRefs.append(ref)
        }
    }

    private func handleHotKey(id: UInt32) {
        DispatchQueue.main.async {
            let model = HeadphonesModel.shared
            guard model.connected else { return }

            if id == self.kHotKeyCycleANC {
                switch model.mode {
                case .noiseCanceling:
                    model.setMode(.ambientSound)
                case .ambientSound:
                    model.setMode(.off)
                default:
                    model.setMode(.noiseCanceling)
                }
            } else if id == self.kHotKeyToggleVoice {
                if model.mode == .ambientSound && model.focusOnVoiceAvailable {
                    model.setFocusOnVoice(!model.focusOnVoice)
                }
            }
        }
    }
}

// Borderless floating panel that stays usable above macOS Full Screen Spaces without triggering a Space switch.
private final class QuickControlsPanel: NSPanel {
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }

    init(contentViewController: NSViewController) {
        super.init(
            contentRect: NSRect(x: 0, y: 0, width: 356, height: 320),
            styleMask: [.nonactivatingPanel, .borderless],
            backing: .buffered,
            defer: false
        )
        self.contentViewController = contentViewController
        isFloatingPanel = true
        // Sit above Full Screen windows and the revealed menu bar without colliding with NSMenu popups (.popUpMenu).
        level = NSWindow.Level(rawValue: NSWindow.Level.statusBar.rawValue + 2)
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle, .transient]
        hidesOnDeactivate = false
        becomesKeyOnlyIfNeeded = false
        backgroundColor = .clear
        isOpaque = false
        hasShadow = true
        isMovable = false
        isReleasedWhenClosed = false
    }
}

// Installed once from AppDelegate; reads and drives the same HeadphonesModel as the window. The icon shows the
// playback device next to the headphones (phone, computer, or its multipoint slot number), and the headphones
// fill in while playback is fixed to this Mac.
@objc final class MenuBarController: NSObject, NSMenuDelegate, NSWindowDelegate {
    private static var instance: MenuBarController?

    private let model = HeadphonesModel.shared
    private let statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
    private let menu = NSMenu()
    private let panel: QuickControlsPanel
    private let hostingController: NSHostingController<QuickControlsView>
    private var globalClickMonitor: Any?
    private var localEventMonitor: Any?
    private var spaceObserver: NSObjectProtocol?
    private var lastAnchorRect: NSRect = .zero
    private var lastScreenFrame: NSRect = .zero
    private var cancellables = Set<AnyCancellable>()

    @objc static func install() {
        guard instance == nil else { return }
        // The panel can open before the window has appeared, so don't wait for it to apply the theme.
        AppTheme.stored.applyToApp()
        GlobalHotkeyManager.shared.setup()
        ConnectionHUDController.shared.setup()
        instance = MenuBarController()
    }

    private override init() {
        let hosting = NSHostingController(rootView: QuickControlsView(
            openWindow: {
                MenuBarController.instance?.closePanel()
                Self.openMainWindow()
            },
            quit: { NSApp.terminate(nil) }
        ))
        self.hostingController = hosting
        self.panel = QuickControlsPanel(contentViewController: hosting)

        super.init()
        hosting.rootView.onPreferredHeightChange = { [weak self] height in
            DispatchQueue.main.async {
                self?.resizeVisiblePanel(toHeight: height)
            }
        }
        menu.delegate = self
        menu.autoenablesItems = false
        panel.delegate = self

        statusItem.button?.target = self
        statusItem.button?.action = #selector(statusItemClicked(_:))
        statusItem.button?.sendAction(on: [.leftMouseDown, .rightMouseDown])
        updateIcon()
        // objectWillChange fires before the new values land, so read them on the next main-loop turn.
        model.objectWillChange
            .sink { [weak self] _ in DispatchQueue.main.async { self?.updateIconAndResizeIfVisible() } }
            .store(in: &cancellables)
    }

    deinit {
        removeMonitors()
    }

    @objc private func statusItemClicked(_ sender: NSStatusBarButton) {
        let event = NSApp.currentEvent
        if event?.modifierFlags.contains(.option) == true && model.connected {
            closePanel()
            // Option + Click instantly cycles ANC mode without opening the panel
            let nextMode: SHCAmbientMode
            switch model.mode {
            case .noiseCanceling: nextMode = .ambientSound
            case .ambientSound: nextMode = .off
            default: nextMode = .noiseCanceling
            }
            model.setMode(nextMode)
            updateIcon()
            return
        }
        if event?.type == .rightMouseDown || event?.modifierFlags.contains(.control) == true {
            closePanel()
            // A status item with a menu attached never sends its action, so attach it for this click only.
            statusItem.menu = menu
            sender.performClick(nil)
            statusItem.menu = nil
        } else if panel.isVisible {
            closePanel()
        } else {
            openPanel(from: sender)
        }
    }

    private func openPanel(from sender: NSStatusBarButton) {
        refreshMultipointIfIdle()

        let contentSize = measuredContentSize()
        let buttonWindowRect = sender.convert(sender.bounds, to: nil)
        let screenRect = sender.window?.convertToScreen(buttonWindowRect) ?? .zero
        let targetScreen = sender.window?.screen
            ?? NSScreen.screens.first(where: { $0.frame.contains(screenRect.origin) })
            ?? NSScreen.main

        lastAnchorRect = screenRect
        if let frame = targetScreen?.frame {
            lastScreenFrame = frame
        }

        positionPanel(contentSize: contentSize, anchorRect: screenRect, screenFrame: targetScreen?.frame)
        panel.orderFrontRegardless()
        panel.makeKey()
        // Attach outside-click monitors after this mouseDown finishes so the opening click cannot close it.
        DispatchQueue.main.async { [weak self] in
            guard let self = self, self.panel.isVisible else { return }
            self.installMonitors()
        }
    }

    private func closePanel() {
        removeMonitors()
        if panel.isVisible {
            panel.orderOut(nil)
        }
    }

    private func measuredContentSize() -> NSSize {
        hostingController.view.layoutSubtreeIfNeeded()
        if #available(macOS 13.0, *) {
            return hostingController.sizeThatFits(in: NSSize(width: 356, height: CGFloat.greatestFiniteMagnitude))
        }
        return hostingController.view.fittingSize
    }

    private func positionPanel(contentSize: NSSize, anchorRect: NSRect, screenFrame: NSRect?) {
        let width = max(contentSize.width, 356)
        let height = max(contentSize.height, 120)

        let hasAnchor = anchorRect.width > 0 && anchorRect.height > 0
        var x = hasAnchor ? (anchorRect.midX - width / 2) : ((screenFrame?.midX ?? 0) - width / 2)
        var y = hasAnchor ? (anchorRect.minY - height - 6) : ((screenFrame?.maxY ?? 600) - 36 - height)

        if let screen = screenFrame {
            x = min(max(x, screen.minX + 8), screen.maxX - width - 8)
            // Keep cleanly below the visible or auto-revealed Full Screen menu bar (including notch displays).
            let menuBarInset = max(28, NSStatusBar.system.thickness + 4)
            let maxTopY = hasAnchor ? min(screen.maxY - menuBarInset, anchorRect.minY - 4) : (screen.maxY - menuBarInset)
            if y + height > maxTopY {
                y = maxTopY - height
            }
            y = max(y, screen.minY + 8)
        }

        panel.setFrame(NSRect(x: x, y: y, width: width, height: height), display: true)
    }

    private func updateIconAndResizeIfVisible() {
        updateIcon()
        guard panel.isVisible else { return }
        DispatchQueue.main.async { [weak self] in
            guard let self = self, self.panel.isVisible else { return }
            let newSize = self.measuredContentSize()
            self.resizeVisiblePanel(toHeight: newSize.height)
        }
    }

    private func resizeVisiblePanel(toHeight rawHeight: CGFloat) {
        guard panel.isVisible else { return }
        let height = max(rawHeight, 120)
        let width: CGFloat = 356
        let screen = panel.screen?.frame ?? lastScreenFrame
        let menuBarInset = max(28, NSStatusBar.system.thickness + 4)
        let maxTopY: CGFloat
        if !lastAnchorRect.isEmpty && !screen.isEmpty {
            maxTopY = min(screen.maxY - menuBarInset, lastAnchorRect.minY - 4)
        } else {
            maxTopY = panel.frame.maxY
        }
        let topEdge = min(panel.frame.maxY > 0 ? panel.frame.maxY : maxTopY, maxTopY)
        let screenMinY = screen.isEmpty ? 8 : screen.minY + 8
        let y = max(topEdge - height, screenMinY)
        let targetFrame = NSRect(x: panel.frame.origin.x, y: y, width: width, height: height)
        if abs(panel.frame.height - height) > 0.5 || abs(panel.frame.origin.y - y) > 0.5 {
            panel.setFrame(targetFrame, display: true)
        }
    }

    private func installMonitors() {
        removeMonitors()

        globalClickMonitor = NSEvent.addGlobalMonitorForEvents(
            matching: [.leftMouseDown, .rightMouseDown, .otherMouseDown]
        ) { [weak self] _ in
            guard let self = self, self.panel.isVisible else { return }
            // Keep open when a native popup menu tracks or when the status button handles its own toggle.
            if self.hasActivePopupMenuWindow() || self.isMouseInsideStatusButton() { return }
            if !self.panel.frame.contains(NSEvent.mouseLocation) {
                self.closePanel()
            }
        }

        localEventMonitor = NSEvent.addLocalMonitorForEvents(
            matching: [.leftMouseDown, .rightMouseDown, .keyDown]
        ) { [weak self] event in
            guard let self = self, self.panel.isVisible else { return event }
            if event.type == .keyDown && event.keyCode == 53 { // Escape
                self.closePanel()
                return nil
            }
            if event.type == .leftMouseDown || event.type == .rightMouseDown {
                let targetWindow = event.window
                let isInPanel = targetWindow === self.panel
                let isInStatusButton = targetWindow === self.statusItem.button?.window || self.isMouseInsideStatusButton()
                let isInOwnedMenu = targetWindow?.className.contains("NSMenu") == true
                    || targetWindow?.level.rawValue ?? 0 >= NSWindow.Level.popUpMenu.rawValue
                if !isInPanel && !isInStatusButton && !isInOwnedMenu {
                    self.closePanel()
                }
            }
            return event
        }

        spaceObserver = NSWorkspace.shared.notificationCenter.addObserver(
            forName: NSWorkspace.activeSpaceDidChangeNotification,
            object: nil,
            queue: .main
        ) { [weak self] _ in
            self?.closePanel()
        }
    }

    private func isMouseInsideStatusButton() -> Bool {
        guard let button = statusItem.button, let window = button.window else { return false }
        let buttonRect = window.convertToScreen(button.convert(button.bounds, to: nil))
        return buttonRect.contains(NSEvent.mouseLocation)
    }

    private func hasActivePopupMenuWindow() -> Bool {
        NSApp.windows.contains { win in
            win !== panel && win.isVisible && win.level.rawValue >= NSWindow.Level.popUpMenu.rawValue
        }
    }

    private func removeMonitors() {
        if let m = globalClickMonitor {
            NSEvent.removeMonitor(m)
            globalClickMonitor = nil
        }
        if let m = localEventMonitor {
            NSEvent.removeMonitor(m)
            localEventMonitor = nil
        }
        if let obs = spaceObserver {
            NSWorkspace.shared.notificationCenter.removeObserver(obs)
            spaceObserver = nil
        }
    }

    func windowDidResize(_ notification: Notification) {
        guard panel.isVisible, !lastAnchorRect.isEmpty else { return }
        let frame = panel.frame
        if abs(frame.maxY - (lastAnchorRect.minY - 6)) > 200 {
            positionPanel(contentSize: frame.size, anchorRect: lastAnchorRect, screenFrame: lastScreenFrame.isEmpty ? nil : lastScreenFrame)
        }
    }

    static func openMainWindow() {
        NSApp.activate(ignoringOtherApps: true)
        NSApp.windows.first { $0.contentViewController != nil && !($0 is NSPanel) }?.makeKeyAndOrderFront(nil)
    }

    // Re-read so the panel or menu reflects changes made from the phone or the headset.
    private func refreshMultipointIfIdle() {
        if model.connected && !model.multipointBusy && !model.refreshingMultipoint {
            model.refreshMultipoint()
        }
    }

    // Phone if the name says so, computer for this Mac (or another Mac), otherwise the slot number.
    private func playbackSymbol(for device: PairedDeviceInfo) -> String {
        let name = device.name.lowercased()
        if name.contains("phone") { return "iphone" }
        if device.isThisMac || name.contains("mac") { return "laptopcomputer" }
        return "\(device.slot).circle"
    }

    private func updateIcon() {
        let device = model.playbackDevice
        statusItem.button?.image = Self.icon(
            baseImage: SonyHubBrandMark.menuBarImage(pinned: model.playbackPinnedToThisMac),
            accessory: device.map(playbackSymbol(for:))
        )
        statusItem.button?.appearsDisabled = !model.connected
        // Keep menu bar item compact (battery details are displayed in the dropdown panel)
        statusItem.button?.title = ""

        let modeDesc: String
        switch model.mode {
        case .noiseCanceling: modeDesc = "Noise Cancelling"
        case .ambientSound: modeDesc = "Ambient Sound (Level \(model.ambientLevel))"
        default: modeDesc = "Off"
        }

        if let device = device {
            let name = device.name.isEmpty ? device.address : device.name
            let batt = model.batteryLevel >= 0 ? " · \(model.batteryLevel)%" : ""
            statusItem.button?.toolTip = "\(model.deviceName.isEmpty ? "Sony Hub" : model.deviceName)\(batt) · \(modeDesc) [Playing on \(name)]"
        } else {
            let batt = model.batteryLevel >= 0 ? " · \(model.batteryLevel)%" : ""
            statusItem.button?.toolTip = model.connected ? "\(model.deviceName)\(batt) · \(modeDesc)" : "Sony Hub (Disconnected)"
        }
    }

    // Draws the Sony Hub Acoustic Bridge mark with an optional device symbol beside it, as one template image.
    private static func icon(baseImage: NSImage, accessory: String?) -> NSImage {
        let accessoryConfig = NSImage.SymbolConfiguration(pointSize: 11, weight: .regular)
        guard let accessory = accessory,
              let accessoryImage = NSImage(systemSymbolName: accessory, accessibilityDescription: nil)?
                .withSymbolConfiguration(accessoryConfig) else {
            return baseImage
        }
        let spacing: CGFloat = 2
        let size = NSSize(width: baseImage.size.width + spacing + accessoryImage.size.width,
                          height: max(baseImage.size.height, accessoryImage.size.height))
        let image = NSImage(size: size, flipped: false) { _ in
            baseImage.draw(in: NSRect(x: 0, y: (size.height - baseImage.size.height) / 2,
                                      width: baseImage.size.width, height: baseImage.size.height))
            accessoryImage.draw(in: NSRect(x: baseImage.size.width + spacing, y: (size.height - accessoryImage.size.height) / 2,
                                           width: accessoryImage.size.width, height: accessoryImage.size.height))
            return true
        }
        image.isTemplate = true
        image.accessibilityDescription = "Sony Hub"
        return image
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        if model.connected {
            menu.addItem(disabledItem(model.deviceName))
            if model.hasPlaybackPinState {
                if model.thisMac != nil {
                    let pinned = model.playbackPinnedToThisMac
                    let pin = actionItem(pinned ? "Playback Fixed to This Mac" : "Pin Playback to This Mac", #selector(pinToThisMac))
                    pin.state = pinned ? .on : .off
                    pin.isEnabled = !pinned && !model.multipointBusy
                    menu.addItem(pin)
                } else {
                    menu.addItem(disabledItem("This Mac isn't a connected device"))
                }
                if model.playbackPinned {
                    let unfix = actionItem("Unfix Playback", #selector(unfixPlayback))
                    unfix.isEnabled = !model.multipointBusy
                    menu.addItem(unfix)
                }
            }
            if model.multipointBusy {
                menu.addItem(disabledItem("Sending…"))
            } else if let error = model.errorMessage {
                menu.addItem(disabledItem(error))
            }
            refreshMultipointIfIdle()
        } else {
            menu.addItem(disabledItem("No headphones connected"))
            let connect = actionItem(model.connecting ? "Connecting…" : "Connect Headphones", #selector(connectHeadphones))
            connect.isEnabled = !model.connecting
            menu.addItem(connect)
        }
        menu.addItem(.separator())
        menu.addItem(actionItem("Open Sony Hub", #selector(openWindow)))
        menu.addItem(actionItem("Quit Sony Hub", #selector(quit), key: "q"))
    }

    @objc private func pinToThisMac() { model.pinPlaybackToThisMac() }
    @objc private func unfixPlayback() { model.setPlaybackPinned(false) }
    @objc private func openWindow() { Self.openMainWindow() }
    @objc private func quit() { NSApp.terminate(nil) }

    @objc private func connectHeadphones() {
        NSApp.activate(ignoringOtherApps: true)
        model.connect()
    }

    private func actionItem(_ title: String, _ action: Selector, key: String = "") -> NSMenuItem {
        let item = NSMenuItem(title: title, action: action, keyEquivalent: key)
        item.target = self
        return item
    }

    private func disabledItem(_ title: String) -> NSMenuItem {
        let item = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        item.isEnabled = false
        return item
    }
}
