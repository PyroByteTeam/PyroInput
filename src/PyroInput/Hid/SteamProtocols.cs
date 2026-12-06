using System.Buffers.Binary;
using HidSharp;
using PyroInput.Core;

namespace PyroInput.Hid;

public enum PacketKind { Ignored, State, Connected, Disconnected, Battery }

/// <summary>Charger state from the battery report. Only the 2026 controller reports it.</summary>
public enum ChargeState { Unknown, Discharging, Charging, Charged }

public readonly record struct BatteryStatus(int Level, ChargeState Charge)
{
    public static BatteryStatus None => new(-1, ChargeState.Unknown);
}

/// <summary>
/// Wire protocol for one family of Valve controllers. Report layouts follow SDL's
/// hidapi Steam drivers (SDL_hidapi_steam.c / SDL_hidapi_steam_triton.c).
/// HidSharp buffers always start with the report ID byte.
/// </summary>
public abstract class SteamProtocol
{
    public abstract ControllerFamily Family { get; }

    /// <summary>Turns off "lizard mode" (keyboard/mouse emulation) so only raw gamepad data is sent.</summary>
    public abstract void EnterGamepadMode(HidWriter w);

    /// <summary>Called every ~3s while connected; some firmwares re-enable lizard mode on their own.</summary>
    public virtual void Maintain(HidWriter w) { }

    /// <summary>Gives the controller back to the OS/Steam in its default state.</summary>
    public abstract void RestoreLizardMode(HidWriter w);

    public abstract PacketKind Parse(ReadOnlySpan<byte> report, ref RawState state, out BatteryStatus battery);

    /// <summary>low/high are 0..1. Called every ~40 ms while non-zero (both protocols time out on their own).</summary>
    public abstract void Rumble(HidWriter w, float low, float high);

    /// <summary>
    /// Plays an audible tone on both haptic actuators, the way Steam plays its chimes: the actuator is
    /// pulsed at the note's frequency, so it sounds like a small speaker. Returns false if unsupported.
    /// </summary>
    public virtual bool Tone(HidWriter w, double hz, int ms) => false;

    /// <summary>Haptic pulse train (on/off in µs) for a square wave at hz lasting ms.</summary>
    protected static (ushort On, ushort Off, ushort Count) ToneTiming(double hz, int ms)
    {
        ushort half = (ushort)Math.Clamp(500_000 / hz, 50, 30_000);
        ushort count = (ushort)Math.Clamp(hz * ms / 1000, 1, ushort.MaxValue);
        return (half, half, count);
    }

    protected static float Axis(short v) => Math.Clamp(v / 32767f, -1f, 1f);
}

/// <summary>Serializes writes to a HID stream and pads buffers to the device's report sizes.</summary>
public sealed class HidWriter(HidStream stream, HidDevice device)
{
    private readonly Lock _gate = new();
    // Windows requires the buffer to be exactly the declared report length (64 on the 2026 model, 65 on the original).
    private readonly int _featureLen = device.GetMaxFeatureReportLength() is > 0 and var n ? n : 65;
    private readonly int _outputLen = Math.Max(1, device.GetMaxOutputReportLength());

    public bool Feature(ReadOnlySpan<byte> data)
    {
        var buf = new byte[_featureLen];
        data[..Math.Min(data.Length, buf.Length)].CopyTo(buf);
        lock (_gate)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try { stream.SetFeature(buf); return true; }
                catch (IOException) { Thread.Sleep(2); } // wireless receivers transiently "fail"
                catch (ObjectDisposedException) { return false; }
            }
        }
        return false;
    }

    public bool Output(ReadOnlySpan<byte> data)
    {
        var buf = new byte[Math.Max(_outputLen, data.Length)];
        data.CopyTo(buf);
        lock (_gate)
        {
            try { stream.Write(buf); return true; }
            catch (Exception e) when (e is IOException or ObjectDisposedException or TimeoutException) { return false; }
        }
    }
}

/// <summary>Original (2015) Steam Controller, wired PID 0x1102 or receiver PID 0x1142.</summary>
public sealed class OriginalProtocol : SteamProtocol
{
    private const byte IdClearDigitalMappings = 0x81;
    private const byte IdSetDefaultDigitalMappings = 0x85;
    private const byte IdSetSettingsValues = 0x87;
    private const byte IdLoadDefaultSettings = 0x8E;
    private const byte IdTriggerHapticPulse = 0x8F;

