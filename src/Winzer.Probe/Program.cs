using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using Winzer.Engine;
using Winzer.Engine.Opponents;
using Winzer.Probe;

return;

/// <summary>
/// Schnittstelle zur Seite. Platz 0 ist die eigene Partie, Platz 1 das Rennen. Jeder Aufruf liefert die fertige Sicht als JSON;
/// bei einem Regelverstoß kommt „!“ und der Grund zurück.
/// </summary>
public static partial class Api
{
    static readonly GameState?[] States = new GameState?[2];
    /// <summary>Stand am Ende des letzten eigenen Zugs – Grundlage für „Was die Nachbarn tun“</summary>
    static GameState? _vorher;

    /// <summary>Vorausplanung des Meisters im Browser (Durchläufe, Züge)</summary>
    static PlannerOptions _planner = Characters.PlannerFor(AiLevel.Meister)!;

    [JSExport]
    public static void Planung(int rollouts, int horizon) => _planner = new PlannerOptions(rollouts, horizon);

    [JSExport]
    public static string Neu(int slot, string options)
    {
        States[slot] = Game.NewGame(JsonSerializer.Deserialize<NewGameOptions>(options, Json.Options)!);
        if (slot == 0) _vorher = null;
        return Sicht.Json(States[slot]!);
    }

    [JSExport]
    public static string Laden(int slot, string json)
    {
        try
        {
            States[slot] = Json.DeserializeState(json) ?? throw new JsonException();
            if (slot == 0) _vorher = null;
            return Sicht.Json(States[slot]!);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException) { return "!Der gespeicherte Spielstand lässt sich nicht lesen."; }
    }

    [JSExport]
    public static string Sichern(int slot) => States[slot] is { } s ? Json.Serialize(s) : "";

    /// <summary>Führt eine oder mehrere Aktionen aus. Bei mehreren entfällt, was nicht (mehr) geht.</summary>
    [JSExport]
    public static string Zug(int slot, string actions)
    {
        if (States[slot] is not { } state) return "!Es läuft keine Partie.";
        var list = JsonSerializer.Deserialize<List<GameAction>>(actions, Json.Options)!;
        var next = state.Clone();
        string? first = null;
        var done = 0;
        foreach (var action in list)
        {
            if (Game.ApplyInPlace(next, action) is { } problem) first ??= problem;
            else done++;
        }
        if (done == 0) return "!" + (first ?? "Nichts zu tun.");
        if (slot == 0) _vorher = list.Exists(a => a is GameAction.EndTurn or GameAction.AutoSkipTurn) ? state : _vorher;
        States[slot] = next;
        return Sicht.Json(next);
    }

    /// <summary>Prüft eine Aktion und sagt, was sie bewirkt.</summary>
    [JSExport]
    public static string Pruefen(int slot, string action)
    {
        if (States[slot] is not { } state) return "{}";
        var a = JsonSerializer.Deserialize<GameAction>(action, Json.Options)!;
        var grund = Game.ValidateAction(state, a);
        return JsonSerializer.Serialize(new { grund, wirkung = grund is null ? Sicht.Wirkung(state, a) : null }, Json.Options);
    }

    /// <summary>Name des Computergegners am Zug; leer, wenn ein Mensch dran ist oder die Partie vorbei ist.</summary>
    [JSExport]
    public static string AmZug(int slot)
    {
        if (States[slot] is not { } s || !string.IsNullOrEmpty(s.WinnerId) || s.Finished) return "";
        var p = Rules.CurrentPlayer(s);
        return p.Ai is null ? "" : p.Name;
    }

    /// <summary>Spielt den Zug des Computergegners, der dran ist.</summary>
    [JSExport]
    public static void Gegnerzug(int slot)
    {
        var state = States[slot]!;
        var me = Rules.CurrentPlayer(state);
        if (me.Level is not AiLevel.Meister) { States[slot] = Ai.PlayAiTurn(state); return; }
        // Wie Opponent.PlayTurn, aber mit der für den Browser gewählten Vorausschau
        var next = state.Clone();
        me = Rules.CurrentPlayer(next);
        var plan = Opponent.PlayInPlace(next, Characters.StrategyFor(me.Ai ?? AiProfileId.Tradition, AiLevel.Meister), _planner);
        me.Thought = plan?.Thought;
        Game.ApplyInPlace(next, new GameAction.EndTurn());
        States[slot] = next;
    }

    [JSExport]
    public static string Zeige(int slot) => States[slot] is { } s ? Sicht.Json(s, slot == 0 ? _vorher : null) : "";

    [JSExport]
    public static string Auswahl() => Sicht.Auswahl();
}
