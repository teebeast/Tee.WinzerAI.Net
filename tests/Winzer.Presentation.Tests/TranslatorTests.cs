using System.Globalization;
using System.Text.RegularExpressions;
using Winzer.Engine;

namespace Winzer.Presentation.Tests;

/// <summary>Die englische Anzeige: Zuordnung zusammengesetzter Texte, Zahlen und Vollständigkeit über ganze Partien</summary>
public sealed class TranslatorTests : IDisposable
{
    public TranslatorTests() => Translator.Language = Language.English;

    public void Dispose()
    {
        Translator.Language = Language.Deutsch;
        Translator.Missing = null;
    }

    [Fact]
    public void Deutsch_bleibt_unveraendert()
    {
        Translator.Language = Language.Deutsch;
        Assert.Equal("Zug beenden", Translator.T("Zug beenden"));
        Assert.Equal("1.234,5 hl", Translator.T("1.234,5 hl"));
    }

    [Theory]
    [InlineData("Zug beenden", "End turn")]
    [InlineData("1.234 €", "€1,234")]
    [InlineData("−1.234.567 €", "−€1,234,567")]
    [InlineData("12,5 hl", "12.5 hl")]
    [InlineData("+30 % Nachfrage", "+30% demand")]
    [InlineData("März, 1. Hälfte", "March, half 1")]
    [InlineData("die 2. Novemberhälfte", "the second half of November")]
    [InlineData("noch 1 Monat", "1 month left")]
    [InlineData("noch 3 Monate", "3 months left")]
    [InlineData("Spätburgunder Spätlese (Jg. 3)", "Pinot Noir Spätlese (vtg. 3)")]
    [InlineData("+0,5 Bekanntheit (statt +1)", "+0.5 renown (instead of +1)")]
    [InlineData("Biohof Morgentau: „Gespritzt wird hier nicht.“", "Biohof Morgentau: “No spraying here.”")]
    [InlineData("Ab Hof und online 1085 Flaschen verkauft: +6.067 € (nach Vertriebskosten).", "Cellar door and online: 1085 bottles sold, +€6,067 (after sales costs).")]
    [InlineData("🔨 Zuschlag: Schlossberg (5 ha Brache, Pfalz) geht für 171.000 € (70 % des Schätzwerts) an auswärtige Investoren.",
        "🔨 Sold: Schlossberg (5 ha fallow, Pfalz) goes for €171,000 (70% of the estimate) to outside investors.")]
    public void Uebersetzt_zusammengesetzte_Texte(string german, string english) => Assert.Equal(english, Translator.T(german));

    [Fact]
    public void Zweimal_uebersetzen_aendert_nichts()
    {
        foreach (var text in new[] { "Gold", "1.234 €", "Kredit über 20.000 € aufgenommen.", "Weingut Sonnenhang" })
        {
            var once = Translator.T(text);
            Assert.Equal(once, Translator.T(once));
        }
    }

    [Theory]
    [InlineData("en", "de-DE", Language.English)]
    [InlineData("de", "en-US", Language.Deutsch)]
    [InlineData(null, "de-AT", Language.Deutsch)]
    [InlineData(null, "fr-FR", Language.English)]
    public void Einstellung_geht_vor_Windows_Sprache(string? setting, string system, Language expected) =>
        Assert.Equal(expected, Translator.FromSetting(setting, CultureInfo.GetCultureInfo(system)));

    /// <summary>Jeder Platzhalter der Übersetzung muss in der deutschen Vorlage vorkommen, sonst stürzt die Anzeige ab.</summary>
    [Fact]
    public void Tabelle_ist_stimmig()
    {
        using var reader = new StreamReader(typeof(Translator).Assembly.GetManifestResourceStream("Winzer.Presentation.Texte.en.txt")!);
        var keys = new HashSet<string>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] is '#' or '!') continue;
            var parts = line.Split('\t');
            Assert.True(parts.Length == 2 && parts[1].Length > 0, line);
            Assert.True(keys.Add(parts[0]), "Doppelt: " + parts[0]);
            var source = Regex.Matches(parts[0], @"\{(\d+)\}").Select(m => m.Groups[1].Value).ToHashSet();
            var target = Regex.Matches(parts[1], @"\{(\d+)(?::[^}]*)?\}").Select(m => m.Groups[1].Value).ToHashSet();
            Assert.True(target.IsSubsetOf(source), line);
        }
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 8)]
    [InlineData(2, 21)]
    public void Logbuch_ganzer_Partien_ist_vollstaendig_uebersetzt(int rules, int seed)
    {
        var options = new NewGameOptions { Seed = seed, RulesVersion = rules, TargetPoints = 400 };
        options.Players.Add(new NewPlayer { Name = "Weingut Sonnenhang", RegionId = RegionId.Mosel });
        foreach (var profile in new[] { AiProfileId.Tradition, AiProfileId.Bio, AiProfileId.Schlitzohr })
            options.Players.Add(new NewPlayer { Name = Ai.AiEstateNames[profile], RegionId = RegionId.Mosel, Ai = profile });
        var session = new GameSession(Game.NewGame(options), "test", new MemorySaveStore(), new SilentAudio());
        new AutoPilot { Adventurous = true }.PlayToEnd(session);

        Translator.Missing = [];
        foreach (var entry in session.State.Log) Translator.T(entry.Text);
        foreach (var entry in Lexicon.Entries)
        {
            Translator.T(entry.Term);
            Translator.T(entry.Text);
        }
        Assert.Empty(Translator.Missing);
    }
}
