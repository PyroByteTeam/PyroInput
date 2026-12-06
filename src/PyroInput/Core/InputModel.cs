namespace PyroInput.Core;

/// <summary>Physical inputs reported by a Steam Controller. One bit per input.</summary>
[Flags]
public enum SteamButtons : ulong
{
    None = 0,
    A = 1UL << 0,
    B = 1UL << 1,
    X = 1UL << 2,
    Y = 1UL << 3,
    LeftBumper = 1UL << 4,
    RightBumper = 1UL << 5,
    View = 1UL << 6,          // left face button (Back)
    Menu = 1UL << 7,          // right face button (Start)
    Steam = 1UL << 8,
    QuickAccess = 1UL << 9,   // "..." button (2026 controller)
    LeftStickClick = 1UL << 10,
    RightStickClick = 1UL << 11,
    DpadUp = 1UL << 12,
    DpadDown = 1UL << 13,
    DpadLeft = 1UL << 14,
    DpadRight = 1UL << 15,
    L4 = 1UL << 16,           // left grip / upper left back button
    R4 = 1UL << 17,
    L5 = 1UL << 18,
    R5 = 1UL << 19,
    LeftPadClick = 1UL << 20,
    RightPadClick = 1UL << 21,
    LeftPadTouch = 1UL << 22,
    RightPadTouch = 1UL << 23,
    LeftTriggerClick = 1UL << 24,   // full-pull click
    RightTriggerClick = 1UL << 25,
    LeftStickTouch = 1UL << 26,
    RightStickTouch = 1UL << 27,
    LeftGripTouch = 1UL << 28,
    RightGripTouch = 1UL << 29,
}

public enum ControllerFamily
{
    /// <summary>Original 2015 Steam Controller (wired or via its USB receiver).</summary>
    Original,
    /// <summary>2026 Steam Controller (wired, Bluetooth or via its puck).</summary>
    Triton,
}

public enum ConnectionKind { Usb, Receiver, Bluetooth }

/// <summary>Normalized snapshot of a physical controller. Sticks/pads are -1..1 (Y up), triggers 0..1.</summary>
public struct RawState
{
    public SteamButtons Buttons;
    public float LeftStickX, LeftStickY;
    public float RightStickX, RightStickY;
    public float LeftPadX, LeftPadY;
    public float RightPadX, RightPadY;
    public float LeftTrigger, RightTrigger;

    public readonly bool Has(SteamButtons b) => (Buttons & b) != 0;
}

/// <summary>Virtual Xbox outputs.</summary>
[Flags]
public enum XboxButtons : ushort
{
    None = 0,
    A = 1 << 0, B = 1 << 1, X = 1 << 2, Y = 1 << 3,
    LeftShoulder = 1 << 4, RightShoulder = 1 << 5,
    Back = 1 << 6, Start = 1 << 7, Guide = 1 << 8,
    LeftThumb = 1 << 9, RightThumb = 1 << 10,
    Up = 1 << 11, Down = 1 << 12, Left = 1 << 13, Right = 1 << 14,
}

public struct XboxState
{
    public XboxButtons Buttons;
    public float LeftX, LeftY, RightX, RightY; // -1..1
    public float LeftTrigger, RightTrigger;    // 0..1
}

/// <summary>What a physical button can be remapped to.</summary>
public enum XboxTarget
{
    None, A, B, X, Y, LB, RB, Back, Start, Guide, LS, RS,
    DpadUp, DpadDown, DpadLeft, DpadRight, LT, RT,
}

public enum AnalogSource { LeftStick, RightStick, LeftPad, RightPad }

public enum StickTarget { None, LeftStick, RightStick, Dpad }

public enum TriggerTarget { None, LeftTrigger, RightTrigger }

public enum TriggerMode { Analog, HairTrigger }

