using Winzer.Engine.Data;

namespace Winzer.Engine.Tests;

/// <summary>Jahresziele nach Schwierigkeit und gleichmäßigere Auftragsanfragen (Regelversion 2)</summary>
public class GoalOrderTests
{
    static GameState NewGame(int rules = 2) => Game.NewGame(new NewGameOptions
    {
        Seed = 21, RulesVersion = rules, Players = [new NewPlayer { Name = "Anna", RegionId = RegionId.Mosel }, new NewPlayer { Name = "Bert", RegionId = RegionId.Mosel }],
    });

    [Fact]
    public void Voller_Keller_macht_den_Absatz_leicht_ein_leerer_schwer()
    {
        var state = NewGame();
        var player = state.Players[0];
        Assert.Equal(GoalEffort.SehrSchwer, GoalRating.Rate(state, player, "absatz"));
        player.Cellar.Add(new WineBatch { Id = "x", Hectoliters = 200, Grape = GrapeId.Riesling });
        Assert.Equal(GoalEffort.Leicht, GoalRating.Rate(state, player, "absatz"));
    }

    [Fact]
    public void Ohne_Geld_oder_ohne_Brache_bringt_mehr_Rebflaeche_mehr_Punkte()
    {
        var state = NewGame();
        var player = state.Players[0];
        player.Money = 2_000_000;
        Assert.Equal(GoalEffort.Leicht, GoalRating.Rate(state, player, "flaeche"));
        player.Money = -Market.AvailableCredit(player);
        Assert.Equal(GoalEffort.SehrSchwer, GoalRating.Rate(state, player, "flaeche"));
        player.Money = 2_000_000;
        foreach (var plot in player.Plots) plot.Grape ??= GrapeId.Riesling;
        Assert.Equal(GoalEffort.SehrSchwer, GoalRating.Rate(state, player, "flaeche"));
    }

    [Fact]
    public void Die_Punkte_stehen_ab_Januar_fest()
    {
        var state = NewGame();
        var player = state.Players[0];
        var before = RulesV2.Goals.Select(g => GoalRating.Points(player, g)).ToList();
        player.Money += 1_000_000;
        player.Reputation = 90;
        Assert.Equal(before, RulesV2.Goals.Select(g => GoalRating.Points(player, g)));
        Assert.Equal(before, RulesV2.Goals.Select(g => GoalRating.Points(Json.DeserializeState(Json.Serialize(state))!.Players[0], g)));
    }

    [Fact]
    public void Alte_Spielstaende_behalten_ihre_Punkte_bis_Januar()
    {
        var player = NewGame().Players[0];
        foreach (var key in player.YearStart.Keys.Where(k => k.StartsWith("punkte-")).ToList()) player.YearStart.Remove(key);
        Assert.All(RulesV2.Goals, g => Assert.Equal(g.Points, GoalRating.Points(player, g)));
    }

    [Fact]
    public void Nie_zwei_unpassende_Anfragen_nacheinander_und_nie_lange_Pausen()
    {
        for (var seed = 0; seed < 40; seed++)
        {
            var state = NewGame();
            state.Rng = new Rng { State = seed * 7919 + 1 };
            state.Year = 3;
            var player = state.Players[0];
            // Reichlich guter Wein: Es gibt immer etwas, das passt
            player.Bottles = [new BottleLot { Id = "a", Grape = player.Plots.First(p => p.Grape is not null).Grape!.Value, Level = QualityLevel.Auslese, Quality = 95, Bottles = 90_000, Registered = true }];
            var missed = false;
            var pause = 0;
            for (var month = 0; month < 60; month++)
            {
                player.OrderOffers = [];
                Orders.MaybeOfferOrder(state, player);
                if (player.OrderOffers.Count == 0) { Assert.True(++pause < 5); continue; }
                pause = 0;
                var fits = Orders.WineFor(player, player.OrderOffers[0]) >= player.OrderOffers[0].Bottles;
                Assert.False(missed && !fits);
                missed = !fits;
            }
        }
    }

    [Fact]
    public void Originalregeln_kennen_keine_Pausenregel()
    {
        var state = NewGame(1);
        state.Year = 3;
        for (var i = 0; i < 24; i++) Orders.MaybeOfferOrder(state, state.Players[0]);
        Assert.Equal(0, state.Players[0].OrderPause);
        Assert.False(state.Players[0].OrderMissed);
    }

