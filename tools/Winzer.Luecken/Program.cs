using System.Globalization;
using Winzer.Arena;
using Winzer.Engine;
using Winzer.Engine.Opponents;
using Winzer.Luecken;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.OutputEncoding = System.Text.Encoding.UTF8;
var options = new Dictionary<string, string>();
for (var i = 1; i < args.Length; i++) if (args[i].StartsWith("--")) options[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "1";
int Int(string name, int fallback) => options.TryGetValue(name, out var v) ? int.Parse(v) : fallback;
var threads = Math.Min(3, Int("threads", 3));
var regions = File.ReadAllText(options.GetValueOrDefault("regions") ?? "tools/Winzer.Arena/lerngebiete.txt").Trim().Split(',').Select(Enum.Parse<RegionId>).ToArray();
Strategy Load(string path) => Strategy.Parse(File.ReadLines(path).First(l => l.Length > 0 && l[0] != '#'));
var meister = new Spieler("Meister", options.TryGetValue("meister", out var meisterFile) ? Load(meisterFile) : Characters.StrategyFor(AiProfileId.Bio, AiLevel.Meister));
var gross = new Spieler("Großgrund", meister.Strategy.With(Gene.AmbGross, 1));
var from = Int("from", 5_000_000);
var n = Int("n", 30);

Spieler[] Tricks() =>
[
    meister,
    meister.With("Panschen unter 60 P.", (Knob.PanschBelow, 60), (Knob.PanschMinHl, 20)),
    meister.With("Panschen unter 150 P.", (Knob.PanschBelow, 150), (Knob.PanschMinHl, 20)),
    meister.With("Panschen immer", (Knob.PanschBelow, 601), (Knob.PanschMinHl, 20)),
    meister.With("Pansch. 10 hl unter 60", (Knob.PanschBelow, 60), (Knob.PanschMinHl, 10), (Knob.PanschPart, 10)),
    meister.With("Pansch. 10 hl unter 200", (Knob.PanschBelow, 200), (Knob.PanschMinHl, 10), (Knob.PanschPart, 10)),
    meister.With("Pansch. 10 hl, Reserve", (Knob.PanschBelow, 200), (Knob.PanschMinHl, 10), (Knob.PanschPart, 10), (Knob.PanschReserve, 80_000)),
    meister.With("Zucker 10 hl unter 200", (Knob.PanschBelow, 200), (Knob.PanschMinHl, 10), (Knob.PanschPart, 10), (Knob.PanschSugar, 1)),
    meister.With("Pansch. einmal", (Knob.PanschBelow, 60), (Knob.PanschMinHl, 20), (Knob.PanschTries, 1)),
    meister.With("Pansch. einmal 100 hl", (Knob.PanschBelow, 60), (Knob.PanschMinHl, 20), (Knob.PanschTries, 1), (Knob.PanschPart, 100)),
    meister.With("Pansch. zweimal 100 hl", (Knob.PanschBelow, 200), (Knob.PanschMinHl, 20), (Knob.PanschTries, 2), (Knob.PanschPart, 100)),
    meister.With("Pansch. dreimal 50 hl", (Knob.PanschBelow, 200), (Knob.PanschMinHl, 20), (Knob.PanschTries, 3), (Knob.PanschPart, 50)),
    meister.With("Zucker einmal alles", (Knob.PanschBelow, 60), (Knob.PanschMinHl, 20), (Knob.PanschTries, 1), (Knob.PanschSugar, 1)),
    meister.With("Panschen ins Fass", (Knob.PanschBelow, 601), (Knob.PanschMinHl, 60), (Knob.PanschBulk, 1)),
    meister.With("1 € Kredit frei", (Knob.Dispo, 1)),
    meister.With("Dezemberkredit", (Knob.DebtSpike, 1)),
    meister.With("Absatzziel im Dezember", (Knob.GoalPush, 1)),
    meister.With("Panschen + 1 € frei", (Knob.PanschBelow, 60), (Knob.PanschMinHl, 20), (Knob.PanschTries, 1), (Knob.Dispo, 1)),
    gross.With("Landrausch + 1 € frei", (Knob.LandRush, 1), (Knob.Dispo, 1)),
    new Spieler("Ohne Endspurt", meister.Strategy.With(Gene.Endgame, 0)),
    new Spieler("Endspurt bis 60 P.", meister.Strategy.With(Gene.Endgame, 60)),
    new Spieler("Ohne Kellermeister", meister.Strategy.With(Gene.MasterYear, 8.9)),
    meister.With("Kellermeister saisonal", (Knob.Season, 1)),
    meister.With("Ausverkauf im Endspurt", (Knob.SellOut, 1)),
    meister.With("Einzeln prüfen", (Knob.Unmerge, 1)),
    gross.With("Großgrund+abstoßen", (Knob.Flip, 1), (Knob.LandRush, 1)),
    gross.With("Großgrund behalten", (Knob.LandRush, 1)),
    meister.With("Gerüchte jeden Monat", (Knob.Sabotage, 1)),
    meister.With("Reben beschädigen", (Knob.Sabotage, 2)),
    meister.With("Ohne Rebenkrone", (Knob.NoShows, 1)),
    meister.With("Ohne Prämierungen", (Knob.NoShows, 2)),
    meister.With("Roden für Jahresziel", (Knob.Replant, 1)),
];

void Bericht(Spieler s)
{
    foreach (var p in new[] { meister, s })
    {
        var r = Messung.Solo(p, regions, from, Math.Max(n, 60), threads);
        Console.WriteLine($"  {p.Name,-10} Jahre {r.Years:0.00}  pleite {100 * r.Broke:0.0} %  Punkte Jahr 3 {r.Points3:0}");
    }
    Messung.Duel(s, meister, regions, 6_000_000, 2200, threads);
    foreach (Knob k in Enum.GetValues<Knob>()) Console.Write($"{k} {s.Knobs[(int)k]:0.##}  ");
    Console.WriteLine();
    Console.WriteLine(string.Join("  ", Enum.GetValues<Gene>().Select(g => (g, d: (s.Strategy[g] - meister.Strategy[g]) / (Strategy.Range(g).Max - Strategy.Range(g).Min))).OrderByDescending(x => Math.Abs(x.d)).Take(10).Select(x => $"{x.g} {meister.Strategy[x.g]:0.##}→{s.Strategy[x.g]:0.##}")));
    Messung.Quellen(s, regions, from, 20, threads);
}

switch (args.FirstOrDefault())
{
    case "tricks":
    {
        var only = options.GetValueOrDefault("only");
        Ergebnis? basis = null;
        Console.WriteLine($"{"Spielweise",-26} {"Jahre",6} {"Diff",6} {"pleite",7} {"P. J3",6} {"T€ J3",6} {"P. J5",6} {"T€ J5",6}");
        foreach (var s in Tricks().Where(s => only is null || s.Name == "Meister" || s.Name.Contains(only)))
        {
            var r = Messung.Solo(s, regions, from, n, threads);
            basis ??= r;
            Console.WriteLine($"{s.Name,-26} {r.Years,6:0.00} {r.Years - basis.Years,6:+0.00;-0.00} {100 * r.Broke,6:0.0}% {r.Points3,6:0} {r.Net3 / 1000,6:0} {r.Points5,6:0} {r.Net5 / 1000,6:0}");
        }
        break;
    }
    case "duelle":
    {
        var only = options.GetValueOrDefault("only");
        foreach (var s in Tricks().Skip(1).Where(s => only is null || s.Name.Contains(only))) Messung.Duel(s, meister, regions, 6_000_000, n, threads);
        break;
    }
    case "suche":
    {
        // --neu: nicht vom Meister aus, sondern von der ungelernten Grundspielweise
        var start = options.TryGetValue("start", out var file) ? Spielweise.Lesen(file) : options.ContainsKey("neu") ? new Spieler("Grundspielweise", new Strategy()) : meister;
        var (best, games) = Suche.Laufen(start, regions, threads, Int("seed", 1), Int("seconds", 55), Int("sigma", 12) / 100.0);
        Spielweise.Schreiben(options["out"], best);
        Console.WriteLine($"{games} Partien");
        Bericht(best with { Name = "Fund" });
        break;
    }
    case "meister":
    {
        // Fund gegen die vier eingebauten Meister im Zweierduell, die Meister planen voraus (--no-plan: ohne; --fund-plan: auch der Fund plant; --style Bio: nur gegen diesen)
        var fund = Spielweise.Lesen(options["start"]) with { Planner = options.ContainsKey("fund-plan") ? new PlannerOptions(96, Threads: 1) : null };
        foreach (var style in options.TryGetValue("style", out var one) ? [Enum.Parse<AiProfileId>(one)] : Enum.GetValues<AiProfileId>())
            Messung.Duel(fund, new StrategySeat($"{style}", Characters.StrategyFor(style, AiLevel.Meister), options.ContainsKey("no-plan") ? null : new PlannerOptions(96, Threads: 1)), regions, from, n, threads);
        break;
    }
    case "pruefe":
        Bericht(Spielweise.Lesen(options["start"]) with { Name = "Fund" });
        break;
    case "zerlege":
    {
        // Welche Änderungen des Funds machen ihn stark? Jede Abweichung einzeln auf den Meister zurückstellen
        var fund = Spielweise.Lesen(options["start"]) with { Name = "Fund" };
        var basis = Messung.Solo(fund, regions, from, n, threads).Years;
        Console.WriteLine($"Fund {basis:0.00}, Meister {Messung.Solo(meister, regions, from, n, threads).Years:0.00}, Fund ohne Knöpfe {Messung.Solo(new Spieler("x", fund.Strategy), regions, from, n, threads).Years:0.00}");
        var rows = Enum.GetValues<Gene>().Select(g => (g.ToString(), $"{meister.Strategy[g]:0.##} → {fund.Strategy[g]:0.##}", Messung.Solo(new Spieler("x", fund.Strategy.With(g, meister.Strategy[g]), fund.Knobs), regions, from, n, threads).Years - basis))
            .Concat(Enum.GetValues<Knob>().Select(k => (k.ToString(), $"0 → {fund.Knobs[(int)k]:0.##}", Messung.Solo(fund.With("x", (k, 0)), regions, from, n, threads).Years - basis)));
        foreach (var (name, change, cost) in rows.OrderByDescending(r => r.Item3).Take(14)) Console.WriteLine($"  {name,-18} {change,-22} bringt {cost:+0.00;-0.00} Jahre");
        break;
    }
    case "sperre":
    {
        foreach (var players in new[] { 2, 4 })
            foreach (var first in new[] { meister, meister.With("Bewerber verbrennen", (Knob.Deny, 1)), meister.With("… jedes Jahr", (Knob.Deny, 2)), new Spieler("Ohne Kellermeister", meister.Strategy.With(Gene.MasterYear, 8.9)) })
                Messung.Sitze(first, meister, regions, players, 6_000_000, n, threads);
        break;
    }
    case "ueberbieten":
        foreach (var players in new[] { 2, 4 })
            foreach (var last in new[] { meister, meister.With("Überbieten", (Knob.Overbid, 1)) })
                Messung.Sitze(last, meister, regions, players, 6_000_000, n, threads, players - 1);
        break;
    case "kellermeister":
        foreach (var first in new[] { meister, meister.With("Verbrennen", (Knob.Deny, 1)), meister.With("jedes Jahr", (Knob.Deny, 2)) })
        {
            var have = new double[2, 8]; var count = new double[8];
            for (var g = 0; g < 200; g++)
            {
                var s = Messung.Start(from + g, [regions[g % regions.Length], regions[g % regions.Length]]);
                while (string.IsNullOrEmpty(s.WinnerId) && !s.Finished && s.Year < 7)
                {
                    var month = s.Month;
                    s = (s.CurrentPlayer == 0 ? first : meister).Turn(s);
                    if (month == s.Month || s.Month != 9 || s.HalfMonth != 1) continue;
                    count[s.Year]++;
                    for (var i = 0; i < 2; i++) if (s.Players[i].CellarMaster is not null) have[i, s.Year]++;
                }
            }
            Console.WriteLine($"{first.Name}: Kellermeister im September, Jahr 1–6: vorn {string.Join(" ", Enumerable.Range(1, 6).Select(y => $"{100 * have[0, y] / Math.Max(1, count[y]):0} %"))}   hinten {string.Join(" ", Enumerable.Range(1, 6).Select(y => $"{100 * have[1, y] / Math.Max(1, count[y]):0} %"))}");
        }
        break;
    case "sitz":
        foreach (var same in new[]
                 {
                     meister, new Spieler("Alle ohne Kellermeister", meister.Strategy.With(Gene.MasterYear, 8.9)), new Spieler("Alle ohne Versteigerung", meister.Strategy.With(Gene.AuctionPremium, 0)),
                     new Spieler("Alle ohne beides", meister.Strategy.With(Gene.AuctionPremium, 0).With(Gene.MasterYear, 8.9)),
                 })
            foreach (var players in new[] { 2, 4 }) Messung.Sitze(same, same, regions, players, 6_000_000, n, threads);
        break;
    case "szenen":
        Szenen.Alle(meister, regions, from, n, threads);
        break;
    case "quellen":
        Messung.Quellen(options.TryGetValue("start", out var q) ? Spielweise.Lesen(q) : meister, regions, from, n, threads);
        break;
}
