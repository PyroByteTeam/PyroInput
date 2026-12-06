using HidSharp;
using PyroInput.Hid;

namespace PyroInput.Core;

/// <summary>Watches for Valve HID interfaces coming and going and keeps one session per interface.</summary>
public sealed class ControllerManager : IDisposable
{
    private readonly Dictionary<string, ControllerSession> _sessions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();
    private readonly Timer _rescan;
    private bool _disposed;

    public VirtualBus Bus { get; }

    public event Action<ControllerSession>? SessionAdded;
    public event Action<ControllerSession>? SessionRemoved;

    public ControllerManager(VirtualBus bus)
    {
        Bus = bus;
        _rescan = new Timer(_ => Scan());
        DeviceList.Local.Changed += (_, _) => _rescan.Change(400, Timeout.Infinite);
    }

    public void Start() => _rescan.Change(0, Timeout.Infinite);

    public IReadOnlyList<ControllerSession> Sessions
    {
        get { lock (_gate) return [.. _sessions.Values]; }
    }

    private void Scan()
    {
        if (_disposed) return;
        List<HidDevice> devices;
        try { devices = [.. DeviceList.Local.GetHidDevices(SteamEndpoint.ValveVid)]; }
        catch { return; }

        var present = new HashSet<string>(devices.Select(d => d.DevicePath), StringComparer.OrdinalIgnoreCase);
        var added = new List<ControllerSession>();
        var removed = new List<ControllerSession>();

        lock (_gate)
        {
            foreach (var path in _sessions.Keys.Where(p => !present.Contains(p)).ToList())
            {
                removed.Add(_sessions[path]);
                _sessions.Remove(path);
            }

            foreach (var d in devices)
            {
                if (_sessions.ContainsKey(d.DevicePath)) continue;
                SteamEndpoint? ep;
                try { ep = SteamEndpoint.TryCreate(d); } catch { ep = null; }
                if (ep == null || !ep.Open()) continue;

                var session = new ControllerSession(ep, Bus);
                ep.Removed += _ => OnEndpointRemoved(ep.Path);
                ep.BeginReading();
                _sessions[d.DevicePath] = session;
                added.Add(session);
            }
        }

        foreach (var s in removed) { s.Dispose(); SessionRemoved?.Invoke(s); }
        foreach (var s in added) SessionAdded?.Invoke(s);
    }

    private void OnEndpointRemoved(string path)
    {
        ControllerSession? s;
        lock (_gate)
        {
            if (!_sessions.Remove(path, out s)) return;
        }
        Task.Run(() => { s.Dispose(); SessionRemoved?.Invoke(s); });
    }

    public void Dispose()
    {
        _disposed = true;
        _rescan.Dispose();
        List<ControllerSession> all;
        lock (_gate) { all = [.. _sessions.Values]; _sessions.Clear(); }
        foreach (var s in all) s.Dispose();
        Bus.Dispose();
    }
}
