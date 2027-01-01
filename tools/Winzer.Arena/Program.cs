using System.Diagnostics;
using System.Globalization;
using Winzer.Arena;
using Winzer.Engine;
using Winzer.Engine.Opponents;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
Console.OutputEncoding = System.Text.Encoding.UTF8;
var options = new Dictionary<string, string>();
for (var i = 1; i < args.Length; i++)
{
    if (!args[i].StartsWith("--")) continue;
    options[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "1";
}
int Int(string name, int fallback) => options.TryGetValue(name, out var v) ? int.Parse(v) : fallback;
var threads = Int("threads", 4);
var regions = options.TryGetValue("regions", out var list) ? list.Split(',').Select(Enum.Parse<RegionId>).ToArray() : Match.AllRegions;
Strategy Load(string? path) => path is null || !File.Exists(path) ? new Strategy() : Strategy.Parse(File.ReadLines(path).First(l => l.Length > 0 && l[0] != '#'));
var planner = options.ContainsKey("plan") ? new PlannerOptions(Int("plan", 96), Int("horizon", 28)) : null;

switch (args.FirstOrDefault())
{
    case "turntime":
    {
        // Zugdauer des Meisters, vier am Tisch: --threads Kerne je Zug, --n Partien nacheinander
        var times = new List<double>();
        for (var game = 0; game < Int("n", 3); game++)
            Match.Play(Int("from", 5_900_000) + game, [.. Balance.Styles.Select(s => new TimedSeat(s, threads, times))], [.. Enumerable.Range(0, 4).Select(i => regions[(game + i) % regions.Length])]);
        times.Sort();
        Console.WriteLine($"{threads} Kern(e): {times.Count} Züge, im Mittel {times.Average():0} ms, 99 % unter {times[(int)(times.Count * 0.99)]:0} ms, längster {times[^1]:0} ms");
        break;
    }
    case "orders":
        OrderStudy.Run(regions, Int("from", 6_400_000), Int("n", 1100), threads);
        break;
    case "shop":
        ShopStudy.Run(Int("from", 6_450_000));
        break;
    case "goals":
        if (!options.ContainsKey("out")) GoalStudy.Ripeness(regions, Int("from", 6_350_000), Int("n", 2200));
        else GoalStudy.Run(options["out"], regions, Int("from", 6_300_000), Int("n", 660), threads);
        break;
    case "speed":
    {
        foreach (var (name, seats) in new (string, Seat[])[]
                 {
                     ("neu solo", [new StrategySeat("n", new Strategy())]), ("alt solo", [new LegacySeat(AiProfileId.Bio)]),
                     ("neu zu viert", [.. Enumerable.Range(0, 4).Select(_ => new StrategySeat("n", new Strategy()))]),
                     ("alt zu viert", [.. Enum.GetValues<AiProfileId>().Select(p => new LegacySeat(p))]),
                 })
        {
            foreach (var measure in new[] { false, true })
            {
                var w = Stopwatch.StartNew();
                var n = 0;
                double years = 0;
                for (; w.Elapsed.TotalSeconds < (measure ? 3 : 1); n++) years += Match.Play(n, seats, [.. seats.Select(_ => Match.AllRegions[n % 13])]).Years;
                if (measure) Console.WriteLine($"{name}: {n / w.Elapsed.TotalSeconds:0} Partien/s je Kern, im Mittel {years / n:0.0} Jahre");
            }
        }
        break;
    }
    case "train":
    {
        var trainer = new Trainer(regions, threads);
        var start = Load(options.GetValueOrDefault("start"));
        var (best, cost) = trainer.Run(start, new Dictionary<Gene, (double, double)>(), Int("seed", 1), Int("seconds", 60), Int("seeds", 2), 10_000, 900_000, 0.12, Console.WriteLine);
        Console.WriteLine($"Kosten {cost:0.000} nach {trainer.Games} Partien");
        for (var i = 0; i < Strategy.Count; i++) Console.WriteLine($"  {(Gene)i,-20} {best.Values[i]:0.###}");
        if (options.TryGetValue("out", out var path)) File.WriteAllText(path, $"# Kosten {cost:0.000}\n{best}\n");
        break;
    }
    case "legacy":
    {
        var seat = new StrategySeat("Neu", Load(options.GetValueOrDefault("strategy")), planner);
        Tournament.VersusLegacy(seat, regions, Int("from", 5_000_000), Int("n", 20), threads, options.ContainsKey("mixed"), options.TryGetValue("difficulty", out var d) ? Enum.Parse<Difficulty>(d) : null);
        break;
    }
    case "solo":
    {
        Seat seat = options.TryGetValue("profile", out var profile) ? new LegacySeat(Enum.Parse<AiProfileId>(profile)) : new StrategySeat("Neu", Load(options.GetValueOrDefault("strategy")), planner);
        Tournament.Solo(seat, regions, Int("from", 5_000_000), Int("n", 40), threads, options.TryGetValue("difficulty", out var d) ? Enum.Parse<Difficulty>(d) : null);
        break;
    }
    case "duel":
    {
        // --seats datei[@durchläufe],datei,…  spielt alle gegeneinander, Sitze rotieren
        var seats = options["seats"].Split(',').Select(entry =>
        {
            var parts = entry.Split('@');
            var name = Path.GetFileNameWithoutExtension(parts[0]) + (parts.Length > 1 ? "+Plan" + parts[1] : "");
            return (Seat)(Enum.TryParse<AiProfileId>(parts[0], out var p) ? new LegacySeat(p) : new StrategySeat(name, Load(parts[0]), parts.Length > 1 ? new PlannerOptions(int.Parse(parts[1]), Int("horizon", 28)) : null));
        }).ToArray();
        Tournament.Duel(seats, regions, Int("from", 6_000_000), Int("n", 20), threads, options.ContainsKey("mixed"));
        break;
    }
    case "learn":
    {
        // Lernt eine Kombination aus Charakter und Stufe innerhalb ihrer Grenzen
        var style = Enum.Parse<AiProfileId>(options["style"]);
        var level = Enum.Parse<AiLevel>(options["level"]);
        var trainer = new Trainer(regions, threads);
        var start = options.ContainsKey("start") ? Load(options["start"]) : Characters.StrategyFor(style, level);
        // --free: ohne Charakter und Stufe, zum Angreifen der Meister
        // --loosen Price,PriceFame: nur diese Grenzen fallen weg – zeigt, was sie an Tempo kosten
        var limits = options.ContainsKey("free") ? [] : Characters.Limits(style, level);
        if (options.TryGetValue("loosen", out var loosen)) foreach (var gene in loosen.Split(',')) limits.Remove(Enum.Parse<Gene>(gene));
        // --rivals a.txt,b.txt: nicht möglichst schnell, sondern möglichst oft vor diesen Spielweisen ankommen
        var aim = options.TryGetValue("rivals", out var rivals) ? new Aim { Rivals = trainer.Arrivals([.. rivals.Split(',').Select(Load)], 920_000, 200) } : null;
        // --against a.txt,b.txt: lernt in echten Duellen gegen diese Spielweisen (mit --free: greift sie an)
        if (options.TryGetValue("against", out var against)) aim = new Aim { Against = [.. against.Split(',').Select(Load)] };
        // --target soll.txt: je Gebiet möglichst genau zum Soll-Jahr ankommen (Zeilen „Mosel 6.9“), gleicht die Stile je Gebiet an
        if (options.TryGetValue("target", out var goal)) aim = new Aim(File.ReadLines(goal).Select(l => l.Split(' ')).ToDictionary(l => Enum.Parse<RegionId>(l[0]), l => double.Parse(l[1])), Characters.Ideal(style, level), 6, 20);
        var (best, cost) = trainer.Run(start, limits, Int("seed", 1), Int("seconds", 50), Int("seeds", 2), 10_000, 900_000, Int("sigma", 12) / 100.0, aim: aim);
        Console.WriteLine($"{style} {level}: {cost:0.000} Jahre nach {trainer.Games} Partien");
        Directory.CreateDirectory(options["out"]);
        File.WriteAllText(Path.Combine(options["out"], $"{style}-{level}.txt"), $"# {cost:0.000}\n{best}\n");
        break;
    }
    case "write":
    {
        // Schreibt gelernte Spielweisen als C#-Datei
        var lines = new List<string>
        {
            "namespace Winzer.Engine.Opponents;", "", "/// <summary>Gelernte Spielweisen – erzeugt von tools/Winzer.Arena (Befehl „write“), nicht von Hand ändern.</summary>",
            "public static class StrategyData", "{", "    public static readonly Dictionary<(AiProfileId Style, AiLevel Level), Strategy> Learned = new()", "    {",
        };
        foreach (var style in Enum.GetValues<AiProfileId>())
            foreach (var level in Characters.Levels)
            {
                var file = Path.Combine(options["from-dir"], $"{style}-{level}.txt");
                if (File.Exists(file)) lines.Add($"        [(AiProfileId.{style}, AiLevel.{level})] = new([{Load(file)}]),");
            }
        lines.AddRange(["    };", "}", ""]);
        File.WriteAllText("src/Winzer.Engine/Opponents/StrategyData.cs", string.Join("\n", lines));
        break;
    }
    case "styles":
    {
        var level = Enum.Parse<AiLevel>(options.GetValueOrDefault("level") ?? "Koenner");
        var seats = Enum.GetValues<AiProfileId>().Select(style => (Seat)new StrategySeat($"{style}", options.TryGetValue("dir", out var dir) ? Load(Path.Combine(dir, $"{style}-{level}.txt")) : Characters.StrategyFor(style, level),
            options.ContainsKey("no-plan") ? null : planner ?? Characters.PlannerFor(level))).ToArray();
        Console.WriteLine($"{level}:");
        Tournament.Duel(seats, regions, Int("from", 6_000_000), Int("n", 40), threads, options.ContainsKey("mixed"));
        break;
    }
    case "balance":
    {
        // Alle vier Charaktere einer Stufe (oder aller Stufen) lernen und ausgleichen; Schritte siehe Balance
        var levels = options.GetValueOrDefault("level") is { } name && name != "Alle" ? [Enum.Parse<AiLevel>(name)] : Characters.Levels;
        var balance = new Balance(options["out"], regions, threads, options.TryGetValue("target", out var pace) ? double.Parse(pace) : null);
        var good = true;
        foreach (var level in levels)
            good &= balance.Run(level, options.GetValueOrDefault("step"), options.TryGetValue("style", out var only) ? Enum.Parse<AiProfileId>(only) : null, Int("seconds", 50), Int("seed", 1));
        return good ? 0 : 1;
    }
    case "portrait":
    {
        // Kennzahlen je Charakter und Erkennbarkeit an öffentlichen Größen
        var level = Enum.Parse<AiLevel>(options.GetValueOrDefault("level") ?? "Meister");
        AiProfileId[] order = [AiProfileId.Tradition, AiProfileId.Genossenschaft, AiProfileId.Bio, AiProfileId.Schlitzohr];
        Console.WriteLine($"{level}{(planner is null ? "" : " mit Planer")}:");
        Portrait.Show([.. order.Select(style => options.TryGetValue("dir", out var dir) ? Load(Path.Combine(dir, $"{style}-{level}.txt")) : Characters.StrategyFor(style, level))], planner, regions, Int("from", 7_000_000), Int("n", 1100), threads);
        break;
    }
    case "limits":
    {
        // Was kostet jede Grenze? Lernt mit allen Grenzen und dann mit je einer gelockerten weiter, jeweils gleich lang.
        LimitStudy.Run(Enum.Parse<AiProfileId>(options["style"]), Enum.Parse<AiLevel>(options.GetValueOrDefault("level") ?? "Meister"), regions, threads, Int("seconds", 30), Int("each", 14),
            Load(options.GetValueOrDefault("start")));
        break;
    }
    case "story":
    {
        var seat = new StrategySeat("Neu", Load(options.GetValueOrDefault("strategy")), planner);
        Story.Tell(seat, regions[0], Int("from", 5_000_000), Int("years", 6));
        break;
    }
    default:
        Console.WriteLine("balance | portrait | limits | learn | write | styles | legacy | solo | duel | story | speed | train");
        break;
}
return 0;
