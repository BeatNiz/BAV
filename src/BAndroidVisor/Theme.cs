using System.Runtime.InteropServices;

namespace BAndroidVisor;

internal static class Theme
{
    public static bool Dark { get; set; } = true;
    public static Color Surface => Dark ? Color.FromArgb(27, 30, 36) : Color.FromArgb(244, 246, 249);
    public static Color TextColor => Dark ? Color.FromArgb(226, 231, 239) : Color.FromArgb(30, 35, 43);
    public static Color Accent => Dark ? Color.FromArgb(45, 83, 108) : Color.FromArgb(190, 222, 244);
    public static Color Border => Dark ? Color.FromArgb(65, 73, 86) : Color.FromArgb(158, 168, 180);
    public static void Apply(Control control)
    {
        control.BackColor = control.Tag as string == "video" ? Color.FromArgb(16, 18, 22) : Surface;
        control.ForeColor = control.Tag as string == "video" ? Color.Silver : TextColor;
        if (control is Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = Border;
            button.BackColor = Dark ? Color.FromArgb(40, 44, 53) : Color.FromArgb(226, 230, 236);
        }
        if (control is TextBoxBase text) text.BorderStyle = BorderStyle.None;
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
