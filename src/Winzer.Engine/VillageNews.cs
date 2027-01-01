using Winzer.Engine.Data;

namespace Winzer.Engine;

/// <summary>
/// Was man im Dorf über die Nachbarn erfährt: nur, was jeder sehen kann – Reben im Weinberg, Preistafel am Hof, Siegel, Feste,
/// Bauten, Zuschläge und Medaillen. Konto, Kredit, Keller, Ambitionen und heimliche Taten kommen nicht vor.
/// </summary>
public static class VillageNews
{
    public sealed record Item(string PlayerId, string Text);

    /// <summary>Neues von den Nachbarn zwischen zwei Ständen derselben Partie</summary>
    public static List<Item> Between(GameState before, GameState after, string viewerId)
    {
        var news = new List<Item>();
        foreach (var now in after.Players)
        {
            if (now.Id == viewerId || before.Players.Find(p => p.Id == now.Id) is not { } old || old.Bankrupt) continue;
            void Add(string text) => news.Add(new Item(now.Id, text));

            foreach (var plot in now.Plots)
            {
                var earlier = old.Plots.Find(p => p.Id == plot.Id);
                if (earlier is null) Add(Purchase(before, after, plot));
                if (plot.Grape is { } grape && earlier?.Grape != grape && (earlier is not null || plot.PlantedYear == after.Year)) Add($"pflanzt {Hectares(plot.Hectares)} {Grapes.All[grape].Name}.");
                if (plot.Grape is null && earlier?.Grape is { } gone) Add($"rodet {Hectares(plot.Hectares)} {Grapes.All[gone].Name}.");
            }
            if (old.Plots.Exists(p => !now.Plots.Exists(n => n.Id == p.Id))) Add("hat einen Weinberg abgegeben.");
            if (now.BioSince is not null && old.BioSince is null) Add("spritzt nicht mehr chemisch und stellt auf Bio um.");
            if (now.BioSince is null && old.BioSince is not null) Add("wirtschaftet wieder herkömmlich.");
            if (now.BioLabel is { } label && old.BioLabel != label) Add($"trägt jetzt das Bio-Siegel {BioData.BioLabels[label].Name}.");
            if (now.HasOnlineShop && !old.HasOnlineShop) Add("verkauft jetzt auch im Internet.");
            if (now.HasVinothek && !old.HasVinothek) Add("eröffnet eine Vinothek.");
            if (now.CellarMaster is { } master && old.CellarMaster?.Name != master.Name) Add("stellt einen neuen Kellermeister ein.");
            if (PriceWord(now) is { } price && price != PriceWord(old)) Add($"verlangt am Hof jetzt {price}.");
            if (now.StraussYear is { } strauss && old.StraussYear != strauss) Add("öffnet eine Straußwirtschaft.");
            if (now.Stats.Medals > old.Stats.Medals)
            {
                var gold = now.Stats.GoldMedals - old.Stats.GoldMedals;
                var all = now.Stats.Medals - old.Stats.Medals;
                Add(gold == all ? $"holt {(all == 1 ? "eine Goldmedaille" : $"{all} Goldmedaillen")}." : $"holt {(all == 1 ? "eine Medaille" : $"{all} Medaillen")}{(gold > 0 ? $", {gold} in Gold" : "")}.");
            }
        }
        foreach (var entry in NewEntries(before.Log, after.Log))
        {
            if (entry.PlayerId is null || entry.PlayerId == viewerId) continue;
            if (entry.Text.StartsWith(Economy.Marketing[MarketingKind.Hoffest].Name, StringComparison.Ordinal)) news.Add(new Item(entry.PlayerId, "lädt zu Weinprobe und Hoffest."));
            else if (entry.Text.StartsWith(Economy.Marketing[MarketingKind.Messe].Name, StringComparison.Ordinal)) news.Add(new Item(entry.PlayerId, "stellt auf der Weinmesse aus."));
        }
        return news.Distinct().ToList();
    }

    /// <summary>Was man über einen Nachbarn weiß, wenn man durch das Dorf geht</summary>
    public static List<(string Label, string Text)> Portrait(GameState state, Player player)
    {
        var vines = player.Plots.Where(p => p.Grape is not null).GroupBy(p => p.Grape!.Value).OrderByDescending(g => g.Sum(p => p.Hectares))
            .Select(g => $"{Grapes.All[g.Key].Name} {Hectares(g.Sum(p => p.Hectares))}").ToList();
        var fallow = player.Plots.Where(p => p.Grape is null).Sum(p => p.Hectares);
        if (fallow > 0) vines.Add($"brach {Hectares(fallow)}");
        var estate = new List<string>();
        if (player.HasVinothek) estate.Add("Vinothek");
        if (player.HasOnlineShop) estate.Add("Online-Shop");
        estate.AddRange(player.Buildings.Select(id => RulesV2.Building(id)?.Name).OfType<string>());
        if (player.CellarMaster is not null) estate.Add("Kellermeister");
        var bought = player.Plots.Count(p => p.BoughtFor is not null);
        var result = new List<(string, string)>
        {
            ("Reben", vines.Count > 0 ? string.Join(", ", vines) : "keine"),
            ("Anbau", BioData.BioInfo(player) is { } bio ? $"Bio-Siegel {bio.Name}" : player.BioSince is not null ? "stellt auf Bio um" : "herkömmlich"),
            ("Preise am Hof", PriceWord(player) ?? "wie üblich"),
        };
        if (estate.Count > 0) result.Add(("Hof", string.Join(", ", estate)));
        if (player.Stats.Medals > 0) result.Add(("Medaillen", $"{player.Stats.Medals}, davon {player.Stats.GoldMedals} in Gold"));
        if (bought > 0) result.Add(("Ersteigert", bought == 1 ? "1 Weinberg" : $"{bought} Weinberge"));
        return result;
    }

    internal static string? PriceWord(Player player) => player.PriceLevel switch
    {
        <= -0.045 => "kleine Preise",
        >= 0.195 => "hohe Preise",
        >= 0.095 => "etwas mehr als üblich",
        _ => null,
    };

    /// <summary>Zuschläge fallen öffentlich: Preis und Schätzwert hat jeder gehört</summary>
    static string Purchase(GameState before, GameState after, Plot plot)
    {
        if (plot.BoughtFor is not { } paid) return $"hat {Hectares(plot.Hectares)} dazugekauft.";
        var lot = (after.Auction?.Lots ?? []).Concat(before.Auction?.Lots ?? []).FirstOrDefault(l => l.Name == plot.Name && Math.Abs(l.Hectares - plot.Hectares) < 1e-6);
        var share = lot is { Estimate: > 0 } ? paid / lot.Estimate : 1;
        return $"zahlt {Util.FormatEuro(paid)} für {Hectares(plot.Hectares)}{(share >= 1.2 ? ", weit über Schätzwert" : share <= 0.9 ? ", unter Schätzwert" : "")}.";
    }

    static string Hectares(double hectares) => $"{Util.FormatNumber(hectares, 1)} ha";

    static IEnumerable<LogEntry> NewEntries(List<LogEntry> before, List<LogEntry> after)
    {
        if (before.Count == 0) return after;
        var last = before[^1];
        var index = after.FindLastIndex(e => e.Year == last.Year && e.Month == last.Month && e.PlayerId == last.PlayerId && e.Text == last.Text);
        return after.Skip(index + 1);
    }
}
