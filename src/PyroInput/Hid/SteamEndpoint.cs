using System.Diagnostics;
using System.Text.RegularExpressions;
using HidSharp;
using PyroInput.Core;

namespace PyroInput.Hid;

/// <summary>
/// One HID interface that can carry one controller: a wired controller, or one slot of a
/// wireless receiver (each receiver exposes up to four). Reads on its own thread.
/// </summary>
public sealed partial class SteamEndpoint : IDisposable
{
    public const int ValveVid = 0x28DE;

    private readonly HidDevice _device;
    private readonly SteamProtocol _protocol;
    private HidStream? _stream;
    private HidWriter? _writer;
    private Thread? _thread;
    private Timer? _rumbleTimer;
    private volatile bool _running;
    private long _lastMaintain;
    private float _rumbleLow, _rumbleHigh;

    public string Path { get; }
    public int ProductId { get; }
    public int Interface { get; }
    public ControllerFamily Family => _protocol.Family;
    public ConnectionKind Connection { get; }
    public string Key { get; }
    public string Serial { get; }

    public bool IsConnected { get; private set; }
    public int Battery { get; private set; } = -1;
    public ChargeState Charge { get; private set; }
    public bool RestoreLizardOnExit { get; set; } = true;

    /// <summary>Raised on the reader thread for every state packet.</summary>
    public event Action<SteamEndpoint, RawState>? StateReceived;
    public event Action<SteamEndpoint>? ConnectionChanged;
    public event Action<SteamEndpoint>? Removed;

    private SteamEndpoint(HidDevice device, SteamProtocol protocol, ConnectionKind kind, int iface)
    {
        _device = device;
        _protocol = protocol;
        Path = device.DevicePath;
        ProductId = device.ProductID;
        Interface = iface;
        Connection = kind;
        string serial;
        try { serial = device.GetSerialNumber(); } catch { serial = ""; }
        Serial = serial;
        var stable = string.IsNullOrWhiteSpace(serial) ? Path.GetHashCode().ToString("x8") : serial;
        Key = $"{ProductId:x4}-{stable}-{iface}";
    }

    [GeneratedRegex(@"[&#]mi_([0-9a-f]{2})", RegexOptions.IgnoreCase)]
    private static partial Regex InterfaceRegex();

    /// <summary>Returns an endpoint if this HID device is a Valve controller interface we understand.</summary>
    public static SteamEndpoint? TryCreate(HidDevice d)
    {
        if (d.VendorID != ValveVid) return null;
        // Skip the keyboard/mouse "lizard mode" collections; controller data uses the vendor collection.
        try { if (d.GetMaxInputReportLength() < 30 || d.GetMaxFeatureReportLength() == 0) return null; }
        catch { return null; }
        var m = InterfaceRegex().Match(d.DevicePath);
        int iface = m.Success ? Convert.ToInt32(m.Groups[1].Value, 16) : -1;

        switch (d.ProductID)
        {
            case 0x1102: // original, USB cable
                return iface == 2 ? new SteamEndpoint(d, new OriginalProtocol(), ConnectionKind.Usb, iface) : null;
            case 0x1142: // original receiver: interfaces 1-4 are controller slots
                return iface is >= 1 and <= 4 ? new SteamEndpoint(d, new OriginalProtocol(), ConnectionKind.Receiver, iface) : null;
            case 0x1302: // 2026 controller, USB cable
                return new SteamEndpoint(d, new TritonProtocol(), ConnectionKind.Usb, iface);
            case 0x1303: // 2026 controller, Bluetooth
                return new SteamEndpoint(d, new TritonProtocol(), ConnectionKind.Bluetooth, iface);
            case 0x1304: // 2026 puck (Proteus / Nereid): interfaces 2-5 are controller slots
            case 0x1305:
                return iface is >= 2 and <= 5 ? new SteamEndpoint(d, new TritonProtocol(), ConnectionKind.Receiver, iface) : null;
            default:
                return null;
        }
    }

    /// <summary>Opens the HID interface (shared, so Steam and others can still see it).</summary>
    public bool Open()
    {
        var cfg = new OpenConfiguration();
        cfg.SetOption(OpenOption.Exclusive, false);
        cfg.SetOption(OpenOption.Interruptible, true);
        if (!_device.TryOpen(cfg, out var stream)) return false;
        _stream = stream;
        _stream.ReadTimeout = 1000;
        _writer = new HidWriter(stream, _device);
        return true;
    }

