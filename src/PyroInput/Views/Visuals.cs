using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using PyroInput.Core;

namespace PyroInput.Views;

internal static class Ink
{
    public static readonly Brush Fg = Frozen(Colors.White);
    public static readonly Brush Muted = Frozen(Color.FromRgb(0x8C, 0x8C, 0x8C));
    public static readonly Brush Dim = Frozen(Color.FromRgb(0x4A, 0x4A, 0x4A));
    public static readonly Brush Faint = Frozen(Color.FromRgb(0x1C, 0x1C, 0x1C));
    public static readonly Brush Card = Frozen(Color.FromRgb(0x0B, 0x0B, 0x0B));

    public static readonly Pen Outline = FrozenPen(Color.FromRgb(0x3A, 0x3A, 0x3A), 1.5);
    public static readonly Pen Grid = FrozenPen(Color.FromRgb(0x22, 0x22, 0x22), 1);
    public static readonly Pen Dash = FrozenPen(Color.FromRgb(0x55, 0x55, 0x55), 1, dashed: true);
    public static readonly Pen Line = FrozenPen(Colors.White, 2);
    public static readonly Pen Ring = FrozenPen(Color.FromRgb(0x9A, 0x9A, 0x9A), 1.5);
    public static readonly Pen Ref = FrozenPen(Color.FromRgb(0x30, 0x30, 0x30), 1, dashed: true);

    private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private static Pen FrozenPen(Color c, double w, bool dashed = false)
    {
        var p = new Pen(Frozen(c), w);
        if (dashed) p.DashStyle = new DashStyle([3, 3], 0);
        p.Freeze();
        return p;
    }

    public static FormattedText Text(Visual v, string s, double size, Brush brush) =>
        new(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(v).PixelsPerDip);
}

