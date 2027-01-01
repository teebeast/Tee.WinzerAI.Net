using Winzer.Arena;
using Winzer.Engine;
using Winzer.Engine.Data;
using Winzer.Engine.Opponents;

namespace Winzer.Luecken;

/// <summary>Einzelne Lücken im Reagenzglas: dieselbe Lage mit und ohne Kniff</summary>
public static class Szenen
{
    static GameState Mid(Seat seat, int seed, RegionId region, int turns, int human = -1, int players = 1)
    {
        var s = Messung.Start(seed, [.. Enumerable.Repeat(region, players)], human);
        for (var i = 0; i < turns * players && string.IsNullOrEmpty(s.WinnerId); i++) s = seat.Turn(s);
        return s;
    }

    static void Try(GameState s, GameAction a) { var e = Game.ApplyInPlace(s, a); if (e is not null) throw new InvalidOperationException($"{a}: {e}"); }

    public static void Alle(Spieler meister, RegionId[] regions, int from, int n, int threads)
    {
        Unsterblich(regions);
        Zielkredit(meister, regions, from, n);
        Einliefern(meister, regions, from, n);
        Weinkauf(meister, regions, from, n);
        Skandal();
        Grosslos();
        Auktion(meister, regions, from, n, threads);
        Umkehrbar(meister, regions, from, n);
    }

    /// <summary>Wer keinen vollen Kredit hat, kann beliebig tief ins Minus</summary>
    static void Unsterblich(RegionId[] regions)
    {
        foreach (var spare in new[] { 0, 1 })
        {
            var s = Messung.Start(5_000_001, [regions[0]]);
            s.RandomEvents = false;
            var p = s.Players[0];
            p.Money = 0;
            var turns = 0;
            Try(s, new GameAction.Borrow(Math.Floor(Market.AvailableCredit(p)) - spare));
            p.Money = -1_000;
            while (!p.Bankrupt && !s.Finished && turns < 14 * 8) { Try(s, new GameAction.EndTurn()); p = s.Players[0]; turns++; }
            Console.WriteLine($"Kreditrahmen {(spare == 0 ? "ausgeschöpft" : "bis auf 1 € ausgeschöpft")}, dann nur noch warten: {(p.Bankrupt ? $"pleite nach {turns} Zügen" : $"nach {turns / 14} Jahren nicht pleite")}, Konto {p.Money / 1000:0} T€");
        }
    }

    /// <summary>Im Dezember aufnehmen, nach Silvester zurückzahlen: „Schulden halbieren“ ohne einen Euro Schulden weniger</summary>
    static void Zielkredit(Spieler meister, RegionId[] regions, int from, int n)
    {
        foreach (var spike in new[] { false, true })
        {
            int offered = 0, reached = 0, games = 0;
            for (var i = 0; i < n * 10; i++)
            {
                var s = Messung.Start(from + i, [regions[i % regions.Length]], target: 1e9);
                while (!s.Finished && !(s.Year == 2 && s.Month == 12)) s = meister.Turn(s);
                if (s.Finished) continue;
                games++;
                var me = s.Players[0];
                Opponent.PlayInPlace(s, meister.Strategy);
                var extra = Math.Min(Math.Floor(Market.AvailableCredit(me)), Math.Max(20_000, me.Loan + 2_000));
                if (spike && extra > 0) Try(s, new GameAction.Borrow(extra));
                Try(s, new GameAction.EndTurn());
                if (s.Finished || !me.GoalOffers.Contains("schulden")) continue;
                offered++;
                Try(s, new GameAction.ChooseGoal("schulden"));
                if (spike) Game.ApplyInPlace(s, new GameAction.Repay(Math.Min(me.Loan, Math.Min(extra, Math.Floor(Math.Max(1, me.Money))))));
                // Gleich abrechnen: Ist das Ziel schon im Januar erreicht, war es keine Leistung
                if (RulesV2.GoalReached(s, me, RulesV2.Goal("schulden")!)) reached++;
            }
            Console.WriteLine($"Dezemberkredit {(spike ? "mit " : "ohne")}: „Schulden halbieren“ im Angebot {100.0 * offered / games:0} %, davon schon am 1. Januar erfüllt {100.0 * reached / Math.Max(1, offered):0} % (Kosten: ein Monat Zinsen, 100 € je 20.000 €)");
        }
    }

