using Winzer.Engine;
using Winzer.Engine.Opponents;

namespace Winzer.Arena;

/// <summary>Messungen gegen feste Gegner und Solo-Kennzahlen</summary>
public static class Tournament
{
    static readonly AiProfileId[] Strong = [AiProfileId.Bio, AiProfileId.Tradition, AiProfileId.Schlitzohr];

    static (double Low, double High) Wilson(double wins, double n)
    {
        const double z = 1.96;
        var p = wins / n;
        var mid = (p + z * z / (2 * n)) / (1 + z * z / n);
        var half = z / (1 + z * z / n) * Math.Sqrt(p * (1 - p) / n + z * z / (4 * n * n));
        return (mid - half, mid + half);
    }

    public static string Share(double wins, double n)
    {
        var (low, high) = Wilson(wins, n);
        return $"{100 * wins / n,5:0.0} %  ({100 * low:0.0}–{100 * high:0.0}, n={n})";
    }

    /// <summary>Kandidat gegen Bio, Tradition und Schlitzohr; Sitz wechselt mit dem Startwert</summary>
    public static void VersusLegacy(Seat candidate, RegionId[] regions, int firstSeed, int seeds, int threads, bool mixed, Difficulty? difficulty, bool details = true)
    {
        var jobs = mixed ? seeds : seeds * regions.Length;
        var results = new (bool Win, bool Broke, double Years, RegionId Home, int Winner)[jobs];
        Parallel.For(0, jobs, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
        {
            var seed = firstSeed + (mixed ? job : job / regions.Length);
            var rng = new Random(seed * 7919);
            var home = mixed ? regions[rng.Next(regions.Length)] : regions[job % regions.Length];
            var chair = seed & 3;
            var seats = new Seat[4];
            var places = new RegionId[4];
            for (int i = 0, k = 0; i < 4; i++)
            {
                seats[i] = i == chair ? candidate : new LegacySeat(Strong[k++]);
                places[i] = i == chair || !mixed ? home : regions[rng.Next(regions.Length)];
            }
            var r = Match.Play(seed, seats, places, 40, 600, difficulty, chair);
            results[job] = (r.Winner == chair, r.Bankrupt[chair], r.Years, home, r.Winner);
        });
        Console.WriteLine($"{candidate.Name} gegen heute{(mixed ? ", gemischte Gebiete" : "")}{(difficulty is { } d ? $", {d}" : "")}: Siege {Share(results.Count(r => r.Win), jobs)}, pleite {100.0 * results.Count(r => r.Broke) / jobs:0.0} %, Siegjahr im Mittel {results.Where(r => r.Win).Select(r => r.Years).DefaultIfEmpty().Average():0.0}");
        if (details)
            Console.WriteLine("  " + string.Join("  ", results.GroupBy(r => r.Home).OrderBy(g => g.Key).Select(g => $"{g.Key} {100.0 * g.Count(r => r.Win) / g.Count():0}")));
    }

    /// <summary>Alle Plätze gegeneinander, jeder sitzt gleich oft auf jedem Stuhl</summary>
    public static (double[] Shares, double Years) Duel(Seat[] seats, RegionId[] regions, int firstSeed, int seeds, int threads, bool mixed, bool print = true)
    {
        var n = seats.Length;
        var jobs = seeds * regions.Length;
        var wins = new double[n]; var broke = new double[n]; var none = 0;
        var years = 0.0;
        Parallel.For(0, jobs, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
        {
            var seed = firstSeed + job;
            var rng = new Random(seed * 7919);
            var shift = job % n;
            var order = Enumerable.Range(0, n).Select(i => (i + shift) % n).ToArray();
            var home = regions[job % regions.Length];
            var r = Match.Play(seed, [.. order.Select(k => seats[k])], [.. order.Select(_ => mixed ? regions[rng.Next(regions.Length)] : home)]);
            lock (wins)
            {
                if (r.Winner >= 0) wins[order[r.Winner]]++; else none++;
                for (var i = 0; i < n; i++) if (r.Bankrupt[i]) broke[order[i]]++;
                years += r.Years;
            }
        });
        if (print)
        {
            for (var i = 0; i < n; i++) Console.WriteLine($"  {seats[i].Name,-24} Siege {Share(wins[i], jobs)}   pleite {100 * broke[i] / jobs:0.0} %");
            Console.WriteLine($"  Partiedauer im Mittel {years / jobs:0.00} Jahre{(none > 0 ? $", {none} ohne Sieger" : "")}");
        }
        return ([.. wins.Select(w => w / jobs)], years / jobs);
    }

    /// <summary>Solo: Jahre bis zum Ziel und Pleiten je Gebiet</summary>
    public static void Solo(Seat seat, RegionId[] regions, int firstSeed, int seeds, int threads, Difficulty? difficulty)
    {
        var results = new (double Years, bool Broke, bool Won)[seeds * regions.Length];
        Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
        {
            var r = Match.Play(firstSeed + job / regions.Length, [seat], [regions[job % regions.Length]], 25, 600, difficulty);
            results[job] = (r.Years, r.Bankrupt[0], r.Winner == 0);
        });
        Console.WriteLine($"{seat.Name} solo{(difficulty is { } d ? $" ({d})" : "")}: pleite {100.0 * results.Count(r => r.Broke) / results.Length:0.0} %, Ziel im Mittel nach {results.Where(r => r.Won).Average(r => r.Years):0.00} Jahren, frühestens {results.Where(r => r.Won).Min(r => r.Years):0.0}");
        for (var i = 0; i < regions.Length; i++)
        {
            var own = results.Where((_, j) => j % regions.Length == i).ToList();
            Console.WriteLine($"  {regions[i],-22} pleite {100.0 * own.Count(r => r.Broke) / own.Count,5:0.0} %   Jahre {own.Where(r => r.Won).Select(r => r.Years).DefaultIfEmpty().Average():0.00}");
        }
    }
}
