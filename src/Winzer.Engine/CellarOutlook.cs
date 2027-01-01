using Winzer.Engine.Data;

namespace Winzer.Engine;

/// <summary>Was aus Sekt oder Barrique wird, bevor man ihn ansetzt: wann er fertig ist und was er voraussichtlich bringt.</summary>
public static class CellarOutlook
{
    /// <summary>Monat, ab dem ein heute angesetzter Wein mit dieser Reifezeit fertig ist, z. B. „Juli, Jahr 4“</summary>
    public static string ReadyText(GameState state, int months)
    {
        var index = state.Month - 1 + months;
        return $"{Game.MonthNames[index % 12]}, Jahr {state.Year + index / 12}";
    }

    /// <summary>Sekt aus dieser Charge, schon geprüft gedacht</summary>
    static BottleLot Sekt(WineBatch batch, double hectoliters)
    {
        var lot = new BottleLot { Sparkling = true, Registered = true, Bottles = Market.HlToBottles(hectoliters) };
        lot.CopyInfoFrom(batch);
        lot.Quality = Math.Min(100, batch.Quality + Economy.SektQualityBonus);
        return lot;
    }

    /// <summary>Punkte aus der amtlichen Prüfung; 0, wenn die Menge nicht reicht oder diese Sorte des Jahrgangs schon gezählt hat</summary>
    public static double SektPoints(GameState state, Player player, WineBatch batch, double hectoliters)
    {
        var lot = Sekt(batch, hectoliters);
        return lot.Bottles < Economy.RegisterMinBottles ? 0 : RulesV2.RegistrationPoints(state, player, lot);
    }

    public static string SektText(GameState state, Player player, WineBatch batch, double hectoliters)
    {
        var lot = Sekt(batch, hectoliters);
        var points = SektPoints(state, player, batch, hectoliters);
        var worth = lot.Bottles < Economy.RegisterMinBottles ? "unter 5 hl keine Prüfung"
            : points == 0 ? "Prüfpunkte schon geholt"
            : $"Prüfung +{Util.FormatNumber(points)} Punkte";
        var price = Js.Round(Market.BottlePrice(lot, player, state) * RulesV2.DirectPriceFactor(state, player));
        return $"fertig {ReadyText(state, Economy.SektMonths)} · {worth} · ab Hof etwa {Util.FormatEuro(price)} je Flasche";
    }

    public static string BarriqueText(GameState state, WineBatch batch) =>
        $"fertig {ReadyText(state, Math.Max(batch.MonthsUntilReady, Economy.BarriqueMonths))} · +{Util.FormatNumber(Cellar.BarriqueBonus(batch))} Güte";
}