    [Theory]
    [InlineData("geprüft")]
    [InlineData("ungeprüft")]
    [InlineData("angemeldet")]
    [InlineData("zurückgehalten")]
    public void Der_Hofladen_verkauft_genau_was_er_ankuendigt(string kind)
    {
        var state = NewGame();
        state.RandomEvents = false;
        for (var turn = 0; turn < 14; turn++)
        {
            var player = Rules.CurrentPlayer(state);
            if (player == state.Players[0])
            {
                player.Orders = []; player.OrderOffers = []; player.ExportOffer = null; player.Decision = null; player.Money = 300_000;
                player.Bottles = [new BottleLot { Id = "a", Origin = "a", Grape = GrapeId.Riesling, Level = QualityLevel.Spaetlese, Quality = 75, Bottles = 90_000, Registered = kind != "ungeprüft", HoldBack = kind == "zurückgehalten" }];
                player.CompetitionEntries = kind == "angemeldet" ? ["a"] : [];
            }
            var shop = FarmShop.Of(state, state.Players[0]);
            Assert.Equal(90_000, shop.Ready + shop.Blocked + shop.Maturing);
            Assert.Equal(kind == "geprüft", shop.BlockedText() == "");
            if (kind == "angemeldet" && player == state.Players[0]) Assert.Equal(90_000 - FarmShop.JuryBottles, shop.Ready);
            if (kind is "ungeprüft" or "zurückgehalten") Assert.Equal(0, shop.Sold);
            var months = FarmShop.MonthsThisTurn(state);
            state = Game.ApplyAction(Game.ApplyAction(state, new GameAction.EndTurn()), new GameAction.EndTurn());
            var sold = 90_000 - state.Players[0].Bottles.Sum(l => l.Bottles);
            // Im Winter ändert sich die Bekanntheit zwischen den beiden Monaten ein wenig
            Assert.InRange(sold, shop.Sold * (months == 2 ? 0.95 : 1), shop.Sold * (months == 2 ? 1.05 : 1));
        }
    }

    static BottleLot Wine(double bottles) => new() { Id = "a", Origin = "a", Grape = GrapeId.Riesling, Level = QualityLevel.Spaetlese, Quality = 95, Bottles = bottles, Registered = true };

    [Fact]
    public void Angemeldeter_Wein_wird_verkauft_und_tritt_trotzdem_an()
    {
        var state = NewGame();
        state.RandomEvents = false;
        state.Month = 6;
        state.HalfMonth = 0;
        state.Players[0].Bottles = [Wine(100)];
        state = Game.ApplyAction(state, new GameAction.EnterCompetition("a"));
        state = Game.ApplyAction(Game.ApplyAction(state, new GameAction.EndTurn()), new GameAction.EndTurn());
        var lot = Assert.Single(state.Players[0].Bottles);
        Assert.Equal(FarmShop.JuryBottles, lot.Bottles);
        Assert.Single(lot.Awards);
    }

    [Fact]
    public void Zurueckhalten_geht_hin_und_zurueck_aber_nur_mit_den_erweiterten_Regeln()
    {
        var state = NewGame();
        state.Players[0].Bottles = [Wine(1000)];
        state = Game.ApplyAction(state, new GameAction.HoldWine("a", true));
        Assert.Equal(SaleStatus.Zurueckgehalten, FarmShop.Status(state.Players[0], state.Players[0].Bottles[0]));
        Assert.NotNull(Game.ValidateAction(state, new GameAction.HoldWine("a", true)));
        state = Game.ApplyAction(state, new GameAction.HoldWine("a", false));
        Assert.True(FarmShop.Sellable(state.Players[0], state.Players[0].Bottles[0]));
        var old = NewGame(1);
        old.Players[0].Bottles = [Wine(1000)];
        Assert.NotNull(Game.ValidateAction(old, new GameAction.HoldWine("a", true)));
    }

    [Fact]
    public void Eine_Medaille_macht_den_Wein_teurer_nur_mit_den_erweiterten_Regeln()
    {
        foreach (var rules in new[] { 1, 2 })
        {
            var state = NewGame(rules);
            var lot = Wine(1000);
            var plain = Market.BottlePrice(lot, state.Players[0], state);
            lot.Awards = [new Award { Competition = CompetitionId.Regional, Year = 1, Medal = Medal.Bronze }, new Award { Competition = CompetitionId.Bund, Year = 1, Medal = Medal.Gold }];
            Assert.Equal(rules == 1 ? plain : plain * 1.15, Market.BottlePrice(lot, state.Players[0], state), 0.02);
        }
    }
}
