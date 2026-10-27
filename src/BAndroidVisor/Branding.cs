namespace BAndroidVisor;

internal static class Branding
{
    // Keep handles alive for native scrcpy windows for the lifetime of this process.
    public static readonly Icon AppIcon = Load(256);
    public static readonly Icon SmallIcon = Load(32);
    private static Icon Load(int size)
    {
        using var stream = typeof(Branding).Assembly.GetManifestResourceStream("BAV.ico")
            ?? throw new InvalidDataException("Falta el icono BAV.");
        return new Icon(stream, new Size(size, size));
    }
}
