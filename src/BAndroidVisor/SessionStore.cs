using System.Text.Json;
using System.Text.RegularExpressions;

namespace BAndroidVisor;

public sealed record SavedDevice(string Serial, string Model, ViewOptions Options);
public sealed record SavedSession
{
    public int Mode { get; init; }
    public int Theme { get; init; }
    public int Quality { get; init; }
    public bool ReadOnly { get; init; }
    public bool ClipboardSync { get; init; } = true;
    public bool External { get; init; }
    public int Width { get; init; } = 1280;
    public int Height { get; init; } = 850;
    public string? ActiveSerial { get; init; }
    public SavedDevice[] Devices { get; init; } = [];
}

public sealed class SessionStore(string path)
{
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BAV", "session.json");
    public SavedSession Load()
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 262144) return new();
            return Sanitize(JsonSerializer.Deserialize<SavedSession>(File.ReadAllText(path)) ?? new());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }
    public static SavedSession Sanitize(SavedSession value) => value with
    {
        Mode = Math.Clamp(value.Mode, 0, 2), Theme = Math.Clamp(value.Theme, 0, 1), Quality = Math.Clamp(value.Quality, 0, 2),
        Width = Math.Clamp(value.Width, 820, 7680), Height = Math.Clamp(value.Height, 500, 4320),
        Devices = (value.Devices ?? []).Where(d => d != null && !string.IsNullOrWhiteSpace(d.Serial) && d.Serial.Length <= 256 && d.Options != null)
            .Where(d => d.Options.DisplayId >= 0 && (!d.Serial.StartsWith("ios:", StringComparison.Ordinal) || d.Options.DisplayId == 0))
            .DistinctBy(d => (d.Serial, d.Options.DisplayId)).Take(8).Select(d => d with
            {
                Model = string.IsNullOrWhiteSpace(d.Model) ? "Android" : d.Model[..Math.Min(d.Model.Length, 128)],
                Options = d.Options with { MaxSize = Math.Clamp(d.Options.MaxSize, 320, 4096), Fps = Math.Clamp(d.Options.Fps, 5, 120) }
            }).ToArray()
    };
    public void Save(SavedSession session)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, JsonSerializer.Serialize(Sanitize(session))); File.Move(temporary, path, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public static class DeviceStatus
{
    public static string Availability(string? state) => state switch
    {
        "device" => "Conectado",
        "unauthorized" => "Sin autorización · acepta la depuración USB en Android",
        "offline" => "ADB sin respuesta · esperando reconexión",
        "display-missing" => "Pantalla no disponible · esperando a que Android la vuelva a publicar",
        null => "Desconectado · esperando reconexión automática",
        _ => $"ADB: {state} · esperando modo normal"
    };
    public static string Screen(string power, string policy)
    {
        if (Regex.IsMatch(power, @"mWakefulness=(Asleep|Dozing)\b")) return "Pantalla apagada · pulsa ☀ para despertar";
        bool locked = Regex.IsMatch(policy, @"\b(showing|mIsShowing)=true\b");
        if (locked && Regex.IsMatch(policy, @"\bsecure=true\b")) return "Bloqueo protegido · desbloquea Android; puede ocultar el video";
        if (locked) return "Pantalla bloqueada · pulsa ☀ o desbloquea Android";
        if (Regex.IsMatch(power, @"mWakefulness=Awake\b")) return "Conectado · pantalla encendida";
        return "Conectado · estado de pantalla no disponible";
    }
    public static int RetrySeconds(int failures) => Math.Min(30, 3 * (1 << Math.Clamp(failures - 1, 0, 4)));
}
