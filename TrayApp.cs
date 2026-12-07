using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace Parlaklik;

/// <summary>Görev çubuğunun sağındaki bildirim alanında (tepside) yaşayan uygulama.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "Parlaklik";

    private readonly NotifyIcon _tray;
    private readonly BrightnessPopup _popup;
    private List<DisplayDevice> _devices;
    private Icon? _icon;

    public bool IsExiting { get; private set; }

    public void ShowPanelFromAnyThread()
    {
        if (_popup.IsDisposed || !_popup.IsHandleCreated) return;
        _popup.BeginInvoke(() => { if (!_popup.Visible) _popup.ShowNearTray(); else _popup.Activate(); });
    }

    public TrayApp(bool showPanelOnStart = false)
    {
        _devices = DisplayEnumerator.Enumerate();

        _popup = new BrightnessPopup(this);
        _ = _popup.Handle; // tutamacı şimdi oluştur: kısayollar hemen çalışsın
        _popup.Build(_devices);

        _tray = new NotifyIcon
        {
            Visible = true,
            ContextMenuStrip = BuildMenu(),
        };
        UpdateIcon();
        UpdateTooltip();

        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) TogglePopup();
        };

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        // Kullanıcı uygulamayı elle açtıysa (masaüstü kısayolu) paneli hemen göster.
        if (showPanelOnStart)
            ShowPanelFromAnyThread();
    }

    // ---------- İşlemler ----------

    private void TogglePopup()
    {
        // Panel açıkken simgeye tıklanınca önce Deactivate ile kapanır; hemen yeniden açmayalım.
        if (_popup.Visible || (DateTime.Now - _popup.LastHidden).TotalMilliseconds < 250)
        {
            _popup.Hide();
            return;
        }
        _popup.ShowNearTray();
    }

    public void SetAll(int value)
    {
        foreach (var d in _devices) d.Write(value);
        _popup.SyncFromDevices();
        UpdateTooltip();
    }

    public void Step(int delta)
    {
        foreach (var d in _devices) d.Write(d.LastKnown + delta);
        _popup.SyncFromDevices();
        UpdateTooltip();

        if (_devices.Count > 0 && !_popup.Visible)
        {
            string text = string.Join("  •  ", _devices.Select(d => $"{d.Name}: %{d.LastKnown}"));
            _tray.ShowBalloonTip(800, "Parlaklık", text, ToolTipIcon.None);
        }
    }

    private void Rescan()
    {
        foreach (var d in _devices) d.Dispose();
        _devices = DisplayEnumerator.Enumerate();
        _popup.Hide();
        _popup.Build(_devices);
        UpdateTooltip();
    }

    public void UpdateTooltip()
    {
        string text = _devices.Count == 0
            ? "Parlaklık — ekran bulunamadı"
            : "Parlaklık\n" + string.Join("\n", _devices.Select(d => $"{d.Name}: %{d.LastKnown}"));
        if (text.Length > 127) text = text[..124] + "...";
        _tray.Text = text;
    }

    // ---------- Menü ----------

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkColors()) };
        menu.ForeColor = Color.FromArgb(240, 240, 240);

        var open = new ToolStripMenuItem("Parlaklık panelini aç", null, (_, _) => _popup.ShowNearTray())
        { Font = new Font(menu.Font, FontStyle.Bold) };
        menu.Items.Add(open);
        menu.Items.Add(new ToolStripSeparator());

        foreach (int p in new[] { 100, 75, 50, 25, 0 })
        {
            int v = p;
            menu.Items.Add($"Tüm ekranlar %{v}", null, (_, _) => SetAll(v));
        }
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add("Ekranları yeniden tara", null, (_, _) => Rescan());

        var autostart = new ToolStripMenuItem("Windows ile başlat") { Checked = IsAutostart() };
        autostart.Click += (_, _) =>
        {
            SetAutostart(!autostart.Checked);
            autostart.Checked = IsAutostart();
        };
        menu.Items.Add(autostart);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Çıkış", null, (_, _) => ExitThread());
        return menu;
    }

    private static bool IsAutostart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunValue) is string s && s.Contains(Environment.ProcessPath ?? "\0", StringComparison.OrdinalIgnoreCase);
    }

    private static void SetAutostart(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue(RunValue, $"\"{Environment.ProcessPath}\" {Program.AutostartArg}");
        else key.DeleteValue(RunValue, false);
    }

    // ---------- Simge ----------

    private void UpdateIcon()
    {
        var old = _icon;
        _icon = CreateSunIcon(IsLightTaskbar() ? Color.FromArgb(30, 30, 30) : Color.White);
        _tray.Icon = _icon;
        if (old != null)
        {
            Native.DestroyIcon(old.Handle);
            old.Dispose();
        }
    }

    private static bool IsLightTaskbar()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int v && v == 1;
    }

    private static Icon CreateSunIcon(Color color)
    {
        int s = Math.Max(16, SystemInformation.SmallIconSize.Width);
        using var bmp = new Bitmap(s, s);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            float c = s / 2f;
            float r = s * 0.2f;
            using var pen = new Pen(color, Math.Max(1.5f, s / 11f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var brush = new SolidBrush(color);
            g.FillEllipse(brush, c - r, c - r, 2 * r, 2 * r);
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                float r1 = s * 0.31f, r2 = s * 0.45f;
                g.DrawLine(pen,
                    c + (float)Math.Cos(a) * r1, c + (float)Math.Sin(a) * r1,
                    c + (float)Math.Cos(a) * r2, c + (float)Math.Sin(a) * r2);
            }
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    // ---------- Sistem olayları ----------

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        // Monitör takıldı/çıkarıldı: kısa bir gecikmeyle yeniden tara.
        var t = new System.Windows.Forms.Timer { Interval = 1500 };
        t.Tick += (_, _) => { t.Dispose(); Rescan(); };
        t.Start();
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General) UpdateIcon();
    }

    protected override void ExitThreadCore()
    {
        IsExiting = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _tray.Visible = false;
        _tray.Dispose();
        _popup.Dispose();
        foreach (var d in _devices) d.Dispose();
        base.ExitThreadCore();
    }

    private sealed class DarkColors : ProfessionalColorTable
    {
        private static readonly Color Bg = Color.FromArgb(43, 43, 43);
        private static readonly Color Hover = Color.FromArgb(65, 65, 65);
        public override Color ToolStripDropDownBackground => Bg;
        public override Color ImageMarginGradientBegin => Bg;
        public override Color ImageMarginGradientMiddle => Bg;
        public override Color ImageMarginGradientEnd => Bg;
        public override Color MenuBorder => Color.FromArgb(70, 70, 70);
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color SeparatorDark => Color.FromArgb(70, 70, 70);
        public override Color SeparatorLight => Bg;
        public override Color CheckBackground => Hover;
        public override Color CheckSelectedBackground => Hover;
        public override Color CheckPressedBackground => Hover;
    }
}
