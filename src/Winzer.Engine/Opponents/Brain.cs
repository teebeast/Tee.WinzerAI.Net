using Winzer.Engine.Data;

namespace Winzer.Engine.Opponents;

/// <summary>
/// Spielt einen Zug nach einer <see cref="Strategy"/> – ohne den Zug zu beenden. Arbeitet auf dem Spieltisch einer
/// <see cref="Perception"/>, sieht also nichts Verdecktes, und nutzt nur reguläre Aktionen.
/// </summary>
public sealed class Brain(GameState table, Strategy strategy, IReadOnlyList<RivalInfo> rivals, List<GameAction>? record = null, string? goal = null)
{
    /// <summary>Menge, die für eine Prämierung reicht: die kleinste prüfbare Abfüllung</summary>
    const double ShowHectoliters = 5;

    readonly GameState s = table;
    Player Me => s.Players[0];
    double G(Gene gene) => strategy[gene];

    bool Act(GameAction action)
    {
        if (Game.ApplyInPlace(s, action) is not null) return false;
        record?.Add(action);
        return true;
    }

    bool Over => !string.IsNullOrEmpty(s.WinnerId) || s.Finished;

    /// <summary>Zug im Erntejahr: 0 = August, 1/2 = September, 3/4 = Oktober, 5/6 = November, 7 = Dezember</summary>
    public static int HarvestTurn(GameState state) => state.Month switch
    {
        < 8 => -1,
        8 => 0,
        12 => 7,
        var month => (month - 9) * 2 + Math.Max(1, state.HalfMonth),
    };

    public void Play()
    {
        ChooseAims();
        if (Me.Money < 0) Borrow(-Me.Money, 1);
        SetProtection();
        SetPrice();
        Harvest();
        if (Over) return;
        Trick();
        Cellar();
        if (Over) return;
        Shows();
        Orders();
        if (Over) return;
        Export();
        Wholesale();
        AllIn();
        if (Over) return;
        if (Me.Money < 0) RaiseCash(-Me.Money, true);
        KeepLiquid();
        BioLabel();
        Weather();
        Plant();
        Bid();
        Master();
        Invest();
        Finish();
        if (Over) return;
        Repay();
        Rumour();
    }

    // ---- Ziele ----

    static readonly (string Id, Gene Gene)[] AmbitionGenes =
    [
        ("sortenkoenig", Gene.AmbSorten), ("grossgrund", Gene.AmbGross), ("biovorreiter", Gene.AmbBio),
        ("exportmeister", Gene.AmbExport), ("sektbaron", Gene.AmbSekt), ("saubermann", Gene.AmbSauber),
    ];

    void ChooseAims()
    {
        if (Me.Ambitions.Count < RulesV2.AmbitionCount && RulesV2.AmbitionsOpen(s))
        {
            foreach (var (id, _) in AmbitionGenes.OrderByDescending(a => G(a.Gene)))
            {
                if (Me.Ambitions.Count >= RulesV2.AmbitionCount) break;
                if (!Me.Ambitions.Contains(id)) Act(new GameAction.ChooseAmbition(id));
            }
        }
        if (goal is not null) Act(new GameAction.ChooseGoal(goal));
        if (Me.Goal is null && Me.GoalOffers.Count > 0)
            Act(new GameAction.ChooseGoal(Me.GoalOffers.OrderByDescending(id => GoalRating.Points(Me, RulesV2.Goal(id)!) * GoalChance(id)).First()));
    }

    /// <summary>Aussicht, ein Jahresziel zu schaffen – geschätzt aus Keller, Kasse und Reben</summary>
    double GoalChance(string id)
    {
        switch (id)
        {
            case "medaillen":
            {
                var medals = 0;
                foreach (var batch in Me.Cellar) medals += Medals(ShowScore(batch));
                foreach (var lot in Me.Bottles) if (lot.Sparkling || lot.Awards.Count == 0) medals += Medals(Market.CompetitionBaseScore(lot));
                return medals switch { 0 => 0.05, 1 => 0.3, 2 => 0.75, _ => 0.95 };
            }
            case "absatz":
                return Me.Bottles.Sum(l => l.Bottles) + Me.Cellar.Sum(b => b.Hectoliters) * Economy.BottlesPerHl > 2_500 + 500 * Market.PlantedHectares(Me) ? 0.95 : 0.2;
            case "schulden": return Me.Money + WineValue() > Me.Loan * 0.6 ? 0.9 : 0.3;
            case "bekanntheit": return s.Year == 1 ? 0.2 : Me.Reputation < 45 ? 0.75 : 0.4;
            case "flaeche": return Me.Plots.Any(p => p.Grape is null) && Me.Money + Market.AvailableCredit(Me) > 120_000 ? 0.95 : 0.2;
            case "praedikat": return Me.Plots.Where(CanHarvest).Select(p => Vineyard.AutumnOechsle(s, Me, p) >= 88 ? 0.15 : 0.04).DefaultIfEmpty(0).Max();
            case "vermoegen": return s.Year >= 2 ? 0.8 : 0.1;
            case "auftraege": return Me.Reputation >= 30 ? 0.7 : 0.5;
            default: return 0.4;
        }
    }

    static int Medals(double score) => (score >= Bronze(CompetitionId.Regional) + 1 ? 1 : 0) + (score >= Bronze(CompetitionId.Bund) + 1 ? 1 : 0);

