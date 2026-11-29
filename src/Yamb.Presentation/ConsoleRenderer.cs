using Yamb.Application.DTOs;
using Yamb.Domain.Enums;

namespace Yamb.Presentation;

/// <summary>
/// Console presentation only. All rule data comes from <see cref="GameDto"/>,
/// so the console cannot drift from the domain rules the way a hardcoded
/// column/roll table would.
/// </summary>
public static class ConsoleRenderer
{
    private static readonly Row[] RowOrder = Enum.GetValues<Row>();

    public static string RowLabel(Row row) => row switch
    {
        Row.Ones => "1s",
        Row.Twos => "2s",
        Row.Threes => "3s",
        Row.Fours => "4s",
        Row.Fives => "5s",
        Row.Sixes => "6s",
        Row.Max => "Max",
        Row.Min => "Min",
        Row.Straight => "St",
        Row.ThreeOfAKind => "3k",
        Row.FullHouse => "FH",
        Row.FourOfAKind => "4k",
        Row.Yamb => "Ya",
        _ => row.ToString()
    };

    public static string ColumnLabel(Column column) => column switch
    {
        Column.Downward => "D",
        Column.Upward => "U",
        Column.Free => "F",
        Column.Announcement => "A",
        Column.Hand => "H",
        Column.Directed => "R",
        Column.BothEnds => "B",
        Column.MiddleOut => "M",
        Column.Obligatory => "O",
        Column.Maximum => "X",
        _ => column.ToString()
    };

    public static string ColumnName(Column column) => column switch
    {
        Column.Downward => "D (Downward)",
        Column.Upward => "U (Upward)",
        Column.Free => "F (Free)",
        Column.Announcement => "A (Announcement)",
        Column.Hand => "H (Hand)",
        Column.Directed => "R (Directed)",
        Column.BothEnds => "B (BothEnds)",
        Column.MiddleOut => "M (MiddleOut)",
        Column.Obligatory => "O (Obligatory)",
        Column.Maximum => "X (Maximum)",
        _ => column.ToString()
    };