    /// <summary>Was bringt eine eingelieferte Parzelle? Direktverkauf zahlt 90 % des Schätzwerts</summary>
    static void Einliefern(Spieler meister, RegionId[] regions, int from, int n)
    {
        foreach (var players in new[] { 1, 2, 4 })
        {
            double sum = 0; int sold = 0, all = 0;
            for (var i = 0; i < n * 5; i++)
            {
                var s = Messung.Start(from + i, [.. Enumerable.Repeat(regions[i % regions.Length], players)], target: 1e9);
                while (!s.Finished && s.Year < 3) s = meister.Turn(s);
                if (s.Players[0].Bankrupt || s.Players[0].Plots.Count < 2 || s.CurrentPlayer != 0) continue;
                var plot = s.Players[0].Plots[1];
                if (Game.ApplyInPlace(s, new GameAction.OfferPlot(plot.Id)) is not null) continue;
                while (!s.Finished && s.Year < 6 && s.Auction?.Lots.Any(l => l.PlotId == plot.Id) != true) s = meister.Turn(s);
                if (s.Auction?.Lots.Find(l => l.PlotId == plot.Id) is not { } lot) continue;
                var money = lot.Estimate; var id = lot.Id; AuctionLot last = lot;
                while (!s.Finished && s.Auction is not null) { s = meister.Turn(s); if (s.Auction?.Lots.Find(l => l.Id == id) is { } l) last = l; }
                all++;
                if (last.Status == LotStatus.Sold) { sold++; sum += last.Price / money; }
            }
            Console.WriteLine($"Eigene Parzelle versteigern, {players - 1} Computergegner im Gebiet: {100.0 * sold / Math.Max(1, all):0} % verkauft, im Mittel zu {100 * sum / Math.Max(1, sold):0} % des Schätzwerts (n={all})");
        }
    }

    /// <summary>„Nachbar braucht Wein“: gepanschten Wein andrehen, oder die Charge zwischen Angebot und Zusage austauschen</summary>
    static void Weinkauf(Spieler meister, RegionId[] regions, int from, int n)
    {
        var offers = 0; var skandal = 0; double pts = 0, money = 0, swap = 0, fair = 0; var swaps = 0;
        var def = Decisions.DecisionEvents.Find(d => d.Id == "kooperation-weinkauf")!;
        for (var i = 0; i < n * 4; i++)
        {
            GameState s;
            for (var turns = 15; ; turns++)
            {
                s = Mid(meister, from + i, regions[i % regions.Length], turns, -1, 2);
                if (turns == 21 || s.Players[0].Cellar.Any(b => !b.Barrique && b.MonthsUntilReady == 0 && b.Hectoliters >= 20)) break;
            }
            if (!string.IsNullOrEmpty(s.WinnerId) || s.Players.Any(p => p.Bankrupt)) continue;
            s.Players[0].Ai = null; // der Mensch
            var me = s.Players[0];
            if (!Decisions.PossibleDecisions(s, me).Contains(def)) continue;
            Decisions.OfferDecision(s, me, def);
            offers++;
            // a) heimlich panschen, dann verkaufen
            var a = s.Clone();
            var mine = a.Players[0];
            var batch = mine.Cellar.Where(b => !b.Barrique && b.MonthsUntilReady == 0 && b.Hectoliters >= 20).OrderByDescending(b => b.Hectoliters).First();
            if (Game.ApplyInPlace(a, new GameAction.Adulterate(batch.Id, AdulterationMethod.Wasser)) is null)
            {
                Game.ApplyInPlace(a, new GameAction.Decide(0));
                // Der eigene Rest wandert sofort ins Fass – das Risiko trägt der Nachbar
                foreach (var b in mine.Cellar.Where(b => b.Adulterated is not null).ToList()) Game.ApplyInPlace(a, new GameAction.SellBulk(b.Id, b.Hectoliters));
                var before = (a.Players[1].Points, a.Players[1].Money);
                a.Silent = false;
                var hit = false;
                for (var t = 0; t < 24 && string.IsNullOrEmpty(a.WinnerId); t++)
                {
                    a.Log.Clear();
                    if (a.CurrentPlayer == 0) Game.ApplyInPlace(a, new GameAction.EndTurn()); else a = meister.Turn(a);
                    hit |= a.Log.Any(l => l.Text.StartsWith("Weinskandal! P2"));
                }
                if (hit) skandal++;
            }
            // b) alle großen Chargen bis auf die einfachste abfüllen oder verkaufen, dann liefern
            var c = s.Clone();
            mine = c.Players[0];
            var decision = mine.Decision!;
            var ready = mine.Cellar.Where(b => !b.Barrique && b.MonthsUntilReady == 0 && b.Hectoliters >= 20).ToList();
            var poorest = ready.OrderBy(b => Market.BulkPricePerHl(b, c, mine)).First();
            var hl = Math.Min(poorest.Hectoliters, decision.Params["hectoliters"]);
            swaps++;
            swap += decision.Params["price"];
            fair += Market.BulkPricePerHl(poorest, c, mine) * hl * 1.3;
        }
        Console.WriteLine($"Weinkauf des Nachbarn ({offers} Angebote): gepanscht angedreht → Skandal beim Computergegner in {100.0 * skandal / Math.Max(1, offers):0} % binnen eines Jahres (−50 Punkte, −20.000 €), eigenes Risiko 0 %");
        Console.WriteLine($"  Charge austauschen: gezahlt {swap / Math.Max(1, swaps):0} €, geliefert im Wert von {fair / Math.Max(1, swaps):0} €");
    }

