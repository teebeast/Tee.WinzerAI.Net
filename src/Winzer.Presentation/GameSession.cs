using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Winzer.Engine;

namespace Winzer.Presentation;

/// <summary>Übersicht nach dem Vorspulen und beim Spielerwechsel</summary>
/// <summary>Etwas Sichtbares, das ein Nachbar getan hat</summary>
public sealed record VillageEntry(string PlayerId, string When, string Text, int Turn);

public sealed class Summary
{
    /// <summary>Wer jetzt am Zug ist</summary>
    public string PlayerName { get; init; } = "";
    /// <summary>Ein anderer Mensch ist jetzt dran</summary>
    public bool Changed { get; init; }
    /// <summary>Vorgespulte Monate (0 beim einfachen Spielerwechsel)</summary>
    public int Months { get; init; }
    /// <summary>Wichtige Hinweise, die jetzt anstehen</summary>
    public List<Hint> Reasons { get; init; } = [];
    /// <summary>Neuigkeiten seit dem letzten Zug dieses Spielers</summary>
    public List<LogEntry> Entries { get; init; } = [];
    public bool Over { get; init; }
    public bool Skipped { get; init; }
}

/// <summary>Wer gerade überlegt; <paramref name="Skipping"/> nennt beim Vorspulen den laufenden Zug</summary>
public sealed record Thinking(string PlayerName, string? Skipping);

/// <summary>
/// Eine laufende Partie: führt Züge aus, lässt Computergegner und Vorspulen laufen, sichert nach jedem Zug
/// und hält fest, was die Oberfläche zeigen soll. Entspricht der Logik von Game.svelte und App.svelte im Original.
/// </summary>
public sealed class GameSession
{
    readonly ISaveStore store;
    readonly IAudio audio;
    /// <summary>Wer gerade vorspult – seit welchem Spielmonat</summary>
    readonly Dictionary<string, int> skipping = [];
    /// <summary>Prämierungen und Jahresrückblicke, die ein Mensch schon gesehen hat</summary>
    readonly HashSet<string> shownShows = [];
    readonly HashSet<string> shownReviews = [];
    /// <summary>Was jeder Mensch zuletzt gesehen hat</summary>
    readonly Dictionary<string, (int From, HashSet<string> Keys)> seen = [];
    /// <summary>Stand am Ende des letzten eigenen Zugs je Mensch – Grundlage für das Dorfgespräch</summary>
    readonly Dictionary<string, GameState> lastTurn = [];
    readonly Dictionary<string, List<VillageEntry>> village = [];
    readonly Dictionary<string, (int Turn, VillageNews.Item? Line)> voices = [];

    public GameSession(GameState state, string saveId, ISaveStore store, IAudio audio)
    {
        State = state;
        SaveId = saveId;
        this.store = store;
        this.audio = audio;
        Nav.Changed += () => Changed?.Invoke();
        // Geladene Partie: Was schon im Spielstand steht, gilt als gesehen
        foreach (var p in state.Players)
        {
            if (state.LastShow is { } show) shownShows.Add($"{p.Id}|{show.Competition}|{show.Year}");
            if (p.Review is { } review) shownReviews.Add($"{p.Id}|{review.Year}");
        }
        var first = Rules.CurrentPlayer(state);
        if (first.Ai is null && RuleTexts.PlanPending(state, first))
        {
            Nav.Overlay = Overlay.Plan;
        }
    }

