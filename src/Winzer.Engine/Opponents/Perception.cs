namespace Winzer.Engine.Opponents;

/// <summary>Was man von einem Nachbarn sieht: Name, Lage, Flächen und Punktestand – nicht Kasse, Keller oder Pläne</summary>
public sealed record RivalInfo(string Id, string Name, RegionId RegionId, double Points, double Reputation, double Hectares, bool Bankrupt, bool Human);

/// <summary>
/// Sicht eines Computergegners auf die Partie. Er bekommt nur, was auch ein Mensch am Bildschirm sieht: das eigene Gut ganz,
/// von den anderen nur Öffentliches, von Markttrends nur die Richtung. Zufallszustand, Termine künftiger Versteigerungen,
/// verdeckte Gebote und geheime Ambitionen kommen gar nicht erst hinein. Die Sicht ist zugleich der Spieltisch für Gedankenspiele.
/// </summary>
public sealed class Perception
{
    /// <summary>Spielstand mit dem eigenen Gut als einzigem Spieler; darf verändert werden</summary>
    public required GameState Table { get; init; }
    public required List<RivalInfo> Rivals { get; init; }

    /// <summary>Angenommene Weite eines erkennbaren Trends: Sichtbar ist nur „steigend“ oder „fallend“</summary>
    const double AssumedTrend = 0.1;

    public static Perception Of(GameState state)
    {
        var me = Rules.CurrentPlayer(state);
        var own = me.Clone();
        var table = new GameState
        {
            Version = state.Version,
            RulesVersion = state.RulesVersion,
            Silent = true,
            Year = state.Year,
            Month = state.Month,
            HalfMonth = state.HalfMonth,
            Players = [own],
            CurrentPlayer = 0,
            Forecast = state.Forecast.Clone(),
            LastWeather = state.LastWeather,
            TargetPoints = state.TargetPoints,
            YearLimit = state.YearLimit,
            AmbitionsUntil = state.AmbitionsUntil,
            RandomEvents = state.RandomEvents,
            ClimateChange = state.ClimateChange,
            Difficulty = state.Difficulty,
            BulkCrisisMonths = state.BulkCrisisMonths,
            // Kennungen müssen zur Partie passen; sie zählen durch alle Güter und dürfen in keine Entscheidung eingehen
            NextId = state.NextId,
            CellarMasterCandidates = state.CellarMasterCandidates.Select(c => c.Clone()).ToList(),
            // Wann die nächste Versteigerung angekündigt wird, weiß niemand – im Mittel in einem Jahr
            MonthsToAuction = 12,
            Auction = state.Auction is { } auction ? Visible(auction, me.Id) : null,
            RipeningWeather = [.. state.RipeningWeather],
        };
        foreach (var (key, trend) in state.Trends)
        {
            var shift = Trends.TrendDirection(trend) switch { TrendDirectionKind.Up => AssumedTrend, TrendDirectionKind.Down => -AssumedTrend, _ => 0 };
            table.Trends[key] = new Trend { Value = trend.Value, Target = trend.Value + shift };
        }
        var rivals = new List<RivalInfo>();
        foreach (var p in state.Players)
        {
            if (p.Id == me.Id) continue;
            rivals.Add(new RivalInfo(p.Id, p.Name, p.RegionId, p.Points, p.Reputation, Market.TotalHectares(p), p.Bankrupt, p.Ai is null));
        }
        table.Rng = new Rng { State = PublicSeed(table) };
        return new Perception { Table = table, Rivals = rivals };
    }

    static AuctionState Visible(AuctionState auction, string myId)
    {
        var copy = auction.Clone();
        foreach (var lot in copy.Lots)
        {
            lot.Limits = lot.Limits.TryGetValue(myId, out var mine) ? new Dictionary<string, double> { [myId] = mine } : [];
            lot.Bids = [];
        }
        return copy;
    }

    /// <summary>
    /// Eigener Würfel für Gedankenspiele: hängt nur an Sichtbarem und hat mit dem Zufall der Partie nichts zu tun.
    /// Gleiche Lage, gleiche Entscheidung – Partien bleiben mit ihrem Startwert wiederholbar.
    /// </summary>
    static int PublicSeed(GameState table)
    {
        unchecked
        {
            var me = table.Players[0];
            var h = 2166136261u;
            void Mix(double value) => h = (h ^ (uint)(long)Math.Round(value * 16)) * 16777619u;
            Mix(table.Year); Mix(table.Month); Mix(table.HalfMonth); Mix(me.Money); Mix(me.Points); Mix(me.Reputation);
            Mix(table.Forecast.Sonnig * 100); Mix(table.Forecast.Nass * 100);
            foreach (var c in me.Id) Mix(c);
            return (int)h;
        }
    }
}
