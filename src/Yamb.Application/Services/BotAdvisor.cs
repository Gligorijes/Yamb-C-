using System.Collections.Concurrent;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;
using Yamb.Domain.Services;

namespace Yamb.Application.Services;

public sealed partial class BotAdvisor : IBotAdvisor
{
    private static readonly ConcurrentDictionary<int, IReadOnlyList<RollOutcome>> OutcomeCache = new();
    private static readonly ConcurrentDictionary<(int Count, int Limit), IReadOnlyList<RollOutcome>> SampledOutcomeCache = new();
    private static readonly ConcurrentDictionary<(GameRuleset Rules, int RollNumber, string Counts), IReadOnlyList<int>> ScoreCache = new();
    private readonly GameRuleset _rules;
    private readonly IBotExperienceStore _experience;

    public BotAdvisor(GameRuleset? ruleset = null, IBotExperienceStore? experience = null)
    {
        _rules = ruleset ?? GameRuleset.Default;
        _experience = experience ?? NullBotExperienceStore.Instance;
    }

    public AvailableMoveDto? ChooseMove(GameDto game, IReadOnlyList<AvailableMoveDto> moves)
    {
        var rules = RulesFor(game);
        var plan = CreatePlan(game, moves, rules, game.AnnouncedRow);
        var counts = ToCounts(game.Dice.Dice.Select(die => die.Value));
        var choice = plan.BestMove(counts, game.RollNumber, game.AllDiceThrownThisRoll);
        if (choice?.Move is { } chosen)
            Remember(game, BotDecisionKind.Move, BotExperienceKeys.Move(chosen));
        return choice?.Move;
    }

    public IReadOnlyList<int> ChooseDiceToHold(GameDto game, IReadOnlyList<AvailableMoveDto> moves)
    {
        var rules = RulesFor(game);
        if (game.RollNumber < 1 || game.RollNumber >= rules.MaxRollsPerTurn ||
            game.Dice.Dice.Count == 0)
            return Array.Empty<int>();

        if (OnlyHandMovesRemain(moves))
            return Array.Empty<int>();

        var plan = CreatePlan(game, moves, rules, game.AnnouncedRow);
        var counts = ToCounts(game.Dice.Dice.Select(die => die.Value));
        var decision = plan.ChooseHold(counts, game.RollNumber, game.AllDiceThrownThisRoll);
        Remember(game, BotDecisionKind.Hold, BotExperienceKeys.Hold(decision.KeptCounts));
        return DiceToToggle(game, decision.KeptCounts);
    }

    public bool ShouldFinishTurn(GameDto game, IReadOnlyList<AvailableMoveDto> moves)
    {
        var rules = RulesFor(game);
        if (game.RollNumber < 1 || game.RollNumber >= rules.MaxRollsPerTurn)
            return false;

        if (OnlyHandMovesRemain(moves))
            return true;

        var plan = CreatePlan(game, moves, rules, game.AnnouncedRow);
        var counts = ToCounts(game.Dice.Dice.Select(die => die.Value));
        var (stop, roll) = plan.CompareStopAndRoll(
            counts,
            game.RollNumber,
            game.AllDiceThrownThisRoll);
        var stateKey = BotExperienceKeys.State(game);
        double finishValue = stop +
            ExperienceBonus(BotDecisionKind.StopRolling, stateKey, BotExperienceKeys.Stop(true));
        double continueValue = roll +
            ExperienceBonus(BotDecisionKind.StopRolling, stateKey, BotExperienceKeys.Stop(false));
        bool finish = finishValue >= continueValue;
        Remember(
            game,
            BotDecisionKind.StopRolling,
            BotExperienceKeys.Stop(finish));
        return finish;
    }

    public Row? ChooseAnnouncement(
        GameDto game,
        IReadOnlyList<AvailableMoveDto> moves,
        IReadOnlyList<AvailableMoveDto> candidates)
    {
        if (game.AnnouncedRow.HasValue || game.RollNumber == 0 || candidates.Count == 0)
            return null;

        var rules = RulesFor(game);
        var engine = new ScoringEngine(rules);
        var counts = ToCounts(game.Dice.Dice.Select(die => die.Value));
        var stateKey = BotExperienceKeys.State(game);
        var baseline = CreatePlan(game, moves, rules, null)
            .ExpectedValue(counts, game.RollNumber, game.AllDiceThrownThisRoll) +
            ExperienceBonus(BotDecisionKind.Announcement, stateKey, BotExperienceKeys.Announcement(null));

        var shortlist = candidates
            .Where(candidate => !IsFilled(game, candidate.Column, candidate.Row))
            .OrderByDescending(candidate => candidate.PreviewScore + engine.GetMaximum(candidate.Row) * 0.25)
            .Take(7)
            .ToList();

        AvailableMoveDto? best = null;
        double bestValue = double.NegativeInfinity;
        foreach (var candidate in shortlist)
        {
            double value = CreatePlan(game, new[] { candidate }, rules, candidate.Row)
                .ExpectedValue(counts, game.RollNumber, game.AllDiceThrownThisRoll) +
                ExperienceBonus(BotDecisionKind.Announcement, stateKey, BotExperienceKeys.Announcement(candidate.Row));
            if (value > bestValue)
            {
                bestValue = value;
                best = candidate;
            }
        }

        var selection = bestValue > baseline + 1.5 ? best?.Row : null;
        Remember(game, BotDecisionKind.Announcement, BotExperienceKeys.Announcement(selection));
        return selection;
    }

    /// <summary>
    /// The Hand column is the only one that depends on all dice being thrown in
    /// the current roll. Holding dice there would leave the bot with no legal
    /// move on the final roll, so always finish the turn instead of rolling.
    /// </summary>
    private static bool OnlyHandMovesRemain(IReadOnlyList<AvailableMoveDto> moves) =>
        moves.Count == 0 || moves.All(move => move.Column == Column.Hand);

    private void Remember(GameDto game, BotDecisionKind kind, string moveKey)
    {
        _experience.RememberDecision(new BotDecisionRecord(
            game.Id,
            kind,
            BotExperienceKeys.State(game),
            moveKey,
            DateTime.UtcNow,
            game.Players.Sum(player => player.Scoresheet.FilledCells) * 10 + game.RollNumber));
    }

    private Plan CreatePlan(
        GameDto game,
        IReadOnlyList<AvailableMoveDto> moves,
        GameRuleset rules,
        Row? announcedRow)
    {
        var engine = new ScoringEngine(rules);
        var candidates = BuildCandidates(game, moves, announcedRow);
        return new Plan(this, game, rules, engine, candidates, announcedRow);
    }

    private GameRuleset RulesFor(GameDto game)
    {
        int diceCount = Math.Clamp(game.Dice.Dice.Count, 5, 6);
        return _rules with
        {
            DiceCount = diceCount,
            ScoringDiceCount = Math.Min(_rules.ScoringDiceCount, diceCount)
        };
    }
}