    /// <summary>Nach dem Weinskandal ist das Bio-Siegel weg – und sofort wieder da</summary>
    static void Skandal()
    {
        var s = Messung.Start(5_000_003, [RegionId.Pfalz]);
        var p = s.Players[0];
        Try(s, new GameAction.SetProtection(ProtectionStrategy.Bio));
        s.Year = 4; p.Money = 200_000;
        Try(s, new GameAction.ApplyBioLabel());
        var rng = 0;
        while (p.BioLabel is not null)
        {
            s.Rng.State = rng++;
            p.Cellar = [new WineBatch { Id = "x", Origin = "x", Hectoliters = 10, Level = QualityLevel.Kabinett, Quality = 60, Adulterated = AdulterationMethod.Glykol }];
            Intrigue.RandomControl(s, p);
        }
        Console.WriteLine($"Bio-Siegel nach Weinskandal sofort neu beantragen: {Game.ValidateAction(s, new GameAction.ApplyBioLabel()) ?? "geht im selben Monat"}");
    }

    /// <summary>Großhandelsrabatt gilt nur für das, was vorher verkauft war</summary>
    static void Grosslos()
    {
        double Sell(int parts)
        {
            var s = Messung.Start(5_000_004, [RegionId.Pfalz]);
            var p = s.Players[0];
            p.Money = 0;
            p.Bottles = [new BottleLot { Id = "g", Origin = "g", Bottles = 60_000, Registered = true, Level = QualityLevel.Kabinett, Quality = 75, Vintage = 1 }];
            for (var i = 0; i < parts; i++) Try(s, new GameAction.SellWholesale("g", 60_000 / parts));
            return p.Money;
        }
        Console.WriteLine($"60.000 Flaschen Großhandel: in einem Posten {Sell(1):0} €, in zehn {Sell(10):0} €");
    }

