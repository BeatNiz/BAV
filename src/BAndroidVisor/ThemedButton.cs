using System.Drawing.Drawing2D;

namespace BAndroidVisor;

// Keep Button's native keyboard, click and accessibility behavior.
internal sealed class ThemedButton : Button
{
    private bool _hover, _pressed;
    [System.ComponentModel.DefaultValue(false)]
    public bool Selected { get; set; }
    [System.ComponentModel.DefaultValue(false)]
    public bool Primary { get; set; }
    public ThemedButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _pressed = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { _pressed = false; Invalidate(); base.OnLostFocus(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        var rect = new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f);
        float radius = Math.Min(6 * scale, Math.Min(rect.Width, rect.Height) / 2);
        using var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        bool accented = Selected || Primary;
        var fill = !Enabled ? Theme.Surface : _pressed ? Theme.Accent : _hover ? Theme.Hover : accented ? Theme.Accent : Theme.Raised;
        using var brush = new SolidBrush(fill);
        using var pen = new Pen(Enabled && (Focused || accented) ? Theme.Focus : Theme.Border, scale);
        g.FillPath(brush, path); g.DrawPath(pen, path);
        var bounds = Rectangle.Inflate(ClientRectangle, -4, -2);
        TextRenderer.DrawText(g, Text, Font, bounds, Enabled ? Theme.TextColor : Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -5, -5), Theme.Focus, fill);
    }
}
