using System.Globalization;
using Winzer.Engine;
using Winzer.Engine.Opponents;

namespace Winzer.Luecken;

public static class Spielweise
{
    public static Spieler Lesen(string file)
    {
        var l = File.ReadAllLines(file);
        var knobs = l[1].Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        Array.Resize(ref knobs, Spieler.KnobCount);
        return new Spieler(Path.GetFileNameWithoutExtension(file), Strategy.Parse(l[0]), knobs);
    }

    public static void Schreiben(string file, Spieler s) =>
        File.WriteAllText(file, $"{s.Strategy}\n{string.Join(", ", s.Knobs.Select(k => k.ToString("0.###", CultureInfo.InvariantCulture)))}\n");
}

/// <summary>CMA-ES (nur Diagonale) über alle Stellschrauben des Meisters und die Zusatzknöpfe; Maß: Jahre bis 600 Punkte</summary>
public static class Suche
{
    static (double Min, double Max) Range(Knob k) => k switch
    {
        Knob.PanschBelow => (-200, 600),
        Knob.PanschMinHl => (5, 120),
        Knob.PanschPart => (0, 200),
        Knob.PanschReserve => (0, 200_000),
        Knob.PanschTries => (0, 8),
        Knob.NoShows or Knob.Sabotage or Knob.Overbid => (0, 0.4),
        Knob.SpikeSize => (20_000, 200_000),
        _ => (0, 1),
    };

    public static (Spieler Best, long Games) Laufen(Spieler start, RegionId[] regions, int threads, int seed, double seconds, double sigma)
    {
        var genes = Strategy.Count;
        var n = genes + Spieler.KnobCount;
        var low = new double[n]; var span = new double[n];
        for (var i = 0; i < n; i++)
        {
            if (i < genes) { var r = Strategy.Range((Gene)i); (low[i], span[i]) = (r.Min, r.Max - r.Min); }
            else { var (a, b) = Range((Knob)(i - genes)); (low[i], span[i]) = (a, b - a); }
        }
        var rng = new Random(seed);
        const int lambda = 32, mu = 16;
        var w = Enumerable.Range(0, mu).Select(i => Math.Log(mu + 0.5) - Math.Log(i + 1)).ToArray();
        var sum = w.Sum();
        for (var i = 0; i < mu; i++) w[i] /= sum;
        var mueff = 1 / w.Sum(x => x * x);
        var cs = (mueff + 2) / (n + mueff + 5);
        var ds = 1 + cs + 2 * Math.Max(0, Math.Sqrt((mueff - 1) / (n + 1)) - 1);
        var cmu = Math.Min(0.5, 2 * (mueff - 2 + 1 / mueff) / (Math.Pow(n + 2, 2) + mueff) * (n + 2) / 3.0);
        var chi = Math.Sqrt(n) * (1 - 1.0 / (4 * n));
        double Gauss() => Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
        // Zusatzknöpfe starten in der Mitte, damit die Suche beide Seiten sieht
        var mean = new double[n];
        var fresh = start.Knobs.All(k => k == 0);
        for (var i = 0; i < n; i++) mean[i] = i < genes ? Math.Clamp((start.Strategy.Values[i] - low[i]) / span[i], 0, 1) : fresh ? 0.45 : Math.Clamp((start.Knobs[i - genes] - low[i]) / span[i], 0, 1);
        Spieler Decode(double[] x) => new("Fund", new Strategy([.. Enumerable.Range(0, genes).Select(i => low[i] + Math.Clamp(x[i], 0, 1) * span[i])]), [.. Enumerable.Range(genes, n - genes).Select(i => low[i] + Math.Clamp(x[i], 0, 1) * span[i])]);
        var c = Enumerable.Repeat(1.0, n).ToArray();
        var ps = new double[n];
        var watch = System.Diagnostics.Stopwatch.StartNew();
        long games = 0;
        for (var g = 0; watch.Elapsed.TotalSeconds < seconds; g++)
        {
            var xs = new double[lambda][];
            for (var k = 0; k < lambda; k++)
            {
                xs[k] = new double[n];
                for (var i = 0; i < n; i++) xs[k][i] = Math.Clamp(mean[i] + (i < genes ? 1 : 2) * sigma * Math.Sqrt(c[i]) * Gauss(), 0, 1);
            }
            var first = 10_000 + rng.Next(900_000);
            var costs = xs.Select(x => Messung.Solo(Decode(x), regions, first, 2, threads, 10).Years).ToArray();
            games += lambda * 2 * regions.Length;
            var order = Enumerable.Range(0, lambda).OrderBy(k => costs[k]).ToArray();
            var old = mean;
            mean = new double[n];
            var norm = 0.0;
            for (var i = 0; i < n; i++)
            {
                var s = sigma * (i < genes ? 1 : 2);
                for (var j = 0; j < mu; j++) mean[i] += w[j] * xs[order[j]][i];
                ps[i] = (1 - cs) * ps[i] + Math.Sqrt(cs * (2 - cs) * mueff) * (mean[i] - old[i]) / s / Math.Sqrt(c[i]);
                norm += ps[i] * ps[i];
                var rank = 0.0;
                for (var j = 0; j < mu; j++) rank += w[j] * Math.Pow((xs[order[j]][i] - old[i]) / s, 2);
                c[i] = Math.Clamp((1 - cmu) * c[i] + cmu * rank, 0.01, 20);
            }
            sigma = Math.Clamp(sigma * Math.Exp(cs / ds * (Math.Sqrt(norm) / chi - 1)), 0.01, 0.3);
            if (g % 20 == 0) Console.WriteLine($"  Gen {g,4}  bester {costs[order[0]]:0.00}  Mittel {costs.Average():0.00}  sigma {sigma:0.000}");
        }
        return (Decode(mean), games);
    }
}
