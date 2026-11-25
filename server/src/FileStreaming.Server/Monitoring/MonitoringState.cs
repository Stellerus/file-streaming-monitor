/// <summary>
/// Switch for session tracking. Turning it off gives the plain-HTTP baseline of experiment E-0 (US-5.3, NFR-04).
/// </summary>
public sealed class MonitoringState(IConfiguration configuration)
{
    private volatile bool _enabled = configuration.GetValue("Monitoring:Enabled", true);

    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }
}
