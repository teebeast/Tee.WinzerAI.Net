using System.Text.RegularExpressions;
using Winzer.Engine.Data;
using Winzer.Engine.Opponents;
using static Winzer.Engine.Tests.TestHelpersA;

namespace Winzer.Engine.Tests;

/// <summary>Gelernte Gegner: nichts Verdecktes in der Entscheidung, wiederholbar, nur gültige Züge</summary>
public class OpponentTests
{
    static readonly AiProfileId[] Styles = [AiProfileId.Bio, AiProfileId.Tradition, AiProfileId.Schlitzohr, AiProfileId.Genossenschaft];

    static GameState NewMatch(int seed, AiLevel level = AiLevel.Meister, int rules = 2, RegionId region = RegionId.Mosel) => Game.NewGame(new NewGameOptions
    {
        Seed = 5_000_000 + seed,
        RulesVersion = rules,
        TargetPoints = 600,
        Players = [.. Styles.Select(style => new NewPlayer { Name = style.ToString(), RegionId = region, Ai = style, Level = level })],
    });

    static Strategy StrategyOf(GameState state) => Characters.StrategyFor(Rules.CurrentPlayer(state).Ai!.Value, AiLevel.Meister);

    /// <summary>Der überlegte Zug als Text. Frisch vergebene Kennungen zählen durch alle Güter – verglichen wird deshalb ihr Abstand zur nächsten freien.</summary>
    static (string? Plan, string Moves) Decide(GameState state, PlannerOptions? planner)
    {
        var view = Perception.Of(state);
        var strategy = StrategyOf(state);
        var plan = planner is null ? null : Planner.Choose(view, strategy, planner);
        var actions = new List<GameAction>();
        var next = view.Table.NextId;
        new Brain(view.Table, plan?.Apply(strategy) ?? strategy, view.Rivals, actions, plan?.Goal).Play();
        var text = string.Join("\n", actions.Select(a => a.ToString()));
        return (plan?.Id, Regex.Replace(text, @"\b(lot|wine|plot)(\d+)", m => int.Parse(m.Groups[2].Value) is var id && id >= next ? $"{m.Groups[1].Value}+{id - next}" : m.Value));
    }

    /// <summary>Spielt eine Partie und zeigt jede Lage vor, in der ein Gegner am Zug ist.</summary>
    static void Walk(GameState state, int turns, Action<GameState> visit)
    {
        for (var i = 0; i < turns && string.IsNullOrEmpty(state.WinnerId) && !state.Finished; i++)
        {
            visit(state);
            Opponent.PlayInPlace(state, StrategyOf(state));
            Game.ApplyInPlace(state, EndTurn);
        }
    }

    /// <summary>Verändert alles, was am Bildschirm niemand sieht.</summary>
    static GameState Disguise(GameState state)
    {
        var other = state.Clone();
        other.Rng.State = unchecked(other.Rng.State * 69_069 + 12_345);
        other.MonthsToAuction = 40;
        other.NextId += 1_000;
        other.LastShow = new CompetitionShow { Competition = CompetitionId.Bund, Year = 1 };
        Util.AddLog(other, null, "Gerede im Dorf");
        var me = Rules.CurrentPlayer(other);
        foreach (var p in other.Players)
        {
            if (p.Id == me.Id) continue;
            p.Money = p.Money * 3 + 77_777;
            p.Loan += 50_000;
            p.TankCapacityHl += 500;
            p.PriceLevel = 0.33;
            p.Cellar = [new WineBatch { Id = "wine9999", Grape = GrapeId.Riesling, Vintage = other.Year, Hectoliters = 90, Level = QualityLevel.Eiswein, Quality = 99, Origin = "wine9999" }];
            p.Bottles = [Lot("lot9999", GrapeId.Riesling, 1, 120, QualityLevel.Beerenauslese, 97, 5_000)];
            p.CompetitionEntries = ["lot9999"];
            p.Ambitions = ["grossgrund", "exportmeister"];
            p.Goal = "praedikat";
            p.ExportOffer = new ExportOffer { Id = "export9999", BottlesPerMonth = 300, PricePerBottle = 9, Months = 12 };
            p.Relations = new Dictionary<string, double> { [me.Id] = -90 };
            p.Thought = "Geheim";
        }
        foreach (var lot in other.Auction?.Lots ?? [])
        {
            var mine = lot.Limits.TryGetValue(me.Id, out var limit) ? limit : (double?)null;
            lot.Limits = new Dictionary<string, double> { [Auction.Investor] = lot.Estimate * 5 };
            foreach (var p in other.Players) if (p.Id != me.Id) lot.Limits[p.Id] = lot.Estimate * 4;
            if (mine is { } own) lot.Limits[me.Id] = own;
            lot.Bids = [new Bid { Bidder = Auction.Investor, Amount = lot.Estimate * 5 }];
        }
        foreach (var trend in other.Trends.Values)
        {
            // Die Richtung ist sichtbar, das Ziel nicht
            trend.Target = Trends.TrendDirection(trend) switch
            {
                TrendDirectionKind.Up => trend.Value + 0.31,
                TrendDirectionKind.Down => trend.Value - 0.31,
                _ => trend.Value + 0.02,
            };
        }
        return other;
    }

