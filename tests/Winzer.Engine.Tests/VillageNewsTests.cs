using Winzer.Engine.Data;

namespace Winzer.Engine.Tests;

public class VillageNewsTests
{
    static GameState Table() => Game.NewGame(new NewGameOptions
    {
        Seed = 11, RulesVersion = 2,
        Players = [new NewPlayer { Name = "Anna", RegionId = RegionId.Mosel }, new NewPlayer { Name = "Kranich", RegionId = RegionId.Mosel, Ai = AiProfileId.Bio, Level = AiLevel.Koenner }],
    });

    [Fact]
    public void Sichtbares_wird_erzaehlt()
    {
        var before = Table();
        var after = before.Clone();
        var rival = after.Players[1];
        rival.BioLabel = BioLabel.Basis;
        rival.PriceLevel = 0.3;
        rival.Plots.Add(new Plot { Id = "neu", Name = "Neu", Hectares = 2, Grape = GrapeId.Silvaner, PlantedYear = after.Year });
        Util.AddLog(after, rival.Id, Economy.Marketing[MarketingKind.Hoffest].Name + ": Bekanntheit +1.0.");
        var text = string.Join(" ", VillageNews.Between(before, after, after.Players[0].Id).Select(n => n.Text));
        foreach (var part in new[] { "dazugekauft", "Silvaner", "Grünblatt", "hohe Preise", "Hoffest" }) Assert.Contains(part, text);
        Assert.Empty(VillageNews.Between(before, after, rival.Id));
    }

    [Fact]
    public void Verdecktes_bleibt_verborgen()
    {
        var before = Table();
        var after = before.Clone();
        var rival = after.Players[1];
        rival.Money += 100_000;
        rival.Loan += 50_000;
        rival.Ambitions.Add("saubermann");
        rival.Tainted = true;
        rival.Cellar.Add(new WineBatch { Id = "x", Hectoliters = 50 });
        Util.AddLog(after, rival.Id, "Heimlich im Keller: gestreckt.");
        Assert.Empty(VillageNews.Between(before, after, after.Players[0].Id));
        Assert.Equal(VillageNews.Portrait(before, before.Players[1]), VillageNews.Portrait(after, rival));
    }

    [Fact]
    public void Stimmen_aendern_nichts_und_kennen_nichts_Verdecktes()
    {
        var state = Game.NewGame(new NewGameOptions
        {
            Seed = 12, RulesVersion = 2,
            Players = [new NewPlayer { Name = "Anna", RegionId = RegionId.Mosel }, .. Enum.GetValues<AiProfileId>().Take(3).Select(a => new NewPlayer { Name = $"{a}", RegionId = RegionId.Mosel, Ai = a, Level = AiLevel.Fortgeschritten })],
        });
        var id = state.Players[0].Id;
        var spoken = new HashSet<string>();
        for (var i = 0; i < 40 && string.IsNullOrEmpty(state.WinnerId) && !state.Finished && !state.Players[0].Bankrupt; i++)
        {
            var before = state.Clone();
            Game.ApplyInPlace(state, new GameAction.EndTurn());
            while (Rules.CurrentPlayer(state).Ai is not null) state = Ai.PlayAiTurn(state);
            var copy = Json.Serialize(state);
            var line = VillageVoices.Line(before, state, id);
            Assert.Equal(copy, Json.Serialize(state));
            var other = state.Clone();
            foreach (var p in other.Players.Skip(1)) { p.Money += 77_000; p.Loan += 5_000; p.Ambitions = []; p.Cellar = []; p.Tainted = true; }
            Assert.Equal(line, VillageVoices.Line(before, other, id));
            if (line is not null) spoken.Add(line.PlayerId);
        }
        Assert.Equal(3, spoken.Count);
    }

    [Fact]
    public void Alte_Gegner_bleiben_stumm()
    {
        var before = Table();
        before.Players[1].Level = null;
        var after = before.Clone();
        after.Players[1].BioSince = 1;
        for (after.Month = 1; after.Month < 12; after.Month++) Assert.Null(VillageVoices.Line(before, after, after.Players[0].Id));
    }
}
