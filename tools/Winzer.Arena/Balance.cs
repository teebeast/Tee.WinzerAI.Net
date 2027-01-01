using System.Diagnostics;
using Winzer.Engine;
using Winzer.Engine.Opponents;

namespace Winzer.Arena;

/// <summary>
/// Lernt die vier Charaktere einer Stufe und gleicht sie aus. Sechs Schritte, jeder für sich wiederholbar; Zwischenstände liegen
/// in <c>ordner/arbeit</c>, das Ergebnis als <c>Charakter-Stufe.txt</c> im Ordner (für „write“).
/// <list type="number">
/// <item>schnell: jeder Charakter lernt, so schnell zu sein, wie seine Grenzen es zulassen</item>
/// <item>soll: gemeinsame Soll-Jahre je Gebiet – was der langsamste Charakter schafft, mindestens der Wert der Stufe</item>
/// <item>ziel: jeder lernt, genau dann anzukommen (Fassung „ziel“) und etwas später („gemach“); übrige Stärke fließt in den Stil</item>
/// <item>regler: ein Regler je Charakter blendet schnell → ziel → gemach über, bis die Siegquoten im Turnier gleich sind</item>
/// <item>feinschliff: 33 Spielarten je Charakter rund um den Regler; es bleiben die, mit denen die Siegquoten aufgehen</item>
/// <item>probe: Siegquoten im selben und in gemischten Gebieten, Jahre, Pleiten auf „Normal“ mit unbenutzten Startwerten</item>
/// </list>
/// Beim Meister folgt „planer“: der Regler läuft mit Vorausplanung in kleineren Stichproben nach.
/// </summary>
/// <param name="pace">Eigener Zielwert für die Zeit des Schnellsten zu viert (Jahre); sonst gilt <see cref="RaceYears"/></param>
public sealed class Balance(string folder, RegionId[] regions, int threads, double? pace = null)
{
    public static readonly AiProfileId[] Styles = [AiProfileId.Tradition, AiProfileId.Genossenschaft, AiProfileId.Bio, AiProfileId.Schlitzohr];

    /// <summary>
    /// Stellschraube der Schwierigkeit: So viele Jahre braucht der Schnellste, wenn alle vier Charaktere im selben Gebiet gegeneinander
    /// spielen. 0 = so schnell, wie der langsamste Charakter es zulässt.
    /// </summary>
    public static double RaceYears(AiLevel level) => level switch { AiLevel.Anfaenger => 7.75, AiLevel.Fortgeschritten => 6.45, AiLevel.Koenner => 5.4, _ => 0 };

    double Race(AiLevel level) => pace ?? RaceYears(level);

    // Lernen und Einstellen nur auf Startwerten bis 999.999, Messen ab 5.000.000
    const int LearnFrom = 10_000, LearnRange = 500_000, ProfileFrom = 560_000, TuneFrom = 600_000, ProbeFrom = 5_000_000;

    readonly string work = Path.Combine(folder, "arbeit");
    readonly Trainer trainer = new(regions, threads);

    string Draft(AiLevel level, AiProfileId style, string kind) => Path.Combine(work, $"{style}-{level}-{kind}.txt");
    string Final(AiLevel level, AiProfileId style) => Path.Combine(folder, $"{style}-{level}.txt");
    static Strategy Load(string path) => Strategy.Parse(File.ReadLines(path).First(l => l.Length > 0 && l[0] != '#'));
    static void Save(string path, Strategy s, string note) => File.WriteAllText(path, $"# {note}\n{s}\n");
    static int MaxYears(AiLevel level) => level == AiLevel.Anfaenger ? 18 : 14;

    public void Fast(AiLevel level, AiProfileId style, double seconds, int seed)
    {
        Directory.CreateDirectory(work);
        var path = Draft(level, style, "schnell");
        var start = File.Exists(path) ? Load(path) : Characters.StrategyFor(style, level);
        var (best, cost) = trainer.Run(start, Characters.Limits(style, level), seed, seconds, 1, LearnFrom, LearnRange, aim: new Aim(MaxYears: MaxYears(level)));
        Save(path, best, $"{cost:0.000}");
        Console.WriteLine($"  schnell  {style,-15} {cost:0.00} Jahre (samt Pleitenaufschlag)");
    }

