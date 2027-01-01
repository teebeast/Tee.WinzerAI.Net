using Winzer.Engine.Data;

namespace Winzer.Engine;

/// <summary>Wie schwer ein Jahresziel für dieses Gut ist</summary>
public enum GoalEffort { Leicht, Machbar, Schwer, SehrSchwer }

/// <summary>
/// Punkte für Jahresziele nach der Lage des Guts: Was es ohnehin schafft, bringt wenig, was ihm schwerfällt, viel.
/// Eingestuft wird einmal im Januar aus Keller, Reben, Geld und Bekanntheit; danach stehen die Punkte bis Dezember fest.
/// Die Schwellen stammen aus Selbstspielpartien („Winzer.Arena goals“): leicht wird in mindestens 85 % der Jahre geschafft,
/// machbar in etwa 60 bis 85 %, schwer in 35 bis 60 %, sehr schwer seltener.
/// Ausnahme ist die Auslese: Gemessen wurde dort, was die Trauben hergeben, wenn man sie hängen lässt.
/// </summary>
public static class GoalRating
{
    public static double PointsFor(GoalEffort effort) => effort switch { GoalEffort.Leicht => 3, GoalEffort.Machbar => 5, GoalEffort.Schwer => 8, _ => 12 };

    public static string Name(GoalEffort effort) => effort switch
    {
        GoalEffort.Leicht => "leicht", GoalEffort.Machbar => "machbar", GoalEffort.Schwer => "schwer", _ => "sehr schwer",
    };

    static string Key(string goalId) => "punkte-" + goalId;

    /// <summary>Hält zu Jahresbeginn für alle Ziele die Punkte fest</summary>
    internal static void Fix(GameState state, Player player)
    {
        foreach (var goal in RulesV2.Goals) player.YearStart[Key(goal.Id)] = PointsFor(Rate(state, player, goal.Id));
    }

    /// <summary>Punkte dieses Ziels in diesem Jahr. Spielstände aus älteren Fassungen behalten bis zum nächsten Januar die alten Punkte.</summary>
    public static double Points(Player player, GoalDef goal) => player.YearStart.GetValueOrDefault(Key(goal.Id), goal.Points);

    /// <summary>Einstufung zu den festgelegten Punkten; leer bei Spielständen aus älteren Fassungen</summary>
    public static string Label(Player player, GoalDef goal)
    {
        if (!player.YearStart.TryGetValue(Key(goal.Id), out var points)) return "";
        foreach (var effort in Enum.GetValues<GoalEffort>()) if (PointsFor(effort) == points) return Name(effort);
        return "";
    }

    public static GoalEffort Rate(GameState state, Player player, string goalId)
    {
        var bearing = player.Plots.Where(p => p.Grape is not null && Rules.PlotAgeFactor(p, state.Year) > 0).ToList();
        var hectares = bearing.Sum(p => p.Hectares);
        // Freier Kredit zählt wie Geld: Sonst machte ein kurz getilgter Kredit das Ziel auf dem Papier schwerer
        var means = player.Money + Market.AvailableCredit(player);
        switch (goalId)
        {
            case "medaillen":
                return ExpectedMedals(player) switch { >= 3 => GoalEffort.Leicht, 2 => GoalEffort.Machbar, _ => GoalEffort.SehrSchwer };
            case "absatz":
            {
                var share = Stock(player) / RulesV2.SalesTarget(player);
                return share >= 1.5 ? GoalEffort.Leicht : share >= 1 ? GoalEffort.Machbar : GoalEffort.SehrSchwer;
            }
            case "schulden":
            {
                var debt = Math.Max(0, player.Loan - Math.Max(0, player.Money)) / Math.Max(1, hectares);
                return debt < 10_000 ? GoalEffort.Machbar : debt < 20_000 ? GoalEffort.Schwer : GoalEffort.SehrSchwer;
            }
            case "bekanntheit":
                return player.Reputation < 60 ? GoalEffort.Machbar : GoalEffort.Schwer;
            case "flaeche":
            {
                var fallow = player.Plots.Where(p => p.Grape is null).ToList();
                if (fallow.Count == 0) return GoalEffort.SehrSchwer;
                // Gemessen am billigsten Weg: die kleinste Brache bepflanzen. Der Rest muss für den laufenden Betrieb reichen.
                var cost = fallow.Min(p => p.Hectares) * Grapes.All.Values.Min(g => g.PlantCostPerHa);
                var left = means - cost;
                return left >= 250_000 ? GoalEffort.Leicht : left >= 150_000 ? GoalEffort.Machbar : left >= 50_000 ? GoalEffort.Schwer : GoalEffort.SehrSchwer;
            }
            case "praedikat":
            {
                var best = bearing.Count == 0 ? 0 : bearing.Max(p => Vineyard.AutumnOechsle(state, player, p));
                return best >= 92 ? GoalEffort.Leicht : best >= 88 ? GoalEffort.Machbar : GoalEffort.SehrSchwer;
            }
            case "vermoegen":
                return state.Year == 1 || hectares < 6 ? GoalEffort.SehrSchwer : hectares < 8 ? GoalEffort.Machbar : GoalEffort.Leicht;
            case "auftraege":
                return player.Reputation >= 30 ? GoalEffort.Machbar : player.Reputation >= 15 ? GoalEffort.Schwer : GoalEffort.SehrSchwer;
            default:
                return GoalEffort.Schwer;
        }
    }

    /// <summary>Flaschen, die sich in diesem Jahr verkaufen lassen, samt dem Wein im Keller</summary>
    static double Stock(Player player) => player.Bottles.Sum(l => l.Bottles) + player.Cellar.Sum(b => b.Hectoliters) * Economy.BottlesPerHl;

    /// <summary>Medaillen, die der Keller ohne weiteres Zutun verspricht (Bronze genügt)</summary>
    static int ExpectedMedals(Player player)
    {
        var scores = player.Bottles.Where(l => l.Awards.Count == 0).Select(Market.CompetitionBaseScore)
            .Concat(player.Cellar.Select(b => b.Quality + Quality.QualityInfo(b.Level).CompetitionBonus));
        return scores.Sum(score => Economy.Competitions.Values.Count(show => score >= show.Thresholds[Medal.Bronze]));
    }
}
