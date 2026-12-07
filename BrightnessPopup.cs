namespace Parlaklik;

/// <summary>Tepsi simgesine tıklayınca görev çubuğunun sağında açılan panel.</summary>
internal sealed class BrightnessPopup : Form
{
    private const int WM_HOTKEY = 0x0312;
    private const int HOTKEY_UP = 1, HOTKEY_DOWN = 2;

    private readonly TrayApp _app;
    private readonly List<(DisplayDevice Dev, FlatSlider Slider, Label Value)> _rows = new();
    private FlatSlider? _all;
    private Label? _allValue;
    private bool _syncing;

    public DateTime LastHidden { get; private set; } = DateTime.MinValue;

    public BrightnessPopup(TrayApp app)
    {
        _app = app;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(32, 32, 32);
        ForeColor = Color.FromArgb(240, 240, 240);
        Font = new Font("Segoe UI", 9f);
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW: Alt+Tab'da görünmesin
            return cp;
        }
    }

    private int S(int px) => (int)Math.Round(px * DeviceDpi / 96f);

    public void Build(IReadOnlyList<DisplayDevice> devices)
    {
        SuspendLayout();
        foreach (Control c in Controls) c.Dispose();
        Controls.Clear();
        _rows.Clear();
        _all = null;
        _allValue = null;

        int width = S(340);
        int margin = S(16);
        int y = S(14);

        var title = new Label
        {
            Text = "☀  Parlaklık",
            Font = new Font("Segoe UI Semibold", 11f),
            AutoSize = true,
            Location = new Point(margin, y),
        };
        Controls.Add(title);
        y += S(34);

        if (devices.Count == 0)
        {
            var info = new Label
            {
                Text = "Parlaklığı ayarlanabilen ekran bulunamadı.\n" +
                       "Harici monitörde menüden DDC/CI seçeneğini açıp\n" +
                       "sağ tık → \"Ekranları yeniden tara\" deneyin.",
                ForeColor = Color.FromArgb(180, 180, 180),
                AutoSize = true,
                Location = new Point(margin, y),
            };
            Controls.Add(info);
            y += S(64);
        }

        if (devices.Count > 1)
        {
            (_all, _allValue) = AddRow("Tüm ekranlar", (int)Math.Round(devices.Average(d => d.LastKnown)), ref y, width, margin, bold: true);
            _all.ValueChanged += (_, _) =>
            {
                if (_syncing) return;
                _app.SetAll(_all.Value);
            };

            var sep = new Panel { BackColor = Color.FromArgb(60, 60, 60), Location = new Point(margin, y), Size = new Size(width - 2 * margin, 1) };
            Controls.Add(sep);
            y += S(12);
        }

        foreach (var dev in devices)
        {
            var (slider, value) = AddRow(dev.Name, dev.LastKnown, ref y, width, margin, bold: false);
            var d = dev;
            slider.ValueChanged += (_, _) =>
            {
                if (_syncing) return;
                d.Write(slider.Value);
                value.Text = $"%{slider.Value}";
                UpdateAllRow();
                _app.UpdateTooltip();
            };
            _rows.Add((dev, slider, value));
        }

        var hint = new Label
        {
            Text = "Kısayol: Ctrl+Alt+PageUp / PageDown",
            ForeColor = Color.FromArgb(140, 140, 140),
            Font = new Font("Segoe UI", 8f),
            AutoSize = true,
            Location = new Point(margin, y + S(2)),
        };
        Controls.Add(hint);
        y += S(30);

        ClientSize = new Size(width, y);
        ResumeLayout();
    }

    private (FlatSlider, Label) AddRow(string name, int initial, ref int y, int width, int margin, bool bold)
    {
        var lbl = new Label
        {
            Text = name,
            AutoSize = false,
            AutoEllipsis = true,
            Location = new Point(margin, y),
            Size = new Size(width - 2 * margin - S(50), S(20)),
            Font = bold ? new Font("Segoe UI Semibold", 9f) : Font,
        };
        var val = new Label
        {
            Text = $"%{initial}",
            AutoSize = false,
            TextAlign = ContentAlignment.TopRight,
            Location = new Point(width - margin - S(50), y),
            Size = new Size(S(50), S(20)),
            ForeColor = Color.FromArgb(200, 200, 200),
        };
        y += S(22);
        var slider = new FlatSlider
        {
            Location = new Point(margin - S(6), y),
            Size = new Size(width - 2 * margin + S(12), S(30)),
        };
        slider.SetSilently(initial);
        y += S(40);

        Controls.Add(lbl);
        Controls.Add(val);
        Controls.Add(slider);
        return (slider, val);
    }

    private void UpdateAllRow()
    {
        if (_all == null || _allValue == null || _rows.Count == 0) return;
        int avg = (int)Math.Round(_rows.Average(r => r.Dev.LastKnown));
        _all.SetSilently(avg);
        _allValue.Text = $"%{avg}";
    }

    /// <summary>Kaydırıcıları cihazların son bilinen değerlerine eşitler.</summary>
    public void SyncFromDevices()
    {
        _syncing = true;
        try
        {
            foreach (var (dev, slider, value) in _rows)
            {
                slider.SetSilently(dev.LastKnown);
                value.Text = $"%{dev.LastKnown}";
            }
            UpdateAllRow();
        }
        finally { _syncing = false; }
    }

    public void ShowNearTray()
    {
        SyncFromDevices();

        var screen = Screen.FromPoint(Cursor.Position);
        var wa = screen.WorkingArea;
        var b = screen.Bounds;
        int gap = S(12);

        int x = wa.Right - Width - gap;
        int y = wa.Bottom - Height - gap;
        if (wa.Top > b.Top) y = wa.Top + gap;            // görev çubuğu üstteyse
        if (wa.Left > b.Left) x = wa.Left + gap;         // görev çubuğu soldaysa
        Location = new Point(x, y);

        Show();
        Activate();
        _rows.FirstOrDefault().Slider?.Focus();

        // Donanımdan güncel değerleri arka planda oku (monitör tuşlarıyla değişmiş olabilir).
        var devices = _rows.Select(r => r.Dev).ToList();
        Task.Run(() =>
        {
            foreach (var d in devices) d.Read();
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(() => { SyncFromDevices(); _app.UpdateTooltip(); });
        });
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        HidePopup();
    }

    private void HidePopup()
    {
        if (!Visible) return;
        Hide();
        LastHidden = DateTime.Now;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) HidePopup();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HidePopup();
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // Windows 11 yuvarlatılmış köşeler (eski sürümlerde sessizce yok sayılır).
        int round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
        // Koyu çerçeve
        int dark = 1;
        Native.DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));

        const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000;
        Native.RegisterHotKey(Handle, HOTKEY_UP, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 0x21);   // PageUp
        Native.RegisterHotKey(Handle, HOTKEY_DOWN, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 0x22); // PageDown
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        Native.UnregisterHotKey(Handle, HOTKEY_UP);
        Native.UnregisterHotKey(Handle, HOTKEY_DOWN);
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            if (id == HOTKEY_UP) _app.Step(+10);
            else if (id == HOTKEY_DOWN) _app.Step(-10);
            return;
        }
        base.WndProc(ref m);
    }
}
