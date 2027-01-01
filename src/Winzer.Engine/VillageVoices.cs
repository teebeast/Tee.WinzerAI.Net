using Winzer.Engine.Data;

namespace Winzer.Engine;

/// <summary>
/// Was die Nachbarn sagen: ein Satz, der zum Charakter passt und sich auf etwas bezieht, das jeder sehen kann.
/// Nichts davon ändert den Spielstand, und nichts verrät Konto, Keller oder Ambitionen. Nur für die gelernten Gegner –
/// die aus Version 0.3.0 verhalten sich anders, als diese Sätze versprechen.
/// </summary>
public static class VillageVoices
{
    /// <summary>Höchstens ein Nachbar meldet sich je Zug: zuerst wer etwas Sichtbares getan hat, sonst in jedem zweiten Zug reihum</summary>
    public static VillageNews.Item? Line(GameState before, GameState after, string viewerId)
    {
        var speakers = after.Players.Where(p => p.Id != viewerId && p is { Ai: not null, Level: not null, Bankrupt: false }).ToList();
        if (speakers.Count == 0) return null;
        var turn = Bio.GameMonth(after);
        var news = VillageNews.Between(before, after, viewerId);
        for (var i = 0; i < speakers.Count; i++)
        {
            var p = speakers[(turn + i) % speakers.Count];
            var lines = About(p, before.Players.Find(o => o.Id == p.Id), [.. news.Where(n => n.PlayerId == p.Id).Select(n => n.Text)]);
            if (lines.Length > 0) return new(p.Id, lines[turn % lines.Length]);
        }
        // Der Oktober hat zwei Züge: im zweiten nicht dasselbe noch einmal
        if (turn % 2 != 0 || after.HalfMonth == 2) return null;
        var idle = speakers[turn / 2 % speakers.Count];
        var talk = Talk(idle);
        return new(idle.Id, talk[turn / 2 / speakers.Count % talk.Length]);
    }

    /// <summary>Sätze zu dem, was dieser Nachbar gerade sichtbar getan hat</summary>
    static string[] About(Player p, Player? old, string[] news)
    {
        bool Did(string part) => news.Any(n => n.Contains(part, StringComparison.Ordinal));
        var fair = Did("Weinmesse");
        var feast = Did("Hoffest");
        var bought = Did("zahlt") || Did("dazugekauft");
        var price = Did("verlangt am Hof");
        var medal = Did("Medaille") || Did("Goldmedaille");
        return p.Ai switch
        {
            AiProfileId.Tradition when fair => ["Auf der Weinmesse kennt man unser Haus seit Generationen.", "Wieder Weinmesse. Ein Handschlag zählt mehr als jede Anzeige."],
            AiProfileId.Tradition when bought => ["Diese Lage wollte schon mein Großvater haben."],
            AiProfileId.Tradition when medal => ["Gute Arbeit braucht keine laute Werbung.", "So hat man es hier schon immer gemacht."],
            AiProfileId.Genossenschaft when bought => ["Wieder ein Feld mehr. Zusammen sind wir größer.", "Fläche kann man nie genug haben."],
            AiProfileId.Genossenschaft when price && p.PriceLevel < 0 => ["Guter Wein für alle, zum kleinen Preis."],
            AiProfileId.Genossenschaft when medal => ["Eine Medaille, und trotzdem bleibt der Preis klein."],
            AiProfileId.Bio when feast => ["Hoffest! Bring die ganze Familie mit.", "Bei uns wird wieder gefeiert. Kommst du auch?", "Volles Haus, offene Kellertür. So gefällt mir das."],
            AiProfileId.Bio when Did("Straußwirtschaft") => ["Die Straußwirtschaft ist offen, setz dich dazu!"],
            AiProfileId.Bio when Did("Bio") => ["Keine Chemie mehr. Hör mal, wie es in den Reben summt.", "Das neue Siegel hängt schon am Tor."],
            AiProfileId.Schlitzohr when bought => ["Zu teuer? Mir doch egal, jetzt gehört es mir.", "Wer zögert, geht leer aus."],
            AiProfileId.Schlitzohr when price && p.PriceLevel > 0 => ["Guter Wein darf wehtun. Im Geldbeutel."],
            AiProfileId.Schlitzohr when medal => ["Eine Medaille? Dann kostet die Flasche ab morgen mehr."],
            _ => [],
        };
    }

    /// <summary>Was sie so sagen, wenn gerade nichts los ist – nur Sätze, die für jede Stufe stimmen</summary>
    static string[] Talk(Player p) => p.Ai switch
    {
        AiProfileId.Tradition =>
        [
            "Internet? Wein muss man riechen, nicht anklicken.", "Feste feiern die anderen. Ich stehe lieber im Keller.",
            "Ein ehrlicher Preis, nicht mehr und nicht weniger.", "Was sich bewährt hat, bleibt.",
        ],
        AiProfileId.Genossenschaft =>
        [
            "Kleine Preise, volle Regale.", "Bei uns zählt die Menge.", "Teuer kann jeder. Günstig ist die Kunst.", "Hast du noch ein Feld übrig? Wir nehmen es.",
        ],
        AiProfileId.Bio =>
        [
            "Unter meinen Reben summt und brummt es.", "Das nächste Hoffest kommt bestimmt.", "Gespritzt wird hier nicht.", "Land auf Pump? Ungern. Der Boden läuft nicht weg.",
        ],
        _ => p.CellarMaster is null
            ?
            [
                "Wer billig verkauft, hat nichts zu sagen.", "Ein Kellermeister? Das Geld spare ich mir.", "Man hört ja so einiges über die Nachbarn.", "Hoffest? Ich verschenke doch keinen Wein.",
            ]
            : ["Wer billig verkauft, hat nichts zu sagen.", "Man hört ja so einiges über die Nachbarn.", "Hoffest? Ich verschenke doch keinen Wein."],
    };

    /// <summary>Zuruf des Höchstbietenden bei der laufenden Versteigerung</summary>
    public static string? Bid(GameState state, AuctionLot lot)
    {
        if (lot.Leader is null || state.Players.Find(p => p.Id == lot.Leader) is not { Ai: { } ai, Level: not null }) return null;
        var dear = lot.Price > lot.Estimate * 1.1;
        return ai switch
        {
            AiProfileId.Tradition => dear ? "Diese Lage ist mir das wert." : "Ich kenne den Boden. Ich biete mit.",
            AiProfileId.Genossenschaft => "Wir brauchen Fläche.",
            AiProfileId.Bio => dear ? "Für diesen Boden mache ich eine Ausnahme." : "Mehr als den Schätzwert zahle ich ungern.",
            _ => dear ? "Mehr hast du nicht?" : "Das war erst der Anfang.",
        };
    }

    /// <summary>Kurzes Merkmal fürs Hofschild: Anbau und Preise</summary>
    public static string Mark(Player player)
    {
        var price = VillageNews.PriceWord(player) switch { null => "übliche Preise", "etwas mehr als üblich" => "etwas teurer", var word => word };
        return player.BioSince is not null || player.BioLabel is not null ? $"Bio, {price}" : price;
    }
}
