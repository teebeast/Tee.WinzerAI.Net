using System.Collections.Concurrent;
using Winzer.Engine;
using Winzer.Engine.Opponents;

namespace Winzer.Presentation.Tests;

/// <summary>Charakter und Stufe der Gegner, ihre Züge im Hintergrund und der Klang zur eigenen Medaille</summary>
public class OpponentTests
{
    static NewGameOptions Options(int rules, AiLevel? level, int seed = 5_000_001, int humans = 1)
    {
        var options = new NewGameOptions { Seed = seed, RulesVersion = rules, TargetPoints = 600 };
        for (var i = 0; i < humans; i++) options.Players.Add(new NewPlayer { Name = $"Mensch {i + 1}", RegionId = RegionId.Mosel });
        foreach (var ai in new[] { AiProfileId.Bio, AiProfileId.Tradition })
        {
            options.Players.Add(new NewPlayer { Name = Ai.AiEstateNames[ai], RegionId = RegionId.Mosel, Ai = ai, Level = level });
        }
        return options;
    }

    sealed class Recorder : IAudio
    {
        public bool Muted { get; set; }
        public List<Sound> Played { get; } = [];
        public void Play(Sound sound) => Played.Add(sound);
    }

    // ---- Auswahl ----

    [Theory]
    [InlineData(Difficulty.Leicht, AiLevel.Anfaenger)]
    [InlineData(Difficulty.Normal, AiLevel.Fortgeschritten)]
    [InlineData(Difficulty.Schwierig, AiLevel.Koenner)]
    public void Voreinstellung_folgt_dem_Schwierigkeitsgrad(Difficulty difficulty, AiLevel expected)
    {
        Assert.Equal(expected, OpponentInfo.LevelFor(AiProfileId.Bio, null, difficulty, extendedRules: true));
        // Eine ausdrückliche Wahl geht vor – nur so kommt der Meister ins Spiel
        Assert.Equal(AiLevel.Meister, OpponentInfo.LevelFor(AiProfileId.Bio, AiLevel.Meister, difficulty, extendedRules: true));
    }

    [Fact]
    public void Menschen_und_Originalregeln_kennen_keine_Stufe()
    {
        Assert.Null(OpponentInfo.LevelFor(null, AiLevel.Meister, Difficulty.Normal, extendedRules: true));
        Assert.Null(OpponentInfo.LevelFor(AiProfileId.Bio, AiLevel.Meister, Difficulty.Normal, extendedRules: false));
        Assert.All(Game.NewGame(Options(1, AiLevel.Meister)).Players, p => Assert.Null(p.Level));
        Assert.Equal([null, AiLevel.Koenner, AiLevel.Koenner], Game.NewGame(Options(2, AiLevel.Koenner)).Players.Select(p => p.Level));
    }

    [Fact]
    public void Titel_nennt_Charakter_und_Stufe()
    {
        Assert.Equal("Biopionier · Könner", OpponentInfo.Title(AiProfileId.Bio, AiLevel.Koenner));
        Assert.Equal("Biopionier", OpponentInfo.Title(AiProfileId.Bio, null));
        Assert.Equal(Ai.AiProfiles[AiProfileId.Bio].Description, OpponentInfo.StyleText(AiProfileId.Bio, null));
    }

    [Fact]
    public void Spielstand_ohne_Stufe_spielt_mit_den_alten_Gegnern_weiter()
    {
        var state = Json.DeserializeState(Json.Serialize(Game.NewGame(Options(2, null))))!;
        var session = new GameSession(state, "alt", new MemorySaveStore(), new SilentAudio());
        for (var i = 0; i < 5; i++)
        {
            session.Run(new GameAction.EndTurn());
            while (session.LiveLot is { } lot) session.Run(new GameAction.AuctionPass(lot.Id));
        }
        Assert.All(session.State.Players, p => Assert.Null(p.Level));
        // Feste Ambitionen haben nur die alten Gegner
        Assert.Equal(["biovorreiter", "saubermann"], session.State.Players[1].Ambitions);
    }

    [Fact]
    public void Sitzt_ein_Gegner_auf_dem_ersten_Platz_zieht_er_zuerst()
    {
        var options = Options(2, AiLevel.Anfaenger);
        options.Players.Reverse();
        var session = new GameSession(Game.NewGame(options), "test", new MemorySaveStore(), new SilentAudio());
        Assert.NotNull(session.Player.Ai);
        session.Resume();
        Assert.Null(session.Player.Ai);
        Assert.Equal(1, session.State.Month);
        Assert.Equal(Overlay.Plan, session.Nav.Overlay);
    }

    // ---- Züge im Hintergrund ----

