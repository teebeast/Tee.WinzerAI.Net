using Microsoft.JSInterop;
using Winzer.Engine;
using Winzer.Presentation;

namespace Winzer.Web;

/// <summary>
/// Spielstände in der IndexedDB, Einstellungen im localStorage des Browsers. Die IndexedDB antwortet erst später, das
/// Spiel fragt aber sofort: Deshalb liegen alle Stände nach <see cref="LoadAsync"/> im Speicher, und Änderungen werden
/// dort und gleich danach in der Datenbank eingetragen. Das Format ist dasselbe wie in den Dateien der Desktop-App.
/// </summary>
public sealed class BrowserSaveStore(IJSInProcessRuntime js) : ISaveStore
{
    readonly Dictionary<string, string> saves = [];
    bool failed;

    /// <summary>Eine Änderung kam nicht in der Datenbank an (voll, gesperrt, privates Fenster)</summary>
    public event Action? Failed;

    public async Task LoadAsync()
    {
        try
        {
            foreach (var (id, content) in await js.InvokeAsync<Dictionary<string, string>>("winzer.saves.all")) saves[id] = content;
        }
        catch (JSException)
        {
            failed = true;
        }
    }

    public string? Location => null;

    /// <summary>
    /// Trägt den Stand ein. Ob die Datenbank ihn annimmt, steht erst danach fest: Scheitert es, meldet <see cref="Failed"/>
    /// das, und weitere Aufrufe liefern false, bis wieder einer gelingt.
    /// </summary>
    public bool Write(string id, GameState state)
    {
        var content = SaveFile.Compose(state);
        saves[id] = content;
        _ = Store("winzer.saves.put", id, content);
        return !failed;
    }

    public void Delete(string id)
    {
        saves.Remove(id);
        _ = Store("winzer.saves.remove", id);
    }

    async Task Store(string function, params object[] args)
    {
        try
        {
            await js.InvokeVoidAsync(function, args);
            failed = false;
        }
        catch (JSException)
        {
            if (failed) return;
            failed = true;
            Failed?.Invoke();
        }
    }

    public IReadOnlyList<SaveSlot> List() =>
        saves.Select(s => SaveFile.Parse(s.Key, s.Value)).OfType<SaveSlot>().OrderByDescending(s => s.SavedAt).ToList();

    public string? GetSetting(string key) => js.Invoke<string?>("winzer.settings.get", key);
    public void SetSetting(string key, string value) => js.InvokeVoid("winzer.settings.set", key, value);
}