    public GameState State { get; private set; }
    public string SaveId { get; }
    public Navigator Nav { get; } = new();
    /// <summary>
    /// Stellt eine Arbeit an den Thread der Oberfläche zu, in der Reihenfolge der Aufrufe. Ist sie gesetzt, überlegen die
    /// Computergegner im Hintergrund, und <see cref="Run"/> kehrt sofort zurück; bis zum Ergebnis ist <see cref="Busy"/> wahr.
    /// Ohne sie läuft alles nacheinander im Aufruf – für Tests, Autopilot und Prüfläufe. Das Ergebnis ist dasselbe.
    /// </summary>
    public Action<Action>? Post { get; init; }
    /// <summary>
    /// Für Köpfe ohne zweiten Thread (Browser): Ist sie neben <see cref="Post"/> gesetzt, überlegen die Computergegner auf
    /// dem Thread der Oberfläche und warten zwischendurch hierauf, damit ein Bild gezeichnet werden kann.
    /// </summary>
    public Func<Task>? Pause { get; init; }
    /// <summary>Die Computergegner ziehen gerade: Weitere Züge werden bis dahin nicht angenommen.</summary>
    public bool Busy { get; private set; }
    /// <summary>Anzeige „… überlegt“; null, solange es zu schnell geht, um sie zu lesen</summary>
    public Thinking? Thinking { get; private set; }
    /// <summary>Meldung zum letzten abgelehnten Zug</summary>
    public string Error { get; private set; } = "";
    public Summary? Summary { get; private set; }
    public string ChallengeMessage { get; private set; } = "";
    public bool SaveFailed { get; private set; }

    /// <summary>Der beendete Zug, solange die Computergegner noch überlegen: Wer jetzt schließt, setzt danach hier fort.</summary>
    GameState? pending;

    /// <summary>Sichert den Stand sofort – etwa vor dem Beenden. Liefert, ob es geklappt hat.</summary>
    public bool Save()
    {
        SaveFailed = !store.Write(SaveId, pending ?? State);
        return !SaveFailed;
    }
    public event Action? Changed;

    public Player Player => Rules.CurrentPlayer(State);
    /// <summary>Mehrere Menschen am selben Gerät</summary>
    public bool HotSeat => State.Players.Count(p => p.Ai is null) > 1;
    /// <summary>Was der Spieler am Zug seit Beginn der Sitzung über die Nachbarn mitbekommen hat, Neues zuletzt</summary>
    public IReadOnlyList<VillageEntry> VillageTalk => village.TryGetValue(Player.Id, out var talk) ? talk : [];
    /// <summary>Davon neu seit dem letzten Zug</summary>
    public IEnumerable<VillageEntry> VillageToday => VillageTalk.Where(e => e.Turn == Bio.GameMonth(State));
    /// <summary>Was ein Nachbar in diesem Zug zu sagen hat</summary>
    public VillageNews.Item? VillageVoice => voices.TryGetValue(Player.Id, out var v) && v.Turn == Bio.GameMonth(State) ? v.Line : null;
    public Player? Winner => State.Players.FirstOrDefault(p => p.Id == State.WinnerId);
    public bool Over => IsOver(State);
    /// <summary>Live-Versteigerung, bei der gerade ein Mensch bieten muss</summary>
    public AuctionLot? LiveLot => Over ? null : Auction.AwaitingLot(State);

    static bool IsOver(GameState s) => !string.IsNullOrEmpty(s.WinnerId) || s.Finished || !Ai.ActiveHumans(s).Any();
    static int TimeOf(int year, int month) => year * 12 + month;
    static string LogKey(LogEntry e) => $"{TimeOf(e.Year, e.Month)}|{e.PlayerId}|{e.Text}";
    static bool IsNews(LogEntry e) => e.Tone is not null || e.Text.StartsWith("📣") || e.Text.StartsWith("🔨");

    /// <summary>Warum ein Zug gerade nicht geht – null, wenn er möglich ist.</summary>
    public string? Problem(GameAction action) => Game.ValidateAction(State, action);

    public void ClearError()
    {
        if (Error.Length == 0) return;
        Error = "";
        Changed?.Invoke();
    }

    public void CloseSummary(Scene? goTo = null)
    {
        Summary = null;
        if (goTo is { } scene) Nav.Go(scene);
        else Changed?.Invoke();
    }