/// <summary>Draws a stick or trackpad: hollow ring = physical position, solid dot = what the game receives.</summary>
public sealed class StickView : FrameworkElement
{
    public static readonly DependencyProperty XProperty = Reg(nameof(X));
    public static readonly DependencyProperty YProperty = Reg(nameof(Y));
    public static readonly DependencyProperty OutXProperty = Reg(nameof(OutX));
    public static readonly DependencyProperty OutYProperty = Reg(nameof(OutY));
    public static readonly DependencyProperty DeadzoneProperty = Reg(nameof(Deadzone));
    public static readonly DependencyProperty ShowOutputProperty = DependencyProperty.Register(nameof(ShowOutput), typeof(bool),
        typeof(StickView), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty IsSquareProperty = DependencyProperty.Register(nameof(IsSquare), typeof(bool),
        typeof(StickView), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(nameof(IsActive), typeof(bool),
        typeof(StickView), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private static DependencyProperty Reg(string name) => DependencyProperty.Register(name, typeof(double), typeof(StickView),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double X { get => (double)GetValue(XProperty); set => SetValue(XProperty, value); }
    public double Y { get => (double)GetValue(YProperty); set => SetValue(YProperty, value); }
    public double OutX { get => (double)GetValue(OutXProperty); set => SetValue(OutXProperty, value); }
    public double OutY { get => (double)GetValue(OutYProperty); set => SetValue(OutYProperty, value); }
    public double Deadzone { get => (double)GetValue(DeadzoneProperty); set => SetValue(DeadzoneProperty, value); }
    public bool ShowOutput { get => (bool)GetValue(ShowOutputProperty); set => SetValue(ShowOutputProperty, value); }
    public bool IsSquare { get => (bool)GetValue(IsSquareProperty); set => SetValue(IsSquareProperty, value); }
    public bool IsActive { get => (bool)GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size < 8) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        double r = size / 2 - 2;

        if (IsSquare)
            dc.DrawRoundedRectangle(Ink.Card, IsActive ? Ink.Ring : Ink.Outline, new Rect(c.X - r, c.Y - r, 2 * r, 2 * r), 12, 12);
        else
            dc.DrawEllipse(Ink.Card, IsActive ? Ink.Ring : Ink.Outline, c, r, r);

        dc.DrawLine(Ink.Grid, new Point(c.X - r, c.Y), new Point(c.X + r, c.Y));
        dc.DrawLine(Ink.Grid, new Point(c.X, c.Y - r), new Point(c.X, c.Y + r));
        if (Deadzone > 0.005)
            dc.DrawEllipse(null, Ink.Dash, c, Deadzone * r, Deadzone * r);

        var raw = new Point(c.X + Math.Clamp(X, -1, 1) * r, c.Y - Math.Clamp(Y, -1, 1) * r);
        dc.DrawEllipse(null, Ink.Ring, raw, 7, 7);

        if (ShowOutput)
        {
            var o = new Point(c.X + Math.Clamp(OutX, -1, 1) * r, c.Y - Math.Clamp(OutY, -1, 1) * r);
            dc.DrawLine(Ink.Grid, c, o);
            dc.DrawEllipse(Ink.Fg, null, o, 4.5, 4.5);
        }
    }
}

/// <summary>Horizontal trigger meter: grey = physical pull, white = output, ticks = deadzone/limit.</summary>
public sealed class TriggerBar : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = Reg(nameof(Value), 0);
    public static readonly DependencyProperty OutputProperty = Reg(nameof(Output), 0);
    public static readonly DependencyProperty DeadzoneProperty = Reg(nameof(Deadzone), 0);
    public static readonly DependencyProperty LimitProperty = Reg(nameof(Limit), 1);

    private static DependencyProperty Reg(string name, double def) => DependencyProperty.Register(name, typeof(double), typeof(TriggerBar),
        new FrameworkPropertyMetadata(def, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Output { get => (double)GetValue(OutputProperty); set => SetValue(OutputProperty, value); }
    public double Deadzone { get => (double)GetValue(DeadzoneProperty); set => SetValue(DeadzoneProperty, value); }
    public double Limit { get => (double)GetValue(LimitProperty); set => SetValue(LimitProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 4 || h < 4) return;
        var box = new Rect(0.5, 0.5, w - 1, h - 1);
        dc.DrawRoundedRectangle(Ink.Card, Ink.Outline, box, 4, 4);
        double inner = w - 4;
        double rawW = Math.Clamp(Value, 0, 1) * inner;
        if (rawW > 0) dc.DrawRoundedRectangle(Ink.Dim, null, new Rect(2, 2, rawW, h - 4), 3, 3);
        double outW = Math.Clamp(Output, 0, 1) * inner;
        if (outW > 0) dc.DrawRoundedRectangle(Ink.Fg, null, new Rect(2, h * 0.5, outW, h * 0.5 - 2), 2, 2);
        if (Deadzone > 0.001) dc.DrawLine(Ink.Dash, new Point(2 + Deadzone * inner, 0), new Point(2 + Deadzone * inner, h));
        if (Limit < 0.999) dc.DrawLine(Ink.Dash, new Point(2 + Limit * inner, 0), new Point(2 + Limit * inner, h));
    }
}

/// <summary>Plots a response curve (input → output) with the live input marked on it.</summary>
public sealed class CurveView : FrameworkElement
{
    public static readonly DependencyProperty SettingsProperty = DependencyProperty.Register(nameof(Settings), typeof(object),
        typeof(CurveView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnSettingsChanged));
    public static readonly DependencyProperty InputProperty = DependencyProperty.Register(nameof(Input), typeof(double),
        typeof(CurveView), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public object? Settings { get => GetValue(SettingsProperty); set => SetValue(SettingsProperty, value); }
    public double Input { get => (double)GetValue(InputProperty); set => SetValue(InputProperty, value); }

    private static void OnSettingsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (CurveView)d;
        if (e.OldValue is INotifyPropertyChanged o) o.PropertyChanged -= view.OnSettingChanged;
        if (e.NewValue is INotifyPropertyChanged n) n.PropertyChanged += view.OnSettingChanged;
    }

    private void OnSettingChanged(object? s, PropertyChangedEventArgs e) => InvalidateVisual();

    public CurveView()
    {
        // Axis labels are drawn, not bound: redraw them when the language changes.
        Action redraw = InvalidateVisual;
        Loaded += (_, _) => Loc.Changed += redraw;
        Unloaded += (_, _) => Loc.Changed -= redraw;
    }

    private Func<double, double>? Response => Settings switch
    {
        StickSettings s => s.Response,
        TriggerSettings t => t.Response,
        _ => null,
    };

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        const double pad = 22;
        if (w < 60 || h < 60) return;
        var plot = new Rect(pad, 6, w - pad - 6, h - pad - 6);
        dc.DrawRoundedRectangle(Ink.Card, Ink.Outline, new Rect(0.5, 0.5, w - 1, h - 1), 8, 8);

        for (int i = 1; i < 4; i++)
        {
            double gx = plot.Left + plot.Width * i / 4, gy = plot.Top + plot.Height * i / 4;
            dc.DrawLine(Ink.Grid, new Point(gx, plot.Top), new Point(gx, plot.Bottom));
            dc.DrawLine(Ink.Grid, new Point(plot.Left, gy), new Point(plot.Right, gy));
        }
        dc.DrawLine(Ink.Ref, plot.BottomLeft, plot.TopRight);

        var inLbl = Ink.Text(this, Loc.T("CurveInput"), 10, Ink.Muted);
        dc.DrawText(inLbl, new Point(plot.Right - inLbl.Width - 2, plot.Bottom + 4));
        var outLbl = Ink.Text(this, Loc.T("CurveOutput"), 10, Ink.Muted);
        dc.PushTransform(new RotateTransform(-90, 6, plot.Bottom));
        dc.DrawText(outLbl, new Point(6 + 0, plot.Bottom - 2));
        dc.Pop();

        var f = Response;
        if (f == null) return;
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            const int n = 160;
            for (int i = 0; i <= n; i++)
            {
                double x = (double)i / n;
                var p = new Point(plot.Left + x * plot.Width, plot.Bottom - Math.Clamp(f(x), 0, 1) * plot.Height);
                if (i == 0) g.BeginFigure(p, false, false); else g.LineTo(p, true, false);
            }
        }
        geo.Freeze();
        dc.DrawGeometry(null, Ink.Line, geo);

        double inp = Math.Clamp(Input, 0, 1);
        double outp = Math.Clamp(f(inp), 0, 1);
        var live = new Point(plot.Left + inp * plot.Width, plot.Bottom - outp * plot.Height);
        dc.DrawLine(Ink.Dash, new Point(live.X, plot.Bottom), live);
        dc.DrawLine(Ink.Dash, new Point(plot.Left, live.Y), live);
        dc.DrawEllipse(Ink.Fg, new Pen(Brushes.Black, 2), live, 6, 6);
        var label = Ink.Text(this, $"{inp * 100:0}% → {outp * 100:0}%", 11, Ink.Fg);
        double lx = Math.Min(live.X + 10, plot.Right - label.Width - 2);
        double ly = Math.Max(live.Y - 20, plot.Top + 2);
        dc.DrawText(label, new Point(lx, ly));
    }
}