    /// <summary>Stellvertreter für den Thread der Oberfläche: Was ankommt, wartet, bis der Test es abarbeitet.</summary>
    sealed class Pump
    {
        readonly BlockingCollection<Action> queue = [];
        public void Post(Action work) => queue.Add(work);
        public void Until(Func<bool> done)
        {
            while (!done())
            {
                Assert.True(queue.TryTake(out var work, TimeSpan.FromSeconds(60)), "keine Antwort aus dem Hintergrund");
                work();
            }
        }
    }

    [Theory]
    [InlineData(AiLevel.Meister, 1, false)]
    [InlineData(AiLevel.Koenner, 2, false)]
    [InlineData(null, 1, false)]
    // Wie im Browser: ohne zweiten Thread, mit Pausen zwischen den Gegnern
    [InlineData(AiLevel.Meister, 1, true)]
    [InlineData(AiLevel.Koenner, 2, true)]
    [InlineData(null, 1, true)]
    public void Im_Hintergrund_kommt_dasselbe_heraus(AiLevel? level, int humans, bool pauses)
    {
        var direct = new GameSession(Game.NewGame(Options(2, level, humans: humans)), "a", new MemorySaveStore(), new SilentAudio());
        var pump = new Pump();
        var background = new GameSession(Game.NewGame(Options(2, level, humans: humans)), "b", new MemorySaveStore(), new SilentAudio()) { Post = pump.Post, Pause = pauses ? () => Task.Delay(1) : null };
        for (var i = 0; i < 6; i++)
        {
            GameAction action = i == 3 ? new GameAction.AutoSkipTurn() : new GameAction.EndTurn();
            direct.Run(action);
            background.Run(action);
            pump.Until(() => !background.Busy);
            Assert.Equal(Json.Serialize(direct.State), Json.Serialize(background.State));
            Assert.Equal(direct.Summary?.Months, background.Summary?.Months);
            Assert.Equal(direct.Nav.Overlay, background.Nav.Overlay);
            foreach (var session in new[] { direct, background })
            {
                if (session.Summary is not null) session.CloseSummary();
                while (session.LiveLot is { } lot) session.Run(new GameAction.AuctionPass(lot.Id));
            }
        }
    }

    /// <summary>Ohne zweiten Thread hält die Oberfläche nur an, solange einer überlegt: Vor jedem steht sein Name auf dem Schirm.</summary>
    [Fact]
    public void Ohne_zweiten_Thread_gibt_es_vor_jedem_Gegner_eine_Pause()
    {
        var pump = new Pump();
        var thread = Environment.CurrentManagedThreadId;
        var shown = new List<string?>();
        GameSession session = null!;
        Task Pause()
        {
            Assert.Equal(thread, Environment.CurrentManagedThreadId);
            // Erst zeichnen lassen, was gemeldet wurde, dann weiterrechnen
            pump.Until(() => session.Thinking?.PlayerName is { } name && !shown.Contains(name));
            shown.Add(session.Thinking!.PlayerName);
            return Task.CompletedTask;
        }
        session = new GameSession(Game.NewGame(Options(2, AiLevel.Meister)), "test", new MemorySaveStore(), new SilentAudio()) { Post = pump.Post, Pause = Pause };
        session.Run(new GameAction.EndTurn());
        pump.Until(() => !session.Busy);
        Assert.Equal([Ai.AiEstateNames[AiProfileId.Bio], Ai.AiEstateNames[AiProfileId.Tradition]], shown);
        Assert.Equal(3, session.State.Month);
    }

    [Fact]
    public void Solange_ein_Gegner_ueberlegt_gilt_kein_zweiter_Klick()
    {
        var pump = new Pump();
        var store = new MemorySaveStore();
        var session = new GameSession(Game.NewGame(Options(2, AiLevel.Meister)), "test", store, new SilentAudio()) { Post = pump.Post };
        var before = session.State;
        var shown = new List<string>();
        session.Changed += () =>
        {
            if (session.Thinking is { } thinking) shown.Add(thinking.PlayerName);
        };
        session.Run(new GameAction.EndTurn());
        Assert.True(session.Busy);
        // Der zweite Zug fällt weg, der Stand bleibt bis zum Ergebnis der alte
        session.Run(new GameAction.EndTurn());
        session.Run(new GameAction.Borrow(5_000));
        Assert.Same(before, session.State);
        Assert.Equal("", session.Error);

        pump.Until(() => !session.Busy);
        Assert.Null(session.Thinking);
        Assert.Equal([Ai.AiEstateNames[AiProfileId.Bio], Ai.AiEstateNames[AiProfileId.Tradition]], shown);
        // Genau ein Zug weiter: vom gemeinsamen Winterzug in den März
        Assert.Equal(3, session.State.Month);
        Assert.Equal(0, session.Player.Loan);
        Assert.Equal(Json.Serialize(session.State), Json.Serialize(store.List()[0].State));
    }