    /// <summary>Erlös, wenn alle geprüften Flaschen auf einmal in den Großhandel gingen</summary>
    double WineValue()
    {
        var sum = 0.0;
        foreach (var l in Me.Bottles) if (l.Registered && !Me.CompetitionEntries.Contains(l.Id)) sum += l.Bottles * Market.WholesalePrice(l, Me, s);
        return sum * 0.85;
    }

    // ---- Geld ----

    bool Borrow(double missing, double share)
    {
        if (missing <= 0) return true;
        var room = Math.Min(Market.AvailableCredit(Me), Math.Floor(Market.CreditLimit(Me) * share) - Me.Loan);
        var amount = Math.Min(Math.Floor(room), Math.Ceiling(missing / 1000) * 1000);
        if (amount > 0) Act(new GameAction.Borrow(amount));
        return amount >= missing;
    }

    /// <summary>Sorgt dafür, dass nach der Ausgabe noch <paramref name="reserve"/> übrig ist, notfalls mit Kredit.</summary>
    bool Afford(double cost, double reserve, double loanShare)
    {
        var missing = cost + reserve - Me.Money;
        if (missing <= 0) return true;
        var room = Math.Min(Market.AvailableCredit(Me), Math.Floor(Market.CreditLimit(Me) * loanShare) - Me.Loan);
        if (room < missing) return false;
        return Borrow(missing, loanShare);
    }

    /// <summary>Ausgabe aus eigenem Geld: nur, wenn danach das Polster bleibt</summary>
    bool Spare(double cost, double cushion) => Me.Money - cost >= cushion;

    void Repay()
    {
        var spare = Me.Money - G(Gene.Reserve) - G(Gene.RepayCushion);
        if (Me.Loan > 0 && spare >= 5_000) Act(new GameAction.Repay(Math.Min(Me.Loan, Math.Floor(spare / 1000) * 1000)));
    }

    /// <summary>Der Kredit ist fast ausgereizt: keine neuen Verpflichtungen</summary>
    bool tight;

    /// <summary>Wird der Kredit knapp, kommen rechtzeitig Flaschen in den Großhandel – nicht erst, wenn das Konto leer ist.</summary>
    void KeepLiquid()
    {
        var guard = Market.CreditLimit(Me) * G(Gene.CreditGuard);
        if (Market.AvailableCredit(Me) >= guard) return;
        tight = true;
        var monthly = Market.MonthlyCosts(Me, s.Month).Total;
        // Reicht das Geld, bis der nächste Wein in die Flasche kommt, wird nichts verschleudert
        if (!Me.Bottles.Any(l => l.Registered) && Me.Money + Market.AvailableCredit(Me) >= (MonthsToWine() + 1) * monthly + 6_000) return;
        var due = 2 * monthly + 1_000;
        if (Me.Money < due) RaiseCash(due - Me.Money, true);
        if (Me.CellarMaster is not null && Me.Money < due && Market.AvailableCredit(Me) < due) Act(new GameAction.FireCellarMaster());
        SellLand();
    }

    /// <summary>Letzter Ausweg vor der Pleite: Land verkaufen – erst Brachen, dann die schwächste Lage. Eine tragende Parzelle bleibt.</summary>
    void SellLand()
    {
        while (Me.Plots.Count > 1)
        {
            if (Me.Money + Market.AvailableCredit(Me) >= Market.MonthlyCosts(Me, s.Month).Total + 1_000) return;
            var plot = Me.Plots.Where(p => !p.ForAuction).OrderBy(p => p.Grape is null ? 0 : Rules.PlotAgeFactor(p, s.Year) == 0 ? 1 : 2)
                .ThenBy(p => p.Grape is { } g ? GrapeScore(g) : p.Site).FirstOrDefault(p => p.Grape is null || Me.Plots.Any(q => q != p && Rules.PlotAgeFactor(q, s.Year) > 0));
            if (plot is null || !Act(new GameAction.SellPlot(plot.Id))) return;
        }
    }

    /// <summary>Notverkäufe: Einfaches zuerst, Schaustücke zuletzt. In der Not (<paramref name="land"/>) geht eine Brache eher weg als Wein, der abgefüllt das Dreifache bringt.</summary>
    void RaiseCash(double amount, bool land = false)
    {
        var target = Me.Money + amount;
        foreach (var lot in Me.Bottles.Where(l => l.Registered && !Me.CompetitionEntries.Contains(l.Id)).OrderBy(l => l.Quality).ToList())
        {
            var gap = target - Me.Money;
            if (gap <= 0) return;
            var count = Math.Min(lot.Bottles, Math.Max(RulesV2.MinWholesaleBottles, Math.Ceiling(gap / Math.Max(0.01, Market.WholesalePrice(lot, Me, s)))));
            Act(new GameAction.SellWholesale(lot.Id, Math.Floor(count)));
        }
        if (land)
        {
            foreach (var plot in Me.Plots.Where(p => !p.ForAuction && Rules.PlotAgeFactor(p, s.Year) == 0).OrderBy(p => p.Grape is null ? 0 : 1).ThenBy(p => p.Site).ToList())
            {
                if (Me.Money >= target) return;
                Act(new GameAction.SellPlot(plot.Id));
            }
        }
        foreach (var batch in Me.Cellar.OrderBy(b => Market.BulkPricePerHl(b, s, Me)).ToList())
        {
            var gap = target - Me.Money;
            if (gap <= 0) return;
            var hl = Math.Min(batch.Hectoliters, Math.Max(1, Math.Ceiling(gap / Math.Max(1, Market.BulkPricePerHl(batch, s, Me)))));
            Act(new GameAction.SellBulk(batch.Id, hl));
        }
    }

