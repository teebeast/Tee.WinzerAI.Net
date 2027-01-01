using Winzer.Engine;
using Winzer.Engine.Data;
using Winzer.Engine.Opponents;

namespace Winzer.Arena;

/// <summary>Wer auf einem Platz sitzt: spielt den Zug des aktuellen Spielers (ohne ihn zu beenden, außer bei Legacy)</summary>
public abstract record Seat(string Name)
{
    /// <param name="watch">Schaut nach den Aktionen, aber vor dem Zugende auf den Tisch</param>
    public abstract GameState Turn(GameState state, Action<GameState>? watch = null);
}

/// <summary>Heutiger Gegner (Version 0.3.0, unverändert)</summary>
public sealed record LegacySeat(AiProfileId Profile) : Seat(Profile.ToString())
{
    public override GameState Turn(GameState state, Action<GameState>? watch = null) => Ai.PlayAiTurn(state);
}

public sealed record StrategySeat(string Name, Strategy Strategy, PlannerOptions? Planner = null) : Seat(Name)
{
    public override GameState Turn(GameState state, Action<GameState>? watch = null)
    {
        Opponent.PlayInPlace(state, Strategy, Planner);
        watch?.Invoke(state);
        Game.ApplyInPlace(state, new GameAction.EndTurn());
        return state;
    }
}

/// <summary>Meister, dessen Zugdauer in Millisekunden mitgeschrieben wird</summary>
public sealed record TimedSeat(AiProfileId Style, int Threads, List<double> Times) : Seat($"{Style}")
{
    public override GameState Turn(GameState state, Action<GameState>? watch = null)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Opponent.PlayInPlace(state, Characters.StrategyFor(Style, AiLevel.Meister), new PlannerOptions(96, Threads: Threads));
        Times.Add(clock.Elapsed.TotalMilliseconds);
        Game.ApplyInPlace(state, new GameAction.EndTurn());
        return state;
    }
}

public sealed record MatchResult(int Winner, double Years, double[] Points, bool[] Bankrupt, GameState State);

public static class Match
{
    public static readonly RegionId[] AllRegions = [.. Regions.All.Keys];

    /// <summary>Zeit in Jahren seit Spielbeginn, auf Halbmonate genau</summary>
    public static double Clock(GameState s) => s.Year - 1 + (s.Month - 1 + (s.HalfMonth == 2 ? 0.5 : 0)) / 12.0;

    public static MatchResult Play(int seed, IReadOnlyList<Seat> seats, IReadOnlyList<RegionId> regions, int maxYears = 25,
        double target = 600, Difficulty? difficulty = null, int difficultySeat = -1, Action<GameState>? watch = null)
    {
        var state = Game.NewGame(new NewGameOptions
        {
            Seed = seed,
            TargetPoints = target,
            RulesVersion = 2,
            Players = seats.Select((s, i) => new NewPlayer { Name = $"P{i + 1}", RegionId = regions[i], Ai = s is LegacySeat l ? l.Profile : AiProfileId.Tradition }).ToList(),
        });
        state.Silent = true;
        for (var i = 0; i < seats.Count; i++)
        {
            // Ohne Stufe gälte jeder als Gegner alter Art und bekäme sein Jahresziel zugeteilt, statt es zu wählen
            if (seats[i] is not LegacySeat) (state.Players[i].Ambitions, state.Players[i].Goal, state.Players[i].Level) = ([], null, AiLevel.Meister);
            if (difficulty is { } d && (difficultySeat < 0 || difficultySeat == i))
            {
                state.Players[i].Difficulty = d;
                state.Players[i].Money = Economy.Difficulties[d].StartMoney;
            }
        }
        while (string.IsNullOrEmpty(state.WinnerId) && !state.Finished && state.Year <= maxYears) state = seats[state.CurrentPlayer].Turn(state, watch);
        var winner = string.IsNullOrEmpty(state.WinnerId) ? -1 : state.Players.FindIndex(p => p.Id == state.WinnerId);
        return new MatchResult(winner, Clock(state), [.. state.Players.Select(p => p.Points)], [.. state.Players.Select(p => p.Bankrupt)], state);
    }
}
