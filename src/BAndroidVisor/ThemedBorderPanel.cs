using System.Drawing.Drawing2D;
namespace BAndroidVisor;

internal sealed class ThemedBorderPanel : Panel
{
    public ThemedBorderPanel()
    {
        Padding = new Padding(7);
        DoubleBuffered = true;
        ResizeRedraw = true;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Width < 16 || Height < 16) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float d = Math.Min(12 * DeviceDpi / 96f, Math.Min(Width - 2, Height - 2));
        using var path = new GraphicsPath();
        path.AddArc(1, 1, d, d, 180, 90);
        path.AddArc(Width - d - 2, 1, d, d, 270, 90);
        path.AddArc(Width - d - 2, Height - d - 2, d, d, 0, 90);
        path.AddArc(1, Height - d - 2, d, d, 90, 90);
        path.CloseFigure();
        using var brush = new SolidBrush(Theme.Raised);
        using var pen = new Pen(Theme.Border);
        e.Graphics.FillPath(brush, path);
        e.Graphics.DrawPath(pen, path);
    }
}
