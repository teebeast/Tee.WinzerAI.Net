using Microsoft.JSInterop;
using Winzer.Presentation;

namespace Winzer.Web;

/// <summary>Spielt die Tonfolgen aus <see cref="Scores"/> über Web Audio.</summary>
public sealed class WebAudio(IJSInProcessRuntime js) : IAudio
{
    public bool Muted { get; set; }

    public void Play(Sound sound)
    {
        if (!Muted) js.InvokeVoid("winzer.play", (object)Scores.All[sound].Select(n => new[] { n.Frequency, n.Seconds, n.Volume }).ToArray());
    }
}

/// <summary>Die Lizenzdatei neben der veröffentlichten Seite (installer/build-web.ps1); im Entwicklerbau fehlt sie.</summary>
public sealed class WebNotices(IJSInProcessRuntime js) : INotices
{
    string? text;

    public async Task LoadAsync(HttpClient http)
    {
        try
        {
            using var response = await http.GetAsync(ThirdPartyNotices.FileName);
            // Manche Server liefern für fehlende Dateien die Startseite
            if (response.IsSuccessStatusCode && response.Content.Headers.ContentType?.MediaType != "text/html") text = await response.Content.ReadAsStringAsync();
        }
        catch (HttpRequestException)
        {
            // Offline: Die Lizenzseite sagt dann, dass die Datei fehlt
        }
    }

    public string? Read() => text;

    public bool Open()
    {
        js.InvokeVoid("open", ThirdPartyNotices.FileName, "_blank");
        return true;
    }
}