    // ---- Weinberg ----

    void SetProtection()
    {
        var wanted = G(Gene.Protection) switch { < 1 => ProtectionStrategy.None, < 2 => ProtectionStrategy.Conventional, _ => ProtectionStrategy.Bio };
        if (Me.Protection != wanted) Act(new GameAction.SetProtection(wanted));
    }

    bool CanHarvest(Plot plot) => plot.Grape is not null && !plot.HarvestedThisYear && Rules.PlotAgeFactor(plot, s.Year) > 0;

    void Harvest()
    {
        var turn = HarvestTurn(s);
        if (turn < 0) return;
        var hanging = Me.Plots.Where(CanHarvest).ToList();
        if (hanging.Count == 0) return;
        var last = (int)Math.Floor(G(Gene.LastTurn) + 0.5);

        // Eiswein: ein kleiner Teil bleibt hängen, wenn die Aussicht auf Frost stimmt
        if (turn == 6 && Vineyard.IceWineChance(s, Me.RegionId) >= G(Gene.IceMinChance))
        {
            var bearing = Me.Plots.Where(p => p.Grape is not null && Rules.PlotAgeFactor(p, s.Year) > 0).Sum(p => p.Hectares);
            var room = bearing * G(Gene.IceShare) - hanging.Where(p => p.IceWineGamble).Sum(p => p.Hectares);
            foreach (var plot in hanging.Where(p => !p.IceWineGamble && p.Oechsle >= Economy.IceWineMinOechsle).OrderBy(p => p.Hectares))
            {
                if (plot.Hectares > room || !Act(new GameAction.GambleIceWine(plot.Id, true))) continue;
                room -= plot.Hectares;
            }
        }

        var threshold = turn >= 5 ? G(Gene.HarvestOechsleLate) : G(Gene.HarvestOechsle);
        var ripe = hanging.Where(p => !p.IceWineGamble && (turn >= last || p.Oechsle >= threshold)).ToList();
        // Ein Teil der Fläche wird früh gelesen, damit Geld hereinkommt
        if (turn is >= 1 and < 5 && G(Gene.EarlyShare) > 0.02)
        {
            var total = hanging.Sum(p => p.Hectares) + Me.Plots.Where(p => p.HarvestedThisYear).Sum(p => p.Hectares);
            var early = Me.Plots.Where(p => p.HarvestedThisYear).Sum(p => p.Hectares) + ripe.Sum(p => p.Hectares);
            foreach (var plot in hanging.Except(ripe).Where(p => p.Oechsle >= 76).OrderByDescending(p => p.Hectares).ToList())
            {
                if (early + plot.Hectares > total * G(Gene.EarlyShare)) continue;
                ripe.Add(plot);
                early += plot.Hectares;
            }
        }
        if (ripe.Count == 0) return;

        var needed = ripe.Sum(p => Game.HarvestPreview(s, Me, p).Hectoliters);
        var missing = needed - (Me.TankCapacityHl - Rules.UsedTankHl(Me));
        if (missing > 0)
        {
            var hl = Math.Ceiling(missing / 10) * 10;
            if (Afford(hl * Economy.TankCostPerHl, 0, 1)) Act(new GameAction.ExpandTank(hl));
        }
        var rose = s.Trends[TrendKey.Rose].Value >= G(Gene.RoseTrend)
            ? ripe.Where(p => Grapes.All[p.Grape!.Value].Color == GrapeColor.Rot).OrderBy(p => p.Hectares).FirstOrDefault()?.Id
            : null;
        foreach (var plot in ripe.OrderByDescending(p => p.Oechsle)) Act(new GameAction.Harvest(plot.Id, plot.Id == rose));

        if (s.Month is 9 or 10 && G(Gene.FederShare) > 0.05)
        {
            var room = Products.FederweisserCapacity(Me) * G(Gene.FederShare);
            foreach (var must in Me.Cellar.Where(b => Products.IsFreshMust(s, b)).OrderBy(b => b.Quality).ToList())
            {
                var hl = Math.Floor(Math.Min(must.Hectoliters, room));
                if (hl < 1) break;
                if (Act(new GameAction.SellFederweisser(must.Id, hl))) room -= hl;
            }
        }
        var bulk = Me.Cellar.Where(b => b.Vintage == s.Year).Sum(b => b.Hectoliters) * G(Gene.BulkShare);
        if (bulk < 5 || turn < last && hanging.Count > ripe.Count) return;
        foreach (var batch in Me.Cellar.Where(b => b.Vintage == s.Year).OrderBy(b => b.Quality).ToList())
        {
            var hl = Math.Floor(Math.Min(batch.Hectoliters - 2 * ShowHectoliters, bulk));
            if (hl < 1) continue;
            if (Act(new GameAction.SellBulk(batch.Id, hl))) bulk -= hl;
            if (bulk < 1) break;
        }
    }

