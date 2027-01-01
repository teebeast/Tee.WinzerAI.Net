using Winzer.Engine.Data;
using static Winzer.Engine.Tests.TestHelpersB;

namespace Winzer.Engine.Tests;

/// <summary>
/// Regellücken, die in Regelversion 2 geschlossen sind: Punkte oder Geld ohne Gegenleistung. Jeder Test spielt den Kniff nach.
/// Gefunden und gemessen mit tools/Winzer.Luecken.
/// </summary>
public class GapTests
{
    static GameState NewGame(int rules = 2, int humans = 1, int computers = 0, RegionId region = RegionId.Pfalz, double target = Js.MaxSafeInteger)
    {
        var players = new List<NewPlayer>();
        for (var i = 0; i < humans; i++) players.Add(new NewPlayer { Name = $"Mensch {i + 1}", RegionId = region });
        for (var i = 0; i < computers; i++) players.Add(new NewPlayer { Name = $"Computer {i + 1}", RegionId = region, Ai = AiProfileId.Tradition });
        var state = Game.NewGame(new NewGameOptions { Seed = 7, RulesVersion = rules, TargetPoints = target, RandomEvents = false, Players = players });
        state.Players[0].Money = 1_000_000;
        return state;
    }

    static GameState Do(GameState state, GameAction action) => Game.ApplyAction(state, action);
    static GameState Next(GameState state) => Do(state, EndTurn);

    static WineBatch Batch(string id, double hectoliters = 100, QualityLevel level = QualityLevel.Auslese, double quality = 90, int vintage = 1, GrapeId grape = GrapeId.Riesling) => new()
    {
        Id = id, Origin = id, Grape = grape, Vintage = vintage, Oechsle = 95, Level = level, Quality = quality, Hectoliters = hectoliters,
    };

    static CellarMaster Master(string name, params CellarSkill[] skills) => new() { Name = name, Talent = 4, Skills = [.. skills], Salary = 5_000 };

    // ---- Neu gefunden ----

    [Fact]
    public void Bewerber_lassen_sich_den_Nachbarn_nicht_wegschnappen()
    {
        var state = NewGame(humans: 2);
        var names = state.CellarMasterCandidates.Select(c => c.Name).ToList();
        Assert.Equal(3, names.Count);
        // Alle einstellen und sofort entlassen kostet nichts – und nimmt den anderen nun auch nichts
        for (var i = 0; i < 3; i++) state = Do(Do(state, new GameAction.HireCellarMaster(i)), new GameAction.FireCellarMaster());
        state = Next(state);
        Assert.Equal("p2", Current(state).Id);
        Assert.Equal(names, state.CellarMasterCandidates.Select(c => c.Name));
        state.Players[1].Money = 100_000;
        state = Do(state, new GameAction.HireCellarMaster(0));
        Assert.Equal(names[0], state.Players[1].CellarMaster!.Name);
        // Wer schon da ist, wird nicht noch einmal eingestellt
        AssertRule(() => Do(state, new GameAction.HireCellarMaster(0)), "arbeitet bereits bei dir");
    }

    [Fact]
    public void Im_Original_bleibt_ein_Eingestellter_vergeben()
    {
        var state = NewGame(rules: 1);
        Assert.Equal(2, Do(state, new GameAction.HireCellarMaster(0)).CellarMasterCandidates.Count);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(1, false)]
    public void Ein_Euro_freier_Kredit_schuetzt_nicht_vor_der_Insolvenz(int rules, bool bankrupt)
    {
        var state = NewGame(rules);
        var player = state.Players[0];
        player.Loan = Market.CreditLimit(player) - 1;
        player.Money = -200_000;
        for (var i = 0; i < 5 && !state.Finished; i++) state = Next(state);
        Assert.Equal(bankrupt, state.Players[0].Bankrupt);
    }

    [Fact]
    public void Wer_sein_Minus_noch_mit_Kredit_decken_kann_ist_nicht_zahlungsunfaehig()
    {
        var state = NewGame();
        state.Players[0].Money = -20_000;
        for (var i = 0; i < 4; i++) state = Next(state);
        Assert.False(state.Players[0].Bankrupt);
        Assert.Equal(0, state.Players[0].MonthsInsolvent);
    }

