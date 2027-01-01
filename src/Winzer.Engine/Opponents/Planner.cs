using Winzer.Engine.Data;

namespace Winzer.Engine.Opponents;

/// <summary>Ein Plan: die gewohnte Spielweise mit einigen geänderten Stellschrauben bis zum Jahresende</summary>
public sealed record Plan(string Id, string Thought, params (Gene Gene, double Value)[] Changes)
{
    /// <summary>Gewünschtes Jahresziel, falls gerade eines zur Wahl steht</summary>
    public string? Goal { get; init; }

    public Strategy Apply(Strategy strategy)
    {
        if (Changes.Length == 0) return strategy;
        var copy = strategy.Clone();
        foreach (var (gene, value) in Changes) copy[gene] = InCharacter(strategy, gene, value);
        return copy;
    }

    /// <summary>
    /// Ein Plan ändert nicht den Charakter: Was der Gegner nie tut (Hoffest, Messe, Straußwirtschaft), lässt er auch im Plan,
    /// und seine Preise bleiben klein, üblich, etwas höher oder hoch.
    /// </summary>
    static double InCharacter(Strategy usual, Gene gene, double value) => gene switch
    {
        Gene.Hoffest or Gene.Messe or Gene.Strauss when usual[gene] >= 1e9 => usual[gene],
        Gene.Price => usual.HoldPrice(value),
        _ => value,
    };
}

/// <param name="Rollouts">Gedachte Partien je Plan in der letzten Runde</param>
/// <param name="Horizon">Wie viele Züge weit vorausgedacht wird</param>
/// <param name="Threads">Auf so viele Kerne verteilt er die Durchläufe; am Ergebnis ändert das nichts</param>
public sealed record PlannerOptions(int Rollouts = 32, int Horizon = 28, int Threads = 1);

/// <summary>
/// Vorausplanung: Der Gegner spielt mehrere Pläne auf seiner eigenen Sicht mehrfach durch – jedes Mal mit anderem Wetter und
/// anderen Zufällen aus eigenem Würfel – und nimmt den Plan, mit dem er im Mittel am frühesten am Ziel ist.
/// </summary>
public static class Planner
{
    /// <summary>Kosten einer Pleite in Jahren</summary>
    const double Ruin = 12;

    public static Plan Choose(Perception view, Strategy strategy, PlannerOptions options)
    {
        var plans = Plans(view.Table, strategy);
        if (plans.Count <= 1 || options.Rollouts <= 0) return plans[0];
        var alive = Enumerable.Range(0, plans.Count).ToList();
        var sums = new double[plans.Count];
        var squares = new double[plans.Count]; // Quadrate der Differenz zur gewohnten Spielweise
        var strategies = plans.Select(p => p.Apply(strategy)).ToArray();
        var done = 0;
        // Erst wenige Durchläufe für alle, dann mehr für die besten
        foreach (var rounds in new[] { options.Rollouts / 4, options.Rollouts / 4, options.Rollouts / 2 })
        {
            var count = Math.Max(1, rounds);
            var first = done;
            var width = alive.Count;
            var chosen = alive;
            var costs = new double[count * width];
            void Think(int job)
            {
                var k = chosen[job % width];
                var seed = unchecked(view.Table.Rng.State * 31 + (first + job / width) * 7_368_787);
                costs[job] = Rollout(view, strategies[k], strategy, plans[k].Goal, seed, options.Horizon);
            }
            if (options.Threads > 1) Parallel.For(0, costs.Length, new ParallelOptions { MaxDegreeOfParallelism = options.Threads }, Think);
            else for (var job = 0; job < costs.Length; job++) Think(job);
            // Zusammengezählt wird immer in derselben Reihenfolge – sonst hinge die Entscheidung am Rechner
            for (var r = 0; r < count; r++, done++)
            {
                var usual = costs[r * width]; // Das Gewohnte steht immer vorn
                for (var i = 0; i < width; i++)
                {
                    var k = chosen[i];
                    var cost = costs[r * width + i];
                    sums[k] += cost;
                    squares[k] += (cost - usual) * (cost - usual);
                }
            }
            if (alive.Count <= 3) continue;
            var keep = Math.Max(3, alive.Count / 2);
            alive = [.. alive.OrderBy(k => k == 0 ? double.MinValue : sums[k]).Take(keep)];
        }
        var best = 0;
        foreach (var k in alive)
        {
            if (k == 0) continue;
            var gain = (sums[0] - sums[k]) / done;
            var error = Math.Sqrt(Math.Max(1e-9, squares[k] / done - gain * gain) / done);
            // Vom Gewohnten weicht er nur ab, wenn der Vorteil mehr ist als Glück im Gedankenspiel
            if (gain > error && sums[k] < sums[best]) best = k;
        }
        return plans[best];
    }

