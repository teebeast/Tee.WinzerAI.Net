using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Winzer.Arena;
using Winzer.Engine;
using Winzer.Engine.Opponents;

namespace Winzer.Luecken;

public sealed record Ergebnis(double Years, double Broke, double Points3, double Net3, double Points5, double Net5);

public static class Messung
{
    /// <summary>Solo auf gleichen Startwerten: Jahre bis 600 Punkte (nicht erreicht = 14 bzw. pleite = 22), Stand nach 3 und 5 Jahren</summary>
    public static Ergebnis Solo(Seat seat, RegionId[] regions, int from, int seeds, int threads, int maxYears = 14)
    {
        var rows = new (double Y, bool B, double P3, double N3, double P5, double N5)[seeds * regions.Length];
        Parallel.For(0, rows.Length, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
        {
            var state = Start(from + job / regions.Length, [regions[job % regions.Length]]);
            double p3 = 600, n3 = 0, p5 = 600, n5 = 0;
            while (string.IsNullOrEmpty(state.WinnerId) && !state.Finished && state.Year <= maxYears)
            {
                var year = state.Year;
                state = seat.Turn(state);
                var p = state.Players[0];
                if (state.Year != year && year == 3) (p3, n3) = (p.Points, Market.NetWorth(p));
                if (state.Year != year && year == 5) (p5, n5) = (p.Points, Market.NetWorth(p));
            }
            var me = state.Players[0];
            if (n5 == 0) (p5, n5) = (me.Points, Market.NetWorth(me));
            rows[job] = (me.Bankrupt ? 22 : string.IsNullOrEmpty(state.WinnerId) ? 14 : Arena.Match.Clock(state), me.Bankrupt, p3, n3, p5, n5);
        });
        return new Ergebnis(rows.Average(r => r.Y), rows.Average(r => r.B ? 1 : 0), rows.Average(r => r.P3), rows.Average(r => r.N3), rows.Average(r => r.P5), rows.Average(r => r.N5));
    }

    public static GameState Start(int seed, RegionId[] regions, int human = -1, double target = 600)
    {
        var state = Game.NewGame(new NewGameOptions
        {
            Seed = seed, TargetPoints = target, RulesVersion = 2,
            Players = regions.Select((r, i) => new NewPlayer { Name = $"P{i + 1}", RegionId = r, Ai = i == human ? null : AiProfileId.Tradition }).ToList(),
        });
        state.Silent = true;
        // Ohne Stufe gälte jeder als Gegner alter Art und bekäme sein Jahresziel zugeteilt, statt es zu wählen
        foreach (var p in state.Players) { p.Ambitions = []; p.Difficulty = null; p.Goal = null; if (p.Ai is not null) p.Level = AiLevel.Meister; }
        return state;
    }

