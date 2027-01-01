using System.Text;
using Winzer.Engine;
using Winzer.Engine.Data;
using Winzer.Engine.Opponents;

namespace Winzer.Arena;

/// <summary>
/// Wie oft wird welches Jahresziel in welcher Lage geschafft? Bewertet jedes Jahr alle Ziele, auch die nicht gewählten.
/// Grundlage für die Punkte nach Schwierigkeit in <see cref="RulesV2"/>.
/// </summary>
public static class GoalStudy
{
    public static void Run(string path, RegionId[] regions, int from, int games, int threads)
    {
        var rows = new StringBuilder("stufe;stil;gebiet;jahr;ziel;punkte;angeboten;gewaehlt;geschafft;geld;frei;kredit;lager;bepflanzt;tragend;brach;bekannt;vermoegen;medaillen;auktion\n");
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, game =>
        {
            var level = Characters.Levels[game % 3];
            var home = regions[game / 3 % regions.Length];
            var state = Game.NewGame(new NewGameOptions
            {
                Seed = from + game, TargetPoints = 600, RulesVersion = 2,
                Players = Balance.Styles.Select(s => new NewPlayer { Name = $"{s}", RegionId = home, Ai = s, Level = level }).ToList(),
            });
            state.Silent = true;
            var open = new Dictionary<string, List<(string Head, GoalDef Goal, string Facts)>>();
            var starts = new Dictionary<string, Dictionary<string, double>>();
            var lines = new StringBuilder();
            while (string.IsNullOrEmpty(state.WinnerId) && !state.Finished && state.Year <= 15)
            {
                var me = Rules.CurrentPlayer(state);
                if (state.Month == 1)
                {
                    if (open.Remove(me.Id, out var old))
                    {
                        var then = me.Clone();
                        then.YearStart = starts[me.Id];
                        foreach (var (head, goal, rest) in old) lines.Append(head).Append(RulesV2.GoalReached(state, then, goal) ? 1 : 0).Append(rest).Append('\n');
                    }
                    var medals = me.Bottles.Where(l => l.Awards.Count == 0).Select(Market.CompetitionBaseScore).Concat(me.Cellar.Select(b => b.Quality + Quality.QualityInfo(b.Level).CompetitionBonus))
                        .Sum(v => Economy.Competitions.Values.Count(c => v >= c.Thresholds[Medal.Bronze]));
                    var info = FormattableString.Invariant($";{me.Money:0};{Market.AvailableCredit(me):0};{me.Loan:0};{me.Bottles.Sum(l => l.Bottles) + me.Cellar.Sum(b => b.Hectoliters) * Economy.BottlesPerHl:0};{Market.PlantedHectares(me):0.0};{me.Plots.Where(p => p.Grape is not null && Rules.PlotAgeFactor(p, state.Year) > 0).Sum(p => p.Hectares):0.0};{me.Plots.Where(p => p.Grape is null).Sum(p => p.Hectares):0.0};{me.Reputation:0};{Market.NetWorth(me):0};{medals};{(state.Auction is null ? 0 : 1)}");
                    var offers = me.GoalOffers.ToHashSet();
                    var year = state.Year;
                    var available = RulesV2.Goals.Where(g => g.Available(state, me)).ToList();
                    var id = me.Id;
                    var style = me.Ai;
                    state = Ai.PlayAiTurn(state);
                    var chosen = state.Players.Find(p => p.Id == id)!.Goal;
                    open[id] = [.. available.Select(g => (FormattableString.Invariant($"{level};{style};{home};{year};{g.Id};{GoalRating.Points(me, g)};{(offers.Contains(g.Id) ? 1 : 0)};{(chosen == g.Id ? 1 : 0)};"), g, info))];
                }
                else
                {
                    var id = me.Id;
                    state = Ai.PlayAiTurn(state);
                    if (state.Players.Find(p => p.Id == id) is { YearStart.Count: > 0 } now && state.Month != 1) starts[id] = new(now.YearStart);
                }
            }
            lock (rows) rows.Append(lines);
        });
        File.WriteAllText(path, rows.ToString());
    }

    /// <summary>Welches Mostgewicht ist erreichbar, wenn die Trauben hängen bleiben? Vorhersage im Januar gegen Höchststand im Herbst.</summary>
    public static void Ripeness(RegionId[] regions, int from, int games)
    {
        var seen = new List<(double Forecast, double Best)>();
        for (var game = 0; game < games; game++)
        {
            var state = Game.NewGame(new NewGameOptions { Seed = from + game, TargetPoints = 600, RulesVersion = 2, Players = [new NewPlayer { Name = "Test", RegionId = regions[game % regions.Length] }] });
            state.Silent = true;
            for (var year = 1; year <= 4 && !state.Finished; year++)
            {
                var me = state.Players[0];
                me.Money = 200_000;
                var forecast = me.Plots.Where(p => p.Grape is not null && Rules.PlotAgeFactor(p, state.Year) > 0).Select(p => Vineyard.AutumnOechsle(state, me, p)).DefaultIfEmpty(0).Max();
                var best = 0.0;
                while (state.Year == year && !state.Finished)
                {
                    foreach (var p in state.Players[0].Plots) if (!p.HarvestedThisYear && p.Grape is not null && Rules.HarvestMonths.Contains(state.Month)) best = Math.Max(best, p.Oechsle);
                    if (Game.ApplyInPlace(state, new GameAction.EndTurn()) is not null) break;
                }
                seen.Add((forecast, best));
            }
        }
        foreach (var group in seen.GroupBy(s => Math.Floor(s.Forecast / 4) * 4).OrderBy(g => g.Key))
            Console.WriteLine($"Vorhersage {group.Key:0}–{group.Key + 4:0} °Oe: Auslese möglich in {100 * group.Average(s => s.Best >= 90 ? 1.0 : 0):0} % (n={group.Count()}), Höchststand im Mittel {group.Average(s => s.Best):0}");
    }
}
