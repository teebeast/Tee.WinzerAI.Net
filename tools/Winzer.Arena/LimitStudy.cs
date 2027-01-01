using Winzer.Engine;
using Winzer.Engine.Opponents;

namespace Winzer.Arena;

/// <summary>
/// Misst, wie viele Jahre jede einzelne Grenze eines Charakters kostet: Ausgangspunkt ist die schnellste Spielweise ganz ohne
/// Charakter; dann gilt je eine Grenze, und es wird gleich lange neu gelernt. Verglichen wird auf gemeinsamen Startwerten.
/// </summary>
public static class LimitStudy
{
    public static void Run(AiProfileId style, AiLevel level, RegionId[] regions, int threads, double seconds, double each, Strategy start)
    {
        var trainer = new Trainer(regions, threads);
        var skill = Characters.LevelLimits(level);
        var basis = trainer.Run(start, skill, 1, seconds, 1, 10_000, 500_000).Best;
        // Zwei unabhängige Anläufe je Grenze; ihr Unterschied zeigt, wie genau die Messung ist
        Strategy[] Learn(Dictionary<Gene, (double Min, double Max)> limits) => [.. new[] { 2, 3 }.Select(seed => trainer.Run(basis, limits, seed, each / 2, 1, 10_000, 500_000, 0.1, restarts: 1, finalSeeds: 20).Best)];
        var own = Characters.Limits(style, level);
        var genes = own.Where(p => !skill.TryGetValue(p.Key, out var s) || s != p.Value).Select(p => p.Key).ToList();
        var learned = new List<Strategy>();
        learned.AddRange(Learn(skill));
        learned.AddRange(Learn(own));
        foreach (var gene in genes) learned.AddRange(Learn(new Dictionary<Gene, (double Min, double Max)>(skill) { [gene] = own[gene] }));
        var each2 = trainer.Evaluate(learned, 800_000, 80);
        var years = each2.Chunk(2).Select(p => p.Average()).ToArray();
        var noise = Math.Sqrt(each2.Chunk(2).Average(p => (p[0] - p[1]) * (p[0] - p[1]) / 4));
        Console.WriteLine($"{style} {level}: ohne Charakter {years[0]:0.00} Jahre, mit allen Grenzen {years[1]:0.00} (Pleiten eingerechnet, Messfehler ±{noise:0.00})");
        foreach (var (gene, i) in genes.Select((g, i) => (g, i)).OrderByDescending(x => years[x.i + 2]))
            Console.WriteLine($"  {gene,-16} {own[gene].Min:0.##} bis {own[gene].Max:0.##}: {years[i + 2] - years[0]:+0.00;-0.00} Jahre (ohne Grenze {learned[0][gene]:0.##}, mit {learned[2 * i + 4][gene]:0.##})");
    }
}
