using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FileStreaming.Infrastructure.Persistence;

/// <summary>
/// One row of the session journal (table "sessions"). Times are stored as Unix milliseconds: SQLite has no date
/// type, and integers can be compared, ordered and indexed directly.
/// </summary>
public sealed class SessionRecord
{
    /// <summary>Session id.</summary>
    public Guid Id { get; set; }

    /// <summary>Requested file name.</summary>
    public string FileName { get; set; } = "";

    /// <summary>X-Client-Id as sent by the client (kept until the experiment series is analysed, BA 2.8).</summary>
    public string? ClientId { get; set; }

    /// <summary>X-Transfer-Id (support code).</summary>
    public string? TransferId { get; set; }

    /// <summary>active, completed, interrupted or failed.</summary>
    public string Status { get; set; } = "";

    /// <summary>HTTP status code, null while active.</summary>
    public int? StatusCode { get; set; }

    /// <summary>Error code of failed sessions.</summary>
    public string? ErrorCode { get; set; }

    /// <summary>First byte of a partial delivery.</summary>
    public long? RangeStart { get; set; }

    /// <summary>Last byte of a partial delivery.</summary>
    public long? RangeEnd { get; set; }

    /// <summary>Bytes the response was meant to carry.</summary>
    public long BytesExpected { get; set; }

    /// <summary>Bytes sent; written when the session ends.</summary>
    public long BytesSent { get; set; }

    /// <summary>Start, Unix milliseconds (UTC).</summary>
    public long StartedAtMs { get; set; }

    /// <summary>End, Unix milliseconds (UTC); null while active.</summary>
    public long? EndedAtMs { get; set; }

    /// <summary>
    /// Label of the run that produced the session (Experiment__RunLabel), for example "native" or "docker-bridge".
    /// Lets experiment series be compared without a schema change.
    /// </summary>
    public string? RunLabel { get; set; }
}

/// <summary>Entity Framework Core context of the session journal.</summary>
public sealed class SessionDbContext(DbContextOptions<SessionDbContext> options) : DbContext(options)
{
    /// <summary>The journal.</summary>
    public DbSet<SessionRecord> Sessions => Set<SessionRecord>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var session = modelBuilder.Entity<SessionRecord>();
        session.ToTable("sessions");
        session.HasKey(s => s.Id);

        session.Property(s => s.Id).HasColumnName("id");
        session.Property(s => s.FileName).HasColumnName("file_name").HasMaxLength(255).IsRequired();
        session.Property(s => s.ClientId).HasColumnName("client_id").HasMaxLength(64);
        session.Property(s => s.TransferId).HasColumnName("transfer_id").HasMaxLength(64);
        session.Property(s => s.Status).HasColumnName("status").HasMaxLength(16).IsRequired();
        session.Property(s => s.StatusCode).HasColumnName("status_code");
        session.Property(s => s.ErrorCode).HasColumnName("error_code").HasMaxLength(32);
        session.Property(s => s.RangeStart).HasColumnName("range_start");
        session.Property(s => s.RangeEnd).HasColumnName("range_end");
        session.Property(s => s.BytesExpected).HasColumnName("bytes_expected");
        session.Property(s => s.BytesSent).HasColumnName("bytes_sent");
        session.Property(s => s.StartedAtMs).HasColumnName("started_at_ms");
        session.Property(s => s.EndedAtMs).HasColumnName("ended_at_ms");
        session.Property(s => s.RunLabel).HasColumnName("run_label").HasMaxLength(32);

        // Lists are ordered by start time and filtered by status; statistics filter by period.
        session.HasIndex(s => s.StartedAtMs).HasDatabaseName("ix_sessions_started_at_ms");
        session.HasIndex(s => new { s.Status, s.StartedAtMs }).HasDatabaseName("ix_sessions_status_started_at_ms");
        session.HasIndex(s => s.TransferId).HasDatabaseName("ix_sessions_transfer_id");
    }
}

/// <summary>Used only by the "dotnet ef" tools to create migrations; the running server configures the context itself.</summary>
public sealed class SessionDbContextDesignTimeFactory : IDesignTimeDbContextFactory<SessionDbContext>
{
    /// <inheritdoc />
    public SessionDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<SessionDbContext>().UseSqlite("Data Source=design-time.db").Options);
}
