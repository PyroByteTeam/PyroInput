namespace PyroInput.Core;

/// <summary>
/// Keeps one PyroInput per user session. A second launch asks the first one to show its window;
/// the installer uses <see cref="QuitEventName"/> to close the app cleanly before replacing files.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\PyroByte.PyroInput";
    public const string ShowEventName = @"Local\PyroByte.PyroInput.Show";
    public const string QuitEventName = @"Local\PyroByte.PyroInput.Quit";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show;
    private readonly EventWaitHandle _quit;
    private readonly RegisteredWaitHandle? _showWait, _quitWait;

    public bool IsFirst { get; }

    public SingleInstance(Action onShow, Action onQuit)
    {
        _mutex = new Mutex(true, MutexName, out bool first);
        IsFirst = first;
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
        if (!first) return;
        _showWait = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => onShow(), null, Timeout.Infinite, false);
        _quitWait = ThreadPool.RegisterWaitForSingleObject(_quit, (_, _) => onQuit(), null, Timeout.Infinite, true);
    }

    /// <summary>Called by a second instance: bring the running one to the front.</summary>
    public void SignalShow() => _show.Set();

    public void Dispose()
    {
        _showWait?.Unregister(null);
        _quitWait?.Unregister(null);
        if (IsFirst) { try { _mutex.ReleaseMutex(); } catch { } }
        _mutex.Dispose();
        _show.Dispose();
        _quit.Dispose();
    }
}