    [Fact]
    public void Entscheidet_ohne_Verdecktes()
    {
        var seen = 0;
        for (var seed = 1; seed <= 3; seed++)
        {
            Walk(NewMatch(seed), 200, state =>
            {
                Assert.Equal(Decide(state, null).Moves, Decide(Disguise(state), null).Moves);
                seen += state.Auction is null ? 0 : 1;
            });
        }
        Assert.True(seen > 10, "Es sollten auch Lagen mit Versteigerung dabei sein.");
    }

    [Fact]
    public void Plant_ohne_Verdecktes()
    {
        var i = 0;
        Walk(NewMatch(4), 240, state =>
        {
            if (i++ % 7 == 0) Assert.Equal(Decide(state, new PlannerOptions(4, 16)), Decide(Disguise(state), new PlannerOptions(4, 16)));
        });
    }

    [Fact]
    public void Plant_auf_mehreren_Kernen_dasselbe()
    {
        var i = 0;
        Walk(NewMatch(7), 240, state =>
        {
            if (i++ % 7 == 0) Assert.Equal(Decide(state, new PlannerOptions(16, 16)), Decide(state, new PlannerOptions(16, 16, 4)));
        });
    }

    [Fact]
    public void Sicht_enthaelt_nur_das_eigene_Gut()
    {
        Walk(NewMatch(5), 120, state =>
        {
            var view = Perception.Of(state);
            Assert.Equal(Rules.CurrentPlayer(state).Id, Assert.Single(view.Table.Players).Id);
            Assert.NotEqual(state.Rng.State, view.Table.Rng.State);
            Assert.Null(view.Table.LastShow);
            Assert.Empty(view.Table.Log);
            foreach (var lot in view.Table.Auction?.Lots ?? [])
            {
                Assert.Empty(lot.Bids);
                Assert.DoesNotContain(lot.Limits.Keys, k => k != view.Table.Players[0].Id);
            }
        });
    }

    [Fact]
    public void Gleiche_Lage_gleicher_Zug()
    {
        static string Run()
        {
            var state = NewMatch(6);
            for (var i = 0; i < 24; i++) state = Ai.PlayAiTurn(state);
            return JsonOf(state);
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void Ein_Zug_laesst_die_uebergebene_Partie_unberuehrt()
    {
        var state = NewMatch(7, AiLevel.Koenner);
        var before = JsonOf(state);
        Ai.PlayAiTurn(state);
        Assert.Equal(before, JsonOf(state));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    public void Ohne_Logbuch_derselbe_Endstand(int seed)
    {
        static string Run(int seed, bool silent)
        {
            var state = NewMatch(seed);
            state.Silent = silent;
            Walk(state, 2_000, _ => { });
            state.Log = [];
            return JsonOf(state);
        }
        Assert.Equal(Run(seed, false), Run(seed, true));
    }

    [Fact]
    public void Jeder_Zug_besteht_aus_gueltigen_Aktionen()
    {
        for (var seed = 10; seed < 16; seed++)
        {
            var state = NewMatch(seed, region: (RegionId)(seed - 10));
            while (string.IsNullOrEmpty(state.WinnerId) && !state.Finished && state.Year <= 12)
            {
                var view = Perception.Of(state);
                var actions = new List<GameAction>();
                new Brain(view.Table, StrategyOf(state), view.Rivals, actions).Play();
                Assert.DoesNotContain(actions, a => a is GameAction.EndTurn or GameAction.AutoSkipTurn);
                // Ob ein gepanschter Wein bei der Prüfung auffliegt, entscheidet erst die Partie – danach kann ein Schritt entfallen
                var tampered = Rules.CurrentPlayer(state) is var me && (me.Cellar.Any(b => b.Adulterated is not null) || me.Bottles.Any(l => l.Adulterated is not null));
                foreach (var action in actions)
                {
                    var problem = Game.ApplyInPlace(state, action);
                    if (!tampered) Assert.True(problem is null, $"{action}: {problem}");
                }
                Game.ApplyInPlace(state, EndTurn);
            }
        }
    }

    [Fact]
    public void Regelversion_1_ignoriert_die_Stufe()
    {
        var with = NewMatch(20, rules: 1);
        Assert.All(with.Players, p => Assert.Null(p.Level));
        var forced = with.Clone();
        foreach (var p in forced.Players) p.Level = AiLevel.Meister;
        for (var i = 0; i < 60; i++) (with, forced) = (Ai.PlayAiTurn(with), Ai.PlayAiTurn(forced));
        foreach (var p in forced.Players) p.Level = null;
        Assert.Equal(JsonOf(with), JsonOf(forced));
    }

    [Fact]
    public void Alte_Strategielisten_bleiben_lesbar()
    {
        var old = Strategy.Parse("100, 90, 5");
        Assert.Equal(5, old[Gene.LastTurn]);
        Assert.Equal(Strategy.Range((Gene)(Strategy.Count - 1)).Start, old[(Gene)(Strategy.Count - 1)]);
        Assert.All(Enum.GetValues<Gene>(), g => Assert.InRange(Strategy.Range(g).Start, Strategy.Range(g).Min, Strategy.Range(g).Max));
    }
}