public static class InputNames
{
    public static string Of(SteamButtons b, ControllerFamily family) => b switch
    {
        SteamButtons.LeftBumper => "Left Bumper",
        SteamButtons.RightBumper => "Right Bumper",
        SteamButtons.View => "View",
        SteamButtons.Menu => "Menu",
        SteamButtons.Steam => "Steam",
        SteamButtons.QuickAccess => "Quick Access",
        SteamButtons.LeftStickClick => "Left Stick Click",
        SteamButtons.RightStickClick => "Right Stick Click",
        SteamButtons.DpadUp => "D-Pad Up",
        SteamButtons.DpadDown => "D-Pad Down",
        SteamButtons.DpadLeft => "D-Pad Left",
        SteamButtons.DpadRight => "D-Pad Right",
        SteamButtons.L4 => family == ControllerFamily.Original ? "Left Grip" : "L4",
        SteamButtons.R4 => family == ControllerFamily.Original ? "Right Grip" : "R4",
        SteamButtons.LeftPadClick => "Left Pad Click",
        SteamButtons.RightPadClick => "Right Pad Click",
        SteamButtons.LeftPadTouch => "Left Pad Touch",
        SteamButtons.RightPadTouch => "Right Pad Touch",
        SteamButtons.LeftTriggerClick => "Left Trigger Full Pull",
        SteamButtons.RightTriggerClick => "Right Trigger Full Pull",
        SteamButtons.LeftStickTouch => "Left Stick Touch",
        SteamButtons.RightStickTouch => "Right Stick Touch",
        SteamButtons.LeftGripTouch => "Left Grip Touch",
        SteamButtons.RightGripTouch => "Right Grip Touch",
        _ => b.ToString(),
    };

    public static string Of(XboxTarget t) => t switch
    {
        XboxTarget.None => "— Unbound —",
        XboxTarget.LB => "LB",
        XboxTarget.RB => "RB",
        XboxTarget.LS => "Left Stick Click",
        XboxTarget.RS => "Right Stick Click",
        XboxTarget.DpadUp => "D-Pad Up",
        XboxTarget.DpadDown => "D-Pad Down",
        XboxTarget.DpadLeft => "D-Pad Left",
        XboxTarget.DpadRight => "D-Pad Right",
        XboxTarget.LT => "LT (full)",
        XboxTarget.RT => "RT (full)",
        _ => t.ToString(),
    };

    public static readonly SteamButtons[] OriginalButtons =
    [
        SteamButtons.A, SteamButtons.B, SteamButtons.X, SteamButtons.Y,
        SteamButtons.LeftBumper, SteamButtons.RightBumper,
        SteamButtons.LeftTriggerClick, SteamButtons.RightTriggerClick,
        SteamButtons.View, SteamButtons.Menu, SteamButtons.Steam,
        SteamButtons.LeftStickClick,
        SteamButtons.DpadUp, SteamButtons.DpadDown, SteamButtons.DpadLeft, SteamButtons.DpadRight,
        SteamButtons.L4, SteamButtons.R4,
        SteamButtons.LeftPadClick, SteamButtons.RightPadClick,
        SteamButtons.LeftPadTouch, SteamButtons.RightPadTouch,
    ];

    public static readonly SteamButtons[] TritonButtons =
    [
        SteamButtons.A, SteamButtons.B, SteamButtons.X, SteamButtons.Y,
        SteamButtons.LeftBumper, SteamButtons.RightBumper,
        SteamButtons.LeftTriggerClick, SteamButtons.RightTriggerClick,
        SteamButtons.View, SteamButtons.Menu, SteamButtons.Steam, SteamButtons.QuickAccess,
        SteamButtons.LeftStickClick, SteamButtons.RightStickClick,
        SteamButtons.DpadUp, SteamButtons.DpadDown, SteamButtons.DpadLeft, SteamButtons.DpadRight,
        SteamButtons.L4, SteamButtons.R4, SteamButtons.L5, SteamButtons.R5,
        SteamButtons.LeftPadClick, SteamButtons.RightPadClick,
        SteamButtons.LeftPadTouch, SteamButtons.RightPadTouch,
        SteamButtons.LeftStickTouch, SteamButtons.RightStickTouch,
        SteamButtons.LeftGripTouch, SteamButtons.RightGripTouch,
    ];

    public static SteamButtons[] ButtonsFor(ControllerFamily f) =>
        f == ControllerFamily.Original ? OriginalButtons : TritonButtons;
}
