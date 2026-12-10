using Microsoft.EntityFrameworkCore;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;

namespace Yamb.Infrastructure.Persistence;

public sealed class EfLeaderboardRepository : ILeaderboardRepository
{
    private readonly IDbContextFactory<YambDbContext> _dbFactory;

    public EfLeaderboardRepository(IDbContextFactory<YambDbContext> dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task<IReadOnlyList<LeaderboardEntry>> GetTopAsync(int count)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await db.LeaderboardEntries
            .AsNoTracking()
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.AchievedAt)
            .Take(count)
            .Select(e => new LeaderboardEntry(e.Id, e.Participants, e.Score, e.AchievedAt))
            .ToListAsync();
    }

    public async Task<bool> QualifiesAsync(int score, int topN)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        return await QualifiesInternalAsync(db, score, topN);
    }

    public async Task AddAsync(LeaderboardEntry entry)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        db.LeaderboardEntries.Add(ToEntity(entry));
        await db.SaveChangesAsync();
    }

    public async Task TrimToAsync(int max)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await TrimInternalAsync(db, max);
        await db.SaveChangesAsync();
    }

    public async Task ClearAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await db.LeaderboardEntries.ExecuteDeleteAsync();
    }

    public async Task<bool> SubmitScoreAsync(Guid? gameId, string participants, int score, int maxEntries)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var trimmed = participants.Trim();
        if (trimmed.Length > 50) trimmed = trimmed[..50];

        if (gameId.HasValue && gameId.Value != Guid.Empty)
        {
            bool alreadySubmitted = await db.LeaderboardEntries
                .AsNoTracking()
                .AnyAsync(e => e.GameId == gameId.Value && e.Participants == trimmed);
            if (alreadySubmitted)
            {
                await tx.CommitAsync();
                return false;
            }
        }

        if (!await QualifiesInternalAsync(db, score, maxEntries))
        {
            await tx.CommitAsync();
            return false;
        }

        db.LeaderboardEntries.Add(new LeaderboardEntryEntity
        {
            Id = Guid.NewGuid(),
            GameId = gameId is { } g && g != Guid.Empty ? g : null,
            Participants = trimmed,
            Score = score,
            AchievedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        await TrimInternalAsync(db, maxEntries);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return true;
    }

    private static async Task<bool> QualifiesInternalAsync(YambDbContext db, int score, int topN)
    {
        int count = await db.LeaderboardEntries.CountAsync();
        if (count < topN) return true;

        int cutoff = await db.LeaderboardEntries
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.AchievedAt)
            .Skip(topN - 1)
            .Select(e => e.Score)
            .FirstOrDefaultAsync();

        return score > cutoff;
    }

    private static async Task TrimInternalAsync(YambDbContext db, int max)
    {
        var toRemove = await db.LeaderboardEntries
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.AchievedAt)
            .Skip(max)
            .ToListAsync();

        if (toRemove.Count == 0) return;
        db.LeaderboardEntries.RemoveRange(toRemove);
    }

    private static LeaderboardEntryEntity ToEntity(LeaderboardEntry entry) => new()
    {
        Id = entry.Id,
        Participants = entry.Participants,
        Score = entry.Score,
        AchievedAt = entry.AchievedAt
    };
}
