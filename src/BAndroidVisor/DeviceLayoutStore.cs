using System.Text.Json;

namespace BAndroidVisor;

// Relative dimensions survive window/DPI changes and are keyed by ADB identity,
// never by the current tab position. Each horizontal row shares a height.
internal sealed class DeviceLayoutStore
{
    private readonly string _path;
    private Dictionary<string, double[]> _sizes = new(StringComparer.Ordinal);

    public DeviceLayoutStore(string? path = null)
    {
        _path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BAV", "layout.json");
        try
        {
            if (!File.Exists(_path) || new FileInfo(_path).Length > 262144) return;
            var sizes = JsonSerializer.Deserialize<Dictionary<string, double[]>>(File.ReadAllText(_path));
            if (sizes != null)
                foreach (var item in sizes.Take(512))
                    if (item.Value is { Length: 2 } && item.Value.All(x => double.IsFinite(x) && x > 0))
                        _sizes[item.Key] = item.Value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
    }

    private double Weight(string[][] groups, int axis) => groups.Sum(group => group.Average(id => _sizes.TryGetValue(id, out var size) ? size[axis] : 1));

    public double Ratio(string[][] first, string[][] second, bool width)
    {
        int axis = width ? 0 : 1;
        var a = Weight(first, axis); var b = Weight(second, axis);
        return a / (a + b);
    }

    public void Resize(string[][] first, string[][] second, bool width, double ratio)
    {
        if (!double.IsFinite(ratio)) return;
        ratio = Math.Clamp(ratio, 0.001, 0.999);
        int axis = width ? 0 : 1;
        var a = Weight(first, axis); var b = Weight(second, axis);
        Scale(first, (a + b) * ratio / a);
        Scale(second, (a + b) * (1 - ratio) / b);
        void Scale(string[][] groups, double factor)
        {
            foreach (var id in groups.SelectMany(g => g).Distinct())
            {
                if (!_sizes.TryGetValue(id, out var size)) _sizes[id] = size = [1, 1];
                size[axis] = Math.Clamp(size[axis] * factor, 0.000001, 1000000);
            }
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(_sizes));
            File.Move(temporary, _path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
