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
    private static string CountKey(int[] counts) => string.Join('.', counts);

    private static int[] Add(int[] left, int[] right) =>
        Enumerable.Range(0, left.Length).Select(i => left[i] + right[i]).ToArray();

    private static int[] Subtract(int[] left, int[] right) =>
        Enumerable.Range(0, left.Length).Select(i => left[i] - right[i]).ToArray();

    private static int Sum(int[] counts) => counts.Sum();

    private static IReadOnlyList<RollOutcome> Outcomes(int diceCount) =>
        OutcomeCache.GetOrAdd(diceCount, static count =>
        {
            var outcomes = new List<RollOutcome>();
            var counts = new int[6];

            void Enumerate(int face, int remaining)
            {
                if (face == 6)
                {
                    if (remaining != 0) return;
                    int factorial = Factorial(count);
                    for (int i = 0; i < counts.Length; i++)
                        factorial /= Factorial(counts[i]);
                    outcomes.Add(new RollOutcome(
                        (int[])counts.Clone(),
                        factorial / Math.Pow(6, count)));
                    return;
                }

                for (int value = 0; value <= remaining; value++)
                {
                    counts[face] = value;
                    Enumerate(face + 1, remaining - value);
                }

                counts[face] = 0;
            }

            Enumerate(0, count);
            return outcomes;
        });

    private static IReadOnlyList<RollOutcome> Outcomes(int diceCount, int limit)
    {
        var all = Outcomes(diceCount);
        if (all.Count <= limit) return all;

        return SampledOutcomeCache.GetOrAdd((diceCount, limit), _ =>
        {
            var ordered = all
                .OrderByDescending(outcome => outcome.Probability)
                .ThenByDescending(outcome => outcome.Counts.Max())
                .ToList();
            var tails = ordered
                .Where(outcome => outcome.Counts.Max() >= 5 ||
                                  outcome.Counts.Count(value => value > 0) >= 5)
                .ToList();
            var pool = tails.Count >= limit
                ? tails
                : ordered.Where(outcome => !tails.Contains(outcome)).ToList();
            var selected = tails.Take(limit).ToList();
            int remaining = limit - selected.Count;
            for (int i = 0; i < remaining; i++)
            {
                int index = (int)((i + 0.5) * pool.Count / Math.Max(1, remaining));
                selected.Add(pool[index]);
            }

            double totalWeight = selected.Sum(outcome => outcome.Probability);
            return selected
                .Select(outcome => outcome with { Probability = outcome.Probability / totalWeight })
                .ToList();
        });
    }

    private static int Factorial(int value)
    {
        int result = 1;
        for (int i = 2; i <= value; i++) result *= i;
        return result;
    }

    private sealed record RollOutcome(int[] Counts, double Probability);

    private sealed record MoveChoice(double Value, AvailableMoveDto Move);

    private sealed record HoldDecision(double Value, int[] KeptCounts);
}
