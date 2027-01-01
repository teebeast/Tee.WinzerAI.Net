namespace Winzer.Engine.Opponents;

/// <summary>
/// Charakter und Können als Grenzen: Der Charakter legt fest, was ein Gegner nie oder immer tut, die Stufe, was er schon kann.
/// Innerhalb dieser Grenzen hat das Selbstspiel die beste Spielweise gesucht (<see cref="StrategyData"/>) – auch der Anfänger
/// spielt also so gut, wie er es versteht, und bekommt weder Bonusgeld noch Abzüge.
/// </summary>
public static class Characters
{
    public static readonly AiLevel[] Levels = [AiLevel.Anfaenger, AiLevel.Fortgeschritten, AiLevel.Koenner, AiLevel.Meister];

    public static string LevelName(AiLevel level) => level switch
    {
        AiLevel.Anfaenger => "Anfänger",
        AiLevel.Fortgeschritten => "Fortgeschritten",
        AiLevel.Koenner => "Könner",
        _ => "Meister",
    };

    public static string LevelText(AiLevel level) => level switch
    {
        AiLevel.Anfaenger => "Liest früh, scheut Kredit und verkauft, was gerade da ist.",
        AiLevel.Fortgeschritten => "Kennt Prämierungen und Kellermeister, plant aber nur bis zur nächsten Lese.",
        AiLevel.Koenner => "Beherrscht sein Handwerk von der späten Lese bis zum Sekt.",
        _ => "Spielt vor jedem Zug mehrere Pläne im Kopf durch.",
    };

    /// <summary>Woran man den Charakter von außen erkennt</summary>
    public static string StyleText(AiProfileId style) => style switch
    {
        AiProfileId.Tradition => "Übliche Preise, jedes Jahr auf der Weinmesse, kein Internet und keine Feste.",
        AiProfileId.Genossenschaft => "Kleine Preise, kauft Land dazu und verkauft viel an Großhandel und Export.",
        AiProfileId.Bio => "Bio vom ersten Jahr an, viele Hoffeste, Straußwirtschaft, Preise steigen mit dem Ruf.",
        _ => "Hohe Preise, kauft auf Pump, bietet hoch und streut Gerüchte. Feste gibt es dort nicht.",
    };

    /// <summary>Nur der Meister plant voraus</summary>
    public static PlannerOptions? PlannerFor(AiLevel level) => level == AiLevel.Meister ? new PlannerOptions(96, Threads: OperatingSystem.IsBrowser() ? 1 : Math.Clamp(Environment.ProcessorCount - 1, 1, 6)) : null;

    /// <summary>Erst ab so viel Geld – also nie</summary>
    const double Never = 1e9;

