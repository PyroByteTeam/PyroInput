using System.Runtime.InteropServices;

namespace PyroInput.Core;

/// <summary>Spots Steam's desktop layout: the cursor following the right thumbstick while it is held.</summary>
public sealed class DesktopInputDetector
{
    private const float Deflection = 0.5f;
    private const int HitsNeeded = 15; // ~0.25 s of matching movement at 60 ticks per second

    private POINT _last;
    private bool _hasLast;
    private int _hits;

    /// <summary>Feed one UI tick. Returns true once the cursor has kept following the stick.</summary>
    /// <param name="x">Right stick X, -1..1.</param>
    /// <param name="y">Right stick Y, -1..1, up is positive.</param>
    public bool Update(float x, float y)
    {
        if (!GetCursorPos(out var p)) return false;
        int dx = p.X - _last.X, dy = p.Y - _last.Y;
        bool hadLast = _hasLast;
        _last = p;
        _hasLast = true;

        if (x * x + y * y < Deflection * Deflection) { _hits = 0; return false; }
        if (!hadLast) return false;

        // Screen Y grows downward, stick Y grows upward.
        bool follows = (dx != 0 && Math.Sign(dx) == Math.Sign(x) && Math.Abs(x) > 0.2f)
                    || (dy != 0 && Math.Sign(dy) == -Math.Sign(y) && Math.Abs(y) > 0.2f);
        if (follows) _hits++;
        else if (dx != 0 || dy != 0) _hits = 0; // moving the other way: that's a real mouse
        else _hits = Math.Max(0, _hits - 1);     // a quiet frame now and then is just timing

        if (_hits < HitsNeeded) return false;
        _hits = 0;
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
}
