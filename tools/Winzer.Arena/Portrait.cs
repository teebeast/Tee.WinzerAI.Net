using Winzer.Engine;
using Winzer.Engine.Data;
using Winzer.Engine.Opponents;

namespace Winzer.Arena;

/// <summary>Führt Buch über ein Gut: was es wirklich tut (Kennzahlen) und was die Mitspieler davon sehen (öffentliche Größen)</summary>
public sealed class Diary(string playerId)
{
    static readonly GrapeId[] Classic = [GrapeId.Riesling, GrapeId.Spaetburgunder, GrapeId.Weissburgunder, GrapeId.Lemberger, GrapeId.Silvaner];
    static readonly GrapeId[] Bulky = [GrapeId.MuellerThurgau, GrapeId.Dornfelder, GrapeId.Trollinger];

    static readonly GrapeId[] Noble = [GrapeId.Riesling, GrapeId.Spaetburgunder, GrapeId.Weissburgunder, GrapeId.Grauburgunder];

    // Laufende Zählung
    double price, credit, turns, wholesale, lastWholesale, bidRatio, export, barrique;
    int bids, hoffest, messe, social, strauss, rumours, tricks;
    bool shop;

    int won, scandals;
    (int, int) lastAuction, lastBid;
    double points, reputation;

    /// <summary>Was der Mitspieler je Nachbar im Dorf sieht (Rangliste und <c>VillageNews</c>)</summary>
    public static readonly string[] PublicNames =
    [
        "Fläche", "Bekanntheit", "Vermögen", "Siegpunkte", "Ortssorte %", "Massensorten %", "Edelsorten %", "Pilzfeste %", "Zahl der Sorten", "Anbauweise", "Preistafel", "Vinothek", "Online-Shop", "Ausbauten", "Kellermeister",
        "Medaillen", "Goldmedaillen", "Ersteigert", "Hoffeste", "Messen", "Straußwirtschaft",
    ];

    /// <summary>Auffälligkeiten, wie ein Mitspieler sie in Worte fassen würde</summary>
    public static readonly (string Name, Func<double[], bool> Holds)[] Marks =
    [
        ("Online-Shop", v => v[12] > 0), ("Weinmesse besucht", v => v[19] >= 1), ("viele Hoffeste", v => v[18] >= 5), ("überhaupt Hoffeste", v => v[18] >= 1), ("Straußwirtschaft", v => v[20] >= 1),
        ("kleine Preise", v => v[10] < 0), ("etwas höhere Preise", v => v[10] == 1), ("hohe Preise", v => v[10] == 2), ("übliche Preise", v => v[10] == 0),
        ("Bio", v => v[9] > 0), ("bunte Sorten (ab 3)", v => v[8] >= 3), ("Massensorten (ab 40 %)", v => v[5] >= 40), ("nur Riesling und Burgunder", v => v[6] >= 95),
        ("Zukauf", v => v[17] >= 1), ("mehrere Zukäufe", v => v[17] >= 2), ("ab 13 ha", v => v[0] >= 13), ("Kellermeister", v => v[14] > 0), ("Vinothek", v => v[11] > 0),
    ];

    /// <summary>Vor jedem Zugende: der eigene Zug ist gespielt, der Monat noch nicht abgerechnet</summary>
    public void Note(GameState s)
    {
        var me = s.Players.Find(p => p.Id == playerId)!;
        if (me.Bankrupt) return;
        if (s.Auction is { Phase: AuctionPhase.Live } auction && (auction.Year, auction.Month) != lastAuction)
        {
            lastAuction = (auction.Year, auction.Month);
            won += auction.Lots.Count(l => l.Leader == playerId);
        }
        // Skandal oder ertappte Sabotage: steht in der Zeitung, hier am plötzlichen Einbruch erkennbar
        if (me.Points < points - 40 || me.Reputation < reputation - 20) scandals++;
        points = me.Points; reputation = me.Reputation;

        if (Rules.CurrentPlayer(s).Id != playerId) return;
        turns++;
        price += me.PriceLevel;
        credit += me.Loan / Math.Max(1, Market.CreditLimit(me));
        if (me.WholesaleThisYear < lastWholesale) lastWholesale = 0;
        wholesale += me.WholesaleThisYear - lastWholesale;
        lastWholesale = me.WholesaleThisYear;
        if (s.Auction is { Phase: AuctionPhase.Announced } next && (next.Year, next.Month) != lastBid)
        {
            var own = next.Lots.Where(l => l.Limits.ContainsKey(playerId)).ToList();
            if (own.Count > 0) lastBid = (next.Year, next.Month);
            foreach (var lot in own) { bids++; bidRatio += lot.Limits[playerId] / lot.Estimate; }
        }
        if (me.MarketingThisMonth.Contains(MarketingKind.Hoffest)) hoffest++;
        if (me.MarketingThisMonth.Contains(MarketingKind.Messe)) messe++;
        if (me.MarketingThisMonth.Contains(MarketingKind.Social)) social++;
        if (me.StraussYear == s.Year && s.Month == 7) strauss++;
        if (me.IntrigueThisMonth) { if (s.Month == 5) rumours++; else tricks++; }
        if (me.ExportContract is not null) export++;
        barrique = Math.Max(barrique, me.BarriqueCapacityHl);
        shop = me.HasOnlineShop;
    }

