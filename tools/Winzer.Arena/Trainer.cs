using Winzer.Engine;
using Winzer.Engine.Opponents;

namespace Winzer.Arena;

/// <summary>
/// Was beim Lernen zählt. Ohne <see cref="Target"/>: so schnell wie möglich ans Ziel. Mit <see cref="Target"/>: möglichst genau
/// dann ankommen (Soll-Jahr je Gebiet), also gleiche Stärke und gleiche Streuung statt Höchstleistung.
/// </summary>
/// <param name="Target">Soll-Jahre bis zum Ziel je Gebiet</param>
/// <param name="Ideal">Musterwerte des Charakters: Was an Stärke übrig ist, fließt in den Stil</param>
public sealed record Aim(IReadOnlyDictionary<RegionId, double>? Target = null, IReadOnlyDictionary<Gene, double>? Ideal = null, double IdealWeight = 0, int MaxYears = 14)
{
    /// <summary>
    /// Ankunftszeiten starker Rivalen je Gebiet, aufsteigend. Dann zählt vor allem, wie oft man vor ihnen am Ziel wäre: Partien
    /// entscheiden sich an wenigen Terminen (den Prämierungen), das sieht man im Mittelwert kaum.
    /// </summary>
    public IReadOnlyDictionary<RegionId, double[]>? Rivals { get; init; }

    /// <summary>
    /// Echte Duelle gegen diese Spielweisen statt Ankunftszeiten: Beide sitzen an einem Tisch und kommen sich bei Aufträgen, Lagen und
    /// Prämierungen in die Quere. Wer allein gleich schnell ist, kann hier trotzdem 60:40 verlieren.
    /// </summary>
    public IReadOnlyList<Strategy>? Against { get; init; }

    /// <summary>Kosten eines Duells: Niederlage, dazu der Punkteabstand, weil Sieg oder Niederlage allein zu grob ist</summary>
    public static double DuelCost(MatchResult r, int seat, double lowest)
    {
        if (r.Bankrupt[seat]) return Ruin;
        var result = r.Winner == seat ? 0 : r.Winner < 0 ? 0.5 : 1;
        return Defeat * (result + (r.Points[1 - seat] - r.Points[seat]) / 600) + 2 * Math.Clamp(1 - lowest / Cushion, 0, 1.5);
    }

    /// <summary>So viele Jahre ist eine sichere Niederlage wert</summary>
    const double Defeat = 4;

    /// <summary>Eine Pleite kostet so viel wie diese Jahre</summary>
    const double Ruin = 50;

    /// <summary>So viel Geld samt freiem Kredit soll immer da sein; darunter wird es zunehmend teuer – das warnt vor Pleiten, bevor sie eintreten</summary>
    const double Cushion = 20_000;

    /// <param name="lowest">Tiefster Stand von Konto und freiem Kredit</param>
    public double Cost(MatchResult r, RegionId region, double lowest)
    {
        if (r.Bankrupt[0]) return Ruin;
        return Pace(r, region) + 2 * Math.Clamp(1 - lowest / Cushion, 0, 1.5);
    }

    double Pace(MatchResult r, RegionId region)
    {
        var years = r.Winner == 0 ? r.Years : MaxYears + 6 * Math.Max(0, 1 - r.Points[0] / 600);
        if (Rivals is not null)
        {
            var field = Rivals[region];
            var beaten = field.Sum(t => t < years - 0.01 ? 1 : t < years + 0.01 ? 0.5 : 0);
            return Defeat * beaten / field.Length + 0.25 * years;
        }
        if (Target is null) return years;
        // Quadratischer Abstand: bestraft zugleich falsches Tempo und Streuung
        var gap = years - Target[region];
        return Math.Min(Ruin, gap * gap);
    }

    /// <summary>Abstand vom Musterbild des Charakters</summary>
    public double Pull(Strategy s) => Ideal is null || Ideal.Count == 0 ? 0 : IdealWeight * Ideal.Average(p =>
    {
        var r = Strategy.Range(p.Key);
        return Math.Pow((s[p.Key] - p.Value) / (r.Max - r.Min), 2);
    });
}