    [Fact]
    public void Kurzer_Dezemberkredit_erfuellt_kein_Jahresziel()
    {
        var state = NewGame();
        var goal = RulesV2.Goal("schulden")!;
        while (state.Month != 12) state = Next(state);
        state.Players[0].Money = 50_000;
        state = Do(state, new GameAction.Borrow(60_000));
        state = Next(state);
        var player = state.Players[0];
        // Aufgenommen und liegen gelassen: Das sind keine Schulden, die man abbauen könnte
        Assert.False(goal.Available(state, player));
        Assert.DoesNotContain("schulden", player.GoalOffers);

        // Echte Schulden: Nur Tilgung aus Verdientem zählt, nicht das Umbuchen von geliehenem Geld
        player.Money = 10_000;
        player.Loan = 90_000;
        RulesV2.StartYear(state);
        player.GoalOffers = ["schulden"];
        Assert.True(goal.Available(state, player));
        state = Do(Do(state, new GameAction.ChooseGoal("schulden")), new GameAction.Borrow(50_000));
        state = Do(state, new GameAction.Repay(50_000));
        Assert.False(RulesV2.GoalReached(state, state.Players[0], goal));
        state.Players[0].Money += 40_000;
        state = Do(state, new GameAction.Repay(45_000));
        Assert.True(RulesV2.GoalReached(state, state.Players[0], goal));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    public void Gepanschtes_laesst_sich_dem_Nachbarn_nicht_unterschieben(int rules)
    {
        var state = NewGame(rules, computers: 1);
        state.Month = 5;
        state.Players[0].Cellar = [Batch("w1")];
        var offer = Decisions.DecisionEvents.Single(d => d.Id == "kooperation-weinkauf");
        Decisions.OfferDecision(state, state.Players[0], offer);
        state = Do(state, new GameAction.Adulterate("w1", AdulterationMethod.Wasser));
        state = Do(state, new GameAction.Decide(0));
        var poisoned = state.Players[1].Cellar.Any(b => b.Adulterated is not null);
        Assert.Equal(rules == 1, poisoned);
        if (rules == 2) Assert.DoesNotContain(offer, Decisions.PossibleDecisions(state, state.Players[0]));
    }

    [Fact]
    public void Ehrlicher_Wein_geht_weiter_an_den_Nachbarn()
    {
        var state = NewGame(computers: 1);
        state.Month = 5;
        state.Players[0].Cellar = [Batch("w1")];
        Decisions.OfferDecision(state, state.Players[0], Decisions.DecisionEvents.Single(d => d.Id == "kooperation-weinkauf"));
        state = Do(state, new GameAction.Decide(0));
        Assert.Single(state.Players[1].Cellar);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(1, true)]
    public void Nach_dem_Weinskandal_beginnt_die_Bio_Umstellung_neu(int rules, bool sofort)
    {
        var state = NewGame(rules);
        state = Do(state, new GameAction.SetProtection(ProtectionStrategy.Bio));
        state.Year = 4;
        state = Do(state, new GameAction.ApplyBioLabel());
        var player = state.Players[0];
        player.Cellar = [Batch("w1")];
        player.Cellar[0].Adulterated = AdulterationMethod.Glykol;
        for (var seed = 0; player.BioLabel is not null; seed++)
        {
            state.Rng.State = seed;
            Intrigue.RandomControl(state, player);
        }
        Assert.Equal(sofort, Game.ValidateAction(state, new GameAction.ApplyBioLabel()) is null);
        if (!sofort) Assert.Equal(Economy.BioConversionMonths, Bio.MonthsUntilEligible(state, player));
    }

    // ---- Früher geschlossen ----

    [Fact]
    public void Pruefpunkte_gibt_es_je_Charge_nur_einmal()
    {
        var state = NewGame();
        state.Players[0].Cellar = [Batch("w1", 30), Batch("w2", 10, quality: 80)];
        for (var i = 0; i < 6; i++)
        {
            state = Do(state, new GameAction.Bottle("w1", 5));
            state = Do(state, new GameAction.Register(state.Players[0].Bottles.Last().Id));
        }
        Assert.Equal(8, state.Players[0].Points);
        Assert.Equal(6, state.Players[0].Bottles.Count);
        // Ein anderer Wein zählt für sich
        state = Do(state, new GameAction.Bottle("w2", 10));
        state = Do(state, new GameAction.Register(state.Players[0].Bottles.Last().Id));
        Assert.Equal(16, state.Players[0].Points);
    }

    [Fact]
    public void Auch_Panschen_macht_aus_einer_geprueften_Charge_keinen_neuen_Wein()
    {
        var state = NewGame();
        state.Players[0].Cellar = [Batch("w1", 30)];
        state = Do(state, new GameAction.Bottle("w1", 5));
        state = Do(state, new GameAction.Register(state.Players[0].Bottles[0].Id));
        state = Do(state, new GameAction.Adulterate("w1", AdulterationMethod.Glykol));
        state = Do(state, new GameAction.Bottle("w1", 5));
        var lot = state.Players[0].Bottles.Last();
        Assert.Equal(QualityLevel.Trockenbeerenauslese, lot.Level);
        Assert.Equal(0, RulesV2.RegistrationPoints(state, state.Players[0], lot));
    }

    [Fact]
    public void Sekt_zaehlt_je_Sorte_und_Jahrgang_einmal()
    {
        var state = NewGame();
        var player = state.Players[0];
        player.CellarMaster = Master("Test", CellarSkill.Sekt);
        player.Cellar = [Batch("w1", 20), Batch("w2", 20)];
        foreach (var id in new[] { "w1", "w1", "w2" }) state = Do(state, new GameAction.MakeSekt(id, 5));
        player = state.Players[0];
        foreach (var lot in player.Bottles) lot.MonthsUntilReady = 0;
        foreach (var id in player.Bottles.Select(l => l.Id).ToList()) state = Do(state, new GameAction.Register(id));
        Assert.Equal(Economy.SektPointsHigh, state.Players[0].Points);
    }

    [Fact]
    public void Sektbaron_zaehlt_Jahre_und_keine_Kleinstmengen()
    {
        var state = NewGame();
        state.Players[0].CellarMaster = Master("Test", CellarSkill.Sekt);
        state.Players[0].Cellar = [Batch("w1", 100)];
        state = Do(state, new GameAction.MakeSekt("w1", 4));
        Assert.Equal(0, state.Players[0].SektYears);
        for (var i = 0; i < 5; i++) state = Do(state, new GameAction.MakeSekt("w1", 5));
        Assert.Equal(1, state.Players[0].SektYears);
        state.Year++;
        state = Do(state, new GameAction.MakeSekt("w1", 5));
        Assert.Equal(2, state.Players[0].SektYears);
    }

    [Fact]
    public void Neuer_Kellermeister_wirkt_erst_nach_drei_Monaten()
    {
        var state = NewGame();
        while (state.Month != 5) state = Next(state);
        state.CellarMasterCandidates = [Master("Test", CellarSkill.Sekt)];
        state = Do(state, new GameAction.HireCellarMaster(0));
        double Bonus() => CellarMasters.CellarMasterBonus(state.Players[0], GrapeId.Riesling, 80, state.Year);
        for (var i = 0; i < RulesV2.SettlingMonths; i++)
        {
            Assert.Equal(0, Bonus());
            Assert.False(CellarMasters.HasSkill(state.Players[0], CellarSkill.Sekt));
            state = Next(state);
        }
        Assert.Equal(4, Bonus());
        // Entlassen und neu einstellen beginnt von vorn
        state = Do(Do(state, new GameAction.FireCellarMaster()), new GameAction.HireCellarMaster(0));
        Assert.Equal(0, Bonus());
    }

    [Fact]
    public void Frisch_Ersteigertes_bringt_beim_Verkauf_keinen_Gewinn()
    {
        var state = NewGame();
        var player = state.Players[0];
        var plot = player.Plots[1];
        plot.BoughtFor = 50_000;
        plot.BoughtYear = 1;
        plot.Site = 2;
        Assert.Equal(45_000, Game.PlotSalePrice(player, plot, 1));
        // Auch nicht, wenn man inzwischen gepflanzt hat
        plot.Grape = GrapeId.Riesling;
        plot.PlantedYear = 1;
        Assert.Equal(45_000, Game.PlotSalePrice(player, plot, 3));
        Assert.True(Game.PlotSalePrice(player, plot, 1 + RulesV2.ResaleYears) > 50_000);
    }

    [Fact]
    public void Kleinstmengen_gibt_es_nur_als_ganzen_Rest()
    {
        var state = NewGame();
        state.Players[0].CellarMaster = Master("Test", CellarSkill.Sekt);
        state.Players[0].Cellar = [Batch("w1", 10), Batch("rest", 0.5)];
        state.Players[0].Bottles = [Lot("l1", GrapeId.Riesling, 1, 95, QualityLevel.Auslese, 80, 500), Lot("l2", GrapeId.Riesling, 1, 95, QualityLevel.Auslese, 80, 20)];
        Assert.NotNull(Game.ValidateAction(state, new GameAction.Bottle("w1", 0.01)));
        Assert.NotNull(Game.ValidateAction(state, new GameAction.SellBulk("w1", 0.01)));
        Assert.NotNull(Game.ValidateAction(state, new GameAction.MakeSekt("w1", 0.01)));
        Assert.NotNull(Game.ValidateAction(state, new GameAction.SellWholesale("l1", 1)));
        Assert.Null(Game.ValidateAction(state, new GameAction.Bottle("rest", 0.5)));
        Assert.Null(Game.ValidateAction(state, new GameAction.SellWholesale("l2", 20)));
    }

    [Fact]
    public void Ambitionen_waehlt_man_frueh_und_nicht_nach_dem_Erreichen()
    {
        var state = NewGame();
        state.Players[0].SektYears = 4;
        AssertRule(() => Do(state, new GameAction.ChooseAmbition("sektbaron")), "schon erreicht");
        Assert.Null(Game.ValidateAction(state, new GameAction.ChooseAmbition("exportmeister")));
        state.Year = RulesV2.AmbitionYears + 1;
        AssertRule(() => Do(state, new GameAction.ChooseAmbition("exportmeister")), "bis zum Ende");
    }

    [Fact]
    public void Eiswein_erfuellt_das_Jahresziel_Auslese()
    {
        var state = NewGame();
        state.Month = 12;
        var player = state.Players[0];
        player.Plots[0].Oechsle = 90;
        player.Plots[0].IceWineGamble = true;
        var goal = RulesV2.Goal("praedikat")!;
        Assert.False(RulesV2.GoalReached(state, player, goal));
        Vineyard.ResolveIceWine(state, player, true);
        Assert.True(RulesV2.GoalReached(state, player, goal));
    }

    [Theory]
    [InlineData(2, 300)]
    [InlineData(1, 0)]
    public void Exportierte_Flaschen_zaehlen_als_verkauft(int rules, double sold)
    {
        var state = NewGame(rules);
        var player = state.Players[0];
        player.Bottles = [Lot("l1", GrapeId.Riesling, 1, 80, QualityLevel.Kabinett, 80, 1000)];
        player.ExportContract = new ExportContract { BottlesPerMonth = 300, PricePerBottle = 5, MinLevel = QualityLevel.Kabinett, MinQuality = 60, Months = 12, MonthsLeft = 12 };
        Exports.DeliverExport(state, player);
        Assert.Equal(sold, player.Stats.BottlesSold);
    }

    [Fact]
    public void Rang_steht_erst_nach_den_Zielpunkten_fest()
    {
        var state = NewGame(humans: 2);
        state.Players[0].Points = 50;
        state.Players[1].Points = 48;
        state.Players[1].Goal = "absatz";
        state.Players[1].Stats.BottlesSold = 1_000_000;
        RulesV2.EndYear(state);
        var reward = GoalRating.Points(state.Players[1], RulesV2.Goal("absatz")!);
        Assert.True(reward > 2);
        Assert.Equal(48 + reward, state.Players[1].Points);
        Assert.Equal(1, state.Players[1].Review!.Rank);
        Assert.Equal(2, state.Players[0].Review!.Rank);
    }

    [Fact]
    public void Im_Winterzug_angekuendigte_Versteigerung_findet_im_Maerz_statt()
    {
        var state = NewGame();
        state.MonthsToAuction = 1;
        state = Next(state);
        Assert.Equal(3, state.Month);
        Assert.Equal(AuctionPhase.Announced, state.Auction!.Phase);
        // Angekündigt für den Monat, in dem dann auch geboten wird
        var announced = state.Auction.Month;
        state = Next(state);
        Assert.Equal(AuctionPhase.Live, state.Auction!.Phase);
        Assert.Equal(announced, state.Month);

        var january = NewGame();
        Auction.AnnounceAuction(january);
        Assert.Equal(3, january.Auction!.Month);
    }

    [Fact]
    public void Lose_desselben_Weins_treten_nur_einmal_an_und_bekommen_eine_Medaille()
    {
        var state = NewGame();
        state.Month = 6;
        state.Players[0].Cellar = [Batch("w1", 20, quality: 100)];
        for (var i = 0; i < 2; i++)
        {
            state = Do(state, new GameAction.Bottle("w1", 5));
            state = Do(state, new GameAction.Register(state.Players[0].Bottles.Last().Id));
        }
        var (first, second) = (state.Players[0].Bottles[0].Id, state.Players[0].Bottles[1].Id);
        state = Do(state, new GameAction.EnterCompetition(first));
        AssertRule(() => Do(state, new GameAction.EnterCompetition(second)), "desselben Weins");
        state = Next(state);
        Assert.Equal(1, state.Players[0].Stats.Medals);
        // Im nächsten Jahr ist der Wein dort schon prämiert, auch das andere Los; bei der Bundesprämierung darf er noch antreten
        var regional = Economy.Competitions[CompetitionId.Regional];
        foreach (var lot in state.Players[0].Bottles) Assert.NotNull(Market.CompetitionEntryProblem(state.Players[0], lot, regional));
        Assert.Contains(state.Players[0].Bottles, l => Market.CompetitionEntryProblem(state.Players[0], l, Economy.Competitions[CompetitionId.Bund]) is null);
    }
}
