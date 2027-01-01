namespace Winzer.Engine.Opponents;

/// <summary>Einstieg für die gelernten Computergegner</summary>
public static class Opponent
{
    /// <summary>Zug des aktuellen gelernten Gegners samt Zugende; der übergebene Spielstand bleibt unverändert.</summary>
    public static GameState PlayTurn(GameState state)
    {
        var next = state.Clone();
        var me = Rules.CurrentPlayer(next);
        if (!RulesV2.On(next))
        {
            // Die Stufe gibt es nur mit den erweiterten Regeln
            var ignored = me.Level;
            me.Level = null;
            next = Ai.PlayAiTurn(next);
            next.Players.Find(p => p.Id == me.Id)!.Level = ignored;
            return next;
        }
        var level = me.Level ?? AiLevel.Koenner;
        var plan = PlayInPlace(next, Characters.StrategyFor(me.Ai ?? AiProfileId.Tradition, level), Characters.PlannerFor(level));
        me.Thought = plan?.Thought;
        Game.ApplyInPlace(next, new GameAction.EndTurn());
        return next;
    }

    /// <summary>Überlegt auf der eigenen Sicht und führt den Zug dann in der Partie aus – ohne ihn zu beenden.</summary>
    public static Plan? PlayInPlace(GameState state, Strategy strategy, PlannerOptions? planner = null)
    {
        var view = Perception.Of(state);
        var plan = planner is null ? null : Planner.Choose(view, strategy, planner);
        var actions = new List<GameAction>();
        new Brain(view.Table, plan?.Apply(strategy) ?? strategy, view.Rivals, actions, plan?.Goal).Play();
        Execute(state, actions);
        return plan;
    }

    /// <summary>Überträgt geplante Aktionen auf die Partie; was dort nicht (mehr) geht, entfällt.</summary>
    public static void Execute(GameState state, List<GameAction> actions)
    {
        foreach (var action in actions)
        {
            if (!string.IsNullOrEmpty(state.WinnerId) || state.Finished) return;
            Game.ApplyInPlace(state, action);
        }
    }
}
