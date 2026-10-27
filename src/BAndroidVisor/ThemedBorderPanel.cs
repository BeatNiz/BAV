namespace BAndroidVisor;

internal sealed class ThemedBorderPanel : Panel
{
    public ThemedBorderPanel()
    {
        Padding = new Padding(1);
        DoubleBuffered = true;
        ResizeRedraw = true;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
    }
}
