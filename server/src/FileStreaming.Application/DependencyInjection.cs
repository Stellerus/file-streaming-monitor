using FileStreaming.Application.Export;
using FileStreaming.Application.Files;
using FileStreaming.Application.Monitoring;
using FileStreaming.Application.Privacy;
using FileStreaming.Application.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FileStreaming.Application;

/// <summary>Registration of the application layer.</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers the use cases and the real-time module. Settings objects (<see cref="MonitoringOptions"/>,
    /// <see cref="PrivacyOptions"/>) are taken from the container when the host has registered them, otherwise defaults.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(new MonitoringOptions());
        services.TryAddSingleton(new PrivacyOptions());

        services.AddSingleton<IClientIdMasker, HmacClientIdMasker>();

        // Real-time module: ingestion → processing → serving.
        services.AddSingleton<TransferCounters>();
        services.AddSingleton<ThroughputSampler>();
        services.AddSingleton<SlidingWindowAggregator>();
        services.AddSingleton<IMetricsSampleObserver>(sp => sp.GetRequiredService<SlidingWindowAggregator>());
        services.AddSingleton<SnapshotBuilder>();
        services.AddSingleton<MonitoringPipeline>();
        services.AddSingleton<ILiveUpdateTrigger>(sp => sp.GetRequiredService<MonitoringPipeline>());
        services.AddSingleton<MonitoringSwitch>();

        // Use cases.
        services.AddSingleton<CatalogService>();
        services.AddSingleton<TransferTracker>();
        services.AddSingleton<SessionQueryService>();
        services.AddSingleton<ExportService>();
        services.AddSingleton<ISessionExportFormatter, CsvSessionFormatter>();
        services.AddSingleton<ISessionExportFormatter, JsonSessionFormatter>();

        return services;
    }
}