    public void Run(GameAction action)
    {
        // Solange die Computergegner ziehen, gilt ein zweiter Klick nicht
        if (Busy) return;
        try
        {
            var before = Player;
            var applied = Game.ApplyAction(State, action);
            if (action is not (GameAction.EndTurn or GameAction.AutoSkipTurn))
            {
                Commit(applied, false, before);
                return;
            }
            MarkSeen(State, before.Id);
            lastTurn[before.Id] = State;
            if (action is GameAction.AutoSkipTurn) skipping[before.Id] = Bio.GameMonth(State);
            Advance(applied, before);
        }
        catch (RuleException e)
        {
            Reject(e);
        }
    }

    /// <summary>
    /// Bringt eine neue oder geladene Partie zum ersten Menschen: Ist ein Computergegner dran, zieht er zuerst.
    /// Das gilt auch, wenn das Programm geschlossen wurde, während die Gegner überlegten.
    /// </summary>
    public void Resume()
    {
        if (Busy || Over || (Player.Ai is null && Player.AutoSkip is null)) return;
        Advance(State, Player);
    }

    void Reject(RuleException e)
    {
        Error = e.Message;
        Changed?.Invoke();
    }

    /// <summary>
    /// Nach einem Zug ziehen die Computergegner und die Züge der Vorspulenden laufen durch, bis ein Mensch dran ist –
    /// im Hintergrund, wenn die Oberfläche <see cref="Post"/> gesetzt hat und wirklich jemand zu ziehen hat.
    /// </summary>
    void Advance(GameState applied, Player before)
    {
        var next = Rules.CurrentPlayer(applied);
        if (Post is not { } post || IsOver(applied) || (next.Ai is null && next.AutoSkip is null))
        {
            Finish(Advisor.Advance(applied), before);
            return;
        }
        Busy = true;
        pending = applied;
        Save();
        var clock = Stopwatch.StartNew();
        Thinking? shown = null;
        void Progress(GameState state)
        {
            var player = Rules.CurrentPlayer(state);
            // Nur der Meister denkt spürbar lange; bei den anderen flackerte die Anzeige bloß auf
            if (player.Level != AiLevel.Meister && clock.ElapsedMilliseconds < 150) return;
            var skips = state.Players.Any(p => p.Ai is null && p.AutoSkip is not null);
            var text = new Thinking(player.Name, skips ? $"{RulesV2.TurnName(state)}, Jahr {state.Year}" : null);
            if (text == shown) return;
            shown = text;
            post(() =>
            {
                if (!Busy) return;
                Thinking = text;
                Changed?.Invoke();
            });
        }
        // Die Gegner rechnen auf Kopien; State bleibt bis zum Ergebnis unverändert und darf weiter gezeichnet werden
        if (Pause is { } pause) _ = Cooperate(pause);
        else Task.Run(() =>
        {
            GameState? result = null;
            Exception? error = null;
            try
            {
                result = Advisor.Advance(applied, Progress);
            }
            catch (Exception e)
            {
                error = e;
            }
            Complete(result, error);
        });

        async Task Cooperate(Func<Task> pause)
        {
            GameState? result = null;
            Exception? error = null;
            try
            {
                var drawn = Stopwatch.StartNew();
                foreach (var (state, done) in Advisor.Steps(applied))
                {
                    result = state;
                    if (done) break;
                    var earlier = shown;
                    Progress(state);
                    // Zeichnen lassen, wenn es etwas Neues zu sehen gibt oder die Oberfläche schon länger steht
                    if (shown == earlier && drawn.ElapsedMilliseconds < 100) continue;
                    await pause();
                    drawn.Restart();
                }
            }
            catch (Exception e)
            {
                (result, error) = (null, e);
            }
            Complete(result, error);
        }

        void Complete(GameState? result, Exception? error) =>
            post(() =>
            {
                Busy = false;
                Thinking = null;
                pending = null;
                if (result is null) Save(); // Zug gescheitert: wieder der Stand davor
                if (result is not null) Finish(result, before);
                else if (error is RuleException rule) Reject(rule);
                else
                {
                    Changed?.Invoke();
                    ExceptionDispatchInfo.Throw(error!);
                }
            });
    }