/// <summary>
/// Selbstspiel: separable CMA-ES über alle Stellschrauben. Jede Generation spielt dieselben Startwerte für alle Kandidaten,
/// damit Unterschiede von der Spielweise kommen und nicht vom Wetter. Läuft in mehreren Anläufen (Neustart mit größerer
/// Schrittweite beim bisher Besten); am Ende treten Mittelwerte mehrerer Abschnitte auf gemeinsamen neuen Startwerten an.
/// </summary>
public sealed class Trainer(RegionId[] regions, int threads)
{
    public long Games;

    /// <summary>Gelernt wird auf „Normal“, also mit 5 % weniger Erlös als in der Partie – so näht keiner auf Kante</summary>
    const Difficulty LearnAt = Difficulty.Normal;

    public double[] Evaluate(IReadOnlyList<Strategy> strategies, int firstSeed, int seeds, Aim? aim = null)
    {
        aim ??= new Aim();
        var sums = new double[strategies.Count];
        var jobs = strategies.Count * seeds * regions.Length;
        Parallel.For(0, jobs, new ParallelOptions { MaxDegreeOfParallelism = threads }, () => new double[strategies.Count], (job, _, local) =>
        {
            var k = job % strategies.Count;
            var rest = job / strategies.Count;
            var seed = firstSeed + rest / regions.Length;
            var region = regions[rest % regions.Length];
            var lowest = double.MaxValue;
            if (aim.Against is { } field)
            {
                // Gegner und Sitz hängen nur an der Partie, nicht am Kandidaten: Alle spielen dieselben Duelle
                var (rival, seat) = (new StrategySeat("r", field[(rest + seed) % field.Count]), (seed / 2 + rest) % 2);
                var own = new StrategySeat("x", strategies[k]);
                var duel = Match.Play(seed, seat == 0 ? [own, rival] : [rival, own], [region, region], aim.MaxYears,
                    watch: s => { if (s.CurrentPlayer == seat) lowest = Math.Min(lowest, s.Players[seat].Money + Market.AvailableCredit(s.Players[seat])); });
                local[k] += Aim.DuelCost(duel, seat, lowest);
                return local;
            }
            var result = Match.Play(seed, [new StrategySeat("x", strategies[k])], [region], aim.MaxYears, 600, LearnAt,
                watch: s => lowest = Math.Min(lowest, s.Players[0].Money + Market.AvailableCredit(s.Players[0])));
            local[k] += aim.Cost(result, region, lowest);
            return local;
        }, local => { lock (sums) for (var i = 0; i < sums.Length; i++) sums[i] += local[i]; });
        Interlocked.Add(ref Games, jobs);
        return [.. sums.Select((s, k) => s / (seeds * regions.Length) + aim.Pull(strategies[k]))];
    }

    /// <summary>Ankunftszeiten dieser Spielweisen je Gebiet, für <see cref="Aim.Rivals"/></summary>
    public Dictionary<RegionId, double[]> Arrivals(IReadOnlyList<Strategy> rivals, int firstSeed, int seeds)
    {
        var raw = new double[rivals.Count * seeds * regions.Length];
        Parallel.For(0, raw.Length, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
        {
            var rest = job / regions.Length;
            var r = Match.Play(firstSeed + rest / rivals.Count, [new StrategySeat("x", rivals[rest % rivals.Count])], [regions[job % regions.Length]], 14, 600, LearnAt);
            raw[job] = r.Winner == 0 ? r.Years : 99;
        });
        Interlocked.Add(ref Games, raw.Length);
        return regions.Select((region, i) => (region, raw.Where((_, j) => j % regions.Length == i).Order().ToArray())).ToDictionary(x => x.region, x => x.Item2);
    }

