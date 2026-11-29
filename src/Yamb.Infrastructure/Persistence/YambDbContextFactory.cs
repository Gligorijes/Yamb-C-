using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Yamb.Infrastructure.Persistence;

/// <summary>
/// Lets `dotnet ef` create the context without running a UI or console host.
/// </summary>
public sealed class YambDbContextFactory : IDesignTimeDbContextFactory<YambDbContext>
{
    public YambDbContext CreateDbContext(string[] args)
    {
        string? dataDir = Environment.GetEnvironmentVariable(
            InfrastructureDataPaths.DataDirectoryEnvironmentVariable);
        string databasePath = string.IsNullOrWhiteSpace(dataDir)
            ? "yamb.db"
            : Path.Combine(dataDir, "yamb.db");

        var options = new DbContextOptionsBuilder<YambDbContext>()
            .UseSqlite($"Data Source={databasePath}")
            .Options;
        return new YambDbContext(options);
    }
}
