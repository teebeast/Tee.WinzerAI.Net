using Winzer.Engine;
using Winzer.Engine.Opponents;

namespace Winzer.Arena;

/// <summary>Wie viele Auftragsanfragen kommen bis Ende Jahr 6, und wie viele passen auf den eigenen Wein?</summary>
public static class OrderStudy
{
    public static void Run(RegionId[] regions, int from, int games, int threads)
    {
        var rows = new List<(double Offers, double Fit, double Delivered)>();
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, game =>
        {
            var home = regions[game % regions.Length];
            var state = Game.NewGame(new NewGameOptions
            {
                Seed = from + game, TargetPoints = 100_000, RulesVersion = 2,
                Players = Balance.Styles.Select(s => new NewPlayer { Name = $"{s}", RegionId = home, Ai = s, Level = AiLevel.Fortgeschritten }).ToList(),
            });
            state.Silent = true;
            var seen = new HashSet<string>();
            var offers = new Dictionary<string, int>();
            var fits = new Dictionary<string, int>();
            while (!state.Finished && state.Year <= 6)
            {
                var me = Rules.CurrentPlayer(state);
                foreach (var o in me.OrderOffers)
                {
                    if (!seen.Add(me.Id + o.Id)) continue;
                    offers[me.Id] = offers.GetValueOrDefault(me.Id) + 1;
                    if (Orders.WineFor(me, o) >= o.Bottles) fits[me.Id] = fits.GetValueOrDefault(me.Id) + 1;
                }
                state = Ai.PlayAiTurn(state);
            }
            lock (rows) foreach (var p in state.Players) if (!p.Bankrupt) rows.Add((offers.GetValueOrDefault(p.Id), fits.GetValueOrDefault(p.Id), p.Stats.OrdersDelivered));
        });
        void Show(string name, Func<(double Offers, double Fit, double Delivered), double> f)
        {
            var v = rows.Select(f).Order().ToList();
            Console.WriteLine($"{name,-22} Mittel {v.Average():0.0}   10 % der Partien höchstens {v[v.Count / 10]:0}, 10 % mindestens {v[v.Count * 9 / 10]:0}");
        }
        Console.WriteLine($"Jahr 2 bis 6, {rows.Count} Güter");
        Show("Anfragen", r => r.Offers);
        Show("davon passend", r => r.Fit);
        Show("geliefert", r => r.Delivered);
    }
}