    /// <summary>Spielt das eigene Gut in Gedanken weiter; Ergebnis: Jahre bis zum Ziel</summary>
    public static double Rollout(Perception view, Strategy now, Strategy later, string? goal, int seed, int horizon)
    {
        var table = view.Table.Clone();
        table.Rng = new Rng { State = seed };
        GuessBidders(table, view.Rivals);
        var start = Clock(table);
        var year = table.Year;
        // Abgerechnet wird immer im Januar: Dann sind Keller und Prämierungen vergleichbar
        for (var turn = 0; turn < horizon || table.Month != 1; turn++)
        {
            new Brain(table, table.Year == year ? now : later, view.Rivals, null, turn == 0 ? goal : null).Play();
            if (!string.IsNullOrEmpty(table.WinnerId)) return Clock(table) - start;
            Game.ApplyInPlace(table, new GameAction.EndTurn());
            if (!string.IsNullOrEmpty(table.WinnerId)) return Clock(table) - start;
            if (table.Finished) return Clock(table) - start + Ruin;
        }
        return Clock(table) - start + Remaining(table);
    }

    // ---- Restzeit ----

    public const int FeatureCount = 16;

    /// <summary>Kennzahlen eines Guts zu Jahresbeginn, aus denen sich die Restzeit schätzen lässt</summary>
    public static void Features(GameState s, Span<double> f)
    {
        var me = s.Players[0];
        Span<double> regional = stackalloc double[3], bund = stackalloc double[3], later = stackalloc double[3];
        regional.Clear(); bund.Clear(); later.Clear();
        var registration = 0.0;
        var bottles = 0.0;
        foreach (var lot in me.Bottles)
        {
            var score = Market.CompetitionBaseScore(lot);
            if (!lot.Registered && !me.ScoredWines.Contains(RulesV2.WineKey(lot))) registration += Market.RegistrationPoints(lot);
            if (lot.MonthsUntilReady <= 5 && !me.ScoredWines.Contains(RulesV2.AwardKey(CompetitionId.Regional, lot))) Push(regional, Prize(CompetitionId.Regional, score));
            if (lot.MonthsUntilReady <= 10 && !me.ScoredWines.Contains(RulesV2.AwardKey(CompetitionId.Bund, lot))) Push(bund, Prize(CompetitionId.Bund, score));
            bottles += lot.Bottles;
        }
        foreach (var batch in me.Cellar)
        {
            var info = Quality.QualityInfo(batch.Level);
            var score = batch.Quality + info.CompetitionBonus;
            registration += info.ApPoints;
            Push(regional, batch.MonthsUntilReady <= 5 ? Prize(CompetitionId.Regional, score) : 0);
            Push(bund, Prize(CompetitionId.Bund, score));
        }
        double bearing = 0, young = 0;
        foreach (var plot in me.Plots)
        {
            if (plot.Grape is not { } grape) continue;
            var age = Rules.PlotAgeFactor(plot, s.Year);
            if (age == 0) { young += plot.Hectares; continue; }
            bearing += plot.Hectares;
            // Was die nächste Lese hier an Gold verspricht
            var score = 27 + Grapes.All[grape].QualityPotential * 4 + Regions.All[me.RegionId].Suitability[grape] * 6 + plot.Site * Economy.SiteQualityBonus +
                Regions.All[me.RegionId].Character.Slope * Economy.SlopeQuality + 12 + 4 + (me.CellarMaster?.Talent + 2 ?? 0);
            Push(later, Prize(CompetitionId.Bund, score));
        }
        var missing = (s.TargetPoints - me.Points) / 100;
        var soon = (regional[0] + regional[1] + regional[2] + bund[0] + bund[1] + bund[2] + registration) / 100;
        var next = (later[0] + later[1] + later[2]) * 1.33 / 100;
        var wealth = (me.Money - me.Loan + bottles * 4 + Rules.UsedTankHl(me) * 500) / 100_000;
        f[0] = 1;
        f[1] = missing;
        f[2] = soon;
        f[3] = next;
        f[4] = Math.Clamp(wealth, -2, 6);
        f[5] = me.Reputation / 100;
        f[6] = bearing / 10;
        f[7] = young / 10;
        f[8] = Math.Max(0, missing - soon - 0.4);
        f[9] = Math.Max(0, missing - soon - next - 1.2);
        f[10] = me.BioLabel is { } label ? Array.IndexOf(BioData.BioOrder, label) + 1 : 0;
        f[11] = me.AmbitionsDone.Count;
        f[12] = me.CellarMaster is null ? 0 : 1;
        f[13] = Math.Min(0, wealth + 0.5);
        f[14] = me.SektYears / 4.0;
        f[15] = f[5] * Math.Max(0, missing - 1);
    }