    private const byte SettingLeftTrackpadMode = 7;
    private const byte SettingRightTrackpadMode = 8;
    private const byte SettingSmoothAbsoluteMouse = 24;
    private const byte SettingWirelessPacketVersion = 49;
    private const byte SettingSleepInactivityTimeout = 50;
    private const ushort TrackpadNone = 7;
    private const ushort TrackpadAbsoluteMouse = 0;

    // Raw button masks (SDL_hidapi_steam.c)
    private const uint RightTrigger = 0x000001, LeftTrigger = 0x000002, RightBumper = 0x000004, LeftBumper = 0x000008,
        North = 0x000010, East = 0x000020, West = 0x000040, South = 0x000080,
        DUp = 0x000100, DRight = 0x000200, DLeft = 0x000400, DDown = 0x000800,
        MenuMask = 0x001000, SteamMask = 0x002000, EscapeMask = 0x004000,
        BackLeft = 0x008000, BackRight = 0x010000,
        LeftPadClicked = 0x020000, RightPadClicked = 0x040000,
        LeftPadFingerDown = 0x080000, RightPadFingerDown = 0x100000,
        JoystickButton = 0x400000, LeftPadAndJoystick = 0x800000;

    private short _prevStickX, _prevStickY, _prevPadX, _prevPadY;
    private uint _lastPacketNum;

    public override ControllerFamily Family => ControllerFamily.Original;

    public override void EnterGamepadMode(HidWriter w)
    {
        w.Feature([0x00, IdClearDigitalMappings, 0x00]);
        w.Feature([0x00, IdLoadDefaultSettings, 0x00]);
        Span<byte> buf = stackalloc byte[3 + 5 * 3];
        buf[0] = 0x00; buf[1] = IdSetSettingsValues; buf[2] = 5 * 3;
        int i = 3;
        Add(buf, ref i, SettingWirelessPacketVersion, 2);
        Add(buf, ref i, SettingLeftTrackpadMode, TrackpadNone);
        Add(buf, ref i, SettingRightTrackpadMode, TrackpadNone);
        Add(buf, ref i, SettingSmoothAbsoluteMouse, 0);
        Add(buf, ref i, SettingSleepInactivityTimeout, 900);
        w.Feature(buf);
    }

    public override void RestoreLizardMode(HidWriter w)
    {
        w.Feature([0x00, IdSetDefaultDigitalMappings, 0x00]);
        w.Feature([0x00, IdLoadDefaultSettings, 0x00]);
        Span<byte> buf = stackalloc byte[3 + 3];
        buf[0] = 0x00; buf[1] = IdSetSettingsValues; buf[2] = 3;
        int i = 3;
        Add(buf, ref i, SettingRightTrackpadMode, TrackpadAbsoluteMouse);
        w.Feature(buf);
    }

    private static void Add(Span<byte> buf, ref int i, byte setting, ushort value)
    {
        buf[i++] = setting;
        buf[i++] = (byte)(value & 0xFF);
        buf[i++] = (byte)(value >> 8);
    }

    public override void Rumble(HidWriter w, float low, float high)
    {
        // Two linear actuators under the pads: left pad = heavy motor, right pad = light motor.
        Pulse(w, side: 1, low);
        Pulse(w, side: 0, high);
    }

    public override bool Tone(HidWriter w, double hz, int ms)
    {
        var (on, off, count) = ToneTiming(hz, ms);
        return PulseRaw(w, 0, on, off, count) & PulseRaw(w, 1, on, off, count);
    }

    private static bool PulseRaw(HidWriter w, byte side, ushort on, ushort off, ushort count)
    {
        Span<byte> buf = stackalloc byte[10];
        buf[0] = 0x00; buf[1] = IdTriggerHapticPulse; buf[2] = 7; buf[3] = side;
        BinaryPrimitives.WriteUInt16LittleEndian(buf[4..], on);
        BinaryPrimitives.WriteUInt16LittleEndian(buf[6..], off);
        BinaryPrimitives.WriteUInt16LittleEndian(buf[8..], count);
        return w.Feature(buf);
    }

    private static void Pulse(HidWriter w, byte side, float level)
    {
        if (level <= 0.01f) return;
        ushort on = (ushort)(80 + level * 520);          // µs actuator on
        ushort off = (ushort)(60 + (1 - level) * 900);   // µs actuator off
        ushort count = (ushort)Math.Clamp(50_000 / (on + off), 1, 500); // cover ~50 ms
        PulseRaw(w, side, on, off, count);
    }

