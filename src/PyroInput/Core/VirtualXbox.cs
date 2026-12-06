using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace PyroInput.Core;

/// <summary>Owns the connection to the ViGEmBus driver, which creates virtual XInput devices.</summary>
public sealed class VirtualBus : IDisposable
{
    private ViGEmClient? _client;

    public bool IsAvailable => _client != null;
    private string? _error;
    private bool _missing;

    /// <summary>Localized each time it is read, so it follows language changes.</summary>
    public string Status => _client != null ? Loc.T("BusReady")
        : _missing ? Loc.T("BusMissing")
        : _error != null ? Loc.F("BusError", _error)
        : Loc.T("BusNotInit");

    public static VirtualBus Open()
    {
        var bus = new VirtualBus();
        bus.Connect();
        return bus;
    }

    /// <summary>Tries to reach the driver again, for when it was installed while the app is running.</summary>
    public bool Connect()
    {
        if (_client != null) return true;
        try
        {
            _client = new ViGEmClient();
            _missing = false;
            _error = null;
        }
        catch (Nefarius.ViGEm.Client.Exceptions.VigemBusNotFoundException)
        {
            _missing = true;
        }
        catch (Exception e)
        {
            _error = e.Message;
        }
        return _client != null;
    }

    public VirtualXboxPad? CreatePad()
    {
        if (_client == null) return null;
        lock (this) return new VirtualXboxPad(_client.CreateXbox360Controller());
    }

    public void Dispose()
    {
        _client?.Dispose();
        _client = null;
    }
}

/// <summary>
/// A virtual Xbox controller that exists only while PyroInput keeps it plugged in.
/// Games see a normal XInput pad; unplugging it (or closing the app) removes it.
/// </summary>
public sealed class VirtualXboxPad : IDisposable
{
    private readonly IXbox360Controller _pad;
    private XboxState _last;
    private bool _hasLast;
    private bool _disposed;

    /// <summary>Raised when a game requests rumble; values are 0..1 (large/heavy, small/light).</summary>
    public event Action<float, float>? Rumble;

    /// <summary>XInput player slot 0-3, or -1 if not known yet.</summary>
    public int UserIndex { get; private set; } = -1;

    internal VirtualXboxPad(IXbox360Controller pad)
    {
        _pad = pad;
        _pad.AutoSubmitReport = false;
        _pad.FeedbackReceived += (_, e) =>
        {
            UserIndex = e.LedNumber;
            Rumble?.Invoke(e.LargeMotor / 255f, e.SmallMotor / 255f);
        };
        _pad.Connect();
        try { UserIndex = _pad.UserIndex; } catch { UserIndex = -1; }
    }

    public void Submit(in XboxState s)
    {
        if (_disposed) return;
        if (_hasLast && Same(s, _last)) return;
        _last = s; _hasLast = true;

        var b = s.Buttons;
        _pad.SetButtonState(Xbox360Button.A, b.HasFlag(XboxButtons.A));
        _pad.SetButtonState(Xbox360Button.B, b.HasFlag(XboxButtons.B));
        _pad.SetButtonState(Xbox360Button.X, b.HasFlag(XboxButtons.X));
        _pad.SetButtonState(Xbox360Button.Y, b.HasFlag(XboxButtons.Y));
        _pad.SetButtonState(Xbox360Button.LeftShoulder, b.HasFlag(XboxButtons.LeftShoulder));
        _pad.SetButtonState(Xbox360Button.RightShoulder, b.HasFlag(XboxButtons.RightShoulder));
        _pad.SetButtonState(Xbox360Button.Back, b.HasFlag(XboxButtons.Back));
        _pad.SetButtonState(Xbox360Button.Start, b.HasFlag(XboxButtons.Start));
        _pad.SetButtonState(Xbox360Button.Guide, b.HasFlag(XboxButtons.Guide));
        _pad.SetButtonState(Xbox360Button.LeftThumb, b.HasFlag(XboxButtons.LeftThumb));
        _pad.SetButtonState(Xbox360Button.RightThumb, b.HasFlag(XboxButtons.RightThumb));
        _pad.SetButtonState(Xbox360Button.Up, b.HasFlag(XboxButtons.Up));
        _pad.SetButtonState(Xbox360Button.Down, b.HasFlag(XboxButtons.Down));
        _pad.SetButtonState(Xbox360Button.Left, b.HasFlag(XboxButtons.Left));
        _pad.SetButtonState(Xbox360Button.Right, b.HasFlag(XboxButtons.Right));
        _pad.SetAxisValue(Xbox360Axis.LeftThumbX, Axis(s.LeftX));
        _pad.SetAxisValue(Xbox360Axis.LeftThumbY, Axis(s.LeftY));
        _pad.SetAxisValue(Xbox360Axis.RightThumbX, Axis(s.RightX));
        _pad.SetAxisValue(Xbox360Axis.RightThumbY, Axis(s.RightY));
        _pad.SetSliderValue(Xbox360Slider.LeftTrigger, (byte)Math.Round(Math.Clamp(s.LeftTrigger, 0, 1) * 255));
        _pad.SetSliderValue(Xbox360Slider.RightTrigger, (byte)Math.Round(Math.Clamp(s.RightTrigger, 0, 1) * 255));
        try { _pad.SubmitReport(); } catch { /* bus went away */ }
    }

    private static short Axis(float v) => (short)Math.Round(Math.Clamp(v, -1f, 1f) * 32767f);

    private static bool Same(in XboxState a, in XboxState b) =>
        a.Buttons == b.Buttons && Axis(a.LeftX) == Axis(b.LeftX) && Axis(a.LeftY) == Axis(b.LeftY) &&
        Axis(a.RightX) == Axis(b.RightX) && Axis(a.RightY) == Axis(b.RightY) &&
        (byte)(a.LeftTrigger * 255) == (byte)(b.LeftTrigger * 255) &&
        (byte)(a.RightTrigger * 255) == (byte)(b.RightTrigger * 255);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _pad.Disconnect(); } catch { }
    }
}