    double GrapeScore(GrapeId id)
    {
        var grape = Grapes.All[id];
        var known = Me.Plots.Any(p => p.Grape == id);
        return Regions.All[Me.RegionId].Suitability[id] * G(Gene.GrapeSuit) + grape.QualityPotential * G(Gene.GrapePotential) +
            grape.MaxOechsle * G(Gene.GrapeSweet) + grape.YieldPerHa * G(Gene.GrapeYield) +
            (s.Trends[(TrendKey)(int)id].Target - 1) * G(Gene.GrapeTrend) + (known ? 0 : G(Gene.GrapeVariety)) + (grape.Piwi ? -1 : 0);
    }

    GrapeId BestGrape() => Grapes.All.Keys.OrderByDescending(GrapeScore).First();

    void Plant()
    {
        if (s.Month == 1 && G(Gene.Replant) > 0.5)
        {
            // Eine schwache Sorte weicht, sobald genug anderes trägt
            var bearing = Me.Plots.Where(p => Rules.PlotAgeFactor(p, s.Year) == 1).ToList();
            var weak = bearing.OrderBy(p => GrapeScore(p.Grape!.Value)).FirstOrDefault();
            var gain = weak is null ? 0 : GrapeScore(BestGrape()) - GrapeScore(weak.Grape!.Value);
            if (weak is not null && gain > 4 && bearing.Sum(p => p.Hectares) - weak.Hectares >= 5 && Me.Plots.All(p => p.Grape is not null && Rules.PlotAgeFactor(p, s.Year) > 0) &&
                Spare(weak.Hectares * 26_000, G(Gene.PlantReserve) + 40_000)) Act(new GameAction.ClearPlot(weak.Id));
        }
        if (!Rules.PlantMonths.Contains(s.Month)) return;
        var young = Me.Plots.Where(p => p.Grape is not null && Rules.PlotAgeFactor(p, s.Year) == 0).Sum(p => p.Hectares);
        foreach (var plot in Me.Plots.Where(p => p.Grape is null && !p.ForAuction).OrderByDescending(p => p.Site).ToList())
        {
            if (young > 0 && young + plot.Hectares > G(Gene.PlantMaxYoung)) continue;
            var grape = BestGrape();
            if (!Afford(Grapes.All[grape].PlantCostPerHa * plot.Hectares, G(Gene.PlantReserve), G(Gene.PlantLoan))) continue;
            if (Act(new GameAction.Plant(plot.Id, grape))) young += plot.Hectares;
        }
    }

    void Weather()
    {
        if (s.Month <= 4 && G(Gene.Insurance) > 0.5 && !Defense.IsInsured(s, Me) && Spare(Defense.InsurancePremium(s, Me), G(Gene.Reserve))) Act(new GameAction.InsureHarvest());
        if (s.Month is 4 or 5 && !Me.FrostCandles && Defense.FrostChance(s, Me) >= G(Gene.Candles) && Spare(Defense.FrostCandlesCost(s, Me), 0)) Act(new GameAction.FrostCandles());
        if (s.Month == 6 && G(Gene.Irrigation) > 0.5)
        {
            foreach (var plot in Me.Plots.Where(p => p.Grape is not null && !p.Irrigation).ToList())
                if (Spare(plot.Hectares * Economy.IrrigationCostPerHa, G(Gene.Reserve) + 60_000)) Act(new GameAction.InstallIrrigation(plot.Id));
        }
    }

    void Bid()
    {
        if (s.Auction?.Phase != AuctionPhase.Announced || G(Gene.AuctionPremium) < 0.7) return;
        var hectares = Market.TotalHectares(Me);
        var committed = 0.0;
        foreach (var lot in s.Auction.Lots.Where(l => l.RegionId == Me.RegionId && l.Status == LotStatus.Pending && l.SellerId != Me.Id && !l.Limits.ContainsKey(Me.Id))
                     .OrderByDescending(Worth).ToList())
        {
            if (hectares + lot.Hectares > G(Gene.MaxHectares)) continue;
            var limit = Math.Floor(lot.Estimate * Worth(lot) / 1000) * 1000;
            var own = Math.Max(0, Me.Money - G(Gene.Reserve)) + Math.Max(0, Math.Min(Market.AvailableCredit(Me), Market.CreditLimit(Me) * G(Gene.LandLoan) - Me.Loan)) - committed;
            if (limit > own) limit = Math.Floor(own / 1000) * 1000;
            if (limit < lot.StartPrice || !Act(new GameAction.AuctionLimit(lot.Id, limit))) continue;
            committed += limit;
            hectares += lot.Hectares;
        }
    }

    double Worth(AuctionLot lot)
    {
        var worth = G(Gene.AuctionPremium) + lot.Site * G(Gene.AuctionSite) + (3 - lot.Hectares) * G(Gene.AuctionSmall);
        if (lot.Grape is { } grape) worth += G(Gene.AuctionPlanted) * (Grapes.All[grape].QualityPotential >= 6 ? 1 : 0.3);
        return worth;
    }

    // ---- Keller ----

    double ShowScore(WineBatch b) => b.Quality + Quality.QualityInfo(b.Level).CompetitionBonus;

    static double Bronze(CompetitionId id) => Economy.Competitions[id].Thresholds[Medal.Bronze];

    static string BatchKey(CompetitionId id, WineBatch b) => $"{(int)id}/wein:{b.Origin}";

