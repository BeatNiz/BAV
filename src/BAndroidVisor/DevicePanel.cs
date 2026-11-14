namespace BAndroidVisor;

internal abstract class DevicePanel : Panel
{
    public abstract AndroidDevice Device { get; }
    public abstract ViewOptions Options { get; }
    public event Action<DevicePanel>? CloseRequested;
    protected void RequestClose() => CloseRequested?.Invoke(this);
    public abstract void Start();
    public abstract Task StopAsync();
    public abstract void UpdateAvailability(string? state);
    public abstract Task ProbeAsync();
}
