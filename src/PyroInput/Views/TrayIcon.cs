using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using PyroInput.Core;
using PyroInput.ViewModels;
using Forms = System.Windows.Forms;

namespace PyroInput.Views;

/// <summary>Notification-area icon. Left click opens the window; right click shows a themed WPF menu.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly MainWindow _window;
    private readonly MainViewModel _vm;
    private readonly ContextMenu _menu = new();
    private Action? _onBalloonClick;

    public TrayIcon(MainWindow window, MainViewModel vm)
    {
        _window = window;
        _vm = vm;

        var res = Application.GetResourceStream(new Uri("pack://application:,,,/PyroInput;component/Assets/logo.ico"))!;
        using (var s = res.Stream) _icon = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(s), Text = "PyroInput", Visible = true };

        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) _window.ShowFromTray();
            else if (e.Button == Forms.MouseButtons.Right) ShowMenu();
        };

        _icon.BalloonTipClicked += (_, _) => (_onBalloonClick ?? _window.ShowFromTray)();
        _icon.BalloonTipClosed += (_, _) => _onBalloonClick = null;

        _vm.ControllerShown += c => Notify(Loc.T("ControllerConnected"), $"{c.DisplayName} · {c.ConnectionText}");
        _vm.ControllerHidden += c => Notify(Loc.T("ControllerDisconnected"), c.DisplayName);
    }

    /// <param name="onClick">What clicking the balloon does; opens the window by default.</param>
    public void Notify(string title, string text, bool force = false, Action? onClick = null)
    {
        if (!force && (!AppSettings.Current.NotifyOnConnect || _window.IsActive)) return;
        _onBalloonClick = onClick;
        _icon.ShowBalloonTip(3000, title, text, Forms.ToolTipIcon.None);
    }

    private void ShowMenu()
    {
        Build();
        var hwnd = new WindowInteropHelper(_window).EnsureHandle();
        SetForegroundWindow(hwnd); // lets the menu close when the user clicks elsewhere
        GetCursorPos(out var pt);
        var dpi = VisualTreeHelper.GetDpi(_window);
        // Submenus open toward the side with more room; the item template flips the arrow to match.
        var area = Forms.Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y)).WorkingArea;
        _menu.Tag = pt.X > area.Left + area.Width / 2 ? "open-left" : null;
        _menu.Placement = PlacementMode.AbsolutePoint;
        _menu.HorizontalOffset = pt.X / dpi.DpiScaleX;
        _menu.VerticalOffset = pt.Y / dpi.DpiScaleY;
        _menu.IsOpen = true;
    }

    private void Build()
    {
        _menu.Items.Clear();
        _menu.Items.Add(new MenuItem { Header = "PyroInput", IsEnabled = false, Tag = "title" });
        _menu.Items.Add(new Separator());
        _menu.Items.Add(new MenuItem { Header = Loc.T("ControllersCaption"), IsEnabled = false, Tag = "caption" });

        if (_vm.Controllers.Count == 0)
            _menu.Items.Add(new MenuItem { Header = Loc.T("NoControllers"), IsEnabled = false });

        foreach (var c in _vm.Controllers)
        {
            var item = new MenuItem { Header = c.DisplayName, InputGestureText = c.IsEmulating ? StatusShort(c) : Loc.T("NotEmulating") };

            var emulate = new MenuItem { Header = Loc.T("EmulateXbox"), IsCheckable = true };
            emulate.SetBinding(MenuItem.IsCheckedProperty, new Binding("EmulationEnabled") { Source = c.Profile, Mode = BindingMode.TwoWay });
            emulate.IsEnabled = _vm.BusAvailable;
            item.Items.Add(emulate);

            var identify = new MenuItem { Header = Loc.T("IdentifyBuzz") };
            identify.Click += (_, _) => c.IdentifyCommand.Execute(null);
            item.Items.Add(identify);

            var show = new MenuItem { Header = Loc.T("ShowInApp") };
            show.Click += (_, _) => { _vm.Selected = c; _vm.ShowSettings = false; _window.ShowFromTray(); };
            item.Items.Add(show);

            _menu.Items.Add(item);
        }

        _menu.Items.Add(new Separator());
        var open = new MenuItem { Header = Loc.T("OpenApp") };
        open.Click += (_, _) => _window.ShowFromTray();
        _menu.Items.Add(open);

        var settings = new MenuItem { Header = Loc.T("Settings") };
        settings.Click += (_, _) => { _vm.ShowSettings = true; _window.ShowFromTray(); };
        _menu.Items.Add(settings);

        _menu.Items.Add(new Separator());
        var quit = new MenuItem { Header = Loc.T("Quit") };
        quit.Click += (_, _) => _window.QuitApp();
        _menu.Items.Add(quit);
    }

    private static string StatusShort(ControllerViewModel c) =>
        c.Session.XInputSlot >= 0 ? Loc.F("Player", c.Session.XInputSlot + 1) : Loc.T("Emulating");

    public void Dispose()
    {
        _menu.IsOpen = false;
        _icon.Visible = false;
        _icon.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
}