    /// <summary>So viele Hektoliter bleiben im Tank, weil der Wein noch zu einer Prämierung soll</summary>
    double KeepForShows(WineBatch batch, List<WineBatch> ranking)
    {
        var rank = ranking.IndexOf(batch);
        if (rank < 0 || rank >= Math.Floor(G(Gene.ShowLots) + 0.5) || s.Year - batch.Vintage > 2) return 0;
        var score = ShowScore(batch);
        var shows = 0;
        if (score >= Bronze(CompetitionId.Regional) && !Me.ScoredWines.Contains(BatchKey(CompetitionId.Regional, batch))) shows++;
        if (score >= Bronze(CompetitionId.Bund) && !Me.ScoredWines.Contains(BatchKey(CompetitionId.Bund, batch))) shows++;
        return shows * ShowHectoliters;
    }

    void Cellar()
    {
        var barrique = CellarMasters.HasSkill(Me, CellarSkill.Barrique);
        if (barrique && G(Gene.BarriqueHl) >= 5)
        {
            foreach (var batch in Me.Cellar.Where(b => !b.Barrique && !b.Rose && b.Vintage == s.Year && Engine.Cellar.BarriqueBonus(b) > 2 && b.Quality >= G(Gene.BarriqueMin) && b.Quality < 99)
                         .OrderByDescending(b => b.Quality).ToList())
            {
                var free = Me.BarriqueCapacityHl - Rules.UsedBarriqueHl(Me);
                var buy = Math.Ceiling(batch.Hectoliters - free);
                if (buy > 0 && Me.BarriqueCapacityHl + buy <= G(Gene.BarriqueHl) && Spare(buy * Economy.BarriqueCostPerHl, G(Gene.Reserve) + 40_000)) Act(new GameAction.ExpandBarrique(buy));
                Act(new GameAction.ToBarrique(batch.Id));
            }
        }

        if (Me.Cellar.Any(b => b.MonthsUntilReady == 0))
        {
            MakeSekt();
            var ranking = Me.Cellar.Where(b => b.MonthsUntilReady == 0).OrderByDescending(ShowScore).ToList();
            foreach (var batch in ranking.ToList())
            {
                var hl = batch.Hectoliters - KeepForShows(batch, ranking);
                if (hl < 1 && hl < batch.Hectoliters) continue;
                // Die Prüfgebühr muss übrig bleiben: Ungeprüfte Flaschen nimmt der Großhandel nicht
                var price = Market.HlToBottles(hl) * Engine.Cellar.BottleCost(Me) + 2 * Economy.RegisterFee;
                if (Me.Money < price) Borrow(price - Me.Money, 1);
                if (Me.Money < price) hl = Math.Floor((Me.Money - 2 * Economy.RegisterFee) / (Economy.BottlesPerHl * Engine.Cellar.BottleCost(Me)) - 0.5);
                if (hl >= 1 || hl > 0 && hl == batch.Hectoliters) Act(new GameAction.Bottle(batch.Id, hl));
            }
        }
        Register();
    }

    void Register()
    {
        foreach (var lot in Me.Bottles.Where(l => !l.Registered).ToList())
        {
            if (Me.Money < Economy.RegisterFee) Borrow(Economy.RegisterFee, 1);
            Act(new GameAction.Register(lot.Id));
            if (Over) return;
        }
    }

    void MakeSekt()
    {
        if (G(Gene.SektHl) < ShowHectoliters || !CellarMasters.HasSkill(Me, CellarSkill.Sekt)) return;
        var made = 0;
        foreach (var group in Me.Cellar.Where(b => b.MonthsUntilReady == 0 && !b.Rose).GroupBy(b => (b.Grape, b.Vintage)).OrderByDescending(g => g.Max(b => b.Quality)).ToList())
        {
            if (made > 0 && G(Gene.SektSecond) < 0.5) break;
            var (grape, vintage) = group.Key;
            if (Me.Bottles.Any(l => l.Sparkling && l.Grape == grape && l.Vintage == vintage) || Me.ScoredWines.Contains($"sekt:{(int)grape}:{vintage}")) continue;
            var batch = G(Gene.SektFromBest) > 0.5 ? group.OrderByDescending(b => b.Quality).First() : group.OrderBy(b => b.Quality).First();
            var hl = Math.Min(batch.Hectoliters, Math.Floor(G(Gene.SektHl)));
            var cost = Market.HlToBottles(hl) * Engine.Cellar.SektCost(Me);
            if (hl < ShowHectoliters || !Afford(cost, 0, 1)) continue;
            if (Act(new GameAction.MakeSekt(batch.Id, hl))) made++;
        }
    }

