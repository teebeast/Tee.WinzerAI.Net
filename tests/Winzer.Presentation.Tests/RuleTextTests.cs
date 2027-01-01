using Winzer.Engine;
using Winzer.Engine.Data;

namespace Winzer.Presentation.Tests;

/// <summary>Was die Oberfläche zu den erweiterten Regeln sagt, muss zu dem passen, was die Engine zulässt.</summary>
public class RuleTextTests
{
    static GameState NewGame(int rules = 2)
    {
        var state = Game.NewGame(new NewGameOptions
        {
            Seed = 5_000_002, RulesVersion = rules, TargetPoints = 600, RandomEvents = false,
            Players = [new NewPlayer { Name = "Mensch", RegionId = RegionId.Mosel }, new NewPlayer { Name = "Rebenhain", RegionId = RegionId.Mosel, Ai = AiProfileId.Tradition }],
        });
        state.Players[0].Money = 200_000;
        return state;
    }

    static WineBatch Batch(GameState state, double hl)
    {
        var batch = new WineBatch { Id = "c1", Origin = RulesV2.On(state) ? "c1" : null, Grape = GrapeId.Riesling, Vintage = 1, Level = QualityLevel.Kabinett, Oechsle = 78, Quality = 70, Hectoliters = hl };
        state.Players[0].Cellar.Add(batch);
        return batch;
    }

    static CellarMaster Master(int settling, params CellarSkill[] skills) => new() { Name = "Karl Brenner", Talent = 3, Salary = 2_000, HiredYear = 1, Settling = settling, Skills = [.. skills] };

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Regler_liefert_nur_Mengen_die_die_Engine_annimmt(int rules)
    {
        foreach (var total in new[] { 0.4, 1, 1.7, 6.3, 48.25 })
        {
            var state = NewGame(rules);
            Batch(state, total);
            for (var step = 0; step <= 20; step++)
            {
                var hl = RuleTexts.Hectoliters(step / 20.0, total);
                Assert.Null(Game.ValidateAction(state, new GameAction.Bottle("c1", hl)));
                Assert.Null(Game.ValidateAction(state, new GameAction.SellBulk("c1", hl)));
            }
            Assert.Equal(total, RuleTexts.Hectoliters(1, total));
        }
        foreach (var total in new double[] { 1, 40, 60, 75, 900 })
        {
            var state = NewGame(rules);
            state.Players[0].Bottles.Add(new BottleLot { Id = "p1", Grape = GrapeId.Riesling, Vintage = 1, Level = QualityLevel.Kabinett, Quality = 70, Bottles = total, Registered = true });
            for (var step = 0; step <= 20; step++)
            {
                Assert.Null(Game.ValidateAction(state, new GameAction.SellWholesale("p1", RuleTexts.WholesaleBottles(state, step / 20.0, total))));
            }
            Assert.Equal(total, RuleTexts.WholesaleBottles(state, 1, total));
        }
    }

    [Fact]
    public void Zweites_Los_desselben_Weins_zeigt_null_Punkte()
    {
        var state = NewGame();
        Batch(state, 20);
        // Nachgefüllt wird nur in ungeprüfte Posten: Erst nach der Prüfung entsteht ein zweites Los
        state = Game.ApplyAction(state, new GameAction.Bottle("c1", 10));
        var first = state.Players[0].Bottles[0];
        Assert.StartsWith("+", RuleTexts.RegistrationReward(state, state.Players[0], first));
        state = Game.ApplyAction(state, new GameAction.Register(first.Id));
        var points = state.Players[0].Points;
        Assert.True(points > 0);
        state = Game.ApplyAction(state, new GameAction.Bottle("c1", 10));
        var second = state.Players[0].Bottles[1];
        Assert.True(RuleTexts.AlreadyScored(state, state.Players[0], second));
        Assert.StartsWith("0 Punkte", RuleTexts.RegistrationReward(state, state.Players[0], second));
        state = Game.ApplyAction(state, new GameAction.Register(second.Id));
        Assert.Equal(points, state.Players[0].Points);
    }

