using System.Runtime.InteropServices;

namespace BAndroidVisor;

// Keep native keyboard navigation and accessibility, but draw the selected
// value and popup items with the application's current palette.
internal sealed class ThemedComboBox : ComboBox
{
    public ThemedComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 22;
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        var selected = (e.State & DrawItemState.Selected) != 0;
        var background = selected ? Theme.Accent : BackColor;
        var foreground = Enabled ? ForeColor : SystemColors.GrayText;
        using var brush = new SolidBrush(background);
        e.Graphics.FillRectangle(brush, e.Bounds);
        var text = e.Index >= 0 && e.Index < Items.Count ? GetItemText(Items[e.Index]) : Text;
        var bounds = Rectangle.Inflate(e.Bounds, -7, 0);
        TextRenderer.DrawText(e.Graphics, text, Font, bounds, foreground,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if ((e.State & DrawItemState.Focus) != 0)
            ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, foreground, background);
        base.OnDrawItem(e);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != 0x000F || !IsHandleCreated) return; // WM_PAINT
        var info = new ComboBoxInfo { Size = Marshal.SizeOf<ComboBoxInfo>() };
        if (!GetComboBoxInfo(Handle, ref info)) return;
        using var graphics = CreateGraphics();
        using var background = new SolidBrush(BackColor);
        var button = Rectangle.FromLTRB(info.Button.Left, info.Button.Top, info.Button.Right, info.Button.Bottom);
        graphics.FillRectangle(background, Rectangle.Inflate(button, 2, 1));
        using var border = new Pen(Focused ? Theme.Focus : Theme.Border);
        graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        using var arrow = new Pen(Enabled ? ForeColor : SystemColors.GrayText, Math.Max(1f, DeviceDpi / 96f));
        var center = new Point(button.Left + button.Width / 2, button.Top + button.Height / 2);
        var offset = Math.Max(3, 3 * DeviceDpi / 96);
        graphics.DrawLines(arrow, [new Point(center.X - offset, center.Y - 1),
            new Point(center.X, center.Y + 2), new Point(center.X + offset, center.Y - 1)]);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ComboBoxInfo
    {
        public int Size;
        public NativeRect Item, Button;
        public int ButtonState;
        public nint Combo, Edit, List;
    }
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetComboBoxInfo(nint window, ref ComboBoxInfo info);
}
