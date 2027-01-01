namespace Winzer.Engine.Opponents;

/// <summary>Stellschrauben einer Spielweise. Das Selbstspiel sucht ihre Werte; was sie bewirken, steht in <see cref="Brain"/>.</summary>
public enum Gene
{
    // Lese
    HarvestOechsle, HarvestOechsleLate, LastTurn, EarlyShare, IceShare, IceMinChance, RoseTrend,
    // Weinberg
    Protection, Insurance, Candles, Irrigation,
    PlantReserve, PlantLoan, PlantMaxYoung, GrapeSuit, GrapePotential, GrapeSweet, GrapeYield, GrapeTrend, GrapeVariety, Replant,
    // Land
    AuctionPremium, AuctionSite, AuctionSmall, AuctionPlanted, MaxHectares, LandLoan,
    // Keller
    BulkShare, SektHl, SektFromBest, SektSecond, BarriqueHl, BarriqueMin,
    MasterYear, MasterTalent, MasterSekt, MasterBarrique, MasterSweet, MasterColor, MasterSalary, MasterSwitch,
    // Verkauf
    Price, PriceStock, PriceFame, KeepMonths, ShowLots, FederShare,
    // Auftritt
    Social, Hoffest, Messe, Shop, Strauss, Vinothek, Schaenke, Gaestehaus, Schatzkammer, Brennerei,
    // Geld
    Reserve, RepayCushion, DonateCushion, Endgame, BioLabel,
    // Ziele
    ExportStock, OrderReach, AmbSorten, AmbGross, AmbBio, AmbExport, AmbSekt, AmbSauber,
    // Ränke
    Trick, Rumour,
    // Vorsicht bei knappem Kredit
    CreditGuard,
    // Kellermeister: Polster vor der Einstellung, wie viel Kredit er wert ist, frühester Monat im ersten Jahr mit ihm
    MasterCash, MasterLoan, MasterMonth,
    // Endspurt: über 0,5 setzt er Wein, Lagen und Kredit für die letzten Punkte ein
    AllIn,
    // Über 0,5 bleibt der Preis in der Klasse, die das Dorf kennt (klein, üblich, etwas höher, hoch), auch wenn Ruf und Lager ihn verschieben
    PriceHold,
}

/// <summary>Zulässiger Bereich und Ausgangswert einer Stellschraube</summary>
public readonly record struct GeneRange(double Min, double Max, double Start);

/// <summary>Eine Spielweise als Liste von Zahlen</summary>
public sealed class Strategy
{
    public static readonly int Count = Enum.GetValues<Gene>().Length;
    public readonly double[] Values;

    public Strategy(double[] values)
    {
        // Fehlende Werte (ältere Listen) füllt der Ausgangswert auf
        Values = new double[Count];
        for (var i = 0; i < Count; i++) Values[i] = i < values.Length ? values[i] : Range((Gene)i).Start;
    }

    public Strategy() : this([]) { }

    public double this[Gene gene]
    {
        get => Values[(int)gene];
        set => Values[(int)gene] = value;
    }

    public Strategy Clone() => new((double[])Values.Clone());

    /// <summary>Hält einen Preis in der Klasse des gewohnten Preises, wenn der Charakter daran hängt (<see cref="Gene.PriceHold"/>)</summary>
    public double HoldPrice(double level)
    {
        if (this[Gene.PriceHold] <= 0.5) return level;
        return this[Gene.Price] switch
        {
            <= -0.045 => Math.Min(-0.05, level),
            < 0.095 => Math.Clamp(level, -0.04, 0.09),
            < 0.195 => Math.Clamp(level, 0.1, 0.19),
            _ => Math.Max(0.2, level),
        };
    }

    public Strategy With(Gene gene, double value)
    {
        var copy = Clone();
        copy[gene] = value;
        return copy;
    }