    [Fact]
    public void Abgelehntes_Zugende_sperrt_nichts()
    {
        var pump = new Pump();
        var state = Game.NewGame(Options(2, AiLevel.Meister));
        state.Finished = true;
        var session = new GameSession(state, "test", new MemorySaveStore(), new SilentAudio()) { Post = pump.Post };
        session.Run(new GameAction.EndTurn());
        Assert.False(session.Busy);
        Assert.NotEqual("", session.Error);
    }

    [Fact]
    public void Schliessen_waehrend_die_Gegner_ueberlegen_verliert_keinen_Zug()
    {
        var direct = new GameSession(Game.NewGame(Options(2, AiLevel.Koenner)), "a", new MemorySaveStore(), new SilentAudio());
        direct.Run(new GameAction.EndTurn());

        var pump = new Pump();
        var store = new MemorySaveStore();
        var closed = new GameSession(Game.NewGame(Options(2, AiLevel.Koenner)), "b", store, new SilentAudio()) { Post = pump.Post };
        closed.Run(new GameAction.EndTurn());
        Assert.True(closed.Busy);
        closed.Save(); // vor dem Beenden
        var stored = Json.DeserializeState(Json.Serialize(store.List().Single().State))!;
        pump.Until(() => !closed.Busy);

        var reopened = new GameSession(stored, "b", new MemorySaveStore(), new SilentAudio());
        reopened.Resume();
        Assert.Equal(Json.Serialize(direct.State), Json.Serialize(reopened.State));
    }

    [Fact]
    public void Dorfgespraech_erzaehlt_von_den_Nachbarn()
    {
        var session = new GameSession(Game.NewGame(Options(2, AiLevel.Koenner)), "dorf", new MemorySaveStore(), new SilentAudio());
        Assert.Empty(session.VillageTalk);
        for (var i = 0; i < 6; i++) session.Run(new GameAction.EndTurn());
        Assert.NotEmpty(session.VillageTalk);
        Assert.DoesNotContain(session.VillageTalk, e => e.PlayerId == session.Player.Id);
        Assert.Contains(session.VillageTalk, e => e.Text.Contains("pflanzt") || e.Text.Contains("Internet"));
    }

    // ---- Medaillenklang ----

    static GameSession AwardSession(int winner, Recorder audio)
    {
        var state = Game.NewGame(Options(1, null));
        state.Month = 6;
        state.RandomEvents = false;
        var player = state.Players[winner];
        player.Bottles.Add(new BottleLot { Id = "gold", Grape = GrapeId.Riesling, Vintage = 1, Level = QualityLevel.Auslese, Oechsle = 100, Quality = 100, Bottles = 900, Registered = true });
        player.CompetitionEntries = ["gold"];
        // Der Meilenstein „erste Medaille“ liegt schon zurück; er stünde sonst mit dem Wort „Medaille“ im Logbuch
        player.Stats.Medals = 1;
        foreach (var milestone in Milestones.All) player.Milestones[milestone.Id] = 1;
        return new GameSession(state, "test", new MemorySaveStore(), audio);
    }

    [Fact]
    public void Eigene_Medaille_klingt()
    {
        var audio = new Recorder();
        var session = AwardSession(0, audio);
        session.Run(new GameAction.EndTurn());
        Assert.Equal(2, session.State.Players[0].Stats.Medals);
        Assert.DoesNotContain(session.State.Log, e => e.Text.Contains("Medaille"));
        Assert.Contains(session.State.Log, e => e.Text.StartsWith("Regionale Weinprämierung: Gold für"));
        Assert.Equal([Sound.Medal], audio.Played);
        // Und nur einmal, nicht noch im nächsten Monat
        session.Run(new GameAction.EndTurn());
        Assert.NotEqual(Sound.Medal, audio.Played[^1]);
    }

    [Fact]
    public void Medaille_eines_Nachbarn_klingt_nicht()
    {
        var before = Game.NewGame(Options(1, null));
        var after = before.Clone();
        after.Players[1].Stats.Medals++;
        Util.AddLog(after, null, "Regionale Weinprämierung: Gold für Biohof Morgentau – Riesling Auslese! +10 Punkte.");
        Util.AddLog(after, after.Players[1].Id, "Die erste Medaille gewonnen.");
        after.Month++;
        Assert.Equal(Sound.Month, Sounds.ForChange(before, after));
    }
}
