using Winzer.Engine;
using Winzer.Engine.Data;

namespace Winzer.Presentation;

/// <summary>
/// Mengen und Hinweise zu Regeln, die der Spieler beim Entscheiden kennen muss. Gerechnet wird in der Engine;
/// hier steht nur, wie es auf der Schaltfläche heißt und wo die Regler anfangen.
/// </summary>
public static class RuleTexts
{
    /// <summary>Ab dieser Menge zählt ein Sektansatz für „Sektbaron“ (in der Engine nicht öffentlich, per Test abgeglichen)</summary>
    public const double SektbaronHectoliters = RulesV2.SektMinHectoliters;

    // ---- Mengen am Regler ----

    /// <summary>Reglerstellung (0–1) in Hektolitern: ganze hl, mindestens 1, ganz rechts samt Rest</summary>
    public static double Hectoliters(double share, double total) =>
        share >= 0.999 ? total : Math.Min(total, Math.Max(RulesV2.MinHectoliters, Js.Round(share * total)));

    /// <summary>Reglerstellung (0–1) in Flaschen für den Großhandel</summary>
    public static double WholesaleBottles(GameState state, double share, double total) =>
        Math.Clamp(Js.Round(total * share), Math.Min(MinWholesale(state), total), total);

    /// <summary>Kleinste Menge, die der Großhandel nimmt – kleinere Posten nur ganz</summary>
    public static double MinWholesale(GameState state) => RulesV2.On(state) ? RulesV2.MinWholesaleBottles : 1;

    // ---- Amtliche Prüfung ----

    /// <summary>„+8 Punkte“ oder warum dieses Los keine mehr bringt</summary>
    public static string RegistrationReward(GameState state, Player player, BottleLot lot) => AlreadyScored(state, player, lot)
        ? "0 Punkte, dieser Wein zählte schon"
        : $"+{Util.FormatNumber(RulesV2.RegistrationPoints(state, player, lot))} Punkte";

    /// <summary>Hat ein anderes Los desselben Weins die Prüfpunkte schon gebracht?</summary>
    public static bool AlreadyScored(GameState state, Player player, BottleLot lot) =>
        Market.RegistrationPoints(lot) > 0 && RulesV2.RegistrationPoints(state, player, lot) <= 0;

    // ---- Kellermeister ----

    static string Months(int months) => months == 1 ? "1 Monat" : $"{months} Monate";

    /// <summary>Arbeitet sich der Kellermeister noch ein?</summary>
    public static string? SettlingText(Player player) => player.CellarMaster is { Settling: > 0 } master
        ? $"{master.Name} arbeitet sich noch {Months(master.Settling)} ein. Bis dahin wirken weder Güte-Zuschlag noch Fähigkeiten."
        : null;

    /// <summary>Warum Sekt oder Barrique gesperrt sind – null, wenn der Kellermeister beides kann</summary>
    public static string? MasterHint(Player player)
    {
        if (player.CellarMaster is not { } master) return "Ohne Kellermeister gibt es weder Sekt noch Barriqueweine.";
        if (SettlingText(player) is { } settling) return settling;
        var missing = new List<string>();
        if (!CellarMasters.HasSkill(player, CellarSkill.Sekt)) missing.Add("Sekt");
        if (!CellarMasters.HasSkill(player, CellarSkill.Barrique)) missing.Add("den Barrique-Ausbau");
        return missing.Count > 0 ? $"{master.Name} beherrscht {string.Join(" und ", missing)} nicht." : null;
    }

    /// <summary>
    /// Die Engine verlangt nur „einen Kellermeister mit dieser Fähigkeit“. Wer einen hat, der sich noch einarbeitet,
    /// erfährt stattdessen, wie lange er wartet.
    /// </summary>
    public static string? SkillProblem(Player player, CellarSkill skill, string? problem) =>
        problem is not null && problem.Contains("Kellermeister") && player.CellarMaster is { Settling: > 0 } master && master.Skills.Contains(skill)
            ? $"{master.Name} arbeitet sich noch {Months(master.Settling)} ein."
            : problem;

    // ---- Ambitionen ----

    /// <summary>Darf der Spieler noch Ambitionen wählen?</summary>
    public static bool CanChooseAmbition(GameState state, Player player) =>
        RulesV2.On(state) && RulesV2.AmbitionsOpen(state) && player.Ambitions.Count < RulesV2.AmbitionCount;

    /// <summary>Wartet in der Gutsplanung eine Wahl – Ambition oder Jahresziel?</summary>
    public static bool PlanPending(GameState state, Player player) =>
        RulesV2.On(state) && (CanChooseAmbition(state, player) || (player.Goal is null && player.GoalOffers.Count > 0));

    /// <summary>Zusatz beim Sektansatz, solange „Sektbaron“ offen ist und dieses Jahr noch nicht zählte</summary>
    public static string? SektbaronNote(GameState state, Player player, double hectoliters)
    {
        const string id = "sektbaron";
        if (!RulesV2.On(state) || !player.Ambitions.Contains(id) || player.AmbitionsDone.Contains(id) || player.SektYear == state.Year) return null;
        return hectoliters >= SektbaronHectoliters ? "zählt für Sektbaron" : $"für Sektbaron ab {Util.FormatNumber(SektbaronHectoliters)} hl";
    }

    // ---- Weiterverkauf ----

    /// <summary>Deckel beim Direktverkauf einer frisch ersteigerten Lage; null, wenn er nicht (mehr) gilt</summary>
    public static string? ResaleNote(Plot plot, int year)
    {
        if (plot.BoughtFor is not { } paid || plot.BoughtYear is not { } bought || year - bought >= RulesV2.ResaleYears) return null;
        return $"Für {Util.FormatEuro(paid)} ersteigert: Bis Ende von Jahr {bought + RulesV2.ResaleYears - 1} bringt der Direktverkauf höchstens {Js.Round(Economy.PlotSaleShare * 100)} % davon.";
    }
}
