using Winzer.Engine;
using Winzer.Engine.Opponents;

namespace Winzer.Presentation;

/// <summary>Charakter und Stufe der Computergegner für Auswahl und Anzeige</summary>
public static class OpponentInfo
{
    /// <summary>Voreingestellte Stufe je Schwierigkeitsgrad. Der Meister spielt nur auf ausdrückliche Wahl mit.</summary>
    public static AiLevel DefaultLevel(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Leicht => AiLevel.Anfaenger,
        Difficulty.Schwierig => AiLevel.Koenner,
        _ => AiLevel.Fortgeschritten,
    };

    /// <summary>
    /// Stufe für einen Platz der neuen Partie: die gewählte, sonst die voreingestellte. Menschen haben keine, und mit den
    /// Originalregeln spielen die Gegner des Originals.
    /// </summary>
    public static AiLevel? LevelFor(AiProfileId? ai, AiLevel? chosen, Difficulty difficulty, bool extendedRules) =>
        ai is null || !extendedRules ? null : chosen ?? DefaultLevel(difficulty);

    /// <summary>„Biopionier · Könner“; Gegner nach Originalart haben keine Stufe</summary>
    public static string Title(AiProfileId ai, AiLevel? level) =>
        Ai.AiProfiles[ai].Name + (level is { } known ? $" · {Characters.LevelName(known)}" : "");

    /// <summary>Spielweise in einem Satz. Gelernte Gegner wählen ihre Sorten selbst, daher ein eigener Text.</summary>
    public static string StyleText(AiProfileId ai, AiLevel? level) => level is null ? Ai.AiProfiles[ai].Description : Characters.StyleText(ai);
}
