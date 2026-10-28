namespace BAndroidVisor;

// A native splitter keeps mouse capture and keyboard navigation while the two
// video windows are resized. Remember proportions, rather than pixel distances.
internal sealed class MosaicSplit : SplitContainer
{
    private double _ratio;
    private bool _applying, _userMoving, _ready;
    private readonly Action<double> _save;

    public MosaicSplit(Orientation orientation, double ratio, Action<double> save)
    {
        _save = save;
        _ratio = Math.Clamp(ratio, 0.001, 0.999);
        Dock = DockStyle.Fill;
        Orientation = orientation;
        Panel1MinSize = Panel2MinSize = 0;
        SplitterWidth = 8;
        TabStop = true;
        AccessibleName = orientation == Orientation.Vertical
            ? "Separador: ajustar ancho de las pantallas" : "Separador: ajustar altura de las pantallas";
        SplitterMoving += (_, e) =>
        {
            if (_applying) return;
            _userMoving = true;
            var span = Available;
            var minimum = Math.Min(ScaleMinimum, Math.Max(0, span / 2));
            if (Orientation == Orientation.Vertical) e.SplitX = Math.Clamp(e.SplitX, minimum, Math.Max(minimum, span - minimum));
            else e.SplitY = Math.Clamp(e.SplitY, minimum, Math.Max(minimum, span - minimum));
        };
        SplitterMoved += (_, _) =>
        {
            if (_applying || !_userMoving || Available <= 0) return;
            _userMoving = false;
            _ratio = (double)SplitterDistance / Available;
            _save(_ratio);
        };
        DoubleClick += (_, _) => { _ratio = 0.5; _save(_ratio); ApplyRatio(); };
        _ready = true;
    }

    private int Available => Math.Max(0, (Orientation == Orientation.Vertical ? ClientSize.Width : ClientSize.Height) - SplitterWidth);
    private int ScaleMinimum => (Orientation == Orientation.Vertical ? 120 : 80) * DeviceDpi / 96;

    protected override void OnSizeChanged(EventArgs e)
    {
        _applying = true;
        try { base.OnSizeChanged(e); }
        finally { _applying = false; }
        ApplyRatio();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!_userMoving) ApplyRatio();
    }

    private void ApplyRatio()
    {
        if (!_ready || _applying || Available <= 0) return;
        _applying = true;
        try
        {
            var minimum = Math.Min(ScaleMinimum, Available / 2);
            SplitterDistance = Math.Clamp((int)Math.Round(Available * _ratio), minimum, Available - minimum);
        }
        finally { _applying = false; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var bounds = SplitterRectangle;
        using var background = new SolidBrush(Theme.Surface);
        e.Graphics.FillRectangle(background, bounds);
        // Keep the generous hit area, but paint only a subtle central line.
        using var pen = new Pen(Theme.Border, Math.Max(1, DeviceDpi / 96));
        if (Orientation == Orientation.Vertical)
            e.Graphics.DrawLine(pen, bounds.Left + bounds.Width / 2, bounds.Top, bounds.Left + bounds.Width / 2, bounds.Bottom);
        else
            e.Graphics.DrawLine(pen, bounds.Left, bounds.Top + bounds.Height / 2, bounds.Right, bounds.Top + bounds.Height / 2);
    }
}