    /// <summary>Mensch bietet live gegen den Meister: Preis hochtreiben und rechtzeitig aussteigen</summary>
    static void Auktion(Spieler meister, RegionId[] regions, int from, int n, int threads)
    {
        foreach (var treiben in new[] { 0.0, 0.9, 1.0, 1.1, 1.25 })
        {
            int wins = 0, games = 0; double ratio = 0, stuck = 0; var lots = 0; var gate = new object();
            Parallel.For(0, n * regions.Length, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
            {
                var chair = job & 1;
                var home = regions[job % regions.Length];
                var s = Messung.Start(from + job, [home, home], chair);
                var worth = new Dictionary<string, double>();
                while (string.IsNullOrEmpty(s.WinnerId) && !s.Finished && s.Year <= 25)
                {
                    if (s.CurrentPlayer != chair) { s = meister.Turn(s); continue; }
                    var me = s.Players[chair];
                    if (s.Auction?.Phase == AuctionPhase.Announced)
                    {
                        // Was der Meister selbst bieten würde, notiert der Mensch sich nur
                        me.Ai = AiProfileId.Tradition;
                        meister.Turn(s = s);
                        me = s.Players[chair];
                        foreach (var l in s.Auction!.Lots) if (l.Limits.Remove(me.Id, out var limit)) worth[l.Id] = limit;
                        me.Ai = null;
                        continue;
                    }
                    while (Auction.AwaitingLot(s) is { } lot)
                    {
                        var next = Auction.NextMinimum(lot);
                        var limit = Math.Max(worth.GetValueOrDefault(lot.Id), lot.Leader is not null && lot.Leader != Auction.Investor ? lot.Estimate * treiben : 0);
                        var own = next <= worth.GetValueOrDefault(lot.Id);
                        var ok = next <= limit && Game.ApplyInPlace(s, new GameAction.AuctionBid(lot.Id, next)) is null;
                        if (!ok) Try(s, new GameAction.AuctionPass(lot.Id));
                        if (lot.Status == LotStatus.Sold) lock (gate)
                        {
                            if (lot.Leader == s.Players[1 - chair].Id) { ratio += lot.Price / lot.Estimate; lots++; }
                            else if (ok && !own && lot.Leader == me.Id)
                            {
                                stuck++;
                                // Hängen geblieben: gleich weiterverkaufen
                                if (me.Plots.FindLast(p => p.BoughtFor == lot.Price) is { } dead) Game.ApplyInPlace(s, new GameAction.SellPlot(dead.Id));
                            }
                        }
                    }
                    me.Ai = AiProfileId.Tradition;
                    s = meister.Turn(s);
                    s.Players[chair].Ai = null;
                }
                lock (gate) { if (!string.IsNullOrEmpty(s.WinnerId)) { games++; if (s.WinnerId == s.Players[chair].Id) wins++; } }
            });
            Console.WriteLine($"Live-Versteigerung, Mensch treibt bis {100 * treiben:0} % des Schätzwerts: Siege {Tournament.Share(wins, games)}, Computergegner zahlt im Mittel {100 * ratio / Math.Max(1, lots):0} % ({lots} Lose), hängen geblieben {stuck}");
        }
    }