    /// <summary>Übernimmt den Stand nach den Zügen der anderen und zeigt, was seitdem geschehen ist.</summary>
    void Finish(GameState next, Player before)
    {
        var now = Rules.CurrentPlayer(next);
        if (lastTurn.Remove(now.Id, out var earlier))
        {
            if (!village.TryGetValue(now.Id, out var talk)) village[now.Id] = talk = [];
            var turn = Bio.GameMonth(next);
            voices[now.Id] = (turn, VillageVoices.Line(earlier, next, now.Id));
            talk.AddRange(VillageNews.Between(earlier, next, now.Id).Select(n => new VillageEntry(n.PlayerId, $"{Game.MonthNames[next.Month - 1]}, Jahr {next.Year}", n.Text, turn)));
        }
        Commit(next, true, before);
        // Wer jetzt dran ist und vorgespult hat, ist fertig damit – oder das Spiel endete während des Vorspulens
        var skipper = skipping.ContainsKey(now.Id) && now.AutoSkip is null ? now.Id
            : IsOver(next) && skipping.ContainsKey(before.Id) ? before.Id
            : null;
        if (skipper is not null)
        {
            var since = skipping[skipper];
            skipping.Remove(skipper);
            ShowSummary(next, before.Id, Bio.GameMonth(next) - since, IsOver(next) ? [] : Advisor.ImportantHints(next), true);
        }
        else if (HotSeat && now.Id != before.Id && !IsOver(next))
        {
            // Mehrere Menschen am Gerät: Die Übersicht verdeckt den Wechsel und zeigt dem Nächsten, was ansteht
            ShowSummary(next, before.Id, 0, Advisor.ImportantHints(next), false);
        }
        Changed?.Invoke();
    }

    void Commit(GameState next, bool endedTurn, Player before)
    {
        Error = "";
        var previous = State;
        if (next.Finished && next.Challenge is not null && !previous.Finished)
        {
            var me = next.Players.First(p => p.Ai is null);
            var best = ChallengeBest(next.Challenge);
            ChallengeMessage = RecordChallengeResult(next.Challenge, me.Points)
                ? $"Neuer Tagesbestwert: {Util.JsNumber(me.Points)} Punkte!"
                : $"{Util.JsNumber(me.Points)} Punkte – dein Bestwert heute: {Util.JsNumber(best ?? 0)} Punkte.";
        }
        audio.Play(Sounds.ForChange(previous, next) ?? Sound.Click);
        State = next;
        SaveFailed = !store.Write(SaveId, next);
        if (endedTurn && HotSeat && Rules.CurrentPlayer(next).Id != before.Id) Nav.Go(Scene.Gut);
        // Was neu ist, kommt zum Spieler, statt in einer Ecke zu warten: Prämierung, Jahresrückblick, Entscheidung, Jahresziel
        var now = Rules.CurrentPlayer(next);
        if (now.Decision is null && Nav.Overlay == Overlay.Decision) Nav.Overlay = Overlay.None;
        if (now.Ai is null && !IsOver(next))
        {
            var queue = new List<Overlay>();
            if (next.LastShow is { Entries.Count: > 0 } show && shownShows.Add($"{now.Id}|{show.Competition}|{show.Year}")) queue.Add(Overlay.Show);
            if (now.Review is { } review && shownReviews.Add($"{now.Id}|{review.Year}")) queue.Add(Overlay.Review);
            var earlier = previous.Players.FirstOrDefault(p => p.Id == now.Id)?.Decision;
            if (now.Decision is { } decision && (earlier is null || earlier.EventId != decision.EventId || earlier.Title != decision.Title))
            {
                queue.Add(Overlay.Decision);
            }
            if (endedTurn && RuleTexts.PlanPending(next, now))
            {
                queue.Add(Overlay.Plan);
            }
            Nav.Enqueue(queue);
        }
        if (!endedTurn) Changed?.Invoke();
    }

