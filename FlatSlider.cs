using System.Drawing.Drawing2D;

namespace Parlaklik;

/// <summary>Windows 11 tarzı düz, karanlık temalı kaydırıcı (0-100).</summary>
internal sealed class FlatSlider : Control
{
    private int _value;
    private bool _dragging;

    public event EventHandler? ValueChanged;

    public Color Accent { get; set; } = Color.FromArgb(76, 194, 255);
    public Color Track { get; set; } = Color.FromArgb(90, 90, 90);

    public FlatSlider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        TabStop = true;
        Cursor = Cursors.Hand;
    }

    public int Value
    {
        get => _value;
        set
        {
            int v = Math.Clamp(value, 0, 100);
            if (v == _value) return;
            _value = v;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Olay tetiklemeden değeri günceller (dışarıdan senkronizasyon için).</summary>
    public void SetSilently(int v)
    {
        if (_dragging) return;
        _value = Math.Clamp(v, 0, 100);
        Invalidate();
    }

    private int Pad => Height / 2;

    private void SetFromX(int x)
    {
        int w = Math.Max(1, Width - 2 * Pad);
        Value = (int)Math.Round((x - Pad) * 100.0 / w);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        _dragging = true;
        Capture = true;
        SetFromX(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) SetFromX(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
        Capture = false;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Value += e.Delta > 0 ? 5 : -5;
        if (e is HandledMouseEventArgs h) h.Handled = true;
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Left: case Keys.Down: Value -= 1; break;
            case Keys.Right: case Keys.Up: Value += 1; break;
            case Keys.PageDown: Value -= 10; break;
            case Keys.PageUp: Value += 10; break;
            case Keys.Home: Value = 0; break;
            case Keys.End: Value = 100; break;
        }
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? BackColor);

        float pad = Pad;
        float cy = Height / 2f;
        float trackH = Math.Max(4f, Height / 7f);
        float w = Width - 2 * pad;
        float x = pad + w * _value / 100f;

        using (var trackPen = new Pen(Track, trackH) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(trackPen, pad, cy, Width - pad, cy);

        if (_value > 0)
            using (var fillPen = new Pen(Accent, trackH) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(fillPen, pad, cy, x, cy);

        float rOuter = Height * 0.32f;
        float rInner = Height * (_dragging || Focused ? 0.18f : 0.14f);
        using (var outer = new SolidBrush(Color.FromArgb(69, 69, 69)))
            g.FillEllipse(outer, x - rOuter, cy - rOuter, rOuter * 2, rOuter * 2);
        using (var inner = new SolidBrush(Accent))
            g.FillEllipse(inner, x - rInner, cy - rInner, rInner * 2, rInner * 2);
    }
}