    public override PacketKind Parse(ReadOnlySpan<byte> report, ref RawState s, out BatteryStatus battery)
    {
        battery = BatteryStatus.None;
        if (report.Length < 2) return PacketKind.Ignored;
        var p = report[1..]; // skip report ID 0
        if (p.Length < 5 || p[0] != 0x01 || p[1] != 0x00) return PacketKind.Ignored;

        switch (p[2])
        {
            case 0x03: // wireless event
                return p[4] == 1 ? PacketKind.Disconnected : PacketKind.Connected;
            case 0x04: // status
                if (p.Length > 14) { battery = new(Math.Clamp((int)p[14], 0, 100), ChargeState.Unknown); return PacketKind.Battery; }
                return PacketKind.Ignored;
            case 0x01: break;
            default: return PacketKind.Ignored;
        }
        if (p.Length < 28) return PacketKind.Ignored;

        uint packetNum = BinaryPrimitives.ReadUInt32LittleEndian(p[4..]);
        if (packetNum == _lastPacketNum && packetNum != 0) return PacketKind.State;
        _lastPacketNum = packetNum;

        uint raw = (uint)(p[8] | p[9] << 8 | p[10] << 16);
        byte trigL = p[11], trigR = p[12];
        short lx = BinaryPrimitives.ReadInt16LittleEndian(p[16..]);
        short ly = BinaryPrimitives.ReadInt16LittleEndian(p[18..]);
        short rx = BinaryPrimitives.ReadInt16LittleEndian(p[20..]);
        short ry = BinaryPrimitives.ReadInt16LittleEndian(p[22..]);

        // The left stick and left pad share one pair of axes; firmware flags tell us which.
        short stickX, stickY, padX, padY;
        bool both = (raw & LeftPadAndJoystick) != 0;
        if ((raw & LeftPadFingerDown) != 0)
        {
            padX = _prevPadX = lx; padY = _prevPadY = ly;
            if (both) { stickX = _prevStickX; stickY = _prevStickY; }
            else { stickX = stickY = 0; _prevStickX = _prevStickY = 0; }
        }
        else
        {
            stickX = _prevStickX = lx; stickY = _prevStickY = ly;
            if (both) { padX = _prevPadX; padY = _prevPadY; }
            else
            {
                padX = padY = 0; _prevPadX = _prevPadY = 0;
                // Older firmware reports a stick click as a left-pad click when the pad is idle.
                if ((raw & LeftPadClicked) != 0) { raw &= ~LeftPadClicked; raw |= JoystickButton; }
            }
        }
        if (both) raw |= LeftPadFingerDown;

        var b = SteamButtons.None;
        void Map(uint mask, SteamButtons to) { if ((raw & mask) != 0) b |= to; }
        Map(South, SteamButtons.A); Map(East, SteamButtons.B); Map(West, SteamButtons.X); Map(North, SteamButtons.Y);
        Map(LeftBumper, SteamButtons.LeftBumper); Map(RightBumper, SteamButtons.RightBumper);
        Map(LeftTrigger, SteamButtons.LeftTriggerClick); Map(RightTrigger, SteamButtons.RightTriggerClick);
        Map(MenuMask, SteamButtons.View); Map(EscapeMask, SteamButtons.Menu); Map(SteamMask, SteamButtons.Steam);
        Map(DUp, SteamButtons.DpadUp); Map(DDown, SteamButtons.DpadDown); Map(DLeft, SteamButtons.DpadLeft); Map(DRight, SteamButtons.DpadRight);
        Map(BackLeft, SteamButtons.L4); Map(BackRight, SteamButtons.R4);
        Map(LeftPadClicked, SteamButtons.LeftPadClick); Map(RightPadClicked, SteamButtons.RightPadClick);
        Map(LeftPadFingerDown, SteamButtons.LeftPadTouch); Map(RightPadFingerDown, SteamButtons.RightPadTouch);
        Map(JoystickButton, SteamButtons.LeftStickClick);

        bool rightTouch = (raw & RightPadFingerDown) != 0;
        s.Buttons = b;
        s.LeftStickX = Axis(stickX); s.LeftStickY = Axis(stickY);
        s.RightStickX = s.RightStickY = 0; // no right stick on this model
        s.LeftPadX = Axis(padX); s.LeftPadY = Axis(padY);
        s.RightPadX = rightTouch ? Axis(rx) : 0; s.RightPadY = rightTouch ? Axis(ry) : 0;
        s.LeftTrigger = trigL / 255f; s.RightTrigger = trigR / 255f;
        return PacketKind.State;
    }
}