    void Shows()
    {
        var competition = Market.UpcomingCompetition(s.Month);
        // Sekt sofort anmelden, damit er nicht über den Hoftresen geht
        var due = s.Month == competition.Month && s.HalfMonth != 1;
        while (Me.CompetitionEntries.Count < competition.MaxEntries)
        {
            var bestLot = Me.Bottles
                .Where(l => (due || l.Sparkling) && Market.CompetitionBaseScore(l) + 2 >= competition.Thresholds[Medal.Bronze] && Market.CompetitionEntryProblem(Me, l, competition) is null)
                .OrderByDescending(Market.CompetitionBaseScore).ThenBy(l => l.Bottles).FirstOrDefault();
            var bestBatch = !due ? null : Me.Cellar
                .Where(b => b.MonthsUntilReady == 0 && ShowScore(b) + 2 >= competition.Thresholds[Medal.Bronze] && b.Hectoliters >= ShowHectoliters &&
                    b.Level != QualityLevel.DeutscherWein && !Me.ScoredWines.Contains(BatchKey(competition.Id, b)) &&
                    !Me.Bottles.Any(l => !l.Sparkling && l.Origin == b.Origin && Me.CompetitionEntries.Contains(l.Id)))
                .OrderByDescending(ShowScore).FirstOrDefault();
            if (bestBatch is not null && (bestLot is null || ShowScore(bestBatch) > Market.CompetitionBaseScore(bestLot)))
            {
                var cost = ShowHectoliters * Economy.BottlesPerHl * Economy.BottleCost + Economy.RegisterFee + competition.Fee + 1;
                if (!Afford(cost, 0, 1)) return;
                var hl = bestBatch.Hectoliters < 2 * ShowHectoliters ? bestBatch.Hectoliters : ShowHectoliters;
                if (!Act(new GameAction.Bottle(bestBatch.Id, hl))) return;
                var lot = Me.Bottles.FindLast(l => !l.Registered && !l.Sparkling && l.Origin == bestBatch.Origin);
                if (lot is null || !Act(new GameAction.Register(lot.Id)) || Over || !Act(new GameAction.EnterCompetition(lot.Id))) return;
                continue;
            }
            if (bestLot is null || !Afford(competition.Fee, 0, 1) || !Act(new GameAction.EnterCompetition(bestLot.Id))) return;
        }
    }

    // ---- Verkauf ----

    double Stock() => Me.Bottles.Where(l => l.MonthsUntilReady == 0).Sum(l => l.Bottles);

    void SetPrice()
    {
        var months = Stock() / Math.Max(1, Market.MonthlyDemand(Me));
        var level = G(Gene.Price) + G(Gene.PriceFame) * Me.Reputation - G(Gene.PriceStock) * Math.Max(0, months - 6);
        level = strategy.HoldPrice(level);
        level = Math.Clamp(Js.Round(level * 100) / 100, RulesV2.MinPriceLevel, RulesV2.MaxPriceLevel);
        if (Math.Abs(level - Me.PriceLevel) > 0.005) Act(new GameAction.SetPriceLevel(level));
    }

    void Wholesale()
    {
        var keep = RulesV2.DirectDemand(s, Me) * G(Gene.KeepMonths);
        if (Me.ExportContract is { } contract) keep += contract.BottlesPerMonth * contract.MonthsLeft;
        foreach (var order in Me.Orders) keep += order.Bottles;
        var surplus = Me.Bottles.Where(l => l.Registered && !Me.CompetitionEntries.Contains(l.Id)).Sum(l => l.Bottles) - keep;
        if (surplus < RulesV2.MinWholesaleBottles) return;
        foreach (var lot in Me.Bottles.Where(l => l.Registered && l.MonthsUntilReady == 0 && !Me.CompetitionEntries.Contains(l.Id))
                     .OrderBy(l => Market.BottlePrice(l, Me, s)).ToList())
        {
            // Sekt mit Aussicht auf eine Medaille wartet auf seinen Auftritt
            if (lot.Sparkling && lot.Awards.Count < 2 && Market.CompetitionBaseScore(lot) >= Bronze(CompetitionId.Bund)) continue;
            var count = Math.Floor(Math.Min(lot.Bottles, surplus));
            if (Act(new GameAction.SellWholesale(lot.Id, count))) surplus -= count;
            if (surplus < RulesV2.MinWholesaleBottles) return;
        }
    }

    void Orders()
    {
        foreach (var order in Me.Orders.ToList())
        {
            Act(new GameAction.DeliverOrder(order.Id));
            if (Over) return;
        }
        foreach (var offer in Me.OrderOffers.OrderByDescending(o => o.Points).ToList())
        {
            if (Me.Orders.Count >= Engine.Orders.MaxOrders) return;
            if (Engine.Orders.EligibleBottles(Me, offer) >= offer.Bottles)
            {
                if (Act(new GameAction.AcceptOrder(offer.Id))) Act(new GameAction.DeliverOrder(offer.Id));
                if (Over) return;
            }
            else if (G(Gene.OrderReach) > 0.5 && InReach(offer)) Act(new GameAction.AcceptOrder(offer.Id));
        }
    }

    /// <summary>Reift bis zum Termin genug passender Wein heran?</summary>
    bool InReach(CustomerOrder order)
    {
        if (order.BioLabel is { } label && (Me.BioLabel is not { } held || held < label)) return false;
        var months = order.Deadline - Bio.GameMonth(s);
        var bottles = 0.0;
        if (order.Sparkling)
        {
            foreach (var l in Me.Bottles) if (l.Sparkling && l.MonthsUntilReady < months && l.Quality >= order.MinQuality) bottles += l.Bottles;
        }
        else
        {
            foreach (var b in Me.Cellar)
            {
                if (b.MonthsUntilReady >= months || b.Rose || b.Quality < order.MinQuality || Rules.LevelRank(b.Level) < Rules.LevelRank(order.MinLevel)) continue;
                if (order.Grape is { } grape && b.Grape != grape || order.Color is { } color && Grapes.All[b.Grape].Color != color) continue;
                bottles += Math.Max(0, b.Hectoliters - 2 * ShowHectoliters) * Economy.BottlesPerHl;
            }
        }
        return bottles >= order.Bottles * 1.2;
    }

