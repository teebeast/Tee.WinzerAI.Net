using Winzer.Engine.Data;

namespace Winzer.Engine;

/// <summary>Steht ein Wein im freien Verkauf, und wenn nicht, warum?</summary>
public enum SaleStatus { ImVerkauf, Angemeldet, Ungeprueft, Reift, Zurueckgehalten }

/// <summary>
/// Was der Hofladen verkaufen darf und was liegen bleibt – eine Stelle für den Verkauf am Monatsende und für jede Anzeige davon.
/// </summary>
/// <param name="Ready">Fertig, geprüft und freigegeben</param>
/// <param name="Untested">Wartet auf die amtliche Prüfung</param>
/// <param name="Entered">Liegt für die Prämierung bereit: in Regelversion 1 das ganze Los, sonst nur die Flaschen für die Jury</param>
/// <param name="Held">Vom Spieler zurückgehalten</param>
/// <param name="Maturing">Reift noch</param>
/// <param name="Demand">Nachfrage im Monat</param>
/// <param name="Sold">Was bis zum nächsten Zug voraussichtlich verkauft wird</param>
public sealed record FarmShop(double Ready, double Untested, double Entered, double Held, double Maturing, double Demand, double Sold)
{
    /// <summary>So viele Flaschen eines angemeldeten Weins hebt der Hofladen für die Jury auf</summary>
    public const double JuryBottles = 12;

    public double Blocked => Untested + Entered + Held;

    /// <summary>In Regelversion 1 liegt angemeldeter Wein bis zur Prämierung fest; die erweiterten Regeln (erkennbar an der Herkunft) kennen das nicht</summary>
    public static bool LockedByShow(Player player, BottleLot lot) => lot.Origin is null && player.CompetitionEntries.Contains(lot.Id);

    /// <summary>Flaschen dieses Postens, die der Hofladen verkaufen darf</summary>
    public static double Available(Player player, BottleLot lot) =>
        !Sellable(player, lot) ? 0 : player.CompetitionEntries.Contains(lot.Id) ? Math.Max(0, lot.Bottles - JuryBottles) : lot.Bottles;

    /// <summary>
    /// Ungeprüfte Prädikatsweine und ungeprüfter Sekt warten auf die Prüfung – nur Restposten, die für eine Prüfung zu klein
    /// sind, gehen als einfacher Wein weg.
    /// </summary>
    public static bool WaitsForTest(BottleLot lot) =>
        !lot.Registered && (lot.Sparkling || lot.Level != QualityLevel.DeutscherWein) && lot.Bottles >= Economy.RegisterMinBottles;

    public static SaleStatus Status(Player player, BottleLot lot) =>
        lot.MonthsUntilReady > 0 ? SaleStatus.Reift
        : LockedByShow(player, lot) ? SaleStatus.Angemeldet
        : WaitsForTest(lot) ? SaleStatus.Ungeprueft
        : lot.HoldBack ? SaleStatus.Zurueckgehalten
        : SaleStatus.ImVerkauf;

    public static bool Sellable(Player player, BottleLot lot) => Status(player, lot) == SaleStatus.ImVerkauf;

    /// <summary>Schild am Wein, z. B. „Im Verkauf: Hofladen und Internet“</summary>
    public static string StatusText(GameState state, Player player, BottleLot lot) => Status(player, lot) switch
    {
        SaleStatus.Reift => $"Nicht im Verkauf: reift noch {(lot.MonthsUntilReady == 1 ? "einen Monat" : $"{lot.MonthsUntilReady} Monate")}",
        SaleStatus.Angemeldet => $"Nicht im Verkauf: Prämierung im {Game.MonthNames[Market.UpcomingCompetition(state.Month).Month - 1]}",
        SaleStatus.Ungeprueft => "Nicht im Verkauf: amtliche Prüfung fehlt",
        SaleStatus.Zurueckgehalten => "Nicht im Verkauf: von dir zurückgehalten",
        _ => player.HasOnlineShop ? "Im Verkauf: Hofladen und Internet" : "Im Verkauf: Hofladen",
    };

    /// <summary>Monate, die mit dem nächsten Zugende abgerechnet werden: im Winterzug zwei, in der ersten Monatshälfte keiner</summary>
    public static int MonthsThisTurn(GameState state) => !RulesV2.On(state) ? 1 : state.HalfMonth == 1 ? 0 : state.Month == 1 ? 2 : 1;

    public static FarmShop Of(GameState state, Player player)
    {
        double ready = 0, untested = 0, entered = 0, held = 0, maturing = 0;
        foreach (var lot in player.Bottles)
        {
            switch (Status(player, lot))
            {
                case SaleStatus.ImVerkauf:
                    var free = Available(player, lot);
                    ready += free;
                    entered += lot.Bottles - free;
                    break;
                case SaleStatus.Zurueckgehalten: held += lot.Bottles; break;
                case SaleStatus.Angemeldet: entered += lot.Bottles; break;
                case SaleStatus.Ungeprueft: untested += lot.Bottles; break;
                default: maturing += lot.Bottles; break;
            }
        }
        var demand = RulesV2.DirectDemand(state, player);
        return new FarmShop(ready, untested, entered, held, maturing, demand, Math.Min(ready, demand * MonthsThisTurn(state)));
    }

    /// <summary>Warum Flaschen liegen bleiben, z. B. „12.000 Flaschen hältst du zurück“; leer, wenn nichts gesperrt ist</summary>
    public string BlockedText()
    {
        var parts = new List<string>();
        if (Entered > 0) parts.Add($"{Util.FormatNumber(Entered)} Flaschen liegen für die Prämierung bereit");
        if (Held > 0) parts.Add($"{Util.FormatNumber(Held)} Flaschen hältst du zurück");
        if (Untested > 0) parts.Add($"{Util.FormatNumber(Untested)} Flaschen warten auf die amtliche Prüfung");
        return string.Join(", ", parts);
    }
}
