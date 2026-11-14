using System.Runtime.InteropServices;

namespace BAndroidVisor;

internal static class Theme
{
    public static bool Dark { get; set; } = true;
    public static Color Surface => Dark ? Color.FromArgb(25, 29, 35) : Color.FromArgb(242, 245, 248);
    public static Color TextColor => Dark ? Color.FromArgb(226, 231, 239) : Color.FromArgb(30, 35, 43);
    public static Color Accent => Dark ? Color.FromArgb(40, 65, 77) : Color.FromArgb(218, 235, 240);
    public static Color Border => Dark ? Color.FromArgb(57, 65, 76) : Color.FromArgb(190, 200, 211);
    public static Color Raised => Dark ? Color.FromArgb(34, 40, 49) : Color.FromArgb(252, 253, 255);
    public static Color Hover => Dark ? Color.FromArgb(46, 57, 68) : Color.FromArgb(229, 238, 245);
    public static Color Focus => Dark ? Color.FromArgb(111, 165, 182) : Color.FromArgb(48, 111, 132);
    public static Color Muted => Dark ? Color.FromArgb(143, 155, 170) : Color.FromArgb(100, 114, 130);
    public static void Apply(Control control)
    {
        control.BackColor = control.Tag as string == "video" ? Color.FromArgb(16, 18, 22) : Surface;
        control.ForeColor = control.Tag as string == "video" ? Color.Silver : TextColor;
        if (control is Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = Border;
            button.BackColor = Raised;
            button.FlatAppearance.MouseOverBackColor = Hover;
            button.FlatAppearance.MouseDownBackColor = Accent;
            button.Invalidate();
        }
        if (control is TextBoxBase text) { text.BorderStyle = BorderStyle.None; text.BackColor = Raised; }
        if (control is ThemedComboBox || control is ListBox) control.BackColor = Raised;
        if (control is MosaicSplit) control.Invalidate();
        if (control is ThemedBorderPanel) control.Invalidate();
        if (control is ThemedComboBox) control.Invalidate();
        if (control is Form form && form.IsHandleCreated)
        {
            var value = Dark ? 1 : 0;
            DwmSetWindowAttribute(form.Handle, 20, ref value, sizeof(int));
        }
        foreach (Control child in control.Controls) Apply(child);
    }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
