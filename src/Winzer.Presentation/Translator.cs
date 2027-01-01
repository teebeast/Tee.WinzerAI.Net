using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Winzer.Presentation;

public enum Language { Deutsch, English }

/// <summary>
/// Übersetzt fertige deutsche Texte erst bei der Anzeige. Regeln, Spielstände und Logbuch bleiben deutsch, deshalb lässt
/// sich die Sprache jederzeit wechseln und auch ein alter Spielstand erscheint vollständig in der gewählten Sprache.
/// <para>
/// Die Tabelle <c>Texte/en.txt</c> enthält die Textvorlagen des Quellcodes mit ihren Platzhaltern. Ein zusammengesetzter Text
/// wird der passenden Vorlage zugeordnet, die eingesetzten Werte werden für sich übersetzt.
/// </para>
/// </summary>
public static partial class Translator
{
    sealed record Template(string[] Literals, int[] Holes, string Target, int Weight);

    /// <summary>Ergebnis eines Teils; <c>Clean</c> ist falsch, wenn darin ein unbekanntes Wort stehen blieb</summary>
    readonly record struct Part(string Text, bool Clean);

    const int MaxCache = 20_000;
    const int MaxDepth = 8;

    static readonly Lock Gate = new();
    static readonly Dictionary<string, string> Exact = [];
    static readonly List<Template> Templates = [];
    /// <summary>Vorlagen, die mit Leerzeichen, Komma oder Doppelpunkt beginnen und an andere Texte angehängt werden</summary>
    static readonly List<Template> Appendices = [];
    static readonly Dictionary<string, Part> Cache = [];
    /// <summary>Schon übersetzte Texte – wer sie noch einmal hereingibt, bekommt sie unverändert zurück</summary>
    static readonly HashSet<string> Produced = [];
    static bool loaded;

    public static Language Language { get; set; } = Language.Deutsch;

    public static bool English => Language == Language.English;

    /// <summary>Sammelt für Prüfläufe Texte, in denen ein unbekanntes Wort stehen blieb; null = nicht sammeln</summary>
    public static SortedSet<string>? Missing { get; set; }

    /// <summary>Sammelt für Prüfläufe jeden gezeigten Text mit seiner Übersetzung; null = nicht sammeln</summary>
    public static SortedDictionary<string, string>? Trace { get; set; }

    /// <summary>Gespeicherte Einstellung („de“ oder „en“); ohne Einstellung entscheidet die Sprache von Windows.</summary>
    public static Language FromSetting(string? setting, CultureInfo system) => setting switch
    {
        "de" => Language.Deutsch,
        "en" => Language.English,
        _ => system.TwoLetterISOLanguageName == "de" ? Language.Deutsch : Language.English,
    };

    public static string Setting => English ? "en" : "de";

    /// <summary>Der Text in der gewählten Sprache. Mehrfaches Übersetzen schadet nicht.</summary>
    public static string T(string text)
    {
        if (!English || text.Length == 0) return text;
        lock (Gate)
        {
            Load();
            if (Produced.Contains(text)) return text;
            if (Cache.Count > MaxCache)
            {
                Cache.Clear();
                Produced.Clear();
            }
            var (result, clean) = Translate(text, 0);
            if (!clean) Missing?.Add($"{text} → {result}");
            Produced.Add(result);
            Trace?.TryAdd(text, result);
            return result;
        }
    }

    static Part Translate(string text, int depth)
    {
        if (text.Length == 0) return new Part(text, true);
        if (Cache.TryGetValue(text, out var known)) return known;
        var result = Resolve(text, depth);
        Cache[text] = result;
        return result;
    }