/// <summary>2026 Steam Controller ("Triton"): wired 0x1302, BLE 0x1303, puck 0x1304/0x1305.</summary>
public sealed class TritonProtocol : SteamProtocol
{
    private const byte StateReport = 0x42, BatteryReport = 0x43, StateBle = 0x45, WirelessX = 0x46,
        StateTimestamp = 0x47, Wireless = 0x79;
    private const byte IdSetSettingsValues = 0x87;
    private const byte SettingLizardMode = 9;
    private const byte OutHapticRumble = 0x80;

    private const uint A_ = 0x1, B_ = 0x2, X_ = 0x4, Y_ = 0x8, Qam = 0x10, R3 = 0x20, ViewBit = 0x40, R4_ = 0x80,
        R5_ = 0x100, R_ = 0x200, DDown = 0x400, DRight = 0x800, DLeft = 0x1000, DUp = 0x2000, MenuBit = 0x4000,
        L3 = 0x8000, SteamBit = 0x10000, L4_ = 0x20000, L5_ = 0x40000, L_ = 0x80000,
        RStickTouch = 0x100000, RPadTouch = 0x200000, RPadClick = 0x400000, RTrigClick = 0x800000,
        LStickTouch = 0x1000000, LPadTouch = 0x2000000, LPadClick = 0x4000000, LTrigClick = 0x8000000,
        RGripTouch = 0x10000000, LGripTouch = 0x20000000;

    public override ControllerFamily Family => ControllerFamily.Triton;

    public override void EnterGamepadMode(HidWriter w) => SetLizard(w, on: false);
    public override void Maintain(HidWriter w) => SetLizard(w, on: false);
    public override void RestoreLizardMode(HidWriter w) => SetLizard(w, on: true);

    private static void SetLizard(HidWriter w, bool on) =>
        w.Feature([0x01, IdSetSettingsValues, 3, SettingLizardMode, (byte)(on ? 1 : 0), 0]);

    public override void Rumble(HidWriter w, float low, float high)
    {
        Span<byte> buf = stackalloc byte[10];
        buf[0] = OutHapticRumble;
        buf[1] = 0; // type
        BinaryPrimitives.WriteUInt16LittleEndian(buf[2..], 0); // intensity
        BinaryPrimitives.WriteUInt16LittleEndian(buf[4..], (ushort)(Math.Clamp(low, 0, 1) * 65535));
        buf[6] = 0; // left gain
        BinaryPrimitives.WriteUInt16LittleEndian(buf[7..], (ushort)(Math.Clamp(high, 0, 1) * 65535));
        buf[9] = 0; // right gain
        w.Output(buf);
    }

    // The 2026 controller has a native tone generator, driven by a short output report
    // (MsgHapticLfoTone in SDL's controller_structs.h). With no LFO it plays a steady tone.
    private const byte OutHapticLfoTone = 0x83;

    public override bool Tone(HidWriter w, double hz, int ms)
    {
        bool ok = true;
        Span<byte> buf = stackalloc byte[10];
        // Side encoding for output reports isn't documented; 1 = left and 2 = right matches the
        // feature-report haptic message, so address each actuator on its own.
        for (byte side = 1; side <= 2; side++)
        {
            buf[0] = OutHapticLfoTone;
            buf[1] = side;
            buf[2] = 0; // gain, dB
            BinaryPrimitives.WriteUInt16LittleEndian(buf[3..], (ushort)Math.Clamp(hz, 20, 20_000));
            BinaryPrimitives.WriteUInt16LittleEndian(buf[5..], (ushort)Math.Clamp(ms, 1, 10_000));
            BinaryPrimitives.WriteUInt16LittleEndian(buf[7..], 0); // LFO frequency
            buf[9] = 0; // LFO depth, percent
            ok &= w.Output(buf);
        }
        return ok;
    }

    // EChargeState from SDL's controller_structs.h: Reset, Discharging, Charging, SrcValidate, ChargingDone.
    // Charging covers both the USB cable and the puck's charging cradle.
    private static ChargeState ToChargeState(byte v) => v switch
    {
        1 => ChargeState.Discharging,
        2 => ChargeState.Charging,
        4 => ChargeState.Charged,
        _ => ChargeState.Unknown,
    };