    public static GeneRange Range(Gene gene) => gene switch
    {
        Gene.HarvestOechsle => new(70, 170, 105),
        Gene.HarvestOechsleLate => new(70, 170, 92),
        // 0 = Aug, 1/2 = Sep, 3/4 = Okt, 5/6 = Nov, 7 = Dez
        Gene.LastTurn => new(2, 7, 5),
        Gene.EarlyShare => new(0, 1, 0),
        Gene.IceShare => new(0, 1, 0.2),
        Gene.IceMinChance => new(0.05, 0.7, 0.35),
        Gene.RoseTrend => new(0.8, 1.6, 1.5),
        // unter 1 keiner, unter 2 konventionell, darüber Bio
        Gene.Protection => new(0, 3, 2.5),
        Gene.Insurance => new(0, 1, 0.3),
        Gene.Candles => new(0, 0.3, 0.12),
        Gene.Irrigation => new(0, 1, 0.1),
        Gene.PlantReserve => new(-20_000, 120_000, 10_000),
        Gene.PlantLoan => new(0, 1, 0.5),
        Gene.PlantMaxYoung => new(0, 20, 4),
        Gene.GrapeSuit => new(0, 4, 1.5),
        Gene.GrapePotential => new(0, 3, 1),
        Gene.GrapeSweet => new(0, 0.3, 0.05),
        Gene.GrapeYield => new(-0.05, 0.1, 0.01),
        Gene.GrapeTrend => new(0, 15, 3),
        Gene.GrapeVariety => new(-3, 5, 0.5),
        Gene.Replant => new(0, 1, 0),
        Gene.AuctionPremium => new(0, 2, 1.1),
        Gene.AuctionSite => new(0, 0.4, 0.05),
        Gene.AuctionSmall => new(0, 0.5, 0.05),
        Gene.AuctionPlanted => new(0, 0.6, 0.1),
        Gene.MaxHectares => new(8, 70, 22),
        Gene.LandLoan => new(0, 1, 0.5),
        Gene.BulkShare => new(0, 0.7, 0),
        Gene.SektHl => new(0, 60, 10),
        Gene.SektFromBest => new(0, 1, 0.8),
        Gene.SektSecond => new(0, 1, 0.3),
        Gene.BarriqueHl => new(0, 200, 30),
        Gene.BarriqueMin => new(40, 100, 75),
        Gene.MasterYear => new(1, 8, 2),
        Gene.MasterTalent => new(0, 5, 2),
        Gene.MasterSekt => new(0, 12, 5),
        Gene.MasterBarrique => new(0, 12, 2),
        Gene.MasterSweet => new(0, 12, 3),
        Gene.MasterColor => new(0, 12, 3),
        Gene.MasterSalary => new(0, 4, 1),
        Gene.MasterSwitch => new(0, 15, 5),
        Gene.Price => new(-0.2, 0.2, 0.15),
        Gene.PriceStock => new(0, 0.05, 0.01),
        Gene.PriceFame => new(-0.004, 0.006, 0.001),
        Gene.KeepMonths => new(0, 36, 12),
        Gene.ShowLots => new(0, 8, 4),
        Gene.FederShare => new(0, 1, 0.2),
        Gene.Social => new(0, 150_000, 10_000),
        Gene.Hoffest => new(0, 300_000, 25_000),
        Gene.Messe => new(0, 300_000, 40_000),
        Gene.Shop => new(0, 300_000, 25_000),
        Gene.Strauss => new(0, 300_000, 25_000),
        Gene.Vinothek => new(0, 900_000, 150_000),
        Gene.Schaenke => new(0, 900_000, 150_000),
        Gene.Gaestehaus => new(0, 900_000, 400_000),
        Gene.Schatzkammer => new(0, 900_000, 200_000),
        Gene.Brennerei => new(0, 900_000, 400_000),
        Gene.Reserve => new(0, 60_000, 12_000),
        Gene.RepayCushion => new(0, 200_000, 30_000),
        Gene.DonateCushion => new(0, 800_000, 150_000),
        Gene.Endgame => new(0, 120, 30),
        Gene.BioLabel => new(0, 60_000, 15_000),
        Gene.ExportStock => new(1, 14, 5),
        Gene.OrderReach => new(0, 1, 0.5),
        Gene.AmbSorten => new(0, 1, 0.9),
        Gene.AmbGross => new(0, 1, 0.4),
        Gene.AmbBio => new(0, 1, 0.6),
        Gene.AmbExport => new(0, 1, 0.3),
        Gene.AmbSekt => new(0, 1, 0.5),
        Gene.AmbSauber => new(0, 1, 0.4),
        Gene.Trick => new(0, 1, 0),
        Gene.Rumour => new(0, 1, 0),
        Gene.CreditGuard => new(0, 1, 0.35),
        Gene.MasterCash => new(-20_000, 40_000, 15_000),
        Gene.MasterLoan => new(0, 1, 0),
        Gene.MasterMonth => new(1, 12, 1),
        Gene.AllIn => new(0, 1, 0),
        Gene.PriceHold => new(0, 1, 0),
        _ => new(0, 1, 0.5),
    };

    public override string ToString() =>
        string.Join(", ", Values.Select(v => v.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)));

    public static Strategy Parse(string text) =>
        new(text.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray());
}
