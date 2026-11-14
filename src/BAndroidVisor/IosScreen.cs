namespace BAndroidVisor;

/// <summary>Focusable, aspect-correct viewport. Letterboxing never sends input.</summary>
internal sealed class IosScreen : Control
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Image? Image { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Rotation { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool InputEnabled { get; set; }
    public event Action<object>? Command;
    public event Action? PasteRequested, CopyRequested;
    private readonly HashSet<int> _keys = [];
    private bool _contact;
    private Point _last;
    private long _lastMove;
    public IosScreen()
    {
        Dock = DockStyle.Fill; Tag = "video"; TabStop = true;
        AccessibleName = "Pantalla iPhone";
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    internal static Rectangle Fit(Size client, Size image)
    {
        if (image.Width <= 0 || image.Height <= 0 || client.Width <= 0 || client.Height <= 0) return Rectangle.Empty;
        var scale = Math.Min((double)client.Width / image.Width, (double)client.Height / image.Height);
        int w = Math.Max(1, (int)(image.Width * scale)), h = Math.Max(1, (int)(image.Height * scale));
        return new((client.Width - w) / 2, (client.Height - h) / 2, w, h);
    }
    internal static Point Map(Point p, Rectangle bounds, int rotation)
    {
        double x = Math.Clamp((double)(p.X - bounds.X) / Math.Max(1, bounds.Width - 1), 0, 1);
        double y = Math.Clamp((double)(p.Y - bounds.Y) / Math.Max(1, bounds.Height - 1), 0, 1);
        (x, y) = rotation switch { 90 => (y, 1 - x), 180 => (1 - x, 1 - y), 270 => (1 - y, x), _ => (x, y) };
        return new((int)Math.Round(x * 65535), (int)Math.Round(y * 65535));
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Image != null) e.Graphics.DrawImage(Image, Fit(ClientSize, Image.Size));
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); Focus();
        if (!InputEnabled || Image == null || e.Button != MouseButtons.Left) return;
        var bounds = Fit(ClientSize, Image.Size);
        if (!bounds.Contains(e.Location)) return;
        _contact = true; Capture = true; SendTouch(e.Location, "contact");
    }
    private void SendTouch(Point p, string type)
    {
        if (Image == null) return;
        _last = p;
        var mapped = Map(p, Fit(ClientSize, Image.Size), Rotation);
        Command?.Invoke(new { op = "touch", type, x = mapped.X, y = mapped.Y });
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_contact || Environment.TickCount64 - _lastMove < 33) return;
        _lastMove = Environment.TickCount64; SendTouch(e.Location, "contact");
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_contact && e.Button == MouseButtons.Left)
        {
            // Preserve the final movement even for drags shorter than the move throttle.
            if (_last != e.Location) SendTouch(e.Location, "contact");
            SendTouch(e.Location, "release"); _contact = false; Capture = false;
        }
        base.OnMouseUp(e);
    }
    public void ReleaseInput()
    {
        if (_contact) { SendTouch(_last, "release"); _contact = false; Capture = false; }
        if (_keys.Count != 0) { _keys.Clear(); Command?.Invoke(new { op = "key", usages = Array.Empty<int>() }); }
    }
    protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) ReleaseInput(); base.OnMouseCaptureChanged(e); }
    protected override void OnLostFocus(EventArgs e) { ReleaseInput(); base.OnLostFocus(e); }
    protected override void OnVisibleChanged(EventArgs e) { if (!Visible) ReleaseInput(); base.OnVisibleChanged(e); }
    protected override bool IsInputKey(Keys keyData) => InputEnabled || base.IsInputKey(keyData);
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (InputEnabled && keyData == (Keys.Control | Keys.V)) { ReleaseInput(); PasteRequested?.Invoke(); return true; }
        if (InputEnabled && keyData == (Keys.Control | Keys.C)) { ReleaseInput(); CopyRequested?.Invoke(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    internal static int Hid(Keys key) => key switch
    {
        >= Keys.A and <= Keys.Z => (int)key - (int)Keys.A + 4,
        >= Keys.D1 and <= Keys.D9 => (int)key - (int)Keys.D1 + 30,
        Keys.D0 => 39, Keys.Enter => 40, Keys.Escape => 41, Keys.Back => 42, Keys.Tab => 43, Keys.Space => 44,
        Keys.OemMinus => 45, Keys.Oemplus => 46, Keys.OemOpenBrackets => 47, Keys.OemCloseBrackets => 48,
        Keys.OemPipe => 49, Keys.OemSemicolon => 51, Keys.OemQuotes => 52, Keys.Oemtilde => 53,
        Keys.Oemcomma => 54, Keys.OemPeriod => 55, Keys.OemQuestion => 56, Keys.CapsLock => 57,
        Keys.Delete => 76, Keys.Home => 74, Keys.End => 77, Keys.PageUp => 75, Keys.PageDown => 78,
        Keys.Right => 79, Keys.Left => 80, Keys.Down => 81, Keys.Up => 82,
        // Windows Ctrl maps to iOS Command for editing shortcuts (A/Z/X etc.).
        Keys.ControlKey or Keys.LControlKey => 227, Keys.ShiftKey or Keys.LShiftKey => 225,
        Keys.Menu or Keys.LMenu => 226, Keys.RControlKey => 231, Keys.RShiftKey => 229, Keys.RMenu => 230,
        _ => 0
    };
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Alt && e.KeyCode == Keys.F4) { ReleaseInput(); e.Handled = true; FindForm()?.Close(); return; }
        if (InputEnabled && e.Control && e.KeyCode is Keys.C or Keys.V)
        {
            ReleaseInput();
            if (e.KeyCode == Keys.C) CopyRequested?.Invoke(); else PasteRequested?.Invoke();
            e.Handled = e.SuppressKeyPress = true; return;
        }
        if (InputEnabled)
        {
            int usage = Hid(e.KeyCode);
            if (usage != 0) { _keys.Add(usage); Command?.Invoke(new { op = "key", usages = _keys.ToArray() }); }
            e.Handled = e.SuppressKeyPress = true;
        }
        base.OnKeyDown(e);
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (InputEnabled && _keys.Remove(Hid(e.KeyCode))) Command?.Invoke(new { op = "key", usages = _keys.ToArray() });
        e.Handled = InputEnabled; base.OnKeyUp(e);
    }
}