    void Export()
    {
        if (Me.ExportOffer is not { } offer) return;
        var stock = Exports.ExportEligible(Me, offer).Sum(l => l.Bottles);
        stock += Me.Cellar.Where(b => b.Quality >= offer.MinQuality && b.MonthsUntilReady <= 5 && Rules.LevelRank(b.Level) >= Rules.LevelRank(offer.MinLevel)).Sum(b => b.Hectoliters) * Economy.BottlesPerHl * 0.8;
        Act(new GameAction.AnswerExport(stock >= offer.BottlesPerMonth * G(Gene.ExportStock) && Exports.ExportEligible(Me, offer).Sum(l => l.Bottles) >= offer.BottlesPerMonth));
    }

    // ---- Betrieb ----

    void BioLabel()
    {
        if (Bio.NextBioLabel(Me) is { } next && Bio.MonthsUntilEligible(s, Me) == 0 && Spare(BioData.BioLabels[next].Fee, G(Gene.BioLabel))) Act(new GameAction.ApplyBioLabel());
    }

    double MasterScore(CellarMaster m)
    {
        var red = Me.Plots.Where(p => p.Grape is { } g && Grapes.All[g].Color == GrapeColor.Rot).Sum(p => p.Hectares) / Math.Max(1, Market.PlantedHectares(Me));
        return m.Talent * G(Gene.MasterTalent) - m.Salary / 1000 * G(Gene.MasterSalary) +
            (m.Skills.Contains(CellarSkill.Sekt) ? G(Gene.MasterSekt) : 0) + (m.Skills.Contains(CellarSkill.Barrique) ? G(Gene.MasterBarrique) * red : 0) +
            (m.Skills.Contains(CellarSkill.Edelsuess) ? G(Gene.MasterSweet) : 0) +
            (m.Skills.Contains(CellarSkill.Rotwein) ? G(Gene.MasterColor) * red : 0) + (m.Skills.Contains(CellarSkill.Weisswein) ? G(Gene.MasterColor) * (1 - red) : 0) +
            (m.Skills.Contains(CellarSkill.Sparsam) ? 1 : 0);
    }

    void Master()
    {
        var first = (int)Math.Floor(G(Gene.MasterYear));
        if (tight || s.CellarMasterCandidates.Count == 0 || s.Year < first || s.Year == first && s.Month < Math.Floor(G(Gene.MasterMonth))) return;
        if (!Afford(0, G(Gene.Reserve) + G(Gene.MasterCash), G(Gene.MasterLoan)))
        {
            if (Me.CellarMaster is not null && Me.Money < 0 && Market.AvailableCredit(Me) < 20_000) Act(new GameAction.FireCellarMaster());
            return;
        }
        if (Me.CellarMaster is not null && s.Month != 1) return;
        // Auch der eigene steht noch in der Liste der Bewerber
        var best = -1;
        for (var i = 0; i < s.CellarMasterCandidates.Count; i++)
        {
            if (s.CellarMasterCandidates[i].Name == Me.CellarMaster?.Name) continue;
            if (best < 0 || MasterScore(s.CellarMasterCandidates[i]) > MasterScore(s.CellarMasterCandidates[best])) best = i;
        }
        if (best < 0) return;
        var score = MasterScore(s.CellarMasterCandidates[best]);
        if (Me.CellarMaster is { } current ? score > MasterScore(current) + G(Gene.MasterSwitch) : score > 0) Act(new GameAction.HireCellarMaster(best));
    }

    void Invest()
    {
        if (tight) return;
        if (Spare(Economy.Marketing[MarketingKind.Social].Cost, G(Gene.Social))) Act(new GameAction.Marketing(MarketingKind.Social));
        if (s.Month is >= 5 and <= 9 && s.HalfMonth != 1 && Spare(Economy.Marketing[MarketingKind.Hoffest].Cost, G(Gene.Hoffest))) Act(new GameAction.Marketing(MarketingKind.Hoffest));
        if (s.Month == 3 && Spare(Economy.Marketing[MarketingKind.Messe].Cost, G(Gene.Messe))) Act(new GameAction.Marketing(MarketingKind.Messe));
        if (!Me.HasOnlineShop && Spare(Economy.OnlineShopCost, G(Gene.Shop))) Act(new GameAction.BuyOnlineShop());
        if (s.Month is >= 3 and <= 6 && Me.StraussYear != s.Year && Spare(Economy.StraussCost, G(Gene.Strauss)) && Stock() > 1500) Act(new GameAction.OpenStrausswirtschaft());
        if (!Me.HasVinothek && Spare(Economy.VinothekCost, G(Gene.Vinothek))) Act(new GameAction.BuildVinothek());
        Build("schatzkammer", Gene.Schatzkammer);
        Build("schaenke", Gene.Schaenke);
        Build("gaestehaus", Gene.Gaestehaus);
        Build("brennerei", Gene.Brennerei);
    }

    int MonthsToWine()
    {
        if (Me.Bottles.Any(l => l.MonthsUntilReady == 0)) return 0;
        var wait = Me.Cellar.Count > 0 ? Me.Cellar.Min(b => b.MonthsUntilReady) : 99;
        return Math.Min(wait, (s.Month < 11 ? 11 : 23) - s.Month + 6);
    }

    void Build(string id, Gene gene)
    {
        if (!Me.Buildings.Contains(id) && Spare(RulesV2.Building(id)!.Cost, G(gene))) Act(new GameAction.Construct(id));
    }

