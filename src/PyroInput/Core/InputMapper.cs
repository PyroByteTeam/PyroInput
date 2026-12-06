using System.Numerics;

namespace PyroInput.Core;

/// <summary>Applies a <see cref="Profile"/> to a physical snapshot, producing virtual Xbox output.</summary>
public static class InputMapper
{
    private const float DpadStickThreshold = 0.5f;
    private const float Sin22 = 0.3827f; // 8-way sector boundary

    public static XboxState Map(in RawState s, Profile p)
    {
        var o = new XboxState();

        // Digital inputs
        ulong bits = (ulong)s.Buttons;
        while (bits != 0)
        {
            ulong bit = bits & (~bits + 1);
            bits &= bits - 1;
            switch (p.GetBinding((SteamButtons)bit))
            {
                case XboxTarget.A: o.Buttons |= XboxButtons.A; break;
                case XboxTarget.B: o.Buttons |= XboxButtons.B; break;
                case XboxTarget.X: o.Buttons |= XboxButtons.X; break;
                case XboxTarget.Y: o.Buttons |= XboxButtons.Y; break;
                case XboxTarget.LB: o.Buttons |= XboxButtons.LeftShoulder; break;
                case XboxTarget.RB: o.Buttons |= XboxButtons.RightShoulder; break;
                case XboxTarget.Back: o.Buttons |= XboxButtons.Back; break;
                case XboxTarget.Start: o.Buttons |= XboxButtons.Start; break;
                case XboxTarget.Guide: o.Buttons |= XboxButtons.Guide; break;
                case XboxTarget.LS: o.Buttons |= XboxButtons.LeftThumb; break;
                case XboxTarget.RS: o.Buttons |= XboxButtons.RightThumb; break;
                case XboxTarget.DpadUp: o.Buttons |= XboxButtons.Up; break;
                case XboxTarget.DpadDown: o.Buttons |= XboxButtons.Down; break;
                case XboxTarget.DpadLeft: o.Buttons |= XboxButtons.Left; break;
                case XboxTarget.DpadRight: o.Buttons |= XboxButtons.Right; break;
                case XboxTarget.LT: o.LeftTrigger = 1; break;
                case XboxTarget.RT: o.RightTrigger = 1; break;
            }
        }

        // Analog sources -> sticks / d-pad
        Vector2 left = default, right = default;
        Route(AnalogSource.LeftStick, s.LeftStickX, s.LeftStickY, true);
        Route(AnalogSource.RightStick, s.RightStickX, s.RightStickY, true);
        Route(AnalogSource.LeftPad, s.LeftPadX, s.LeftPadY, !p.PadDpadRequiresClick || s.Has(SteamButtons.LeftPadClick));
        Route(AnalogSource.RightPad, s.RightPadX, s.RightPadY, !p.PadDpadRequiresClick || s.Has(SteamButtons.RightPadClick));
        o.LeftX = left.X; o.LeftY = left.Y; o.RightX = right.X; o.RightY = right.Y;

        // Triggers
        ApplyTrigger(p.GetTrigger(0), (float)p.LeftTrigger.Response(s.LeftTrigger), ref o);
        ApplyTrigger(p.GetTrigger(1), (float)p.RightTrigger.Response(s.RightTrigger), ref o);
        return o;

        void Route(AnalogSource src, float x, float y, bool dpadAllowed)
        {
            var target = p.GetStick(src);
            if (target == StickTarget.None) return;
            var v = p.SettingsFor(src).Apply(x, y);
            switch (target)
            {
                case StickTarget.LeftStick: if (v.LengthSquared() > left.LengthSquared()) left = v; break;
                case StickTarget.RightStick: if (v.LengthSquared() > right.LengthSquared()) right = v; break;
                case StickTarget.Dpad:
                    float m = v.Length();
                    if (!dpadAllowed || m < DpadStickThreshold) break;
                    if (v.Y > Sin22 * m) o.Buttons |= XboxButtons.Up;
                    if (v.Y < -Sin22 * m) o.Buttons |= XboxButtons.Down;
                    if (v.X > Sin22 * m) o.Buttons |= XboxButtons.Right;
                    if (v.X < -Sin22 * m) o.Buttons |= XboxButtons.Left;
                    break;
            }
        }
    }

    private static void ApplyTrigger(TriggerTarget t, float v, ref XboxState o)
    {
        if (t == TriggerTarget.LeftTrigger) o.LeftTrigger = Math.Max(o.LeftTrigger, v);
        else if (t == TriggerTarget.RightTrigger) o.RightTrigger = Math.Max(o.RightTrigger, v);
    }
}