    /// <summary>Starts the reader thread. Subscribe to events before calling this.</summary>
    public void BeginReading()
    {
        if (_stream == null || _running) return;
        _running = true;
        _thread = new Thread(ReadLoop) { IsBackground = true, Name = $"PyroInput HID {Key}", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        _rumbleTimer = new Timer(_ => RumbleTick(), null, 40, 40);
    }

    public void SetRumble(float low, float high)
    {
        _rumbleLow = Math.Clamp(low, 0, 1);
        _rumbleHigh = Math.Clamp(high, 0, 1);
        if (_rumbleLow <= 0 && _rumbleHigh <= 0 && IsConnected && _writer != null && Family == ControllerFamily.Triton)
            _protocol.Rumble(_writer, 0, 0); // stop immediately
    }

    // Rising C major arpeggio (C6, E6, G6, C7): high enough to be heard clearly through the actuators.
    private static readonly (double Hz, int Ms)[] IdentifyChime = [(1046.5, 110), (1318.5, 110), (1568.0, 110), (2093.0, 220)];
    private int _identifying;

    /// <summary>
    /// Short buzz so the user can tell which physical controller is which. With sound, a chime is
    /// played on the haptic actuators right after the buzz.
    /// </summary>
    public void Identify(bool withSound)
    {
        if (Interlocked.Exchange(ref _identifying, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try
            {
                SetRumble(0.6f, 0.6f);
                await Task.Delay(350);
                SetRumble(0, 0);
                if (!withSound) return;
                await Task.Delay(60);
                foreach (var (hz, ms) in IdentifyChime)
                {
                    if (!IsConnected || _writer == null || !_protocol.Tone(_writer, hz, ms)) break;
                    await Task.Delay(ms + 15);
                }
            }
            catch { /* best effort */ }
            finally { Volatile.Write(ref _identifying, 0); }
        });
    }

    private void RumbleTick()
    {
        if (!IsConnected || _writer == null) return;
        float lo = _rumbleLow, hi = _rumbleHigh;
        if (lo > 0 || hi > 0) _protocol.Rumble(_writer, lo, hi);
    }

    private void SetConnected(bool connected)
    {
        if (IsConnected == connected) return;
        IsConnected = connected;
        if (connected && _writer != null)
        {
            _protocol.EnterGamepadMode(_writer);
            _lastMaintain = Stopwatch.GetTimestamp();
        }
        ConnectionChanged?.Invoke(this);
    }

    private void ReadLoop()
    {
        var buf = new byte[Math.Max(65, _device.GetMaxInputReportLength())];
        var state = new RawState();
        try
        {
            while (_running)
            {
                int n;
                try { n = _stream!.Read(buf, 0, buf.Length); }
                catch (TimeoutException) { continue; }
                if (n <= 0) continue;

                var kind = _protocol.Parse(buf.AsSpan(0, n), ref state, out var battery);
                switch (kind)
                {
                    case PacketKind.State:
                        if (!IsConnected) SetConnected(true); // may have missed the wireless event
                        StateReceived?.Invoke(this, state);
                        break;
                    case PacketKind.Connected:
                        SetConnected(true);
                        break;
                    case PacketKind.Disconnected:
                        SetConnected(false);
                        Charge = ChargeState.Unknown;
                        break;
                    case PacketKind.Battery:
                        Battery = battery.Level;
                        Charge = battery.Charge;
                        break;
                }

                if (IsConnected && Stopwatch.GetElapsedTime(_lastMaintain).TotalSeconds >= 3)
                {
                    _lastMaintain = Stopwatch.GetTimestamp();
                    _protocol.Maintain(_writer!);
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // Unplugged or closed.
        }
        finally
        {
            bool unexpected = _running;
            _running = false;
            if (IsConnected) { IsConnected = false; ConnectionChanged?.Invoke(this); }
            if (unexpected) Removed?.Invoke(this);
        }
    }

    public void Dispose()
    {
        if (_stream == null) return;
        var wasRunning = _running;
        _running = false;
        _rumbleTimer?.Dispose();
        try
        {
            if (wasRunning && IsConnected && _writer != null)
            {
                if (Family == ControllerFamily.Triton) _protocol.Rumble(_writer, 0, 0);
                if (RestoreLizardOnExit) _protocol.RestoreLizardMode(_writer);
            }
        }
        catch { /* best effort */ }
        try { _stream.Dispose(); } catch { }
        _thread?.Join(1500);
        _stream = null;
    }
}