    static readonly Dictionary<AiProfileId, Dictionary<Gene, (double Min, double Max)>> StyleLimits = new()
    {
        // Tradition. Im Dorf zu sehen: Riesling oder Burgunder statt Neuem, übliche Preise, jedes Jahr auf der Weinmesse, aber weder Hoffest
        // noch Straußwirtschaft noch Internet; bleibt bei seinen Lagen. Im Keller Holzfass und Prämierungsweine.
        [AiProfileId.Tradition] = new()
        {
            [Gene.Protection] = (1.2, 1.8), [Gene.GrapePotential] = (1.5, 3), [Gene.GrapeYield] = (-0.05, 0), [Gene.GrapeVariety] = (-3, 0), [Gene.GrapeTrend] = (0, 3), [Gene.MaxHectares] = (8, 12),
            [Gene.BarriqueHl] = (40, 200), [Gene.BarriqueMin] = (40, 75), [Gene.MasterBarrique] = (6, 12), [Gene.Shop] = (Never, Never), [Gene.Hoffest] = (Never, Never), [Gene.Strauss] = (Never, Never),
            [Gene.Price] = (-0.02, 0.05), [Gene.PriceFame] = (-0.0003, 0.0003), [Gene.PriceStock] = (0, 0.005), [Gene.Messe] = (0, 8_000), [Gene.MasterYear] = (1, 3),
            [Gene.AmbSorten] = (0.8, 1), [Gene.AmbSauber] = (0.5, 1), [Gene.Rumour] = (0, 0), [Gene.Trick] = (0, 0), [Gene.BulkShare] = (0, 0.1),
        },
        // Genossenschaft. Im Dorf zu sehen: kleine Preise, Müller-Thurgau, Dornfelder und andere ertragreiche Sorten, kauft Lage um Lage dazu,
        // weder Feste noch Messe. Dahinter viel Großhandel, Export und Aufträge.
        [AiProfileId.Genossenschaft] = new()
        {
            [Gene.Protection] = (1.2, 1.8), [Gene.GrapeYield] = (0.08, 0.1), [Gene.GrapePotential] = (0, 0.5), [Gene.GrapeSweet] = (0, 0.01), [Gene.GrapeSuit] = (0, 2.5), [Gene.GrapeTrend] = (0, 2), [Gene.GrapeVariety] = (0, 1),
            [Gene.MaxHectares] = (28, 70), [Gene.AuctionPremium] = (1, 1.4), [Gene.LandLoan] = (0.5, 1), [Gene.Price] = (-0.2, -0.12), [Gene.PriceFame] = (-0.004, 0), [Gene.Messe] = (Never, Never), [Gene.Hoffest] = (Never, Never), [Gene.Strauss] = (Never, Never),
            [Gene.PlantReserve] = (-20_000, 20_000), [Gene.PlantLoan] = (0.5, 1), [Gene.PlantMaxYoung] = (6, 20),
            [Gene.MasterYear] = (1, 3), [Gene.KeepMonths] = (0, 24), [Gene.ExportStock] = (1, 4), [Gene.OrderReach] = (0.6, 1), [Gene.AmbGross] = (0.8, 1), [Gene.Rumour] = (0, 0), [Gene.Trick] = (0, 0),
        },
        // Bio. Im Dorf zu sehen: vom ersten Jahr an Bio bis zum höchsten Siegel, jede Lage eine andere Sorte, ein Hoffest nach dem anderen,
        // Straußwirtschaft, etwas höhere Preise. Wenig Kredit, bietet nie über Wert.
        [AiProfileId.Bio] = new()
        {
            [Gene.Protection] = (2.2, 3), [Gene.BioLabel] = (0, 8_000), [Gene.GrapeVariety] = (4.5, 5), [Gene.GrapePotential] = (0, 0.4), [Gene.GrapeSweet] = (0, 0.02), [Gene.GrapeSuit] = (0, 1), [Gene.GrapeTrend] = (0, 3),
            [Gene.PlantReserve] = (-20_000, 30_000), [Gene.PlantMaxYoung] = (6, 20), [Gene.MasterYear] = (1, 3),
            [Gene.Hoffest] = (0, 12_000), [Gene.Strauss] = (0, 20_000), [Gene.Shop] = (0, 40_000), [Gene.BarriqueHl] = (0, 0), [Gene.Price] = (0.11, 0.15), [Gene.PriceFame] = (0, 0.0004), [Gene.PriceStock] = (0, 0.003),
            [Gene.PlantLoan] = (0.4, 0.9), [Gene.LandLoan] = (0, 0.25), [Gene.RepayCushion] = (0, 40_000), [Gene.MaxHectares] = (10, 16),
            [Gene.AuctionPremium] = (0, 0.95), [Gene.AuctionSite] = (0, 0.05), [Gene.AuctionSmall] = (0, 0.03), [Gene.AuctionPlanted] = (0, 0.1), [Gene.AmbBio] = (0.9, 1), [Gene.BulkShare] = (0, 0), [Gene.Rumour] = (0, 0), [Gene.Trick] = (0, 0),
        },
        // Schlitzohr. Im Dorf zu sehen: hohe Preise, ersteigert Lagen weit über Wert, pflanzt, was gerade in Mode ist, lädt nie zum Fest und
        // spart sich lange den Kellermeister. Dahinter Kredit, Gerüchte, und manchmal dreht er selbst am Wein.
        [AiProfileId.Schlitzohr] = new()
        {
            [Gene.Protection] = (1.2, 1.8), [Gene.GrapeTrend] = (8, 15), [Gene.GrapeVariety] = (0, 3), [Gene.PlantLoan] = (0.5, 1), [Gene.LandLoan] = (0.5, 1), [Gene.AuctionPremium] = (1.3, 2), [Gene.MaxHectares] = (13, 15.5), [Gene.RepayCushion] = (60_000, 200_000),
            [Gene.Price] = (0.2, 0.2), [Gene.PriceFame] = (0, 0), [Gene.PriceStock] = (0, 0), [Gene.Shop] = (0, 40_000), [Gene.Messe] = (100_000, 300_000), [Gene.Hoffest] = (Never, Never), [Gene.Strauss] = (Never, Never), [Gene.MasterYear] = (4, 8), [Gene.Insurance] = (0, 0.3), [Gene.Rumour] = (0.8, 1), [Gene.Trick] = (0, 1), [Gene.AmbSauber] = (0, 0),
        },
    };