    public override PacketKind Parse(ReadOnlySpan<byte> r, ref RawState s, out BatteryStatus battery)
    {
        battery = BatteryStatus.None;
        if (r.Length < 2) return PacketKind.Ignored;
        switch (r[0])
        {
            case Wireless:
            case WirelessX:
                return r[1] switch { 1 => PacketKind.Disconnected, 2 => PacketKind.Connected, _ => PacketKind.Ignored };
            case BatteryReport:
                if (r.Length < 3) return PacketKind.Ignored;
                battery = new(Math.Clamp((int)r[2], 0, 100), ToChargeState(r[1]));
                return PacketKind.Battery;
            case StateReport:
            case StateBle:
            case StateTimestamp:
                break;
            default:
                return PacketKind.Ignored;
        }

        bool ts = r[0] == StateTimestamp;
        int padBase = ts ? 20 : 18;
        if (r.Length < padBase + 12) return PacketKind.Ignored;

        uint raw = BinaryPrimitives.ReadUInt32LittleEndian(r[2..]);
        short tl = BinaryPrimitives.ReadInt16LittleEndian(r[6..]);
        short tr = BinaryPrimitives.ReadInt16LittleEndian(r[8..]);
        short lsx = BinaryPrimitives.ReadInt16LittleEndian(r[10..]);
        short lsy = BinaryPrimitives.ReadInt16LittleEndian(r[12..]);
        short rsx = BinaryPrimitives.ReadInt16LittleEndian(r[14..]);
        short rsy = BinaryPrimitives.ReadInt16LittleEndian(r[16..]);
        short lpx = BinaryPrimitives.ReadInt16LittleEndian(r[padBase..]);
        short lpy = BinaryPrimitives.ReadInt16LittleEndian(r[(padBase + 2)..]);
        short rpx = BinaryPrimitives.ReadInt16LittleEndian(r[(padBase + 6)..]);
        short rpy = BinaryPrimitives.ReadInt16LittleEndian(r[(padBase + 8)..]);

        var b = SteamButtons.None;
        void Map(uint mask, SteamButtons to) { if ((raw & mask) != 0) b |= to; }
        Map(A_, SteamButtons.A); Map(B_, SteamButtons.B); Map(X_, SteamButtons.X); Map(Y_, SteamButtons.Y);
        Map(L_, SteamButtons.LeftBumper); Map(R_, SteamButtons.RightBumper);
        Map(MenuBit, SteamButtons.View); Map(ViewBit, SteamButtons.Menu); // matches SDL's Back/Start assignment
        Map(SteamBit, SteamButtons.Steam); Map(Qam, SteamButtons.QuickAccess);
        Map(L3, SteamButtons.LeftStickClick); Map(R3, SteamButtons.RightStickClick);
        Map(DUp, SteamButtons.DpadUp); Map(DDown, SteamButtons.DpadDown); Map(DLeft, SteamButtons.DpadLeft); Map(DRight, SteamButtons.DpadRight);
        Map(L4_, SteamButtons.L4); Map(R4_, SteamButtons.R4); Map(L5_, SteamButtons.L5); Map(R5_, SteamButtons.R5);
        Map(LPadClick, SteamButtons.LeftPadClick); Map(RPadClick, SteamButtons.RightPadClick);
        Map(LPadTouch, SteamButtons.LeftPadTouch); Map(RPadTouch, SteamButtons.RightPadTouch);
        Map(LTrigClick, SteamButtons.LeftTriggerClick); Map(RTrigClick, SteamButtons.RightTriggerClick);
        Map(LStickTouch, SteamButtons.LeftStickTouch); Map(RStickTouch, SteamButtons.RightStickTouch);
        Map(LGripTouch, SteamButtons.LeftGripTouch); Map(RGripTouch, SteamButtons.RightGripTouch);

        bool lTouch = (raw & LPadTouch) != 0, rTouch = (raw & RPadTouch) != 0;
        s.Buttons = b;
        s.LeftTrigger = Math.Clamp(tl / 32767f, 0f, 1f);
        s.RightTrigger = Math.Clamp(tr / 32767f, 0f, 1f);
        s.LeftStickX = Axis(lsx); s.LeftStickY = Axis(lsy);
        s.RightStickX = Axis(rsx); s.RightStickY = Axis(rsy);
        s.LeftPadX = lTouch ? Axis(lpx) : 0; s.LeftPadY = lTouch ? Axis(lpy) : 0;
        s.RightPadX = rTouch ? Axis(rpx) : 0; s.RightPadY = rTouch ? Axis(rpy) : 0;
        return PacketKind.State;
    }
}