    void MarkSeen(GameState state, string playerId)
    {
        var from = TimeOf(state.Year, state.Month);
        seen[playerId] = (from, state.Log.Where(e => TimeOf(e.Year, e.Month) == from).Select(LogKey).ToHashSet());
    }

    /// <summary>Neuigkeiten für einen Spieler seit seinem letzten Zug</summary>
    List<LogEntry> NewsSince(GameState state, string playerId)
    {
        var mark = seen.TryGetValue(playerId, out var m) ? m : (From: TimeOf(state.Year, state.Month) - 1, Keys: new HashSet<string>());
        return state.Log
            .Where(e => (e.PlayerId is null || e.PlayerId == playerId) && IsNews(e) && TimeOf(e.Year, e.Month) >= mark.From && !mark.Keys.Contains(LogKey(e)))
            .ToList();
    }

    void ShowSummary(GameState state, string previousId, int months, List<Hint> reasons, bool skipped)
    {
        var now = Rules.CurrentPlayer(state);
        Summary = new Summary
        {
            PlayerName = now.Name,
            Changed = HotSeat && now.Id != previousId,
            Months = months,
            Reasons = reasons,
            Entries = NewsSince(state, now.Id),
            Over = IsOver(state),
            Skipped = skipped,
        };
    }

    /// <summary>Bestes eigenes Ergebnis der Tages-Challenge an diesem Datum</summary>
    public double? ChallengeBest(string date) =>
        double.TryParse(store.GetSetting("challenge." + date), System.Globalization.CultureInfo.InvariantCulture, out var best) ? best : null;

    bool RecordChallengeResult(string date, double points)
    {
        var best = ChallengeBest(date);
        if (best is not null && best >= points) return false;
        store.SetSetting("challenge." + date, Util.JsNumber(points));
        return true;
    }
}

/// <summary>Welcher Klang zu einer Zustandsänderung passt – angelehnt an soundForChange im Original.</summary>
public static class Sounds
{
    public static Sound? ForChange(GameState before, GameState after)
    {
        var fresh = after.Log.Skip(Math.Max(0, after.Log.Count - Math.Max(0, NewEntries(before, after)))).ToList();
        if (fresh.Any(e => e.Text.Contains("Weinskandal"))) return Sound.Scandal;
        if (HumanMedals(after) > HumanMedals(before)) return Sound.Medal;
        if (fresh.Any(e => e.Text.Contains("Frost"))) return Sound.Frost;
        if (after.Month != before.Month || after.Year != before.Year) return Sound.Month;
        var a = Rules.CurrentPlayer(after);
        var b = before.Players.FirstOrDefault(p => p.Id == a.Id);
        if (b is null) return null;
        if (a.Plots.Count(p => p.HarvestedThisYear) > b.Plots.Count(p => p.HarvestedThisYear)) return Sound.Harvest;
        if (a.Money > b.Money) return Sound.Sale;
        return null;
    }

    /// <summary>
    /// Medaillen der Menschen am Gerät. Gezählt statt im Logbuch gesucht: Die Meldung nennt nur „Gold für …“, und
    /// Medaillen der Computergegner sollen nicht klingen.
    /// </summary>
    static double HumanMedals(GameState state) => state.Players.Where(p => p.Ai is null).Sum(p => p.Stats.Medals);

    static int NewEntries(GameState before, GameState after)
    {
        if (before.Log.Count == 0) return after.Log.Count;
        var last = before.Log[^1];
        var index = after.Log.LastIndexOf(last);
        return index < 0 ? after.Log.Count : after.Log.Count - 1 - index;
    }
}