    /// <summary>
    /// Der Meister darf vom Muster abweichen, wo es viel Zeit kostet und von außen kaum zu sehen ist. Null = keine Grenze.
    /// </summary>
    static readonly Dictionary<AiProfileId, Dictionary<Gene, (double Min, double Max)?>> MasterFreedom = new()
    {
        // Preise dürfen mit Ruf und Lager wandern, aber nur in der Spanne, die im Dorf gleich heißt (PriceHold). Lebensziele wählt jeder frei.
        [AiProfileId.Tradition] = new() { [Gene.Messe] = (0, 30_000), [Gene.GrapePotential] = (0.4, 3), [Gene.Price] = (-0.04, 0.09), [Gene.PriceFame] = null, [Gene.PriceStock] = null, [Gene.AmbSorten] = null, [Gene.AmbSauber] = null, [Gene.BulkShare] = null },
        // Bio tilgt früh – aber nicht so früh, dass für Reben und Keller nichts bleibt
        [AiProfileId.Bio] = new() { [Gene.GrapeSweet] = null, [Gene.GrapeSuit] = null, [Gene.RepayCushion] = null, [Gene.PlantReserve] = null, [Gene.PlantMaxYoung] = null, [Gene.PlantLoan] = null, [Gene.Price] = (0.1, 0.19), [Gene.PriceFame] = null, [Gene.PriceStock] = null, [Gene.AmbBio] = null, [Gene.BulkShare] = null, [Gene.Shop] = (0, 120_000), [Gene.AuctionSmall] = (0, 0.3), [Gene.LandLoan] = null, [Gene.Hoffest] = (0, 50_000), [Gene.Strauss] = (0, 50_000) },
        [AiProfileId.Schlitzohr] = new() { [Gene.MasterYear] = (1, 8), [Gene.GrapeTrend] = (4, 15), [Gene.MaxHectares] = (13, 22), [Gene.Insurance] = null, [Gene.AmbSauber] = null, [Gene.Shop] = (0, 120_000), [Gene.AuctionPremium] = (1.1, 2), [Gene.RepayCushion] = null },
        [AiProfileId.Genossenschaft] = new() { [Gene.Price] = (-0.2, -0.05), [Gene.PriceFame] = null, [Gene.AmbGross] = null, [Gene.AuctionPremium] = (0.8, 1.4), [Gene.ExportStock] = null, [Gene.KeepMonths] = null, [Gene.PlantReserve] = null, [Gene.PlantLoan] = null, [Gene.PlantMaxYoung] = null, [Gene.GrapeYield] = (0.02, 0.1), [Gene.GrapePotential] = null, [Gene.GrapeSuit] = null, [Gene.GrapeSweet] = null },
    };

    static readonly Dictionary<AiLevel, Dictionary<Gene, (double Min, double Max)>> Skill = new()
    {
        [AiLevel.Anfaenger] = new()
        {
            [Gene.LastTurn] = (2, 3), [Gene.HarvestOechsle] = (70, 84), [Gene.HarvestOechsleLate] = (70, 84), [Gene.IceShare] = (0, 0),
            [Gene.SektHl] = (0, 0), [Gene.BarriqueHl] = (0, 0), [Gene.ShowLots] = (1, 1), [Gene.PlantLoan] = (0, 0.5), [Gene.LandLoan] = (0, 0.5), [Gene.MasterYear] = (3, 8),
            [Gene.OrderReach] = (0, 0.7), [Gene.Endgame] = (0, 0), [Gene.DonateCushion] = (400_000, 800_000), [Gene.CreditGuard] = (0.05, 0.6), [Gene.AllIn] = (0, 0),
        },
        [AiLevel.Fortgeschritten] = new()
        {
            [Gene.LastTurn] = (3, 4), [Gene.HarvestOechsle] = (76, 92), [Gene.HarvestOechsleLate] = (76, 92), [Gene.IceShare] = (0, 0.2),
            [Gene.SektHl] = (0, 8), [Gene.ShowLots] = (1, 2), [Gene.PlantLoan] = (0, 0.6), [Gene.MasterYear] = (3, 8), [Gene.Endgame] = (0, 5), [Gene.DonateCushion] = (300_000, 800_000), [Gene.CreditGuard] = (0.05, 0.6), [Gene.AllIn] = (0, 0),
        },
        [AiLevel.Koenner] = new() { [Gene.LastTurn] = (3, 5), [Gene.ShowLots] = (2, 3), [Gene.Endgame] = (0, 15), [Gene.DonateCushion] = (150_000, 800_000), [Gene.CreditGuard] = (0.05, 0.6), [Gene.AllIn] = (0, 0) },
        [AiLevel.Meister] = new() { [Gene.CreditGuard] = (0.05, 0.6), [Gene.AllIn] = (1, 1), [Gene.PriceHold] = (1, 1) },
    };