    public void SetTarget(AiLevel level)
    {
        var profiles = Styles.Select(s => trainer.Profile(Load(Draft(level, s, "schnell")), ProfileFrom, 60, 25, Difficulty.Normal)).ToArray();
        var means = profiles.Select(p => p.Values.Average(v => v.Years)).ToArray();
        // Der Schnellste von vieren ist rund 8 % früher am Ziel als jeder für sich; genau stellt es der Regler ein
        var target = Math.Max(Race(level) * 1.08, means.Max());
        // Schwere Gebiete dauern für alle länger: Das Verhältnis zum Mittel bleibt
        var perRegion = regions.ToDictionary(r => r, r => target * profiles.Average(p => p[r].Years) / means.Average());
        File.WriteAllLines(Path.Combine(work, $"soll-{level}.txt"), perRegion.Select(p => $"{p.Key} {p.Value:0.000}"));
        Console.WriteLine($"  soll     {target:0.00} Jahre; frei schaffen sie {string.Join(", ", Styles.Select((s, i) => $"{s} {means[i]:0.00}"))}");
    }

    Dictionary<RegionId, double> Target(AiLevel level) => File.ReadLines(Path.Combine(work, $"soll-{level}.txt")).Select(l => l.Split(' ')).ToDictionary(p => Enum.Parse<RegionId>(p[0]), p => double.Parse(p[1]));

    /// <param name="slow">„gemach“: ein Zehntel später als das Soll</param>
    public void Shape(AiLevel level, AiProfileId style, bool slow, double seconds, int seed)
    {
        var target = Target(level).ToDictionary(p => p.Key, p => p.Value * (slow ? 1.12 : 1));
        var start = Load(Draft(level, style, slow ? "ziel" : "schnell"));
        var aim = new Aim(target, Characters.Ideal(style, level), 6, MaxYears(level) + 2);
        var (best, cost) = trainer.Run(start, Characters.Limits(style, level), seed + 7, seconds, 1, LearnFrom, LearnRange, 0.1, aim: aim, restarts: 1);
        var profile = trainer.Profile(best, ProfileFrom, 40, 25, Difficulty.Normal);
        var kind = slow ? "gemach" : "ziel";
        Save(Draft(level, style, kind), best, $"{cost:0.000}");
        Console.WriteLine($"  {kind,-8} {style,-15} {profile.Values.Average(v => v.Years):0.00} Jahre (Soll {target.Values.Average():0.00}), Streuung {profile.Values.Average(v => v.Spread):0.00}, pleite {100 * profile.Values.Average(v => v.Broke):0.0} %");
    }

    /// <summary>Überblendung: 0 = schnell, 1 = ziel, 2 = gemach</summary>
    Strategy Blend(AiLevel level, AiProfileId style, double t)
    {
        t = Math.Clamp(t, 0, 2);
        var (a, b) = t <= 1 ? (Load(Draft(level, style, "schnell")), Load(Draft(level, style, "ziel"))) : (Load(Draft(level, style, "ziel")), Load(Draft(level, style, "gemach")));
        var w = t <= 1 ? t : t - 1;
        return new Strategy([.. a.Values.Zip(b.Values, (x, y) => x + w * (y - x))]);
    }

    double lastYears;

    /// <summary>Siegquoten: die halbe Stichprobe im selben Gebiet, die halbe gemischt</summary>
    double[][] Race(Strategy[] strategies, PlannerOptions? planner, int from, int gamesEach, bool print = false)
    {
        var seats = Styles.Select((s, i) => (Seat)new StrategySeat($"{s}", strategies[i], planner)).ToArray();
        var seeds = Math.Max(1, gamesEach / regions.Length);
        var result = new double[2][];
        foreach (var mixed in new[] { false, true })
        {
            if (print) Console.WriteLine(mixed ? "  gemischte Gebiete" : "  selbes Gebiet");
            var (wins, years) = Tournament.Duel(seats, regions, from + (mixed ? 100_000 : 0), seeds, threads, mixed, print);
            result[mixed ? 1 : 0] = wins;
            if (!mixed) lastYears = years;
        }
        return result;
    }

    /// <summary>Reglerstellungen je Charakter: 0 = schnell, 16 = ziel, 32 = gemach. Fein genug, dass nicht mehrere Schwellen zugleich kippen.</summary>
    const int Stops = 33, Unit = 16;

    /// <summary>Alle Turnierpartien des Ausgleichs: wer mit welcher Reglerstellung antrat und wer gewann</summary>
    readonly List<(int[] Stops, bool Mixed, int Winner, double Years)> games = [];