    /// <summary>Anteil der Siege von a gegen b im Zweierduell im selben Gebiet; <paramref name="first"/>: a sitzt immer vorn</summary>
    public static double Duel(Seat a, Seat b, RegionId[] regions, int from, int games, int threads, bool first = false)
    {
        var wins = 0; var n = 0;
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
        {
            var chair = first ? 0 : job & 1;
            var home = regions[job / 2 % regions.Length];
            var state = Start(from + job / 2, [home, home]);
            while (string.IsNullOrEmpty(state.WinnerId) && !state.Finished && state.Year <= 25) state = (state.CurrentPlayer == chair ? a : b).Turn(state);
            if (string.IsNullOrEmpty(state.WinnerId)) return;
            Interlocked.Increment(ref n);
            if (state.Players[chair].Id == state.WinnerId) Interlocked.Increment(ref wins);
        });
        Console.WriteLine($"  {a.Name,-26} gegen {b.Name}{(first ? " (sitzt vorn)" : "")}: Siege {Tournament.Share(wins, Math.Max(1, n))}");
        return (double)wins / Math.Max(1, n);
    }

    /// <summary>Wie oft gewinnt welcher Sitz? <paramref name="first"/> sitzt vorn, alle anderen spielen <paramref name="seat"/>.</summary>
    public static void Sitze(Seat first, Seat seat, RegionId[] regions, int players, int from, int games, int threads, int chair = 0)
    {
        var wins = new int[players]; var late = 0;
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
        {
            var state = Start(from + job, [.. Enumerable.Repeat(regions[job % regions.Length], players)]);
            while (string.IsNullOrEmpty(state.WinnerId) && !state.Finished && state.Year <= 25) state = (state.CurrentPlayer == chair ? first : seat).Turn(state);
            var w = state.Players.FindIndex(p => p.Id == state.WinnerId);
            if (w < 0) return;
            Interlocked.Increment(ref wins[w]);
            // Sieg mitten in der Runde: Die Runde zu Ende spielen lassen – hätte dann ein anderer vorn gelegen?
            if (state.CurrentPlayer != w || w == players - 1) return;
            state.WinnerId = null;
            state.TargetPoints = 1e9;
            for (var i = w + 1; i < players; i++) { state.CurrentPlayer = i; if (!state.Players[i].Bankrupt) { state.TargetPoints = 600; Opponent.PlayInPlace(state, ((Spieler)seat).Strategy); state.WinnerId = null; } }
            if (state.Players.Any(p => p.Points >= 600 && p != state.Players[w])) Interlocked.Increment(ref late);
        });
        Console.WriteLine($"{players} Spieler, auf Sitz {chair + 1} {first.Name}: Siege je Sitz {string.Join("  ", wins.Select(w => $"{100.0 * w / wins.Sum():0.0} %"))}  (n={wins.Sum()}); in {100.0 * late / wins.Sum():0.0} % hätte ein späterer Sitz das Ziel in derselben Runde auch erreicht");
    }

    static readonly (string Key, string Name)[] Sources =
    [
        ("Meilenstein", "Meilensteine"), ("Ambition erfüllt", "Ambitionen"), ("Jahresziel erreicht", "Jahresziele"), ("amtliche Prüfung", "Amtliche Prüfung"),
        ("Rebenkrone", "Große Rebenkrone"), ("Regionale Weinprämierung", "Regionale Prämierung"), ("stiftet", "Spenden"), ("Flaschen an", "Aufträge"),
        ("Exportvertrag mit", "Export"), ("Schatzkammer", "Schatzkammer"), ("Winzer des Jahres", "Glück"), ("Weinkritiker", "Glück"),
    ];

    /// <summary>Woher kommen die Punkte? Liest das Logbuch von Solopartien.</summary>
    public static void Quellen(Seat seat, RegionId[] regions, int from, int seeds, int threads)
    {
        var sums = new ConcurrentDictionary<string, double>();
        var games = seeds * regions.Length;
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
        {
            var state = Start(from + job / regions.Length, [regions[job % regions.Length]]);
            state.Silent = false;
            while (string.IsNullOrEmpty(state.WinnerId) && !state.Finished && state.Year <= 14)
            {
                state.Log.Clear();
                state = seat.Turn(state);
                foreach (var e in state.Log)
                {
                    var m = Regex.Match(e.Text, @"\+([\d.]+) Punkte");
                    if (!m.Success) continue;
                    var name = Sources.FirstOrDefault(s => e.Text.Contains(s.Key)).Name ?? "Sonstiges";
                    sums.AddOrUpdate(name, double.Parse(m.Groups[1].Value), (_, v) => v + double.Parse(m.Groups[1].Value));
                }
            }
        });
        var total = sums.Values.Sum();
        Console.WriteLine($"Punktequellen {seat.Name} ({total / games:0} Punkte je Partie):");
        foreach (var (name, sum) in sums.OrderByDescending(s => s.Value)) Console.WriteLine($"  {name,-22} {sum / games,6:0.0}  {100 * sum / total,5:0.0} %");
    }
}