    static Part Resolve(string text, int depth)
    {
        if (Exact.TryGetValue(text, out var exact)) return new Part(exact, true);
        if (!text.Any(char.IsLetter)) return new Part(Numbers(text), true);
        if (depth > MaxDepth) return new Part(Numbers(text), false);

        Part? fallback = null;
        foreach (var template in Templates)
        {
            if (Apply(template, text, depth) is not { } match) continue;
            if (match.Clean) return match;
            fallback ??= match;
        }
        if (Append(text, depth) is { } appended) return appended;
        var core = text.Trim(' ');
        if (core.Length < text.Length)
        {
            var start = text.Length - text.TrimStart(' ').Length;
            var inner = Translate(core, depth);
            return inner with { Text = new string(' ', start) + inner.Text + new string(' ', text.Length - start - core.Length) };
        }
        // „Riesling Kabinett“, „Biohof Morgentau holt eine Medaille“: vorn ein bekannter Begriff oder Name
        for (var at = text.LastIndexOf(' '); at > 0; at = text.LastIndexOf(' ', at - 1))
        {
            if (!Exact.TryGetValue(text[..at], out var head)) continue;
            var rest = Translate(text[(at + 1)..], depth + 1);
            if (rest.Clean) return new Part(head + " " + rest.Text, true);
        }
        if (Split(text, depth) is { } split)
        {
            if (split.Clean || fallback is null) return split;
        }
        if (fallback is { } best) return best;

        // Symbol davor oder Satzzeichen dahinter
        var edges = Edges().Match(text);
        if (edges.Success && edges.Groups[2].Length < text.Length)
        {
            var inner = Translate(edges.Groups[2].Value, depth + 1);
            return inner with { Text = Numbers(edges.Groups[1].Value) + inner.Text + edges.Groups[3].Value };
        }
        // „12 Monate“
        var counted = Counted().Match(text);
        if (counted.Success)
        {
            var inner = Translate(counted.Groups[2].Value, depth + 1);
            return inner with { Text = Numbers(counted.Groups[1].Value) + " " + inner.Text };
        }
        var number = Numbers(text);
        if (Unit().IsMatch(text)) return new Part(number, true);
        return new Part(number, false);
    }

    /// <summary>Angehängter Satzteil, der in der Tabelle mit Leerzeichen oder Komma beginnt, z. B. „ (Nachbar)“ oder „, davon 2 in Gold“</summary>
    static Part? Append(string text, int depth)
    {
        for (var at = text.Length - 1; at > 0; at--)
        {
            if (text[at] is not (' ' or ',' or ':')) continue;
            var tail = text[at..];
            Part? end = Exact.TryGetValue(tail, out var exact) ? new Part(exact, true) : null;
            for (var i = 0; end is null && i < Appendices.Count; i++)
            {
                if (Apply(Appendices[i], tail, depth) is { Clean: true } match) end = match;
            }
            if (end is null) continue;
            var start = Translate(text[..at], depth + 1);
            if (start.Clean) return new Part(start.Text + end.Value.Text, true);
        }
        return null;
    }

    static readonly (string German, string English)[] Separators =
        [("\n", "\n"), (". ", ". "), (" · ", " · "), (": ", ": "), (" – ", " – "), ("; ", "; "), (", ", ", "), (" und ", " and "), (" + ", " + "), (" (", " ("), (" / ", " / ")];

    static Part? Split(string text, int depth)
    {
        Part? first = null;
        foreach (var (german, english) in Separators)
        {
            for (var at = text.IndexOf(german, StringComparison.Ordinal); at >= 0; at = text.IndexOf(german, at + 1, StringComparison.Ordinal))
            {
                if (at == 0 || at + german.Length >= text.Length) continue;
                var left = Translate(text[..at], depth + 1);
                var right = Translate(text[(at + german.Length)..], depth + 1);
                var joined = new Part(left.Text + english + right.Text, left.Clean && right.Clean);
                if (joined.Clean) return joined;
                first ??= joined;
            }
        }
        return first;
    }

    /// <summary>Ordnet den Text der Vorlage zu. Jeder Platzhalter reicht bis zum nächsten festen Stück der Vorlage.</summary>
    static Part? Apply(Template template, string text, int depth)
    {
        var literals = template.Literals;
        var last = literals.Length - 1;
        if (text.Length < template.Weight || !text.StartsWith(literals[0], StringComparison.Ordinal) || !text.EndsWith(literals[last], StringComparison.Ordinal)) return null;
        var position = literals[0].Length;
        var values = new string[template.Holes.Length];
        for (var i = 1; i <= last; i++)
        {
            int next;
            if (i == last) next = text.Length - literals[i].Length;
            else if (literals[i].Length == 0) next = position;
            else next = text.IndexOf(literals[i], position, StringComparison.Ordinal);
            if (next < position) return null;
            values[template.Holes[i - 1]] = text[position..next];
            position = next + literals[i].Length;
        }
        var clean = true;
        var output = Hole().Replace(template.Target, m =>
        {
            var value = values[int.Parse(m.Groups[1].Value)];
            if (m.Groups[2].Success) return value == "1" ? m.Groups[2].Value : m.Groups[3].Value;
            var part = Translate(value, depth + 1);
            clean &= part.Clean;
            return part.Text;
        });
        return new Part(output, clean);
    }