    [Fact]
    public void Mit_Originalregeln_zaehlt_jedes_Los()
    {
        var state = NewGame(1);
        Batch(state, 20);
        state = Game.ApplyAction(state, new GameAction.Bottle("c1", 10));
        state = Game.ApplyAction(state, new GameAction.Register(state.Players[0].Bottles[0].Id));
        state = Game.ApplyAction(state, new GameAction.Bottle("c1", 10));
        Assert.StartsWith("+", RuleTexts.RegistrationReward(state, state.Players[0], state.Players[0].Bottles[1]));
    }

    [Fact]
    public void Kellermeister_in_der_Einarbeitung_gilt_nicht_als_unfaehig()
    {
        var state = NewGame();
        Batch(state, 20);
        var player = state.Players[0];
        player.BarriqueCapacityHl = 50;
        player.CellarMaster = Master(2, CellarSkill.Sekt, CellarSkill.Barrique);
        Assert.Contains("noch 2 Monate", RuleTexts.MasterHint(player));
        var problem = Game.ValidateAction(state, new GameAction.MakeSekt("c1", 6));
        Assert.Equal("Karl Brenner arbeitet sich noch 2 Monate ein.", RuleTexts.SkillProblem(player, CellarSkill.Sekt, problem));
        Assert.Equal("Karl Brenner arbeitet sich noch 2 Monate ein.", RuleTexts.SkillProblem(player, CellarSkill.Barrique, Game.ValidateAction(state, new GameAction.ToBarrique("c1"))));

        // Fehlt die Fähigkeit wirklich, bleibt es bei der Meldung der Engine
        player.CellarMaster = Master(2, CellarSkill.Rotwein);
        Assert.Equal(problem, RuleTexts.SkillProblem(player, CellarSkill.Sekt, problem));
        player.CellarMaster = Master(0, CellarSkill.Sekt, CellarSkill.Barrique);
        Assert.Null(RuleTexts.SettlingText(player));
        Assert.Null(RuleTexts.MasterHint(player));
        Assert.Null(Game.ValidateAction(state, new GameAction.MakeSekt("c1", 6)));
    }

    [Fact]
    public void Sektbaron_zaehlt_ab_der_genannten_Menge_einmal_im_Jahr()
    {
        var state = NewGame();
        Batch(state, 30);
        state.Players[0].CellarMaster = Master(0, CellarSkill.Sekt);
        Assert.Null(RuleTexts.SektbaronNote(state, state.Players[0], 10));
        state.Players[0].Ambitions = ["sektbaron"];

        Assert.Equal("für Sektbaron ab 5 hl", RuleTexts.SektbaronNote(state, state.Players[0], 4));
        state = Game.ApplyAction(state, new GameAction.MakeSekt("c1", RuleTexts.SektbaronHectoliters - 1));
        Assert.Equal(0, state.Players[0].SektYears);
        Assert.Equal("zählt für Sektbaron", RuleTexts.SektbaronNote(state, state.Players[0], 5));
        state = Game.ApplyAction(state, new GameAction.MakeSekt("c1", RuleTexts.SektbaronHectoliters));
        Assert.Equal(1, state.Players[0].SektYears);
        Assert.Null(RuleTexts.SektbaronNote(state, state.Players[0], 10));
    }

    [Fact]
    public void Nach_der_Frist_mahnt_nichts_mehr_zu_Ambitionen()
    {
        var state = NewGame();
        var player = state.Players[0];
        Assert.True(RuleTexts.CanChooseAmbition(state, player));
        player.Goal = "vermoegen";
        state.Year = RulesV2.AmbitionYears;
        Assert.True(RuleTexts.PlanPending(state, player));
        state.Year++;
        Assert.False(RuleTexts.CanChooseAmbition(state, player));
        Assert.False(RuleTexts.PlanPending(state, player));
        Assert.DoesNotContain(Advisor.MonthHints(state, player), h => h.Text.Contains("Ambition"));
        Assert.Equal(Overlay.None, new GameSession(state, "test", new MemorySaveStore(), new SilentAudio()).Nav.Overlay);
        // Ein offenes Jahresziel öffnet die Gutsplanung weiterhin
        player.Goal = null;
        Assert.True(RuleTexts.PlanPending(state, player));
    }

