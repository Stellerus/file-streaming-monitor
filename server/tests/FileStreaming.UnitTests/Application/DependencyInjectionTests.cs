using FileStreaming.Application;
using FileStreaming.Application.Export;
using FileStreaming.Application.Files;
using FileStreaming.Application.Monitoring;
using FileStreaming.Application.Sessions;
using FileStreaming.Infrastructure.Live;
using FileStreaming.Infrastructure.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FileStreaming.UnitTests.Application;

public class DependencyInjectionTests
{
    private sealed class EmptyStorage : IFileStorage
    {
        public IReadOnlyList<StoredFile> List() => [];

        public StoredFile? Find(string name) => null;

        public Stream OpenRead(StoredFile file) => Stream.Null;
    }

    [Fact]
    public void Every_use_case_can_be_built_from_the_registrations()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IFileStorage, EmptyStorage>()
            .AddSingleton<IActiveSessionRegistry, InMemoryActiveSessionRegistry>()
            .AddSingleton<ISessionJournal, InMemorySessionJournal>()
            .AddSingleton<ISnapshotFeed, LiveFeed>()
            .AddApplication()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        Assert.NotNull(services.GetRequiredService<CatalogService>());
        Assert.NotNull(services.GetRequiredService<TransferTracker>());
        Assert.NotNull(services.GetRequiredService<SessionQueryService>());
        Assert.NotNull(services.GetRequiredService<ExportService>());
        Assert.NotNull(services.GetRequiredService<MonitoringPipeline>());
        Assert.True(services.GetRequiredService<MonitoringSwitch>().Enabled);
        Assert.Equal(2, services.GetServices<ISessionExportFormatter>().Count());
        Assert.Same(TimeProvider.System, services.GetRequiredService<TimeProvider>());
        Assert.NotNull(services.GetRequiredService<ILogger<TransferTracker>>());
    }
}
