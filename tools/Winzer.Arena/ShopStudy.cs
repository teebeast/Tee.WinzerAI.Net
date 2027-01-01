using Winzer.Engine;
using Winzer.Engine.Data;

namespace Winzer.Arena;

/// <summary>Hält der Hofladen, was die Anzeige verspricht? Vergleicht die Nachfrage-Anzeige am Zuganfang mit dem Verkauf am Monatsende.</summary>
public static class ShopStudy
{
    public static void Run(int seed)
    {
        foreach (var mode in new[] { "geprüft", "ungeprüft", "angemeldet" })
        {
            var state = Game.NewGame(new NewGameOptions { Seed = seed, TargetPoints = 100_000, RulesVersion = 2, Players = [new NewPlayer { Name = "Test", RegionId = RegionId.Mosel }] });
            state.Silent = false;
            var me = state.Players[0];
            me.Reputation = 60; me.HasOnlineShop = true; me.HasVinothek = true; me.Money = 500_000;
            for (var i = 0; i < 2; i++) me.Bottles.Add(new BottleLot { Id = "los" + i, Origin = "o" + i, Grape = GrapeId.Riesling, Level = QualityLevel.Spaetlese, Quality = 75, Bottles = 20_000, Registered = mode != "ungeprüft" });
            Console.WriteLine($"-- {mode}");
            for (var turn = 0; turn < 12; turn++)
            {
                me = state.Players[0];
                if (me.Decision is { } d) Game.ApplyInPlace(state, new GameAction.Decide(d.Options.Count - 1));
                if (mode == "angemeldet") foreach (var lot in me.Bottles.ToList()) Game.ApplyInPlace(state, new GameAction.EnterCompetition(lot.Id));
                me = state.Players[0];
                var (shown, stock, name) = (RulesV2.DirectDemand(state, me), me.Bottles.Sum(l => l.Bottles), RulesV2.TurnName(state));
                var problem = Game.ApplyInPlace(state, new GameAction.EndTurn());
                me = state.Players[0];
                Console.WriteLine($"{name,-24} angezeigt {shown,6:0}  verkauft {stock - me.Bottles.Sum(l => l.Bottles),6:0}  Rest {me.Bottles.Sum(l => l.Bottles),6:0} {problem}");
            }
        }
    }
}
