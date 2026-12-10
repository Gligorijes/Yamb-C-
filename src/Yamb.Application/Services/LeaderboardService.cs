using Microsoft.Extensions.Options;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Options;

namespace Yamb.Application.Services;

public sealed class LeaderboardService : ILeaderboardService
{
    private readonly ILeaderboardRepository _repository;
    private readonly LeaderboardOptions _options;
    private static readonly SemaphoreSlim SubmitGate = new(1, 1);

    public LeaderboardService(ILeaderboardRepository repository, IOptions<LeaderboardOptions> options)
    {
        _repository = repository;
        _options = options.Value;
    }

    public async Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(int? count = null)
    {
        int requested = Math.Clamp(count ?? _options.MaxEntries, 1, _options.MaxEntries);
        var entries = await _repository.GetTopAsync(requested);
        return entries
            .Select((entry, index) => new LeaderboardEntryDto(index + 1, entry.Participants, entry.Score, entry.AchievedAt))
            .ToList();
    }

    public Task<bool> IsHighScoreAsync(int score) =>
        _repository.QualifiesAsync(score, _options.MaxEntries);

    public Task<bool> SubmitScoreAsync(string participants, int score) =>
        SubmitScoreAsync(Guid.Empty, participants, score);

    public async Task<bool> SubmitScoreAsync(Guid gameId, string participants, int score)
    {
        if (string.IsNullOrWhiteSpace(participants))
            throw new ArgumentException("Participants cannot be empty.", nameof(participants));

        await SubmitGate.WaitAsync();
        try
        {
            return await _repository.SubmitScoreAsync(
                gameId == Guid.Empty ? null : gameId,
                participants,
                score,
                _options.MaxEntries);
        }
        finally
        {
            SubmitGate.Release();
        }
    }

    public Task ClearScoresAsync() => _repository.ClearAsync();
}