    static void Push(Span<double> best, double value)
    {
        for (var i = 0; i < best.Length; i++) if (value > best[i]) (best[i], value) = (value, best[i]);
    }

    /// <summary>Erwartete Punkte bei einer Prämierung; die drei Juroren streuen im Mittel um knapp zwei Punkte.</summary>
    static double Prize(CompetitionId id, double score)
    {
        var show = Economy.Competitions[id];
        double Over(Medal medal) => Math.Clamp((score - show.Thresholds[medal]) / 6 + 0.5, 0, 1);
        var (gold, silver, bronze) = (Over(Medal.Gold), Over(Medal.Silber), Over(Medal.Bronze));
        return gold * show.Points[Medal.Gold] + (silver - gold) * show.Points[Medal.Silber] + (bronze - silver) * show.Points[Medal.Bronze];
    }

    /// <summary>Gewichte zu <see cref="Features"/>, aus Selbstspielpartien angepasst (kleinste Quadrate)</summary>
    static readonly double[] Weights = [2.1466, 0.2342, -0.3936, -0.164, -0.0337, -0.648, 0.0709, -0.2327, -0.0588, 0.2129, -0.0165, 0.0204, -0.0384, -1.236, -0.1338, 0.0105];

    /// <summary>Schätzung der Restzeit in Jahren nach dem Ende des Gedankenspiels</summary>
    static double Remaining(GameState table)
    {
        Span<double> f = stackalloc double[FeatureCount];
        Features(table, f);
        var years = 0.0;
        for (var i = 0; i < FeatureCount; i++) years += Weights[i] * f[i];
        return Math.Max(0.3, years);
    }

    static double Clock(GameState s) => s.Year - 1 + (s.Month - 1 + (s.HalfMonth == 2 ? 0.5 : 0)) / 12.0;

    /// <summary>Wer mitbietet, ist verdeckt – im Gedankenspiel wird es geraten: Investoren und Nachbarn im selben Gebiet</summary>
    static void GuessBidders(GameState table, IReadOnlyList<RivalInfo> rivals)
    {
        if (table.Auction is not { } auction) return;
        foreach (var lot in auction.Lots)
        {
            if (lot.Status != LotStatus.Pending) continue;
            if (Rng.NextFloat(table.Rng) < Economy.AuctionInvestorChance)
                lot.Limits[Auction.Investor] = Js.Round(lot.Estimate * Rng.NextRange(table.Rng, Economy.AuctionInvestorRange.Min, Economy.AuctionInvestorRange.Max));
            foreach (var r in rivals)
            {
                // Der stärkste Mitbieter steht stellvertretend beim Investor
                if (r.Bankrupt || r.RegionId != lot.RegionId || Rng.NextFloat(table.Rng) > 0.4) continue;
                lot.Limits[Auction.Investor] = Math.Max(lot.Limits.GetValueOrDefault(Auction.Investor), Js.Round(lot.Estimate * Rng.NextRange(table.Rng, 0.9, 1.3)));
            }
        }
    }

    /// <summary>Was der gewohnte Zug gerade bedeutet – für die Anzeige der Gedanken</summary>
    static string Usual(GameState s)
    {
        var me = s.Players[0];
        var missing = s.TargetPoints - me.Points;
        if (s.TargetPoints > 0 && missing <= 60) return $"Noch {Util.FormatNumber(missing)} Punkte – jetzt nichts mehr riskieren.";
        if (me.Money < 0) return "Erst muss das Konto wieder ins Plus.";
        if (Brain.HarvestTurn(s) >= 1) return "Die Lese läuft nach Plan.";
        return s.Month switch
        {
            1 or 2 => "Der Winter ist zum Rechnen da.",
            3 or 4 => "Abfüllen, prüfen lassen, Weinberge richten.",
            5 or 6 when me.Bottles.Count > 0 => "Die besten Flaschen bleiben für die Weinprämierung.",
            7 or 8 => "Der Hofladen läuft, die Trauben reifen.",
            _ when me.Loan > 100_000 => "Nach und nach den Kredit tilgen.",
            _ => "Alles läuft, wie es soll.",
        };
    }

