using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AutoFipe.Core.Data;

/// <summary>Cria contextos de curta duração apontando para um arquivo SQLite.</summary>
public class AutoFipeDbFactory(string databasePath)
{
    public string DatabasePath { get; } = databasePath;

    public static string BuildConnectionString(string path, bool pooling = true) => new SqliteConnectionStringBuilder
    {
        DataSource = path,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Pooling = pooling,
        DefaultTimeout = 30
    }.ToString();

    public static AutoFipeDbContext Create(string path, bool pooling = true)
    {
        var options = new DbContextOptionsBuilder<AutoFipeDbContext>()
            .UseSqlite(BuildConnectionString(path, pooling))
            .Options;
        return new AutoFipeDbContext(options);
    }

    public AutoFipeDbContext CreateDbContext() => Create(DatabasePath);

    /// <summary>Aplica as migrations e liga o modo WAL (App e Worker acessam o banco ao mesmo tempo).</summary>
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await using var db = CreateDbContext();
        await db.Database.MigrateAsync(ct);
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct);
    }
}

/// <summary>Usado apenas pelo "dotnet ef" em tempo de design.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AutoFipeDbContext>
{
    public AutoFipeDbContext CreateDbContext(string[] args) =>
        AutoFipeDbFactory.Create(Path.Combine(Path.GetTempPath(), "autofipe-design.db"));
}