    /// <summary>Spielt Partien, bis die Zahl oder die Zeit erreicht ist; die Reglerstellungen bestimmt <paramref name="pick"/> je Partie</summary>
    double[][] Play(Strategy[,] pool, PlannerOptions? planner, ref int seed, int count, double seconds, Func<Random, int[]> pick)
    {
        var from = seed;
        seed += count;
        var watch = Stopwatch.StartNew();
        var wins = new double[2][]; wins[0] = new double[4]; wins[1] = new double[4];
        var total = new int[2];
        Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
        {
            if (watch.Elapsed.TotalSeconds > seconds) return;
            var rng = new Random((from + job) * 7919);
            var stops = pick(rng);
            var mixed = (job & 1) == 1;
            var chair = rng.Next(4);
            var home = regions[job / 2 % regions.Length];
            var order = Enumerable.Range(0, 4).Select(i => (i + chair) % 4).ToArray();
            var r = Match.Play(from + job, [.. order.Select(k => new StrategySeat("x", pool[k, stops[k]], planner))], [.. order.Select(_ => mixed ? regions[rng.Next(regions.Length)] : home)]);
            lock (games)
            {
                total[mixed ? 1 : 0]++;
                if (r.Winner < 0) return;
                games.Add((stops, mixed, order[r.Winner], r.Years));
                wins[mixed ? 1 : 0][order[r.Winner]]++;
            }
        });
        for (var m = 0; m < 2; m++) for (var i = 0; i < 4; i++) wins[m][i] /= Math.Max(1, total[m]);
        return wins;
    }

    /// <summary>
    /// Stärke jeder Reglerstellung aus allen Partien (Bradley-Terry für vier Teilnehmer): Die Siegchance ist die eigene Stärke
    /// geteilt durch die Summe am Tisch. Nachbarstellungen stützen einander ein wenig, damit Glück nicht zählt.
    /// </summary>
    double[,,] Fit(double[,,]? prior, double priorGames, int[]? center = null, int reach = Stops)
    {
        var g = new double[2, 4, Stops];
        // Wie viele Partien jeder Charakter gewann und wie viele nach Vorwissen zu erwarten waren, für beide Spielarten zusammen
        var won = new double[2, 4]; var due = new double[2, 4];
        // Mit Vorwissen hängen beide Spielarten am selben Faktor je Charakter: mehrmals abwechselnd rechnen
        for (var turn = 0; turn < (prior is null ? 2 : 12); turn++)
        {
            var m = turn & 1;
            for (var i = 0; i < 4; i++) for (var k = 0; k < Stops; k++) g[m, i, k] = prior?[m, i, k] ?? 1;
            // Weit entfernte Stellungen verfälschen das Bild: Dort entscheidet der Abstand, nicht die Stärke
            var own = games.Where(x => x.Mixed == (m == 1) && (center is null || Enumerable.Range(0, 4).All(i => Math.Abs(x.Stops[i] - center[i]) <= reach))).ToList();
            for (var step = 0; step < 60; step++)
            {
                var wins = new double[4, Stops]; var share = new double[4, Stops];
                foreach (var (stops, _, winner, _) in own)
                {
                    var sum = 0.0;
                    for (var i = 0; i < 4; i++) sum += g[m, i, stops[i]];
                    wins[winner, stops[winner]]++;
                    for (var i = 0; i < 4; i++) share[i, stops[i]] += 1 / sum;
                }
                for (var i = 0; i < 4; i++)
                {
                    var level = 1.0;
                    if (prior is not null)
                    {
                        // Vorwissen gilt bis auf einen gemeinsamen Faktor je Charakter; der bleibt nahe 1, bis genug Partien dagegen sprechen
                        (won[m, i], due[m, i]) = (0, 0);
                        for (var k = 0; k < Stops; k++) { won[m, i] += wins[i, k]; due[m, i] += share[i, k] * prior[m, i, k]; }
                        level = (won[0, i] + won[1, i] + 15) / (due[0, i] + due[1, i] + 15);
                    }
                    var old = Enumerable.Range(0, Stops).Select(k => g[m, i, k]).ToArray();
                    for (var k = 0; k < Stops; k++)
                    {
                        var near = prior is not null ? prior[m, i, k] * level : (old[Math.Max(0, k - 1)] + old[Math.Min(Stops - 1, k + 1)]) / 2;
                        // Vorwissen im Wert von priorGames Partien, in denen vier Gleichstarke am Tisch saßen
                        g[m, i, k] = (wins[i, k] + priorGames / 4) / (share[i, k] + priorGames / 4 / near);
                    }
                }
                var mean = 0.0;
                for (var i = 0; i < 4; i++) for (var k = 0; k < Stops; k++) mean += g[m, i, k] / (4 * Stops);
                for (var i = 0; i < 4; i++) for (var k = 0; k < Stops; k++) g[m, i, k] /= mean;
            }
        }
        return g;
    }

    static double[][] Expect(double[,,] g, int[] stops) => [.. Enumerable.Range(0, 2).Select(m =>
    {
        var sum = Enumerable.Range(0, 4).Sum(i => g[m, i, stops[i]]);
        return Enumerable.Range(0, 4).Select(i => g[m, i, stops[i]] / sum).ToArray();
    })];

    /// <summary>Abstand von „jeder ein Viertel“; der größte Ausreißer zählt besonders</summary>
    static double Miss(double[][] wins) => wins.Sum(w => w.Sum(p => (p - 0.25) * (p - 0.25))) + 4 * Math.Pow(wins.Max(w => w.Max(p => Math.Abs(p - 0.25))), 2);

    /// <summary>Ausgewogenste Stellungen, bei gleicher Güte die nächste am Soll</summary>
    /// <param name="risk">Pleitenanteil auf „Normal“ im schwersten Gebiet je Stellung</param>
    /// <param name="reachable">Falls angegeben: beste Güte, die mit dieser Stellung noch möglich ist (vorher mit großen Werten füllen)</param>
    /// <param name="center">Nur Stellungen in der Nähe davon, weiter weg fehlen Partien</param>
    static int[] Choose(double[,,] g, double[,] years, double[,] risk, double target, int[]? center = null, int reach = Stops, double[,]? reachable = null)
    {
        int From(int i) => center is null ? 0 : Math.Max(0, center[i] - reach);
        int To(int i) => center is null ? Stops : Math.Min(Stops, center[i] + reach + 1);
        double Danger(int i, int k) => Math.Pow(Math.Max(0, risk[i, k] - 0.02), 2) * 20;
        int[] best = [Unit, Unit, Unit, Unit];
        var least = double.MaxValue;
        var danger = new double[4, Stops];
        for (var i = 0; i < 4; i++) for (var k = 0; k < Stops; k++) danger[i, k] = Danger(i, k);
        for (var a = From(0); a < To(0); a++)
            for (var b = From(1); b < To(1); b++)
                for (var c = From(2); c < To(2); c++)
                    for (var d = From(3); d < To(3); d++)
                    {
                        double squares = 0, worst = 0;
                        for (var m = 0; m < 2; m++)
                        {
                            double w = g[m, 0, a], x = g[m, 1, b], y = g[m, 2, c], z = g[m, 3, d], sum = w + x + y + z;
                            w = w / sum - 0.25; x = x / sum - 0.25; y = y / sum - 0.25; z = z / sum - 0.25;
                            squares += w * w + x * x + y * y + z * z;
                            worst = Math.Max(worst, Math.Max(Math.Max(w * w, x * x), Math.Max(y * y, z * z)));
                        }
                        var late = (years[0, a] + years[1, b] + years[2, c] + years[3, d]) / 4 - target;
                        var cost = squares + 4 * worst + 0.2 * late * late + danger[0, a] + danger[1, b] + danger[2, c] + danger[3, d];
                        if (cost < least) (least, best) = (cost, [a, b, c, d]);
                        if (reachable is null) continue;
                        if (cost < reachable[0, a]) reachable[0, a] = cost;
                        if (cost < reachable[1, b]) reachable[1, b] = cost;
                        if (cost < reachable[2, c]) reachable[2, c] = cost;
                        if (cost < reachable[3, d]) reachable[3, d] = cost;
                    }
        return best;
    }

    /// <summary>Jahre und Pleitenrisiko (schwerstes Gebiet) jeder Stellung aus Einzelpartien auf „Normal“</summary>
    /// <param name="near">So viele Nachbarstellungen mitteln – seltene Pleiten brauchen viele Partien</param>
    (double[,] Years, double[,] Risk) Survey(Strategy[,] pool, int seeds, int near)
    {
        var years = new double[4, Stops]; var risk = new double[4, Stops];
        for (var i = 0; i < 4; i++)
        {
            var row = Enumerable.Range(0, Stops).Select(k => trainer.Profile(pool[i, k], ProfileFrom + 5_000, seeds, 25, Difficulty.Normal)).ToArray();
            for (var k = 0; k < Stops; k++)
            {
                years[i, k] = row[k].Values.Average(v => v.Years);
                risk[i, k] = regions.Max(r => Enumerable.Range(0, Stops).Where(n => Math.Abs(n - k) <= near).Average(n => row[n][r].Broke));
            }
        }
        return (years, risk);
    }

    /// <summary>Stellt die Regler so, dass die Siegquoten im Turnier gleich sind</summary>
    /// <param name="scout">Partien mit zufälligen Reglerstellungen, um jede Stellung kennenzulernen</param>
    public void Tune(AiLevel level, int scout, double seconds)
    {
        games.Clear();
        var pool = new Strategy[4, Stops];
        for (var i = 0; i < 4; i++) for (var k = 0; k < Stops; k++) pool[i, k] = Blend(level, Styles[i], (double)k / Unit);
        var (years, risk) = Survey(pool, 30, 2);
        var seed = TuneFrom;
        const int weight = 40;
        Play(pool, null, ref seed, scout, seconds, rng => [rng.Next(Stops), rng.Next(Stops), rng.Next(Stops), rng.Next(Stops)]);
        var g = Fit(null, weight);
        // Aus den gespielten Partien: Um wie viel ist der Schnellste zu viert früher da als die vier im Mittel allein?
        double Solo() => Race(level) <= 0 ? Target(level).Values.Average()
            : Race(level) + games.Where(x => !x.Mixed).Average(x => Enumerable.Range(0, 4).Average(i => years[i, x.Stops[i]]) - x.Years);
        // Partien mit weit gestreuten Stellungen entscheidet der Ausreißer; darum zählt nach der ersten Runde nur noch die Gegenprobe
        var target = Solo();
        // Dann immer dichter um die beste Stellung herum
        var center = Choose(g, years, risk, target);
        for (var i = 0; i < 2; i++)
        {
            var known = games.Count;
            Play(pool, null, ref seed, scout, seconds, rng => [.. center.Select(c => Math.Clamp(c + rng.Next(-3, 4), 0, Stops - 1))]);
            if (Race(level) > 0)
                target = Race(level) + games.Skip(known).Where(x => !x.Mixed).Average(x => Enumerable.Range(0, 4).Average(k => years[k, x.Stops[k]]) - x.Years);
            g = Fit(null, weight, center, 6);
            Console.WriteLine($"  suche    um {string.Join(" ", center.Select(c => $"{(double)c / Unit:0.00}"))}: Schnellster {games.Skip(known).Where(x => !x.Mixed).Average(x => x.Years):0.00} Jahre");
            center = Choose(g, years, risk, target, center, 4);
        }
        var expected = Expect(g, center);
        Console.WriteLine($"  regler   {string.Join("  ", Styles.Select((x, i) => $"{x} {(double)center[i] / Unit:0.00} (erwartet {100 * expected[0][i]:0}/{100 * expected[1][i]:0} %)"))}");
        File.WriteAllText(ChoiceFile(level), string.Join(" ", center));
    }

    /// <summary>
    /// Feinschliff: Der Regler springt, sobald eine Schwelle kippt. Darum treten je Charakter 33 Spielarten rund um seine Stellung an –
    /// jede Stellschraube für sich irgendwo zwischen den gelernten Fassungen – und nach und nach bleiben die, mit denen es aufgeht.
    /// </summary>
    public void Polish(AiLevel level, int size, double seconds)
    {
        Strategy[]? champions = null;
        var least = 1.0;
        for (var pass = 0; pass < 4; pass++)
        {
            // Gespeichert wird nur, was besser aufgeht als alles davor
            var (found, miss) = PolishOnce(level, size, seconds, pass, champions, least);
            if (miss < least) (champions, least) = (found, miss);
            if (least < 0.03) break;
        }
    }

    /// <returns>Die gewählten Spielarten und der größte erwartete Abstand von einem Viertel</returns>
    (Strategy[] Champions, double Miss) PolishOnce(AiLevel level, int size, double seconds, int pass, Strategy[]? champions, double least)
    {
        games.Clear();
        var center = File.ReadAllText(ChoiceFile(level)).Split(' ').Select(int.Parse).ToArray();
        var rng0 = new Random(4711 + pass);
        var pool = new Strategy[4, Stops];
        for (var i = 0; champions is not null && i < 4; i++)
        {
            // Weitere Runden: die beste Fassung, bei der nach und nach mehr Stellschrauben schneller oder gemächlicher stehen
            Strategy[] ends = [Blend(level, Styles[i], 0), Blend(level, Styles[i], 2)];
            for (var k = 0; k < Stops; k++)
            {
                var (end, share) = (ends[k & 1], (k + 1) / 2 / 20.0);
                pool[i, k] = new Strategy([.. champions[i].Values.Select((v, x) => rng0.NextDouble() < share ? v + (0.3 + 0.7 * rng0.NextDouble()) * (end.Values[x] - v) : v)]);
            }
        }
        for (var i = 0; champions is null && i < 4; i++)
        {
            var around = Enumerable.Range(-6, 13).Select(d => Blend(level, Styles[i], Math.Clamp(center[i] + d, 0, Stops - 1) / (double)Unit)).ToArray();
            for (var k = 0; k < Stops; k++)
                pool[i, k] = k < 9 ? around[k + 2] : new Strategy([.. Enumerable.Range(0, Strategy.Count).Select(x => around[rng0.Next(around.Length)].Values[x])]);
        }
        var (years, risk) = Survey(pool, 25, 0);
        // Zu wenige Partien für seltene Pleiten: Erst die engere Wahl wird genau geprüft
        for (var i = 0; i < 4; i++) for (var k = 0; k < Stops; k++) risk[i, k] *= 0.5;
        var seed = TuneFrom + 60_000 + pass * 30_000;
        var even = new double[2, 4, Stops];
        for (var i = 0; i < 4; i++) for (var k = 0; k < Stops; k++) even[0, i, k] = even[1, i, k] = 1;
        var arms = Enumerable.Range(0, 4).Select(_ => Enumerable.Range(0, Stops).ToArray()).ToArray();
        var target = Target(level).Values.Average();
        double[,,] g = even;
        var miss = 1.0;
        foreach (var keep in new[] { 12, 5, 1 })
        {
            var known = games.Count;
            Play(pool, null, ref seed, size, seconds, rng => [.. arms.Select(a => a[rng.Next(a.Length)])]);
            var recent = games.Skip(known).Where(x => !x.Mixed).ToList();
            if (Race(level) > 0) target = Race(level) + recent.Average(x => Enumerable.Range(0, 4).Average(k => years[k, x.Stops[k]]) - x.Years);
            g = Fit(even, 40);
            // Was nicht mehr mitspielt, darf nicht gewählt werden
            for (var i = 0; i < 4; i++) for (var k = 0; k < Stops; k++) if (!arms[i].Contains(k)) risk[i, k] = 9;
            var reachable = new double[4, Stops];
            for (var i = 0; i < 4; i++) for (var k = 0; k < Stops; k++) reachable[i, k] = double.MaxValue;
            center = Choose(g, years, risk, target, reachable: reachable);
            var expected = Expect(g, center);
            Console.WriteLine($"  feld     {arms.Max(a => a.Length),2} Spielarten je Charakter, erwartet {string.Join("  ", Styles.Select((s, i) => $"{s} {100 * expected[0][i]:0.0}/{100 * expected[1][i]:0.0} %"))}; Schnellster {recent.Average(x => x.Years):0.00} Jahre");
            miss = expected.Max(w => w.Max(p => Math.Abs(p - 0.25)));
            if (keep == 1) break;
            arms = [.. Enumerable.Range(0, 4).Select(i => arms[i].OrderBy(k => reachable[i, k]).Take(keep).ToArray())];
            if (keep == 12)
                for (var i = 0; i < 4; i++) foreach (var k in arms[i])
                {
                    var profile = trainer.Profile(pool[i, k], ProfileFrom + 6_000, 120, 25, Difficulty.Normal);
                    (years[i, k], risk[i, k]) = (profile.Values.Average(v => v.Years), profile.Values.Max(v => v.Broke));
                }
        }
        var chosen = Enumerable.Range(0, 4).Select(i => pool[i, center[i]]).ToArray();
        if (miss >= least) return (chosen, miss);
        SaveField(level, pool, years, risk, g, center);
        for (var i = 0; i < 4; i++) Save(Final(level, Styles[i]), pool[i, center[i]], $"ausgeglichen, Pleiten auf Normal im schwersten Gebiet {100 * risk[i, center[i]]:0.0} %");
        File.Delete(PlannerGames(level));
        File.Delete(PlannerProbe(level));
        return (chosen, miss);
    }

    /// <summary>Spielarten samt gemessener Stärke – Grundlage für das Nachstellen mit Planer</summary>
    void SaveField(AiLevel level, Strategy[,] pool, double[,] years, double[,] risk, double[,,] g, int[] center) =>
        File.WriteAllLines(Path.Combine(work, $"feld-{level}.txt"), Enumerable.Range(0, 4 * Stops).Select(n => (I: n / Stops, K: n % Stops)).Select(x =>
            $"{years[x.I, x.K]:0.0000} {risk[x.I, x.K]:0.0000} {g[0, x.I, x.K]:0.000000} {g[1, x.I, x.K]:0.000000} {(center[x.I] == x.K ? 1 : 0)}|{pool[x.I, x.K]}"));

    (Strategy[,] Pool, double[,] Years, double[,] Risk, double[,,] Strength, int[] Center) LoadField(AiLevel level)
    {
        var pool = new Strategy[4, Stops]; var years = new double[4, Stops]; var risk = new double[4, Stops]; var g = new double[2, 4, Stops]; var center = new int[4];
        foreach (var (line, n) in File.ReadLines(Path.Combine(work, $"feld-{level}.txt")).Select((l, n) => (l, n)))
        {
            var (i, k) = (n / Stops, n % Stops);
            var parts = line.Split('|');
            var v = parts[0].Split(' ').Select(double.Parse).ToArray();
            (years[i, k], risk[i, k], g[0, i, k], g[1, i, k]) = (v[0], v[1], v[2], v[3]);
            if (v[4] > 0) center[i] = k;
            pool[i, k] = Strategy.Parse(parts[1]);
        }
        return (pool, years, risk, g, center);
    }

    string ChoiceFile(AiLevel level) => Path.Combine(work, $"regler-{level}.txt");
    string PlannerGames(AiLevel level) => Path.Combine(work, $"planerpartien-{level}.txt");

    /// <summary>
    /// Nachstellen mit Vorausplanung. Solche Partien sind tausendmal teurer: Die Form der Stärkekurven stammt deshalb aus dem
    /// Ausgleich ohne Planer, gelernt wird nur, um wie viel der Planer jeden Charakter verschiebt. Jeder Aufruf spielt
    /// <paramref name="seconds"/> lang weiter, sammelt die Partien in einer Datei und stellt neu ein.
    /// </summary>
    public void TunePlanner(AiLevel level, PlannerOptions planner, double seconds)
    {
        games.Clear();
        if (File.Exists(PlannerGames(level)))
            games.AddRange(File.ReadLines(PlannerGames(level)).Select(l => l.Split(' ').Select(int.Parse).ToArray()).Select(v => (v[..4], v[4] == 1, v[5], 0.0)));
        var before = games.Count;
        var (pool, years, risk, prior, usual) = LoadField(level);
        // Mit Planer sind auch die im Feinschliff ausgeschiedenen Spielarten wieder im Rennen: Der Planer kann einen Charakter weit verschieben
        for (var i = 0; i < 4; i++) for (var k = 0; k < Stops; k++) if (risk[i, k] >= 9) risk[i, k] = 0.03;
        var target = Target(level).Values.Average();
        const int weight = 60;
        var reachable = new double[4, Stops];
        for (var i = 0; i < 4; i++) for (var k = 0; k < Stops; k++) reachable[i, k] = double.MaxValue;
        Choose(before == 0 ? prior : Fit(prior, weight), years, risk, target, reachable: reachable);
        var arms = Enumerable.Range(0, 4).Select(i => before == 0 ? [usual[i]] : Enumerable.Range(0, Stops).OrderBy(k => reachable[i, k]).Take(5).ToArray()).ToArray();
        var seed = TuneFrom + 200_000 + before * 2;
        Play(pool, planner, ref seed, 100_000, seconds, rng => [.. arms.Select(a => a[rng.Next(a.Length)])]);
        File.WriteAllLines(PlannerGames(level), games.Select(x => $"{string.Join(" ", x.Stops)} {(x.Mixed ? 1 : 0)} {x.Winner}"));
        var g = Fit(prior, weight);
        var stops = Choose(g, years, risk, target);
        var expected = Expect(g, stops);
        Console.WriteLine($"  planer   {string.Join("  ", Styles.Select((s, i) => $"{s} (erwartet {100 * expected[0][i]:0}/{100 * expected[1][i]:0} %)"))}, bisher {games.Count} Partien");
        for (var i = 0; i < 4; i++) Save(Final(level, Styles[i]), pool[i, stops[i]], $"ausgeglichen mit Planer aus {games.Count} Partien");
        File.Delete(PlannerProbe(level));
    }

    string PlannerProbe(AiLevel level) => Path.Combine(work, $"planerprobe-{level}.txt");

    /// <summary>Messung mit Planer auf unbenutzten Startwerten; sammelt über mehrere Aufrufe</summary>
    public bool ProbePlanner(AiLevel level, PlannerOptions planner, double seconds)
    {
        games.Clear();
        if (File.Exists(PlannerProbe(level)))
            games.AddRange(File.ReadLines(PlannerProbe(level)).Select(l => l.Split(' ').Select(int.Parse).ToArray()).Select(v => (new int[4], v[0] == 1, v[1], 0.0)));
        var pool = new Strategy[4, 1];
        for (var i = 0; i < 4; i++) pool[i, 0] = Load(Final(level, Styles[i]));
        var seed = ProbeFrom + 500_000 + games.Count * 2;
        Play(pool, planner, ref seed, 100_000, seconds, _ => [0, 0, 0, 0]);
        File.WriteAllLines(PlannerProbe(level), games.Select(x => $"{(x.Mixed ? 1 : 0)} {x.Winner}"));
        var good = true;
        foreach (var mixed in new[] { false, true, })
        {
            var own = games.Where(x => x.Mixed == mixed).ToList();
            Console.WriteLine($"  mit Planer, {(mixed ? "gemischte Gebiete" : "selbes Gebiet")}: {string.Join("   ", Styles.Select((s, i) => $"{s} {Tournament.Share(own.Count(x => x.Winner == i), own.Count)}"))}");
            good &= Enumerable.Range(0, 4).All(i => own.Count(x => x.Winner == i) / (double)own.Count is > 0.2 and < 0.3);
        }
        Console.WriteLine($"  zusammen: {string.Join("   ", Styles.Select((s, i) => $"{s} {Tournament.Share(games.Count(x => x.Winner == i), games.Count)}"))}");
        return good;
    }

    /// <returns>Alle Ziele erreicht?</returns>
    public bool Probe(AiLevel level, PlannerOptions? planner, int games, int soloSeeds, int from = ProbeFrom)
    {
        var strategies = Styles.Select(s => Load(Final(level, s))).ToArray();
        var wins = Race(strategies, planner, from, games, true);
        var error = 1.96 * Math.Sqrt(0.25 * 0.75 / (games / regions.Length * regions.Length));
        var good = wins.All(w => w.All(p => p - error > 0.2 && p + error < 0.3));
        if (Race(level) > 0)
        {
            var off = lastYears - Race(level);
            Console.WriteLine($"  Schnellster zu viert nach {lastYears:0.00} Jahren (Ziel {Race(level):0.00})");
            good &= Math.Abs(off) < 0.2;
        }
        if (soloSeeds > 0)
        {
            Console.WriteLine($"  solo auf „Normal“, {soloSeeds} Partien je Gebiet");
            for (var i = 0; i < 4; i++)
            {
                var results = new (double Years, bool Broke)[soloSeeds * regions.Length];
                Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = threads }, job =>
                {
                    var r = Match.Play(from + 200_000 + job / regions.Length, [new StrategySeat("x", strategies[i], planner)], [regions[job % regions.Length]], 25, 600, Difficulty.Normal);
                    results[job] = (r.Years, r.Bankrupt[0]);
                });
                var broke = regions.Select((r, k) => (Region: r, Share: results.Where((_, j) => j % regions.Length == k).Average(x => x.Broke ? 1.0 : 0))).OrderByDescending(x => x.Share).ToList();
                var alive = results.Where(r => !r.Broke).Select(r => r.Years).ToList();
                var mean = alive.Average();
                good &= broke[0].Share < 0.05;
                Console.WriteLine($"    {Styles[i],-15} {mean:0.00} Jahre (±{Math.Sqrt(alive.Average(y => (y - mean) * (y - mean))):0.00})   pleite {100 * broke.Average(b => b.Share):0.0} %, höchstens {100 * broke[0].Share:0.0} % ({broke[0].Region})");
            }
        }
        Console.WriteLine(good ? $"  ZIEL ERREICHT ({level})" : $"  ZIEL VERFEHLT ({level})");
        return good;
    }

    /// <param name="step">leer = alles; sonst schnell, soll, ziel, regler, feinschliff, probe, planer oder planerprobe</param>
    public bool Run(AiLevel level, string? step, AiProfileId? only, double seconds, int seed)
    {
        var watch = Stopwatch.StartNew();
        bool Does(string name) => step is null || step == name;
        var styles = only is { } o ? [o] : Styles;
        Console.WriteLine($"{level}:");
        if (Does("schnell")) foreach (var s in styles) Fast(level, s, seconds, seed);
        if (Does("soll")) SetTarget(level);
        if (Does("ziel")) foreach (var s in styles) { Shape(level, s, false, seconds * 0.6, seed); Shape(level, s, true, seconds * 0.4, seed); }
        if (Does("regler")) Tune(level, 6_000, seconds * 1.5);
        if (Does("feinschliff")) Polish(level, 9_000, seconds * 1.5);
        var good = !Does("probe") || Probe(level, null, 4400, 300);
        if (level == AiLevel.Meister)
        {
            // Ohne --step laufen alle Teile hintereinander: gut zehn Minuten Nachstellen, zehn Minuten Messen
            var planner = Characters.PlannerFor(level)!;
            var parts = step is null ? 12 : 1;
            if (Does("planer")) for (var i = 0; i < parts; i++) TunePlanner(level, planner, seconds);
            if (Does("planerprobe")) for (var i = 0; i < parts; i++) good = ProbePlanner(level, planner, seconds);
        }
        Console.WriteLine($"  {watch.Elapsed.TotalSeconds:0} s");
        return good;
    }
}
