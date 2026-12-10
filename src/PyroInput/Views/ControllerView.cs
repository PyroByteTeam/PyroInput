using System.Windows;
using System.Windows.Media;
using PyroInput.Core;

namespace PyroInput.Views;

/// <summary>Live drawing of the physical controller: pressed inputs glow, sticks move, touched surfaces brighten.</summary>
public sealed class ControllerView : FrameworkElement
{
    // everything is laid out on a fixed canvas and scaled to fit
    private const double W = 600, H = 450;

    public static readonly DependencyProperty FamilyProperty = DependencyProperty.Register(nameof(Family), typeof(ControllerFamily),
        typeof(ControllerView), new FrameworkPropertyMetadata(ControllerFamily.Original, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty PressedProperty = DependencyProperty.Register(nameof(Pressed), typeof(SteamButtons),
        typeof(ControllerView), new FrameworkPropertyMetadata(SteamButtons.None, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LeftStickXProperty = Reg(nameof(LeftStickX));
    public static readonly DependencyProperty LeftStickYProperty = Reg(nameof(LeftStickY));
    public static readonly DependencyProperty RightStickXProperty = Reg(nameof(RightStickX));
    public static readonly DependencyProperty RightStickYProperty = Reg(nameof(RightStickY));
    public static readonly DependencyProperty LeftPadXProperty = Reg(nameof(LeftPadX));
    public static readonly DependencyProperty LeftPadYProperty = Reg(nameof(LeftPadY));
    public static readonly DependencyProperty RightPadXProperty = Reg(nameof(RightPadX));
    public static readonly DependencyProperty RightPadYProperty = Reg(nameof(RightPadY));
    public static readonly DependencyProperty LeftTriggerProperty = Reg(nameof(LeftTrigger));
    public static readonly DependencyProperty RightTriggerProperty = Reg(nameof(RightTrigger));

    private static DependencyProperty Reg(string name) => DependencyProperty.Register(name, typeof(double), typeof(ControllerView),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public ControllerFamily Family { get => (ControllerFamily)GetValue(FamilyProperty); set => SetValue(FamilyProperty, value); }
    public SteamButtons Pressed { get => (SteamButtons)GetValue(PressedProperty); set => SetValue(PressedProperty, value); }
    public double LeftStickX { get => (double)GetValue(LeftStickXProperty); set => SetValue(LeftStickXProperty, value); }
    public double LeftStickY { get => (double)GetValue(LeftStickYProperty); set => SetValue(LeftStickYProperty, value); }
    public double RightStickX { get => (double)GetValue(RightStickXProperty); set => SetValue(RightStickXProperty, value); }
    public double RightStickY { get => (double)GetValue(RightStickYProperty); set => SetValue(RightStickYProperty, value); }
    public double LeftPadX { get => (double)GetValue(LeftPadXProperty); set => SetValue(LeftPadXProperty, value); }
    public double LeftPadY { get => (double)GetValue(LeftPadYProperty); set => SetValue(LeftPadYProperty, value); }
    public double RightPadX { get => (double)GetValue(RightPadXProperty); set => SetValue(RightPadXProperty, value); }
    public double RightPadY { get => (double)GetValue(RightPadYProperty); set => SetValue(RightPadYProperty, value); }
    public double LeftTrigger { get => (double)GetValue(LeftTriggerProperty); set => SetValue(LeftTriggerProperty, value); }
    public double RightTrigger { get => (double)GetValue(RightTriggerProperty); set => SetValue(RightTriggerProperty, value); }

    // ---------- palette ----------

    private static readonly Brush BodyFill = Frozen(Color.FromRgb(0x16, 0x16, 0x16));
    private static readonly Brush PartFill = Frozen(Color.FromRgb(0x0B, 0x0B, 0x0B));
    private static readonly Brush CapFill = Frozen(Color.FromRgb(0x22, 0x22, 0x22));
    private static readonly Brush PadPressFill = Frozen(Color.FromRgb(0x2C, 0x2C, 0x2C));
    private static readonly Brush Black = Frozen(Colors.Black);
    private static readonly Pen BodyPen = FrozenPen(Color.FromRgb(0x3A, 0x3A, 0x3A), 1.5);
    private static readonly Pen PartPen = FrozenPen(Color.FromRgb(0x34, 0x34, 0x34), 1.2);
    private static readonly Pen TouchPen = FrozenPen(Color.FromRgb(0xB0, 0xB0, 0xB0), 1.5);
    private static readonly Pen PressPen = FrozenPen(Colors.White, 2);
    private static readonly Pen PanelPen = FrozenPen(Color.FromRgb(0x26, 0x26, 0x26), 1.5);
    private static readonly Pen RearPen = MakeRearPen();
    private static readonly Brush Glow = GlowBrush(0.55);
    private static readonly Brush SoftGlow = GlowBrush(0.16);

    private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private static Pen FrozenPen(Color c, double w) { var p = new Pen(Frozen(c), w); p.Freeze(); return p; }

    private static Pen MakeRearPen()
    {
        var p = new Pen(Frozen(Color.FromRgb(0x4A, 0x4A, 0x4A)), 1.2) { DashStyle = new DashStyle([3, 2], 0) };
        p.Freeze();
        return p;
    }

    private static Brush GlowBrush(double alpha)
    {
        byte a = (byte)(alpha * 255);
        var b = new RadialGradientBrush();
        b.GradientStops.Add(new GradientStop(Color.FromArgb(a, 255, 255, 255), 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(a / 3), 255, 255, 255), 0.45));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
        b.Freeze();
        return b;
    }

    // outlines traced from Valve's product photos, on a 600 x 450 canvas
    private static readonly Geometry TritonBody = Shape(
        "M110,46 C200,40 400,40 490,46 C545,50 568,80 574,140 C580,210 578,300 566,380 " +
        "C558,430 530,448 498,444 C470,440 455,410 445,380 C435,355 420,348 400,348 L200,348 " +
        "C180,348 165,355 155,380 C145,410 130,440 102,444 C70,448 42,430 34,380 " +
        "C22,300 20,210 26,140 C32,80 55,50 110,46 Z");

    // the recessed lower face that holds the trackpads
    private static readonly Geometry TritonPanel = Shape(
        "M152,374 C122,362 112,342 112,318 L112,210 C112,184 130,172 160,172 L440,172 " +
        "C470,172 488,184 488,210 L488,318 C488,342 478,362 448,374");

    private static readonly Geometry OriginalBody = Shape(
        "M120,42 C200,30 400,30 480,42 C550,50 580,95 578,160 C576,220 560,260 556,290 " +
        "C552,330 585,390 570,425 C555,450 505,452 488,428 C468,398 448,342 410,322 " +
        "C360,300 240,300 190,322 C152,342 132,398 112,428 C95,452 45,450 30,425 " +
        "C15,390 48,330 44,290 C40,260 24,220 22,160 C20,95 50,50 120,42 Z");

    private static Geometry Shape(string data) { var g = Geometry.Parse(data); g.Freeze(); return g; }

    private bool On(SteamButtons b) => (Pressed & b) != 0;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 40 || h < 40) return;
        double s = Math.Min(w / W, h / H);
        dc.PushTransform(new TranslateTransform((w - W * s) / 2, (h - H * s) / 2));
        dc.PushTransform(new ScaleTransform(s, s));

        // triggers are hidden behind the bumpers on the real thing, so they float above as meters
        Trigger(dc, new Rect(98, 0, 90, 18), LeftTrigger, On(SteamButtons.LeftTriggerClick), "LT");
        Trigger(dc, new Rect(412, 0, 90, 18), RightTrigger, On(SteamButtons.RightTriggerClick), "RT");

        // bumpers peek out above the top edge, so they go before the body
        double by = Family == ControllerFamily.Triton ? 28 : 19; // the original's top edge sits higher
        Bumper(dc, new Rect(88, by, 104, 34), "LB", On(SteamButtons.LeftBumper));
        Bumper(dc, new Rect(408, by, 104, 34), "RB", On(SteamButtons.RightBumper));

        if (Family == ControllerFamily.Triton) DrawTriton(dc); else DrawOriginal(dc);

        dc.Pop();
        dc.Pop();
    }

    // ---------- layouts ----------

    private void DrawTriton(DrawingContext dc)
    {
        dc.DrawGeometry(BodyFill, BodyPen, TritonBody);
        dc.DrawGeometry(null, PanelPen, TritonPanel);

        ViewButton(dc, new Point(200, 78));
        MenuButton(dc, new Point(400, 78));
        dc.DrawEllipse(Ink.Dim, null, new Point(300, 76), 2, 2); // status led
        SteamButton(dc, new Point(300, 115), 19);

        Dpad(dc, new Point(127, 115));
        Face(dc, new Point(472, 117), 31, 15);
        Stick(dc, new Point(218, 150), 40, LeftStickX, LeftStickY, On(SteamButtons.LeftStickTouch), On(SteamButtons.LeftStickClick));
        Stick(dc, new Point(382, 150), 40, RightStickX, RightStickY, On(SteamButtons.RightStickTouch), On(SteamButtons.RightStickClick));

        Pad(dc, new Point(190, 262), 58, 5, LeftPadX, LeftPadY, On(SteamButtons.LeftPadTouch), On(SteamButtons.LeftPadClick));
        Pad(dc, new Point(410, 262), 58, -5, RightPadX, RightPadY, On(SteamButtons.RightPadTouch), On(SteamButtons.RightPadClick));
        QuickAccess(dc, new Point(300, 262));

        if (On(SteamButtons.LeftGripTouch)) dc.DrawEllipse(SoftGlow, null, new Point(82, 370), 60, 70);
        if (On(SteamButtons.RightGripTouch)) dc.DrawEllipse(SoftGlow, null, new Point(518, 370), 60, 70);
        Rear(dc, new Point(80, 344), 44, "L4", On(SteamButtons.L4));
        Rear(dc, new Point(88, 376), 44, "L5", On(SteamButtons.L5));
        Rear(dc, new Point(520, 344), 44, "R4", On(SteamButtons.R4));
        Rear(dc, new Point(512, 376), 44, "R5", On(SteamButtons.R5));
    }

    private void DrawOriginal(DrawingContext dc)
    {
        dc.DrawGeometry(BodyFill, BodyPen, OriginalBody);

        var lp = new Point(141, 142);
        Pad(dc, lp, 78, null, LeftPadX, LeftPadY, On(SteamButtons.LeftPadTouch), On(SteamButtons.LeftPadClick));
        PadArrows(dc, lp, 78);
        Pad(dc, new Point(459, 142), 78, null, RightPadX, RightPadY, On(SteamButtons.RightPadTouch), On(SteamButtons.RightPadClick));

        SteamButton(dc, new Point(300, 108), 21);
        ArrowButton(dc, new Point(250, 156), -1, On(SteamButtons.View));
        ArrowButton(dc, new Point(350, 156), 1, On(SteamButtons.Menu));

        Stick(dc, new Point(228, 226), 38, LeftStickX, LeftStickY, false, On(SteamButtons.LeftStickClick));
        Face(dc, new Point(366, 226), 25, 12);

        Rear(dc, new Point(76, 388), 0, InputNames.Of(SteamButtons.L4, Family), On(SteamButtons.L4));
        Rear(dc, new Point(524, 388), 0, InputNames.Of(SteamButtons.R4, Family), On(SteamButtons.R4));
    }

    // ---------- parts ----------

    private void Label(DrawingContext dc, string text, Point c, double size, Brush brush)
    {
        var ft = Ink.Text(this, text, size, brush);
        dc.DrawText(ft, new Point(c.X - ft.Width / 2, c.Y - ft.Height / 2));
    }

    private static void GlowAt(DrawingContext dc, Point c, double rx, double ry) => dc.DrawEllipse(Glow, null, c, rx, ry);

    /// <summary>A rounded button: white with a halo while pressed, brighter outline while touched.</summary>
    private void Part(DrawingContext dc, Rect r, double radius, bool pressed, bool touched, string? label, double fontSize = 10.5)
    {
        var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        if (pressed) GlowAt(dc, c, r.Width * 0.85, r.Height * 1.4 + 10);
        dc.DrawRoundedRectangle(pressed ? Ink.Fg : PartFill, pressed ? null : touched ? TouchPen : PartPen, r, radius, radius);
        if (label != null) Label(dc, label, c, fontSize, pressed ? Black : Ink.Muted);
    }

    private void Round(DrawingContext dc, Point c, double r, bool pressed, string? label, double fontSize = 12.5)
    {
        if (pressed) GlowAt(dc, c, r * 2.4, r * 2.4);
        dc.DrawEllipse(pressed ? Ink.Fg : PartFill, pressed ? null : PartPen, c, r, r);
        if (label != null) Label(dc, label, c, fontSize, pressed ? Black : Ink.Muted);
    }

    private void Trigger(DrawingContext dc, Rect r, double value, bool click, string label)
    {
        var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        if (click) GlowAt(dc, c, r.Width * 0.8, r.Height * 1.3);
        dc.DrawRoundedRectangle(click ? Ink.Fg : PartFill, PartPen, r, 8, 8);
        double v = Math.Clamp(value, 0, 1);
        if (!click && v > 0.01)
        {
            double fh = (r.Height - 4) * v;
            dc.DrawRoundedRectangle(Ink.Dim, null, new Rect(r.X + 2, r.Bottom - 2 - fh, r.Width - 4, fh), 6, 6);
        }
        Label(dc, label, c, 10.5, click ? Black : v > 0.5 ? Ink.Fg : Ink.Muted);
    }

    private void Stick(DrawingContext dc, Point c, double r, double x, double y, bool touched, bool click)
    {
        dc.DrawEllipse(PartFill, PartPen, c, r, r);
        double travel = r * 0.3;
        var cap = new Point(c.X + Math.Clamp(x, -1, 1) * travel, c.Y - Math.Clamp(y, -1, 1) * travel);
        double cr = r * 0.72;
        if (click) GlowAt(dc, cap, cr * 2.4, cr * 2.4);
        dc.DrawEllipse(click ? Ink.Fg : CapFill, click ? null : touched ? TouchPen : PartPen, cap, cr, cr);
        dc.DrawEllipse(null, click ? new Pen(Black, 1) : PartPen, cap, cr * 0.7, cr * 0.7); // concave top
    }

    /// <summary>A trackpad: round when <paramref name="tilt"/> is null, otherwise a rounded square tilted by that many degrees.</summary>
    private static void Pad(DrawingContext dc, Point c, double r, double? tilt, double x, double y, bool touched, bool click)
    {
        if (click) GlowAt(dc, c, r * 1.4, r * 1.4);
        var fill = click ? PadPressFill : PartFill;
        var pen = click ? PressPen : touched ? TouchPen : PartPen;
        if (tilt is double t)
        {
            dc.PushTransform(new RotateTransform(t, c.X, c.Y));
            dc.DrawRoundedRectangle(fill, pen, new Rect(c.X - r, c.Y - r, 2 * r, 2 * r), 18, 18);
        }
        else
        {
            dc.DrawEllipse(fill, pen, c, r, r);
            dc.DrawEllipse(null, Ink.Grid, c, r * 0.84, r * 0.84); // the raised rim around the original's pads
        }

        dc.DrawLine(Ink.Grid, new Point(c.X - r * 0.3, c.Y), new Point(c.X + r * 0.3, c.Y));
        dc.DrawLine(Ink.Grid, new Point(c.X, c.Y - r * 0.3), new Point(c.X, c.Y + r * 0.3));

        if (touched)
        {
            double reach = r - 10;
            var f = new Point(c.X + Math.Clamp(x, -1, 1) * reach, c.Y - Math.Clamp(y, -1, 1) * reach);
            dc.DrawEllipse(SoftGlow, null, f, 22, 22);
            dc.DrawEllipse(Ink.Fg, null, f, 5, 5);
        }
        if (tilt != null) dc.Pop();
    }

    private void Bumper(DrawingContext dc, Rect r, string label, bool pressed)
    {
        if (pressed) GlowAt(dc, new Point(r.X + r.Width / 2, r.Y + 8), r.Width * 0.8, 34);
        dc.DrawRoundedRectangle(pressed ? Ink.Fg : PartFill, pressed ? null : PartPen, r, 14, 14);
        Label(dc, label, new Point(r.X + r.Width / 2, r.Y + 9), 10.5, pressed ? Black : Ink.Muted); // only the top strip shows
    }

    /// <summary>The original's View and Menu buttons: small round buttons with an arrow pointing outward.</summary>
    private void ArrowButton(DrawingContext dc, Point c, int dir, bool pressed)
    {
        Round(dc, c, 11, pressed, null);
        var brush = pressed ? Black : Ink.Muted;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(c.X + dir * 5, c.Y), true, true);
            ctx.LineTo(new Point(c.X - dir * 3, c.Y - 5), true, false);
            ctx.LineTo(new Point(c.X - dir * 3, c.Y + 5), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(brush, null, g);
    }

    /// <summary>D-pad arrows printed on the original controller's left pad.</summary>
    private void PadArrows(DrawingContext dc, Point c, double r)
    {
        double d = r * 0.68, a = 6;
        Arrow(dc, new Point(c.X, c.Y - d), 0, -1, a, On(SteamButtons.DpadUp));
        Arrow(dc, new Point(c.X, c.Y + d), 0, 1, a, On(SteamButtons.DpadDown));
        Arrow(dc, new Point(c.X - d, c.Y), -1, 0, a, On(SteamButtons.DpadLeft));
        Arrow(dc, new Point(c.X + d, c.Y), 1, 0, a, On(SteamButtons.DpadRight));
    }

    private static void Arrow(DrawingContext dc, Point c, double dx, double dy, double a, bool pressed)
    {
        if (pressed) GlowAt(dc, c, 18, 18);
        var tip = new Point(c.X + dx * a, c.Y + dy * a);
        var l = new Point(c.X - dx * a * 0.4 + dy * a, c.Y - dy * a * 0.4 + dx * a);
        var rr = new Point(c.X - dx * a * 0.4 - dy * a, c.Y - dy * a * 0.4 - dx * a);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(tip, true, true);
            ctx.LineTo(l, true, false);
            ctx.LineTo(rr, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(pressed ? Ink.Fg : Ink.Dim, null, g);
    }

    private void Dpad(DrawingContext dc, Point c)
    {
        const double arm = 24, len = 28;
        dc.DrawRoundedRectangle(PartFill, null, new Rect(c.X - arm / 2, c.Y - arm / 2, arm, arm), 2, 2);
        Part(dc, new Rect(c.X - arm / 2, c.Y - arm / 2 - len, arm, len), 4, On(SteamButtons.DpadUp), false, null);
        Part(dc, new Rect(c.X - arm / 2, c.Y + arm / 2, arm, len), 4, On(SteamButtons.DpadDown), false, null);
        Part(dc, new Rect(c.X - arm / 2 - len, c.Y - arm / 2, len, arm), 4, On(SteamButtons.DpadLeft), false, null);
        Part(dc, new Rect(c.X + arm / 2, c.Y - arm / 2, len, arm), 4, On(SteamButtons.DpadRight), false, null);
    }

    private void Face(DrawingContext dc, Point c, double gap, double r)
    {
        Round(dc, new Point(c.X, c.Y - gap), r, On(SteamButtons.Y), "Y");
        Round(dc, new Point(c.X + gap, c.Y), r, On(SteamButtons.B), "B");
        Round(dc, new Point(c.X, c.Y + gap), r, On(SteamButtons.A), "A");
        Round(dc, new Point(c.X - gap, c.Y), r, On(SteamButtons.X), "X");
    }

    private void ViewButton(DrawingContext dc, Point c)
    {
        bool on = On(SteamButtons.View);
        Part(dc, new Rect(c.X - 18, c.Y - 8, 36, 16), 8, on, false, null);
        var pen = new Pen(on ? Black : Ink.Muted, 1);
        dc.DrawRectangle(null, pen, new Rect(c.X - 5, c.Y - 4, 7, 5));
        dc.DrawRectangle(null, pen, new Rect(c.X - 2, c.Y - 1, 7, 5));
    }

    private void MenuButton(DrawingContext dc, Point c)
    {
        bool on = On(SteamButtons.Menu);
        Part(dc, new Rect(c.X - 18, c.Y - 8, 36, 16), 8, on, false, null);
        var pen = new Pen(on ? Black : Ink.Muted, 1);
        for (int i = -1; i <= 1; i++) dc.DrawLine(pen, new Point(c.X - 5, c.Y + i * 3), new Point(c.X + 5, c.Y + i * 3));
    }

    private void SteamButton(DrawingContext dc, Point c, double r)
    {
        bool on = On(SteamButtons.Steam);
        Round(dc, c, r, on, null);
        dc.DrawEllipse(null, new Pen(on ? Black : Ink.Muted, 1.2), c, r * 0.45, r * 0.45);
    }

    private void QuickAccess(DrawingContext dc, Point c)
    {
        bool on = On(SteamButtons.QuickAccess);
        Part(dc, new Rect(c.X - 23, c.Y - 10, 46, 20), 10, on, false, null);
        for (int i = -1; i <= 1; i++) dc.DrawEllipse(on ? Black : Ink.Muted, null, new Point(c.X + i * 7, c.Y), 2, 2);
    }

    /// <summary>A button on the back of the controller, drawn dashed on the grip it sits behind.</summary>
    private void Rear(DrawingContext dc, Point c, double width, string label, bool pressed)
    {
        var ft = Ink.Text(this, label, 9.5, Ink.Muted);
        double wd = Math.Max(width, ft.Width + 16);
        var r = new Rect(c.X - wd / 2, c.Y - 9, wd, 18);
        if (pressed)
        {
            GlowAt(dc, c, wd * 0.9, 30);
            dc.DrawRoundedRectangle(Ink.Fg, null, r, 9, 9);
        }
        else dc.DrawRoundedRectangle(PartFill, RearPen, r, 9, 9);
        Label(dc, label, c, 9.5, pressed ? Black : Ink.Muted);
    }
}