    /// <summary>Mittlere Jahre und Pleitenanteil je Gebiet</summary>
    public Dictionary<RegionId, (double Years, double Spread, double Broke)> Profile(Strategy strategy, int firstSeed, int seeds, int maxYears = 25, Difficulty? difficulty = null)
    {
        var raw = new (double Years, bool Broke)[seeds * regions.Length];
        Parallel.For(0, raw.Length, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
        {
            var r = Match.Play(firstSeed + job / regions.Length, [new StrategySeat("x", strategy)], [regions[job % regions.Length]], maxYears, 600, difficulty);
            raw[job] = (r.Winner == 0 ? r.Years : maxYears, r.Bankrupt[0]);
        });
        Interlocked.Add(ref Games, raw.Length);
        return regions.Select((region, i) =>
        {
            var own = raw.Where((_, j) => j % regions.Length == i).ToList();
            var ok = own.Where(x => !x.Broke).Select(x => x.Years).DefaultIfEmpty(maxYears).ToList();
            var mean = ok.Average();
            return (region, (mean, Math.Sqrt(ok.Average(y => (y - mean) * (y - mean))), own.Average(x => x.Broke ? 1.0 : 0)));
        }).ToDictionary(x => x.region, x => x.Item2);
    }

    static double Scale(int i) => Strategy.Range((Gene)i).Max - Strategy.Range((Gene)i).Min;

    /// <param name="limits">Eingeengte Bereiche je Stellschraube – so bekommt ein Gegner seinen Charakter</param>
    public (Strategy Best, double Cost) Run(Strategy start, IReadOnlyDictionary<Gene, (double Min, double Max)> limits, int seed, double seconds, int seedsPerGeneration,
        int trainFrom, int trainRange, double sigma = 0.12, Action<string>? log = null, Aim? aim = null, int restarts = 2, int finalSeeds = 40)
    {
        var n = Strategy.Count;
        var low = new double[n]; var high = new double[n];
        for (var i = 0; i < n; i++)
        {
            var r = Strategy.Range((Gene)i);
            var (min, max) = limits.TryGetValue((Gene)i, out var l) ? l : (r.Min, r.Max);
            low[i] = (min - r.Min) / Scale(i); high[i] = (max - r.Min) / Scale(i);
        }
        Strategy Decode(double[] x)
        {
            var v = new double[n];
            for (var i = 0; i < n; i++) v[i] = Strategy.Range((Gene)i).Min + Math.Clamp(x[i], low[i], high[i]) * Scale(i);
            return new Strategy(v);
        }
        var origin = new double[n];
        for (var i = 0; i < n; i++) origin[i] = Math.Clamp((start.Values[i] - Strategy.Range((Gene)i).Min) / Scale(i), low[i], high[i]);

        var rng = new Random(seed);
        var pool = new List<double[]> { origin };
        var from = origin;
        for (var run = 0; run < restarts; run++)
        {
            // Der letzte Anlauf bekommt am meisten Zeit und beginnt feiner
            var share = seconds * 0.93 * (run + 1) / (restarts * (restarts + 1) / 2.0);
            pool.AddRange(Climb(from, low, high, rng, share, seedsPerGeneration, trainFrom, trainRange, run == 0 ? sigma : sigma * 0.7, Decode, aim ?? new Aim(), log));
            if (run == restarts - 1) break;
            var middle = Evaluate([.. pool.Select(Decode)], trainFrom + trainRange + 500, Math.Max(4, finalSeeds / 3), aim);
            from = pool[Array.IndexOf(middle, middle.Min())];
        }
        // Endauswahl: Vorrunde für alle, Schlussrunde für die besten vier – alle auf denselben neuen Startwerten
        var first = Evaluate([.. pool.Select(Decode)], trainFrom + trainRange + 1000, Math.Max(4, finalSeeds / 2), aim);
        var finalists = Enumerable.Range(0, pool.Count).OrderBy(k => first[k]).Take(4).Select(k => Decode(pool[k])).ToArray();
        var last = Evaluate(finalists, trainFrom + trainRange + 2000, finalSeeds * 2, aim);
        var best = Array.IndexOf(last, last.Min());
        return (finalists[best], last[best]);
    }