    public static void Render(GameDto game)
    {
        SafeClear();
        var player = game.Players[game.CurrentPlayerIndex];

        Console.WriteLine($"=== {game.Mode} | Turn: {player.Name} | Roll {game.RollNumber}/{game.MaxRollsPerTurn} ===");
        Console.WriteLine();

        if (game.AnnouncedRow is not null)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"Announced: {RowLabel(game.AnnouncedRow.Value)} - you MUST write it in column A this turn.");
            Console.ResetColor();
        }

        RenderSheet(player.Scoresheet, game.Columns);
        RenderDice(game);

        Console.WriteLine();
        Console.WriteLine("Columns: " + string.Join("  ", game.Columns.Select(c => $"{ColumnLabel(c)}={c}")));
        string announce = game.Columns.Contains(Column.Announcement) ? "  a=announce" : "";
        Console.WriteLine($"Commands: r=roll  h<n>=hold die n{announce}  w=write score  ?=help  q=quit");
    }

    private static void RenderSheet(ScoresheetDto sheet, IReadOnlyList<Column> columns)
    {
        Console.Write(new string(' ', 5));
        foreach (var column in columns)
            Console.Write($"{ColumnLabel(column),4}");
        Console.WriteLine();

        foreach (var row in RowOrder)
        {
            if (!sheet.RowTotals.ContainsKey(row)) continue;

            Console.Write($"{RowLabel(row),5}");
            foreach (var column in columns)
            {
                string cell = sheet.Cells.TryGetValue(column, out var cells) &&
                              cells.TryGetValue(row, out var value) && value.HasValue
                    ? value.Value.ToString()
                    : ".";
                Console.Write($"{cell,4}");
            }
            Console.WriteLine();
        }

        RenderBonusRow("Num", sheet, columns, b => b.NumbersBonus);
        RenderBonusRow("M+M", sheet, columns, b => b.MaxMinBonus);
        RenderBonusRow("Cmb", sheet, columns, b => b.CombinationsBonus);
        RenderColumnTotals(sheet, columns);

        Console.WriteLine($"{"TOTAL",5}  {sheet.FinalScore?.ToString() ?? "--"}");
    }

    private static void RenderBonusRow(
        string label,
        ScoresheetDto sheet,
        IReadOnlyList<Column> columns,
        Func<BonusesDto, int?> selector)
    {
        Console.Write($"{label,5}");
        foreach (var column in columns)
        {
            int? value = sheet.Bonuses.TryGetValue(column, out var bonuses) ? selector(bonuses) : null;
            Console.Write($"{(value.HasValue ? value.Value.ToString() : "."),4}");
        }
        Console.WriteLine();
    }

    private static void RenderColumnTotals(ScoresheetDto sheet, IReadOnlyList<Column> columns)
    {
        Console.Write($"{"Sum",5}");
        foreach (var column in columns)
        {
            int? total = sheet.ColumnTotals.TryGetValue(column, out var value) ? value : null;
            Console.Write($"{(total.HasValue ? total.Value.ToString() : "."),4}");
        }
        Console.WriteLine();
    }

    private static void RenderDice(GameDto game)
    {
        Console.WriteLine();
        Console.Write("Dice: ");
        for (int i = 0; i < game.Dice.Dice.Count; i++)
        {
            var die = game.Dice.Dice[i];
            Console.Write(die.IsHeld ? $"[{die.Value}]'" : $"[{die.Value}]");
            Console.Write(' ');
        }
        Console.WriteLine("  (' = held)");
    }

    public static void RenderRules(GameDto? game = null)
    {
        SafeClear();
        int rolls = game?.MaxRollsPerTurn ?? 3;
        int dice = game?.Dice.Dice.Count ?? 6;
        int scoring = game?.ScoringDiceCount ?? Math.Min(5, dice);
        var columns = game?.Columns ?? Enum.GetValues<Column>().Where(IsKnownColumn).ToList();

        Console.WriteLine(
            $"""
            YAMB - HOW TO PLAY

            Each turn: roll up to {rolls} times, hold dice between rolls, then write ONE score.
            Only {scoring} of the {dice} dice count toward each score.

            ROWS:
              1s..6s   sum of ALL matching dice
              Max      sum of the highest scoring dice
              Min      sum of the lowest scoring dice
              St       straight: 66 / 56 / 46 on 1st / 2nd / 3rd roll
              3k       three of a kind: 3 x face + 20
              FH       full house (3+2, different faces): 3xf1 + 2xf2 + 30
              4k       four of a kind: 4 x face + 40
              Ya       yamb (all scoring dice equal): face x {scoring} + 50

            COLUMNS (this game):
            {string.Join(Environment.NewLine, columns.Select(c => $"  {ColumnLabel(c)}  {c,-12} {ColumnRule(c)}"))}

            BONUSES (per column):
              Num  numbers 1-6 sum + 30 if >= 60
              M+M  (Max - Min) x Ones
              Cmb  sum of St + 3k + FH + 4k + Ya

                    Final score = sum of all column totals.
            """);
    }

    private static string ColumnRule(Column column) => column switch
    {
        Column.Downward => "fill top to bottom, strictly in order",
        Column.Upward => "fill bottom to top, strictly in order",
        Column.Free => "fill any empty cell",
        Column.Announcement => "declare a row after roll 1; write it that turn",
        Column.Hand => "valid only when the last roll had no held dice",
        Column.Directed => "follow the row announced for this turn",
        Column.BothEnds => "fill from the top down or the bottom up",
        Column.MiddleOut => "fill from Max upward or from Min downward",
        Column.Obligatory => "fill cells in the fixed release order",
        Column.Maximum => "write only a row's theoretical maximum",
        _ => string.Empty
    };

    private static bool IsKnownColumn(Column column) => Enum.IsDefined(column);

    public static void SafeClear()
    {
        try
        {
            Console.Clear();
        }
        catch (IOException)
        {
        }
    }
}
