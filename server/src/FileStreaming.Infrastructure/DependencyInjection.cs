using FileStreaming.Application.Files;
using FileStreaming.Application.Monitoring;
using FileStreaming.Application.Sessions;
using FileStreaming.Infrastructure.Files;
using FileStreaming.Infrastructure.Live;
using FileStreaming.Infrastructure.Persistence;
using FileStreaming.Infrastructure.Sessions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FileStreaming.Infrastructure;

/// <summary>Registration and start-up of the infrastructure layer.</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers the implementations of the application ports. The sections "Storage", "Persistence" and
    /// "Experiment" of the configuration are read when the services are first resolved, not here: configuration
    /// sources added after this call (environment-specific files, test hosts) are taken into account.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton(sp =>
            sp.GetRequiredService<IConfiguration>().GetSection("Storage").Get<StorageOptions>() ?? new StorageOptions());
        services.AddSingleton(sp =>
        {
            var configuration = sp.GetRequiredService<IConfiguration>();
            var persistence = configuration.GetSection("Persistence").Get<PersistenceOptions>() ?? new PersistenceOptions();
            persistence.RunLabel ??= configuration["Experiment:RunLabel"];
            return persistence;
        });

        services.AddSingleton<IFileStorage, FileSystemStorage>();
        services.AddSingleton<IActiveSessionRegistry, InMemoryActiveSessionRegistry>();
        services.AddSingleton<ISnapshotFeed, LiveFeed>();

        services.AddDbContextFactory<SessionDbContext>((sp, options) =>
        {
            var path = Path.GetFullPath(sp.GetRequiredService<PersistenceOptions>().SqlitePath);
            options.UseSqlite(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
        });

        // "sqlite" (default): the journal survives restarts; "memory": for quick local runs without a database file.
        services.AddSingleton<ISessionJournal>(sp => sp.GetRequiredService<PersistenceOptions>().UsesSqlite
            ? ActivatorUtilities.CreateInstance<SqliteSessionJournal>(sp)
            : new InMemorySessionJournal());

        return services;
    }

    /// <summary>
    /// Prepares storage before the server accepts requests: applies database migrations, switches SQLite to
    /// write-ahead logging (readers do not block the writer) and closes sessions left active by a crash (NFR-08).
    /// </summary>
    public static async Task InitializeInfrastructureAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var persistence = services.GetRequiredService<PersistenceOptions>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DependencyInjection).FullName!);

        if (persistence.UsesSqlite)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(persistence.SqlitePath));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var contexts = services.GetRequiredService<IDbContextFactory<SessionDbContext>>();
            await using var db = await contexts.CreateDbContextAsync(cancellationToken);
            await db.Database.MigrateAsync(cancellationToken);
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
            logger.LogInformation("Session journal: SQLite at {DatabasePath}", Path.GetFullPath(persistence.SqlitePath));
        }
        else
        {
            logger.LogWarning("Session journal: in memory; session records are lost when the server stops");
        }

        var journal = services.GetRequiredService<ISessionJournal>();
        var time = services.GetRequiredService<TimeProvider>();
        var closed = await journal.CloseUnfinishedAsync(time.GetUtcNow(), cancellationToken);
        if (closed > 0)
        {
            logger.LogWarning("{Count} sessions were still active when the server stopped; marked as interrupted", closed);
        }
    }
}
