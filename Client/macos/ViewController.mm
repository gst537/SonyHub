//
//  ViewController.mm
//  SonyHub
//  Thin AppKit host: the storyboard instantiates this controller; it swaps its content for the
//  modern SwiftUI interface (built in ContentView.swift, exposed via HeadphonesUIFactory).
//

#import "ViewController.h"
#import "SonyHeadphonesClient-Swift.h"

@interface ViewController () <NSWindowDelegate>
@property (nonatomic, assign) BOOL windowConfigured;
@end

@implementation ViewController

- (void)viewDidLoad {
    [super viewDidLoad];

    // Drop legacy storyboard controls; the modern SwiftUI hierarchy owns the view hierarchy.
    for (NSView *subview in [self.view.subviews copy]) {
        [subview removeFromSuperview];
    }

    NSViewController *ui = [HeadphonesUIFactory makeViewController];
    [self addChildViewController:ui];
    ui.view.translatesAutoresizingMaskIntoConstraints = NO;
    [self.view addSubview:ui.view];

    [NSLayoutConstraint activateConstraints:@[
        [ui.view.leadingAnchor constraintEqualToAnchor:self.view.leadingAnchor],
        [ui.view.trailingAnchor constraintEqualToAnchor:self.view.trailingAnchor],
        [ui.view.topAnchor constraintEqualToAnchor:self.view.topAnchor],
        [ui.view.bottomAnchor constraintEqualToAnchor:self.view.bottomAnchor]
    ]];
}

- (void)viewWillAppear {
    [super viewWillAppear];

    NSWindow *window = self.view.window;
    if (!window) return;

    window.contentMinSize = NSMakeSize(360, 500);
    window.contentMaxSize = NSMakeSize(CGFLOAT_MAX, CGFLOAT_MAX);
    window.styleMask |= NSWindowStyleMaskResizable | NSWindowStyleMaskFullSizeContentView;
    window.titlebarAppearsTransparent = YES;
    window.titleVisibility = NSWindowTitleHidden;
    window.delegate = self;

    if (!self.windowConfigured) {
        self.windowConfigured = YES;
        if (![window setFrameUsingName:@"SonyHubMain"]) {
            NSScreen *screen = window.screen ?: [NSScreen mainScreen];
            CGFloat visibleHeight = screen ? (NSHeight(screen.visibleFrame) - 60) : 800;
            [window setContentSize:NSMakeSize(420, MIN(820, MAX(520, visibleHeight)))];
            [window center];
        }
        window.frameAutosaveName = @"SonyHubMain";
    }
}

- (BOOL)windowShouldClose:(NSWindow *)sender {
    [sender orderOut:nil];
    return NO;
}

// Legacy storyboard action connections resolve to these no-op stubs (their controls are removed above).
- (IBAction)connectToDevice:(id)sender {}
- (IBAction)ANCSliderChanged:(id)sender {}
- (IBAction)ANCEnabledButtonChanged:(id)sender {}
- (IBAction)focusOnVoiceChanged:(id)sender {}
- (IBAction)surroundChanged:(id)sender {}
- (IBAction)soundPositionChanged:(id)sender {}

@end