    /// <summary>Zulässige Werte für diesen Gegner. Wo Charakter und Können sich widersprechen, gilt das Können.</summary>
    public static Dictionary<Gene, (double Min, double Max)> Limits(AiProfileId style, AiLevel level)
    {
        var result = new Dictionary<Gene, (double Min, double Max)>(StyleLimits[style]);
        if (level == AiLevel.Meister && MasterFreedom.TryGetValue(style, out var freedom))
        {
            foreach (var (gene, limit) in freedom)
            {
                if (limit is { } wider) result[gene] = wider;
                else result.Remove(gene);
            }
        }
        foreach (var (gene, limit) in Skill[level])
        {
            if (!result.TryGetValue(gene, out var own)) { result[gene] = limit; continue; }
            var (min, max) = (Math.Max(own.Min, limit.Min), Math.Min(own.Max, limit.Max));
            result[gene] = min <= max ? (min, max) : limit;
        }
        return result;
    }

    /// <summary>Musterwerte: So sähe der Charakter in Reinform aus. Beim Lernen zieht es ihn dorthin, soweit die Stärke reicht.</summary>
    static readonly Dictionary<AiProfileId, Dictionary<Gene, double>> Pure = new()
    {
        [AiProfileId.Tradition] = new() { [Gene.MaxHectares] = 10, [Gene.Messe] = 0, [Gene.BarriqueHl] = 150, [Gene.BarriqueMin] = 50, [Gene.MasterBarrique] = 12, [Gene.GrapePotential] = 3, [Gene.GrapeVariety] = -2, [Gene.GrapeTrend] = 0 },
        [AiProfileId.Genossenschaft] = new() { [Gene.Price] = -0.15, [Gene.KeepMonths] = 2, [Gene.MaxHectares] = 60, [Gene.AuctionPremium] = 1.2, [Gene.GrapeYield] = 0.1, [Gene.GrapeSuit] = 0.5, [Gene.OrderReach] = 0.9 },
        [AiProfileId.Bio] = new() { [Gene.GrapeVariety] = 5, [Gene.Hoffest] = 0, [Gene.Strauss] = 0, [Gene.BioLabel] = 2_000, [Gene.LandLoan] = 0 },
        [AiProfileId.Schlitzohr] = new() { [Gene.Price] = 0.2, [Gene.AuctionPremium] = 1.7, [Gene.RepayCushion] = 150_000, [Gene.MaxHectares] = 15, [Gene.GrapeTrend] = 15 },
    };

    /// <summary>Musterwerte innerhalb der Grenzen dieser Stufe</summary>
    public static Dictionary<Gene, double> Ideal(AiProfileId style, AiLevel level)
    {
        var limits = Limits(style, level);
        return Pure[style].ToDictionary(p => p.Key, p => limits.TryGetValue(p.Key, out var l) ? Math.Clamp(p.Value, l.Min, l.Max) : p.Value);
    }

    /// <summary>Nur die Grenzen des Könnens, ohne Charakter</summary>
    public static Dictionary<Gene, (double Min, double Max)> LevelLimits(AiLevel level) => new(Skill[level]);

    public static Strategy StrategyFor(AiProfileId style, AiLevel level) => StrategyData.Learned.TryGetValue((style, level), out var values) ? values : new Strategy();
}
