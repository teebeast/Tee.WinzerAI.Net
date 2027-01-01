using Winzer.Engine;
using Winzer.Engine.Opponents;

namespace Winzer.Arena;

/// <summary>Erzählt eine Solo-Partie Zug für Zug – zum Nachlesen, was ein Gegner tut und warum er scheitert</summary>
public static class Story
{
    public static void Tell(StrategySeat seat, RegionId region, int seed, int years)
    {
        var state = Game.NewGame(new NewGameOptions { Seed = seed, TargetPoints = 600, RulesVersion = 2, Players = [new NewPlayer { Name = "Ich", RegionId = region, Ai = AiProfileId.Tradition }] });
        state.Players[0].Ambitions = [];
        while (string.IsNullOrEmpty(state.WinnerId) && !state.Finished && state.Year <= years)
        {
            state.Log.Clear();
            var plan = Opponent.PlayInPlace(state, seat.Strategy, seat.Planner);
            var me = state.Players[0];
            Console.WriteLine($"-- J{state.Year} {RulesV2.TurnName(state)}: {me.Money:0} EUR, Kredit {me.Loan:0}/{Market.CreditLimit(me):0}, {me.Points} P, Ruf {me.Reputation:0}{(plan is null ? "" : $" [{plan.Id}]")}");
            Game.ApplyInPlace(state, new GameAction.EndTurn());
            foreach (var e in state.Log) Console.WriteLine($"     {e.Text}");
        }
    }
}