    /// <summary>Ein Anlauf; liefert den Endstand und die Mittel über die letzten Abschnitte als Kandidaten</summary>
    List<double[]> Climb(double[] origin, double[] low, double[] high, Random rng, double seconds, int seedsPerGeneration, int trainFrom, int trainRange,
        double sigma, Func<double[], Strategy> decode, Aim aim, Action<string>? log)
    {
        var n = origin.Length;
        const int lambda = 32, mu = lambda / 2;
        var weights = Enumerable.Range(0, mu).Select(i => Math.Log(mu + 0.5) - Math.Log(i + 1)).ToArray();
        var total = weights.Sum();
        for (var i = 0; i < mu; i++) weights[i] /= total;
        var mueff = 1 / weights.Sum(w => w * w);
        var cs = (mueff + 2) / (n + mueff + 5);
        var ds = 1 + 2 * Math.Max(0, Math.Sqrt((mueff - 1) / (n + 1)) - 1) + cs;
        var cc = (4 + mueff / n) / (n + 4 + 2 * mueff / n);
        var c1 = 2 / (Math.Pow(n + 1.3, 2) + mueff);
        var cmu = Math.Min(1 - c1, 2 * (mueff - 2 + 1 / mueff) / (Math.Pow(n + 2, 2) + mueff));
        c1 *= (n + 2) / 3.0; cmu = Math.Min(1 - c1, cmu * (n + 2) / 3.0);
        var chi = Math.Sqrt(n) * (1 - 1.0 / (4 * n) + 1.0 / (21.0 * n * n));

        var mean = (double[])origin.Clone();
        var c = Enumerable.Repeat(1.0, n).ToArray();
        var ps = new double[n]; var pc = new double[n];
        double Gauss() => Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
        var averages = new List<double[]>();
        var sum = new double[n]; var summed = 0;
        const int sections = 6; // die letzten drei liefern Mittelwerte
        var section = 0;

        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var g = 0; watch.Elapsed.TotalSeconds < seconds; g++)
        {
            var xs = new double[lambda][];
            for (var k = 0; k < lambda; k++)
            {
                xs[k] = new double[n];
                for (var i = 0; i < n; i++) xs[k][i] = Math.Clamp(mean[i] + sigma * Math.Sqrt(c[i]) * Gauss(), low[i], high[i]);
            }
            var costs = Evaluate([.. xs.Select(decode)], trainFrom + rng.Next(trainRange), seedsPerGeneration, aim);
            var order = Enumerable.Range(0, lambda).OrderBy(k => costs[k]).ToArray();
            var old = mean;
            mean = new double[n];
            for (var i = 0; i < n; i++) for (var j = 0; j < mu; j++) mean[i] += weights[j] * xs[order[j]][i];
            var norm = 0.0;
            for (var i = 0; i < n; i++)
            {
                var y = (mean[i] - old[i]) / sigma;
                ps[i] = (1 - cs) * ps[i] + Math.Sqrt(cs * (2 - cs) * mueff) * y / Math.Sqrt(c[i]);
                norm += ps[i] * ps[i];
            }
            norm = Math.Sqrt(norm);
            var hs = norm / Math.Sqrt(1 - Math.Pow(1 - cs, 2 * (g + 1))) < (1.4 + 2.0 / (n + 1)) * chi ? 1 : 0;
            for (var i = 0; i < n; i++)
            {
                pc[i] = (1 - cc) * pc[i] + hs * Math.Sqrt(cc * (2 - cc) * mueff) * (mean[i] - old[i]) / sigma;
                var rank = 0.0;
                for (var j = 0; j < mu; j++) rank += weights[j] * Math.Pow((xs[order[j]][i] - old[i]) / sigma, 2);
                c[i] = Math.Clamp((1 - c1 - cmu) * c[i] + c1 * pc[i] * pc[i] + cmu * rank, 0.01, 20);
            }
            sigma = Math.Clamp(sigma * Math.Exp(cs / ds * (norm / chi - 1)), 0.01, 0.3);
            for (var i = 0; i < n; i++) sum[i] += mean[i];
            summed++;
            var now = (int)(watch.Elapsed.TotalSeconds / seconds * sections);
            if (now > section)
            {
                if (section >= sections - 3) averages.Add([.. sum.Select(v => v / summed)]);
                Array.Clear(sum); summed = 0; section = now;
            }
            if (g % 20 == 0) log?.Invoke($"  Gen {g,4} {watch.Elapsed.TotalSeconds,5:0} s  bester {costs[order[0]]:0.000}  Mittel {costs.Average():0.000}  sigma {sigma:0.000}  Partien {Games}");
        }
        averages.Add(mean);
        return averages;
    }
}