    /// <summary>Was ein Mitspieler am Bildschirm sieht</summary>
    public double[] Public(GameState s)
    {
        var me = s.Players.Find(p => p.Id == playerId)!;
        var vines = me.Plots.Where(p => p.Grape is not null).ToList();
        var area = Math.Max(0.1, vines.Sum(p => p.Hectares));
        double Share(Func<GrapeId, bool> test) => 100 * vines.Where(p => test(p.Grape!.Value)).Sum(p => p.Hectares) / area;
        var local = Regions.All[me.RegionId].StartGrape;
        return
        [
            Market.TotalHectares(me), me.Reputation, Market.NetWorth(me) / 100_000, me.Points / 10, Share(g => g == local), Share(g => Bulky.Contains(g)), Share(g => Noble.Contains(g)), Share(g => Grapes.All[g].Piwi),
            vines.Select(p => p.Grape).Distinct().Count(), me.BioLabel is { } l ? (int)l + 2 : me.BioSince is not null ? 1 : 0,
            me.PriceLevel switch { <= -0.045 => -1, >= 0.195 => 2, >= 0.095 => 1, _ => 0 }, me.HasVinothek ? 1 : 0, me.HasOnlineShop ? 1 : 0, me.Buildings.Count, me.CellarMaster is null ? 0 : 1,
            me.Stats.Medals, me.Stats.GoldMedals, me.Plots.Count(p => p.BoughtFor is not null), hoffest, messe, strauss,
        ];
    }

    public static readonly string[] Names =
    [
        "Fläche ha", "Preisaufschlag %", "Kredit % vom Rahmen", "Gebot % Schätzwert", "Gebote/Jahr", "Zuschläge", "Großhandel %", "Export Monate/Jahr", "Aufträge/Jahr", "Siegel (0–3)", "Klassik % Fläche", "Masse % Fläche",
        "Sorten", "Barrique hl", "Internet %", "Messen/Jahr", "Hoffeste/Jahr", "Straußwirtsch./Jahr", "Social/Jahr", "Gerüchte/Jahr", "gepanscht/Jahr", "Sekt Jahre", "Medaillen", "Spenden", "erwischt",
    ];

    public double[] Values(GameState s)
    {
        var me = s.Players.Find(p => p.Id == playerId)!;
        var years = Math.Max(1, Match.Clock(s));
        var planted = me.Plots.Where(p => p.Grape is not null).ToList();
        var area = Math.Max(0.1, planted.Sum(p => p.Hectares));
        return
        [
            Market.TotalHectares(me), 100 * price / Math.Max(1, turns), 100 * credit / Math.Max(1, turns), bids > 0 ? 100 * bidRatio / bids : double.NaN, bids / years, won, 100 * wholesale / Math.Max(1, me.Stats.BottlesSold),
            export / 17 * 12 / years, me.Stats.OrdersDelivered / years, me.BioLabel is { } l ? (int)l + 1 : 0,
            100 * planted.Where(p => Classic.Contains(p.Grape!.Value)).Sum(p => p.Hectares) / area, 100 * planted.Where(p => Bulky.Contains(p.Grape!.Value)).Sum(p => p.Hectares) / area,
            planted.Select(p => p.Grape).Distinct().Count(), barrique, shop ? 100 : 0, messe / years, hoffest / years, strauss / years, social / years, rumours / years, tricks / years, me.SektYears, me.Stats.Medals, me.Donations, scandals,
        ];
    }
}