    /// <summary>„1.234,5“ → “1,234.5”, „12 €“ → “€12”, „5 %“ → “5%”</summary>
    static string Numbers(string text)
    {
        if (!text.Any(char.IsAsciiDigit)) return text;
        text = Number().Replace(text, m => m.Value.Replace('.', '\u0001').Replace(',', '.').Replace('\u0001', ','));
        text = Euro().Replace(text, "€$1");
        return Percent().Replace(text, "$1%");
    }

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        using var stream = typeof(Translator).Assembly.GetManifestResourceStream("Winzer.Presentation.Texte.en.txt")
            ?? throw new InvalidOperationException("Die englische Texttabelle fehlt.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            var tab = line.IndexOf('\t');
            if (tab <= 0 || line[0] is '#' or '!') continue;
            var (german, english) = (Unescape(line[..tab]), Unescape(line[(tab + 1)..]));
            Add(german, english);
            // Überschriften stehen in Meldungen auch ohne ihr Symbol
            var (plainGerman, plainEnglish) = (Symbol().Match(german), Symbol().Match(english));
            if (plainGerman.Success && plainEnglish.Success) Add(german[plainGerman.Length..], english[plainEnglish.Length..]);
        }
        // Die genaueste Vorlage zuerst; bei Gleichstand entscheidet die Reihenfolge der Tabelle
        var sorted = Templates.OrderByDescending(t => t.Weight).ToList();
        Templates.Clear();
        Templates.AddRange(sorted);
        Appendices.AddRange(sorted.Where(t => t.Literals[0].Length > 0 && t.Literals[0][0] is ' ' or ',' or ':'));
    }

    static void Add(string german, string english)
    {
        var holes = Plain().Matches(german);
        if (holes.Count == 0)
        {
            Exact.TryAdd(german, english);
            return;
        }
        var literals = Plain().Split(german).Where((_, i) => i % 2 == 0).ToArray();
        Templates.Add(new Template(literals, holes.Select(h => int.Parse(h.Groups[1].Value)).ToArray(), english, literals.Sum(l => l.Length)));
    }

    static string Unescape(string text) => text.Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\\\", "\\");

    [GeneratedRegex(@"\{(\d+)\}")] private static partial Regex Plain();
    [GeneratedRegex(@"\{(\d+)(?::([^|}]*)\|([^}]*))?\}")] private static partial Regex Hole();
    [GeneratedRegex(@"(?<![\d.,])(?:[1-9]\d{0,2}(?:\.\d{3})+(?:,\d+)?|\d+,\d+)(?![\d]|[.,]\d)")] private static partial Regex Number();
    [GeneratedRegex(@"(\d[\d.,]*)[\u00a0 ]€")] private static partial Regex Euro();
    [GeneratedRegex(@"(\d)[\u00a0 ]%")] private static partial Regex Percent();
    [GeneratedRegex(@"^([^\p{L}\d]*)(.*?)([^\p{L}\d%€)]*)$", RegexOptions.Singleline)] private static partial Regex Edges();
    [GeneratedRegex(@"^([+−~≈-]?[\d.,]+(?:[\u00a0 ][%€])?)[\u00a0 ](.+)$", RegexOptions.Singleline)] private static partial Regex Counted();
    [GeneratedRegex(@"^[^\p{L}\d\s+\-−–„…{(,:.·&/‹*≈~|]+ (?=.)")] private static partial Regex Symbol();
    [GeneratedRegex(@"^(?:hl|ha|°Oe|p\. a\.|[A-Z])$")] private static partial Regex Unit();
}
