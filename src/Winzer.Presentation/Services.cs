using Winzer.Engine;

namespace Winzer.Presentation;

/// <summary>Ein gespeicherter Spielstand</summary>
public sealed record SaveSlot(string Id, DateTime SavedAt, GameState State);

/// <summary>Ablage für Spielstände und kleine Einstellungen – je Kopf (Desktop, Browser) eigens umgesetzt.</summary>
public interface ISaveStore
{
    /// <summary>Sichert den Stand; false, wenn das nicht gelang.</summary>
    bool Write(string id, GameState state);
    void Delete(string id);
    /// <summary>Alle lesbaren Spielstände, der zuletzt gespielte zuerst</summary>
    IReadOnlyList<SaveSlot> List();
    /// <summary>Ablageort für die Anzeige; null, wenn es keinen Ordner gibt</summary>
    string? Location { get; }
    string? GetSetting(string key);
    void SetSetting(string key, string value);
}

public enum Sound { Click, Harvest, Sale, Month, Medal, Frost, Scandal }

/// <summary>Ton: Frequenz in Hz, Dauer in Sekunden, Lautstärke 0–1</summary>
public readonly record struct Note(double Frequency, double Seconds, double Volume = 0.25);

/// <summary>Die Klänge des Spiels als Tonfolgen; jeder Kopf erzeugt daraus selbst den Ton.</summary>
public static class Scores
{
    public static readonly IReadOnlyDictionary<Sound, Note[]> All = new Dictionary<Sound, Note[]>
    {
        [Sound.Click] = [new(660, 0.04, 0.12)],
        [Sound.Harvest] = [new(392, 0.08), new(494, 0.08), new(587, 0.14)],
        [Sound.Sale] = [new(880, 0.06), new(1175, 0.12)],
        [Sound.Month] = [new(330, 0.10, 0.18), new(262, 0.16, 0.18)],
        [Sound.Medal] = [new(523, 0.10), new(659, 0.10), new(784, 0.10), new(1047, 0.28)],
        [Sound.Frost] = [new(1568, 0.07, 0.15), new(1319, 0.07, 0.15), new(1047, 0.2, 0.15)],
        [Sound.Scandal] = [new(196, 0.2), new(185, 0.2), new(147, 0.4)],
    };
}

public interface IAudio
{
    bool Muted { get; set; }
    void Play(Sound sound);
}

/// <summary>Ablage im Arbeitsspeicher – für Tests und als Rückfall.</summary>
public sealed class MemorySaveStore : ISaveStore
{
    readonly Dictionary<string, SaveSlot> slots = [];
    readonly Dictionary<string, string> settings = [];

    public bool Write(string id, GameState state)
    {
        slots[id] = new SaveSlot(id, DateTime.Now, state.Clone());
        return true;
    }

    public void Delete(string id) => slots.Remove(id);
    public IReadOnlyList<SaveSlot> List() => slots.Values.OrderByDescending(s => s.SavedAt).ToList();
    public string? Location => null;
    public string? GetSetting(string key) => settings.GetValueOrDefault(key);
    public void SetSetting(string key, string value) => settings[key] = value;
}

public sealed class SilentAudio : IAudio
{
    public bool Muted { get; set; } = true;
    public void Play(Sound sound) { }
}