/// <summary>Unterscheidbarkeit: Kennzahlen je Charakter und ein einfacher Erkenner, der nur Öffentliches kennt</summary>
public static class Portrait
{
    static readonly AiProfileId[] Styles = [AiProfileId.Tradition, AiProfileId.Genossenschaft, AiProfileId.Bio, AiProfileId.Schlitzohr];

    /// <returns>Trefferquoten am Ende von Jahr 2, 3, 4 und der Partie</returns>
    public static double[] Show(Strategy[] strategies, PlannerOptions? planner, RegionId[] regions, int firstSeed, int games, int threads, bool print = true)
    {
        var n = Styles.Length;
        var values = new double[games * n][];
        var places = new RegionId[games * n];
        var views = new double[4][][];
        for (var k = 0; k < 4; k++) views[k] = new double[games * n][];
        Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
        {
            var seats = Enumerable.Range(0, n).Select(i => (i + job) % n).ToArray();
            var home = regions[job % regions.Length];
            var rng = new Random(firstSeed + job);
            var diaries = Enumerable.Range(0, n).Select(i => new Diary($"p{i + 1}")).ToArray();
            var ready = false;
            var r = Match.Play(firstSeed + job, [.. seats.Select(k => new StrategySeat($"{Styles[k]}", strategies[k], planner))],
                [.. seats.Select(_ => (job / regions.Length & 1) == 0 ? home : regions[rng.Next(regions.Length)])], watch: s =>
                {
                    if (!ready) { for (var i = 0; i < n; i++) diaries[i] = new Diary(s.Players[i].Id); ready = true; }
                    foreach (var d in diaries) d.Note(s);
                    if (s.Month == 12 && s.Year is 2 or 3 or 4)
                        for (var i = 0; i < n; i++) views[s.Year - 2][job * n + seats[i]] = diaries[i].Public(s);
                });
            for (var i = 0; i < n; i++)
            {
                places[job * n + seats[i]] = r.State.Players[i].RegionId;
                values[job * n + seats[i]] = diaries[i].Values(r.State);
                views[3][job * n + seats[i]] = diaries[i].Public(r.State);
            }
        });
        // Zu früh beendete Partien: letzter Stand zählt
        for (var k = 2; k >= 0; k--) for (var j = 0; j < views[k].Length; j++) views[k][j] ??= views[k + 1][j];
        if (print)
        {
            Console.WriteLine($"  {"Kennzahl",-22}{string.Join("", Styles.Select(x => $"{x,16}"))}");
            for (var m = 0; m < Diary.Names.Length; m++)
                Console.WriteLine($"  {Diary.Names[m],-22}{string.Join("", Enumerable.Range(0, n).Select(k => $"{values.Where((_, j) => j % n == k).Select(v => v[m]).Where(v => !double.IsNaN(v)).DefaultIfEmpty().Average(),16:0.0}"))}");
        }
        if (print)
        {
            var same = Enumerable.Range(0, games * n).ToArray();
            var home = new RegionId[games * n];
            for (var j = 0; j < home.Length; j++) home[j] = places[j];
            var least = new int[n]; Array.Fill(least, int.MaxValue); var where = new RegionId[n];
            var names = new HashSet<string>[n];
            Console.WriteLine("  Auffälligkeiten Ende Jahr 3 (Anteil der Partien in %; * hebt diesen Charakter um mindestens 40 Punkte von jedem anderen ab)");
            double[] Shares(IEnumerable<int> rows, Func<double[], bool> test) => [.. Enumerable.Range(0, n).Select(k => rows.Where(j => j % n == k).Select(j => test(views[1][j]) ? 1.0 : 0).DefaultIfEmpty().Average())];
            static bool Apart(double[] p, int k) { var rest = p.Where((_, j) => j != k).ToArray(); return p[k] - rest.Max() >= 0.4 || rest.Min() - p[k] >= 0.4; }
            foreach (var (name, holds) in Diary.Marks)
            {
                var p = Shares(same, holds);
                Console.WriteLine($"  {name,-28}{string.Join("", Enumerable.Range(0, n).Select(k => $"{100 * p[k],15:0}{(Apart(p, k) ? "*" : " ")}"))}");
            }
            foreach (var region in regions)
            {
                var rows = same.Where(j => home[j] == region).ToList();
                var counts = Enumerable.Range(0, n).Select(k => Diary.Marks.Count(m => Apart(Shares(rows, m.Holds), k))).ToArray();
                for (var k = 0; k < n; k++) if (counts[k] < least[k]) (least[k], where[k]) = (counts[k], region);
            }
            var pairs = regions.SelectMany(region =>
            {
                var rows = same.Where(j => home[j] == region).ToList();
                var shares = Diary.Marks.Select(m => Shares(rows, m.Holds)).ToArray();
                return from a in Enumerable.Range(0, n) from b in Enumerable.Range(a + 1, n - a - 1) select (Count: shares.Count(p => Math.Abs(p[a] - p[b]) >= 0.4), A: Styles[a], B: Styles[b], Region: region);
            }).OrderBy(x => x.Count).First();
            Console.WriteLine($"  Merkmale zwischen je zweien: mindestens {pairs.Count} ({pairs.A} und {pairs.B}, {pairs.Region})");
            Console.WriteLine($"  Eigene Merkmale im ungünstigsten Gebiet: {string.Join(", ", Enumerable.Range(0, n).Select(k => $"{Styles[k]} {least[k]} ({where[k]})"))}");
        }
        string[] moments = ["Ende Jahr 2", "Ende Jahr 3", "Ende Jahr 4", "Partieende"];
        var hits = new double[4];
        for (var k = 0; k < 4; k++)
        {
            var (hit, table) = Classify(views[k], n);
            hits[k] = hit;
            if (print) Console.WriteLine($"  Erkannt nur an Öffentlichem, {moments[k]}: {100 * hit:0} % (Raten 25 %)   je Charakter {string.Join(" / ", Enumerable.Range(0, n).Select(i => $"{Styles[i]} {100 * table[i, i]:0}"))}");
            if (print && k == 3)
                for (var i = 0; i < n; i++) Console.WriteLine($"    {Styles[i],-15} wird gehalten für {string.Join(", ", Enumerable.Range(0, n).Where(j => j != i).Select(j => $"{Styles[j]} {100 * table[i, j]:0} %"))}");
        }
        return hits;
    }

    /// <summary>
    /// Lineare Diskriminanzanalyse: gemeinsame Streuung, Mittelpunkt je Charakter, der nächste gewinnt. Gelernt auf der ersten,
    /// geprüft auf der zweiten Hälfte der Partien.
    /// </summary>
    static (double Hit, double[,] Table) Classify(double[][] rows, int n)
    {
        var d = rows[0].Length;
        var half = rows.Length / n / 2 * n;
        var means = new double[n][];
        for (var k = 0; k < n; k++) means[k] = [.. Enumerable.Range(0, d).Select(i => rows.Take(half).Where((_, j) => j % n == k).Average(r => r[i]))];
        var cov = new double[d, d];
        for (var j = 0; j < half; j++)
            for (var a = 0; a < d; a++)
                for (var b = 0; b < d; b++) cov[a, b] += (rows[j][a] - means[j % n][a]) * (rows[j][b] - means[j % n][b]) / half;
        for (var a = 0; a < d; a++) cov[a, a] = cov[a, a] * 1.02 + 0.02;
        var weights = means.Select(m => Solve(cov, m)).ToArray();
        var table = new double[n, n];
        var hit = 0.0;
        var tested = rows.Length - half;
        for (var j = half; j < rows.Length; j++)
        {
            var best = Enumerable.Range(0, n).MaxBy(k => Enumerable.Range(0, d).Sum(i => weights[k][i] * (rows[j][i] - means[k][i] / 2)));
            if (best == j % n) hit++;
            table[j % n, best] += (double)n / tested;
        }
        return (hit / tested, table);
    }

    static double[] Solve(double[,] matrix, double[] right)
    {
        var n = right.Length;
        var a = (double[,])matrix.Clone(); var x = (double[])right.Clone();
        for (var i = 0; i < n; i++)
            for (var k = i + 1; k < n; k++)
            {
                var f = a[k, i] / a[i, i];
                for (var j = i; j < n; j++) a[k, j] -= f * a[i, j];
                x[k] -= f * x[i];
            }
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = i + 1; j < n; j++) x[i] -= a[i, j] * x[j];
            x[i] /= a[i, i];
        }
        return x;
    }
}