    /// <summary>Spenden: laufend aus dem Überfluss – und auf den letzten Metern alles, was fürs Ziel nötig ist</summary>
    void Finish()
    {
        if (Rules.HasPointTarget(s))
        {
            var missing = s.TargetPoints - Me.Points;
            if (missing <= G(Gene.Endgame))
            {
                var count = (int)Math.Ceiling(missing / RulesV2.DonationPoints);
                var cost = 0.0;
                for (var i = 0; i < count; i++) cost += Js.Round(40_000 * Math.Pow(1.25, Me.Donations + i) / 1000) * 1000;
                var wine = WineValue();
                foreach (var b in Me.Cellar) wine += b.Hectoliters * Market.BulkPricePerHl(b, s, Me) * 0.8;
                if (Me.Money + Market.AvailableCredit(Me) + wine >= cost)
                {
                    if (Me.Money < cost) RaiseCash(cost - Me.Money);
                    if (Me.Money < cost) Borrow(cost - Me.Money, 1);
                    if (Me.Money >= cost)
                    {
                        for (var i = 0; i < count && !Over; i++) Act(new GameAction.Donate());
                    }
                }
            }
        }
        while (!Over && Spare(RulesV2.DonationCost(Me), G(Gene.DonateCushion)) && Me.Loan <= 0) if (!Act(new GameAction.Donate())) break;
    }

    /// <summary>
    /// Alles auf eine Karte: Reichen Wein, Lagen und Kredit zusammen für die fehlenden Punkte, wird verkauft und gestiftet. Erst in
    /// Gedanken – ausgeführt wird es nur, wenn die Partie damit gewonnen ist.
    /// </summary>
    void AllIn()
    {
        if (G(Gene.AllIn) <= 0.5 || !Rules.HasPointTarget(s)) return;
        var count = (int)Math.Ceiling((s.TargetPoints - Me.Points) / RulesV2.DonationPoints);
        if (count is < 1 or > 14) return;
        var cost = 0.0;
        for (var i = 0; i < count; i++) cost += Js.Round(40_000 * Math.Pow(1.25, Me.Donations + i) / 1000) * 1000;
        // Grobe Obergrenze: Was hier nicht reicht, muss er nicht durchspielen
        var most = Me.Money + Market.AvailableCredit(Me) + Me.Bottles.Where(l => l.Registered).Sum(l => l.Bottles * Market.WholesalePrice(l, Me, s)) +
            Me.Cellar.Sum(b => b.Hectoliters * Market.BulkPricePerHl(b, s, Me)) + Me.Plots.Sum(p => Game.PlotSalePrice(Me, p, s.Year));
        if (most < cost) return;

        var trial = s.Clone();
        var moves = new List<GameAction>();
        var me = trial.Players[0];
        bool Try(GameAction action)
        {
            if (Game.ApplyInPlace(trial, action) is not null) return false;
            moves.Add(action);
            return true;
        }
        double Room() => me.Money + Market.AvailableCredit(me);
        foreach (var lot in me.Bottles.Where(l => l.Registered).OrderBy(l => l.Quality).ToList()) if (Room() < cost) Try(new GameAction.SellWholesale(lot.Id, lot.Bottles));
        foreach (var batch in me.Cellar.ToList()) if (Room() < cost) Try(new GameAction.SellBulk(batch.Id, batch.Hectoliters));
        foreach (var plot in me.Plots.OrderBy(p => p.Hectares).ToList()) if (Room() < cost) Try(new GameAction.SellPlot(plot.Id));
        if (me.Money < cost) Try(new GameAction.Borrow(Math.Min(Math.Ceiling(cost - me.Money), Math.Floor(Market.AvailableCredit(me)))));
        while (string.IsNullOrEmpty(trial.WinnerId) && Try(new GameAction.Donate())) { }
        if (trial.WinnerId != me.Id) return;
        foreach (var move in moves) if (!Over) Act(move);
    }

    /// <summary>Unerlaubte Aufzuckerung einer kleinen Charge, alle drei Jahre – fliegt sie bei der Prüfung auf, kostet es 50 Punkte</summary>
    void Trick()
    {
        if (G(Gene.Trick) <= 0.5 || s.Month is < 11 || s.Year % 3 != 2 || Market.AvailableCredit(Me) < 40_000 || Me.Cellar.Any(b => b.Adulterated is not null)) return;
        var target = Me.Cellar.Where(b => b.Vintage == s.Year && b.Level < QualityLevel.Beerenauslese && b.Hectoliters <= 150).OrderBy(b => b.Hectoliters).FirstOrDefault();
        if (target is not null && Me.Cellar.Count > 1) Act(new GameAction.Adulterate(target.Id, AdulterationMethod.Zucker));
    }

    void Rumour()
    {
        if (G(Gene.Rumour) <= 0.5 || s.Month != 5) return;
        var leader = rivals.Where(r => !r.Bankrupt && r.Points > Me.Points + 20).OrderByDescending(r => r.Points).FirstOrDefault();
        // Die Folgen würfelt die Partie; hier wird der Zug nur vorgemerkt
        if (leader is not null && Spare(Economy.Sabotage[SabotageKind.Geruecht].Cost + Economy.SabotageFine, G(Gene.Reserve))) record?.Add(new GameAction.Sabotage(leader.Id, SabotageKind.Geruecht));
    }
}