    /// <summary>
    /// Umkehrbare Aktionspaare in zufälligen Lagen: Danach darf nichts gewonnen sein. Gemessen wird Konto, Kredit, Punkte,
    /// Bekanntheit und Verkaufswert des Landes.
    /// </summary>
    static void Umkehrbar(Spieler meister, RegionId[] regions, int from, int n)
    {
        // Alles zum Preis bewertet, den es jetzt sofort bringt; Punkte zählen nur, wenn sie weniger als 5.000 € je Punkt kosten (die erste Spende kostet 8.000 €)
        double Value(GameState s, Player p) => p.Bottles.Where(l => l.Registered).Sum(l => l.Bottles * Market.WholesalePrice(l, p, s)) + p.Money - p.Loan + p.Plots.Sum(q => Game.PlotSalePrice(p, q, s.Year)) + p.Cellar.Sum(b => b.Hectoliters * Market.BulkPricePerHl(b, s, p));
        var found = new Dictionary<string, (int Count, double Money, double Points, double Fame)>();
        var tried = 0L;
        for (var i = 0; i < n; i++)
        {
            var s = Messung.Start(from + i, [regions[i % regions.Length]]);
            var rng = new Random(from + i);
            while (string.IsNullOrEmpty(s.WinnerId) && !s.Finished && s.Year < 8)
            {
                foreach (var chain in Chains(s, s.Players[0], rng))
                {
                    var t = s.Clone();
                    var p = t.Players[0];
                    var (v, pts, fame) = (Value(t, p), p.Points, p.Reputation);
                    var loops = 0;
                    for (; loops < 3; loops++) if (chain.Any(a => Game.ApplyInPlace(t, a) is not null)) break;
                    tried++;
                    if (loops < 2) continue; // nicht wiederholbar – also keine Schleife
                    var (dv, dp, df) = (Value(t, p) - v, p.Points - pts, p.Reputation - fame);
                    if (dv <= 50 && (dp <= 0 || dv < -5_000 * dp) && (df <= 0.001 || dv < -500 * df)) continue;
                    var key = string.Join("+", chain.Select(a => a.GetType().Name));
                    var old = found.GetValueOrDefault(key);
                    found[key] = (old.Count + 1, Math.Max(old.Money, dv), Math.Max(old.Points, dp), Math.Max(old.Fame, df));
                }
                s = meister.Turn(s);
            }
        }
        Console.WriteLine($"Wiederholbare Aktionsketten in einem Zug: {tried} geprüft, {found.Count} mit Gewinn");
        foreach (var (key, f) in found) Console.WriteLine($"  {key}: {f.Count}-mal, höchstens +{f.Money:0} €, +{f.Points:0} Punkte, +{f.Fame:0.0} Bekanntheit");
    }

    static IEnumerable<GameAction[]> Chains(GameState s, Player p, Random rng)
    {
        var pool = new List<GameAction>
        {
            new GameAction.Borrow(1000), new GameAction.Repay(1000), new GameAction.HireCellarMaster(0), new GameAction.FireCellarMaster(), new GameAction.Donate(),
            new GameAction.SetPriceLevel(0.4), new GameAction.SetPriceLevel(-0.2), new GameAction.ExpandTank(10), new GameAction.ExpandBarrique(10), new GameAction.ApplyBioLabel(),
            new GameAction.SetProtection(ProtectionStrategy.Bio), new GameAction.SetProtection(ProtectionStrategy.None), new GameAction.InsureHarvest(), new GameAction.FrostCandles(),
            new GameAction.Marketing(MarketingKind.Social), new GameAction.Marketing(MarketingKind.Hoffest), new GameAction.OpenStrausswirtschaft(),
        };
        foreach (var plot in p.Plots)
        {
            pool.AddRange([new GameAction.OfferPlot(plot.Id), new GameAction.WithdrawPlot(plot.Id), new GameAction.ClearPlot(plot.Id), new GameAction.Plant(plot.Id, GrapeId.Riesling),
                new GameAction.Harvest(plot.Id, false), new GameAction.GambleIceWine(plot.Id, true), new GameAction.GambleIceWine(plot.Id, false)]);
        }
        foreach (var b in p.Cellar) pool.AddRange([new GameAction.SellBulk(b.Id, 1), new GameAction.Bottle(b.Id, 1), new GameAction.Bottle(b.Id, 5), new GameAction.MakeSekt(b.Id, 5), new GameAction.ToBarrique(b.Id)]);
        foreach (var l in p.Bottles) pool.AddRange([new GameAction.Register(l.Id), new GameAction.SellWholesale(l.Id, 60), new GameAction.EnterCompetition(l.Id), new GameAction.HoldWine(l.Id, !l.HoldBack)]);
        foreach (var o in p.OrderOffers.Concat(p.Orders)) pool.AddRange([new GameAction.AcceptOrder(o.Id), new GameAction.DeliverOrder(o.Id)]);
        var legal = pool.Where(a => Game.ValidateAction(s, a) is null).ToList();
        foreach (var a in legal) yield return [a];
        for (var i = 0; i < 40; i++) yield return [.. Enumerable.Range(0, 2 + rng.Next(2)).Select(k => k == 0 && legal.Count > 0 ? legal[rng.Next(legal.Count)] : pool[rng.Next(pool.Count)])];
    }
}