    [Fact]
    public void Hinweis_zum_Weiterverkauf_gilt_so_lange_wie_der_Deckel()
    {
        var state = NewGame();
        var player = state.Players[0];
        var plot = player.Plots[0];
        Assert.Null(RuleTexts.ResaleNote(plot, 2));
        var free = Game.PlotSalePrice(player, plot, 2);
        (plot.BoughtFor, plot.BoughtYear) = (10_000, 2);
        for (var year = 2; year <= 6; year++)
        {
            var capped = Game.PlotSalePrice(player, plot, year) == 9_000;
            Assert.Equal(capped, RuleTexts.ResaleNote(plot, year) is not null);
        }
        Assert.True(free > 9_000);
        Assert.Contains("Bis Ende von Jahr 4", RuleTexts.ResaleNote(plot, 2));
    }

    [Fact]
    public void Versteigerungshinweis_nennt_nach_dem_Winterzug_den_Maerz()
    {
        var state = NewGame();
        state.Auction = new AuctionState { Year = 1, Month = 3, Phase = AuctionPhase.Announced, Lots = [new AuctionLot { Id = "l", RegionId = RegionId.Mosel }] };
        Assert.Contains(Advisor.MonthHints(state, state.Players[0]), h => h.Text.StartsWith("📣 Im März werden"));
        state.Month = 2;
        Assert.Contains(Advisor.MonthHints(state, state.Players[0]), h => h.Text.StartsWith("📣 Nächsten Monat werden"));
    }

    [Fact]
    public void Lexikon_ist_sortiert_und_nennt_die_neuen_Regeln()
    {
        var terms = Lexicon.Entries.Select(e => e.Term).ToList();
        Assert.Equal(terms.OrderBy(t => t, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("de-DE"), true)), terms);
        string Text(string term) => Lexicon.Entries.First(e => e.Term.StartsWith(term)).Text;
        Assert.Contains($"ab {RulesV2.MinWholesaleBottles} Flaschen", Text("Kleinmengen"));
        Assert.Contains("drei Monate", Text("Kellermeister"));
        Assert.Contains("nur einmal", Text("Amtliche"));
        Assert.Equal((3, 3, 2, 0.9), (RulesV2.SettlingMonths, RulesV2.ResaleYears, RulesV2.AmbitionYears, Economy.PlotSaleShare));
    }

    [Theory]
    [InlineData(84, 10)]
    [InlineData(60, 3)]
    public void Die_Sektvorschau_haelt_was_sie_verspricht(double quality, double points)
    {
        var state = NewGame();
        state.Month = 11;
        state.HalfMonth = 0;
        var batch = Batch(state, 10);
        batch.Quality = quality;
        state.Players[0].CellarMaster = Master(0, CellarSkill.Sekt);
        Assert.Equal(points, CellarOutlook.SektPoints(state, state.Players[0], batch, 5));
        Assert.Contains($"+{points} Punkte", CellarOutlook.SektText(state, state.Players[0], batch, 5));
        Assert.Contains("keine Prüfung", CellarOutlook.SektText(state, state.Players[0], batch, 2));
        var promised = CellarOutlook.ReadyText(state, Economy.SektMonths);
        state = Game.ApplyAction(state, new GameAction.MakeSekt("c1", 5));
        while (state.Players[0].Bottles[0].MonthsUntilReady > 0)
        {
            state.Players[0].Decision = null;
            state = Game.ApplyAction(state, new GameAction.EndTurn());
            while (Rules.CurrentPlayer(state).Ai is not null) state = Ai.PlayAiTurn(state);
        }
        Assert.Equal(promised, $"{Game.MonthNames[state.Month - 1]}, Jahr {state.Year}");
        var lot = state.Players[0].Bottles[0];
        var before = state.Players[0].Points;
        state = Game.ApplyAction(state, new GameAction.Register(lot.Id));
        Assert.Equal(points, state.Players[0].Points - before);
        Assert.Contains("schon geholt", CellarOutlook.SektText(state, state.Players[0], batch, 5));
    }
}
