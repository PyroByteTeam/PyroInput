using System.ComponentModel;
using System.Diagnostics;
using PyroInput.Hid;

namespace PyroInput.Core;

/// <summary>A physical controller, its profile and (while emulating) its virtual Xbox pad.</summary>
public sealed class ControllerSession : IDisposable
{
    private readonly VirtualBus _bus;
    private readonly Lock _gate = new();
    private VirtualXboxPad? _pad;
    private RawState _raw;
    private XboxState _out;
    private long _packets;
    private Timer? _saveTimer;
    private bool _everConnected;

    public SteamEndpoint Endpoint { get; }
    public Profile Profile { get; }

    public bool IsConnected => Endpoint.IsConnected;
    public bool IsEmulating => _pad != null;
    public int XInputSlot => _pad?.UserIndex ?? -1;
    public long PacketCount => Interlocked.Read(ref _packets);

    /// <summary>Raised (on any thread) when connection or emulation state changes.</summary>
    public event Action<ControllerSession>? StatusChanged;

    public ControllerSession(SteamEndpoint endpoint, VirtualBus bus)
    {
        Endpoint = endpoint;
        _bus = bus;
        Profile = ProfileStore.Load(endpoint.Key, endpoint.Family);
        Endpoint.RestoreLizardOnExit = Profile.RestoreLizardOnExit;

        Profile.PropertyChanged += OnProfileChanged;
        Profile.BindingsChanged += ScheduleSave;
        foreach (var s in new INotifyPropertyChanged[]
                 { Profile.LeftStick, Profile.RightStick, Profile.LeftPad, Profile.RightPad, Profile.LeftTrigger, Profile.RightTrigger })
            s.PropertyChanged += (_, _) => ScheduleSave();

        Endpoint.StateReceived += OnState;
        Endpoint.ConnectionChanged += _ => { _everConnected |= Endpoint.IsConnected; UpdatePad(); StatusChanged?.Invoke(this); };
    }

    public (RawState raw, XboxState output) Snapshot()
    {
        lock (_gate) return (_raw, _out);
    }

    private void OnState(SteamEndpoint _, RawState s)
    {
        var o = InputMapper.Map(s, Profile);
        lock (_gate) { _raw = s; _out = o; }
        Interlocked.Increment(ref _packets);
        _pad?.Submit(o);
    }

    private void OnProfileChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Profile.EmulationEnabled)) UpdatePad();
        if (e.PropertyName == nameof(Profile.RestoreLizardOnExit)) Endpoint.RestoreLizardOnExit = Profile.RestoreLizardOnExit;
        ScheduleSave();
    }

    /// <summary>Plugs the virtual pad in when connected + enabled, unplugs it otherwise.</summary>
    public void UpdatePad()
    {
        bool want = Endpoint.IsConnected && Profile.EmulationEnabled && _bus.IsAvailable;
        lock (_gate)
        {
            if (want && _pad == null)
            {
                try
                {
                    _pad = _bus.CreatePad();
                    if (_pad != null)
                        _pad.Rumble += (lo, hi) =>
                        {
                            float k = (float)Profile.RumbleStrength;
                            Endpoint.SetRumble(lo * k, hi * k);
                        };
                }
                catch (Exception e)
                {
                    Debug.WriteLine($"Virtual pad failed: {e}");
                    _pad = null;
                }
            }
            else if (!want && _pad != null)
            {
                _pad.Dispose();
                _pad = null;
                Endpoint.SetRumble(0, 0);
            }
        }
        StatusChanged?.Invoke(this);
    }

    private void ScheduleSave()
    {
        _saveTimer ??= new Timer(_ => ProfileStore.Save(Endpoint.Key, Profile));
        _saveTimer.Change(500, Timeout.Infinite);
    }

    public void Dispose()
    {
        _saveTimer?.Dispose();
        if (_everConnected) ProfileStore.Save(Endpoint.Key, Profile); // don't litter profiles for empty receiver slots
        lock (_gate)
        {
            _pad?.Dispose();
            _pad = null;
        }
        Endpoint.Dispose();
    }
}