    /// <summary>Was in dieser Lage überhaupt zur Wahl steht. Der erste Plan ist immer die gewohnte Spielweise.</summary>
    public static List<Plan> Plans(GameState s, Strategy g)
    {
        var me = s.Players[0];
        var plans = new List<Plan> { new("gewohnt", Usual(s)) };
        var turn = Brain.HarvestTurn(s);
        var hanging = me.Plots.Where(p => p.Grape is not null && !p.HarvestedThisYear && Rules.PlotAgeFactor(p, s.Year) > 0 && !p.IceWineGamble).ToList();
        if (turn >= 1 && hanging.Count > 0)
        {
            plans.Add(new("alles-lesen", "Jetzt lesen – besser wird es nicht.", (Gene.LastTurn, turn)));
            if (turn < 7) plans.Add(new("warten", "Noch hängen lassen.", (Gene.LastTurn, turn + 1), (Gene.HarvestOechsle, 170), (Gene.HarvestOechsleLate, 170)));
            if (turn < 6) plans.Add(new("november", "Bis Ende November hängen lassen.", (Gene.LastTurn, 6), (Gene.HarvestOechsle, 170), (Gene.HarvestOechsleLate, 170)));
            if (hanging.Count > 1)
            {
                var middle = hanging.Average(p => p.Oechsle);
                plans.Add(new("reifste-zuerst", "Die reifsten Lagen zuerst, der Rest wartet.", (Gene.LastTurn, Math.Max(turn + 1, g[Gene.LastTurn])), (Gene.HarvestOechsle, middle), (Gene.HarvestOechsleLate, middle)));
            }
            if (turn == 6) plans.Add(new("eiswein", "Ein Teil bleibt für Eiswein hängen.", (Gene.IceShare, 0.5), (Gene.IceMinChance, 0)));
        }
        if (Rules.PlantMonths.Contains(s.Month) && me.Plots.Any(p => p.Grape is null))
        {
            plans.Add(new("pflanzen", "Brachen bepflanzen, auch auf Kredit.", (Gene.PlantReserve, 5_000), (Gene.PlantLoan, 0.95), (Gene.PlantMaxYoung, 12)));
        }
        if (s.Auction?.Phase == AuctionPhase.Announced && s.Auction.Lots.Any(l => l.RegionId == me.RegionId))
        {
            plans.Add(new("kein-gebot", "Bei dieser Versteigerung nicht mitbieten.", (Gene.AuctionPremium, 0)));
            plans.Add(new("bieten", "Zum Schätzwert mitbieten.", (Gene.AuctionPremium, 1.05), (Gene.LandLoan, 0.8), (Gene.MaxHectares, 60)));
            plans.Add(new("hoch-bieten", "Diese Lage muss es sein.", (Gene.AuctionPremium, 1.4), (Gene.LandLoan, 0.95), (Gene.MaxHectares, 60)));
        }
        if (s.CellarMasterCandidates.Count > 0 && (s.Month == 1 || me.CellarMaster is null))
        {
            plans.Add(new("kellermeister", "Einen Kellermeister einstellen.", (Gene.MasterYear, 1), (Gene.MasterMonth, 1), (Gene.Reserve, 0), (Gene.MasterSwitch, 0)));
            plans.Add(new("ohne-kellermeister", "Mit dem Kellermeister noch warten.", (Gene.MasterYear, 99)));
        }
        if (me.Bottles.Count > 0)
        {
            plans.Add(new("raeumen", "Das Lager räumen – Geld ist wichtiger.", (Gene.KeepMonths, 3)));
            plans.Add(new("lagern", "Flaschen für den Hofladen zurückhalten.", (Gene.KeepMonths, Math.Max(24, g[Gene.KeepMonths] * 1.7))));
            plans.Add(new("teurer", "Höhere Preise ab Hof.", (Gene.Price, Math.Min(0.4, g[Gene.Price] + 0.12))));
            plans.Add(new("billiger", "Niedrigere Preise, mehr Kundschaft.", (Gene.Price, Math.Max(-0.2, g[Gene.Price] - 0.12))));
        }
        if (s.Month is 3 or 5 or 6 && me.Money > 15_000)
        {
            plans.Add(new("werben", "Bekannter werden: Messe, Hoffest, Straußwirtschaft.", (Gene.Messe, 0), (Gene.Hoffest, 0), (Gene.Strauss, 0), (Gene.Social, 0)));
            plans.Add(new("sparen", "Kein Geld für Werbung.", (Gene.Messe, 1e9), (Gene.Hoffest, 1e9), (Gene.Strauss, 1e9), (Gene.Social, 1e9)));
        }
        if (me.Money > 100_000)
        {
            plans.Add(new("bauen", "Das Gut ausbauen.", (Gene.Schaenke, 20_000), (Gene.Schatzkammer, 20_000), (Gene.Vinothek, 20_000)));
        }
        foreach (var id in me.Goal is null ? me.GoalOffers : []) plans.Add(new("ziel-" + id, $"Jahresziel: {RulesV2.Goal(id)!.Title}.") { Goal = id });
        return plans;
    }
}
