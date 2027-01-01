using Winzer.Engine.Data;

namespace Winzer.Engine.Tests;

/// <summary>Freie Partien mit erweiterten Regeln, gespeichert vor der Regel „Ein Wein zählt einmal“</summary>
public class SaveUpgradeTests
{
    static GameState OldSave(int year, int sekt)
    {
        var state = Game.NewGame(new NewGameOptions { Seed = 3, RulesVersion = 2, Players = [new NewPlayer { Name = "Anna", RegionId = RegionId.Mosel }] });
        state.Year = year;
        state.AmbitionsUntil = null;
        state.Players[0].Stats.Sekt = sekt;
        state.Players[0].Bottles.Add(new BottleLot { Id = "alt", Grape = GrapeId.Riesling, Vintage = 1, Level = QualityLevel.Auslese, Quality = 90, Bottles = 2000, Registered = true });
        return Json.DeserializeState(Json.Serialize(state))!;
    }

    [Fact]
    public void Sektbaron_behaelt_seinen_Fortschritt() => Assert.Equal(3, OldSave(5, 3).Players[0].SektYears);

    [Fact]
    public void Ambitionen_bleiben_noch_ein_Jahr_waehlbar()
    {
        var state = OldSave(5, 0);
        Assert.Null(Game.ValidateAction(state, new GameAction.ChooseAmbition("biovorreiter")));
        state.Year = 7;
        Assert.NotNull(Game.ValidateAction(state, new GameAction.ChooseAmbition("biovorreiter")));
    }

    [Fact]
    public void Schon_gepruefter_Wein_bringt_nicht_noch_einmal_Punkte()
    {
        var state = OldSave(3, 0);
        var lot = state.Players[0].Bottles[0].Clone();
        lot.Registered = false;
        Assert.Equal(0, RulesV2.RegistrationPoints(state, state.Players[0], lot));
    }

    [Fact]
    public void Praemierter_Wein_tritt_nicht_noch_einmal_an()
    {
        var state = OldSave(3, 0);
        var lot = state.Players[0].Bottles[0];
        Assert.NotNull(lot.Origin);
        var again = lot.Clone();
        again.Id = "zweites";
        lot.Awards.Add(new Award { Competition = CompetitionId.Regional });
        state.AmbitionsUntil = null;
        RulesV2.UpgradeSave(state);
        Assert.NotNull(Market.CompetitionEntryProblem(state.Players[0], again, Economy.Competitions[CompetitionId.Regional]));
    }

    [Fact]
    public void Neue_Spielstaende_bleiben_unveraendert()
    {
        var state = Game.NewGame(new NewGameOptions { Seed = 3, RulesVersion = 2, Players = [new NewPlayer { Name = "Anna", RegionId = RegionId.Mosel }] });
        state.Players[0].Stats.Sekt = 4;
        var loaded = Json.DeserializeState(Json.Serialize(state))!;
        Assert.Equal(RulesV2.AmbitionYears, loaded.AmbitionsUntil);
        Assert.Equal(0, loaded.Players[0].SektYears);
    }
}
