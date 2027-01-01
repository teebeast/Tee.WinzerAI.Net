using System.Text.Json;
using Winzer.Engine;
using Winzer.Engine.Data;
using Winzer.Engine.Opponents;
using static Winzer.Engine.Util;
using A = Winzer.Engine.GameAction;

namespace Winzer.Probe;

/// <summary>Ein Regler (<c>Feld</c> der Aktion wird mit dem eingestellten Wert mal <c>Mal</c> gefüllt)</summary>
public sealed record Menge(string Feld, double Min, double Max, double Schritt, double Start, string Einheit, double Mal = 1);

public sealed record Option(object Wert, string Text);

public sealed record Wahl(string Feld, List<Option> Optionen);

/// <summary>Ein Knopf. <c>Grund</c> sagt, warum er gerade nicht geht; <c>Sicher</c> verlangt eine Rückfrage.</summary>
public sealed record Knopf(string Text, List<GameAction> Aktion, string? Grund, string? Wirkung, Menge? Menge, Wahl? Wahl, bool Sicher, bool Haupt);

public sealed record Karte(string Id, string Gruppe, string Titel, string Text, List<string[]> Werte, List<Knopf> Knoepfe, string? Bild = null, string? Schild = null, bool Frei = false);

/// <summary>Baut aus dem Spielstand, was die Seite zeigt: für den Menschen am Zug samt allen Handlungen mit Begründung.</summary>
public static class Sicht
{
    static readonly JsonSerializerOptions Aus = new(global::Winzer.Engine.Json.Options) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    static string N(double v, int d = 0) => FormatNumber(v, d);
    static string E(double v) => FormatEuro(Js.Round(v));
    static string Cent(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " €";
    static string Prozent(double v) => N(v * 100) + " %";
    static string Vorzeichen(double v, int d = 0) => (v == 0 ? "" : v > 0 ? "+" : "−") + N(Math.Abs(v), d);

    public static string Auswahl() => JsonSerializer.Serialize(new
    {
        gebiete = Regions.All.Values.Select(r => new { id = r.Id, name = r.Name, text = r.Character.Profile }),
        charaktere = Ai.AiProfiles.Values.Select(p => new { id = p.Id, name = p.Name, text = Characters.StyleText(p.Id), gut = Ai.AiEstateNames[p.Id] }),
        stufen = Characters.Levels.Select(l => new { id = l, name = Characters.LevelName(l), text = Characters.LevelText(l) }),
        grade = Economy.Difficulties.Select(d => new { id = d.Key, name = d.Value.Name, text = d.Value.Description }),
    }, Aus);

    /// <summary>Folgen einer Aktion ohne Zufall, z. B. „−12.000 €, +4 Punkte“</summary>
    public static string? Wirkung(GameState state, GameAction action)
    {
        if (action is A.Decide or A.Sabotage or A.AuctionBid or A.AuctionPass or A.EndTurn or A.AutoSkipTurn or A.AcceptOrder or A.DeclineOrder or A.AnswerExport
            or A.GambleIceWine or A.OfferPlot or A.WithdrawPlot or A.ChooseGoal or A.ChooseAmbition or A.FireCellarMaster or A.Adulterate) return null;
        // Ob eine Prüfung Gepanschtes entdeckt, verrät die Vorschau nicht
        if (action is A.Register r && Rules.CurrentPlayer(state).Bottles.Find(l => l.Id == r.LotId)?.Adulterated is not null) return null;
        if (action is A.MakeSekt m && Rules.CurrentPlayer(state).Cellar.Find(b => b.Id == m.BatchId) is { } base1)
            return $"−{E(Js.Round(Market.HlToBottles(m.Hectoliters) * Cellar.SektCost(Rules.CurrentPlayer(state))))} · {CellarOutlook.SektText(state, Rules.CurrentPlayer(state), base1, m.Hectoliters)}";
        if (action is A.ToBarrique t && Rules.CurrentPlayer(state).Cellar.Find(b => b.Id == t.BatchId) is { } base2) return CellarOutlook.BarriqueText(state, base2);
        if (action is A.HoldWine h) return h.Hold ? "Hofladen und Internet verkaufen ihn nicht mehr" : "wird am Monatsende wieder verkauft";
        var copy = state.Clone();
        copy.Silent = true;
        var before = Rules.CurrentPlayer(state);
        if (Game.ApplyInPlace(copy, action) is not null) return null;
        var after = Rules.CurrentPlayer(copy);
        if (action is A.SetPriceLevel) return $"etwa {N(RulesV2.DirectDemand(copy, after))} Flaschen Nachfrage im Monat, {N(RulesV2.SalesCostShare(copy, after) * 100)} % Vertriebskosten";
        var parts = new List<string>();
        if (Math.Abs(after.Money - before.Money) >= 0.5) parts.Add(Vorzeichen(after.Money - before.Money) + " €");
        if (Math.Abs(after.Points - before.Points) >= 0.5) parts.Add(Vorzeichen(after.Points - before.Points) + " Punkte");
        if (Math.Abs(after.Reputation - before.Reputation) >= 0.05) parts.Add("Bekanntheit " + Vorzeichen(after.Reputation - before.Reputation, 1));
        return parts.Count > 0 ? string.Join(", ", parts) : null;
    }

    public static string Json(GameState s, GameState? vorher = null)
    {
        var me = s.Players.Find(p => p.Ai is null);
        var over = !string.IsNullOrEmpty(s.WinnerId) || s.Finished;
        var turn = Rules.CurrentPlayer(s);
        var mine = me is not null && !over && turn == me;
        return JsonSerializer.Serialize(new
        {
            jahr = s.Year,
            monat = s.Month,
            haelfte = s.HalfMonth,
            zug = RulesV2.TurnName(s),
            naechster = RulesV2.NextTurnName(s),
            zeit = s.Year - 1 + (s.Month - 1 + (s.HalfMonth == 2 ? 0.5 : 0)) / 12.0,
            wetter = s.LastWeather is { } w ? Weather.WeatherLabels[w] : null,
            wetterArt = s.LastWeather,
            prognose = new[] { s.Forecast.Sonnig, s.Forecast.Wechselhaft, s.Forecast.Nass },
            ziel = s.TargetPoints,
            sieger = s.WinnerId,
            vorbei = over,
            amZug = turn.Id,
            meinZug = mine,
            spieler = s.Players.Select(p => Gut(s, p)),
            ich = me is null ? null : Kasse(s, me),
            hinweise = mine ? Advisor.MonthHints(s, me!).Select(h => new { text = h.Text, wichtig = h.Important, bereich = h.Area }) : null,
            log = s.Log.Where(l => me is null ? l.PlayerId is null : l.PlayerId is null || l.PlayerId == me.Id).TakeLast(60).Select(l => new { jahr = l.Year, monat = l.Month, text = l.Text, ton = l.Tone, mein = l.PlayerId is not null }),
            dorf = me is null || vorher is null ? null : VillageNews.Between(vorher, s, me.Id).Select(n => new { gut = n.PlayerId, text = n.Text }),
            spruch = me is null || vorher is null || VillageVoices.Line(vorher, s, me.Id) is not { } line ? null : new { gut = line.PlayerId, text = line.Text },
            auktion = Versteigerung(s, me),
            praemierung = s.LastShow is { } show && show.Entries.Count > 0 ? new
            {
                name = Economy.Competitions[show.Competition].Name, jahr = show.Year,
                weine = show.Entries.Where(e => me is not null && e.PlayerId == me.Id).Select(e => new { wein = e.Wine, jury = e.Jury, wertung = e.Score, medaille = e.Medal, punkte = e.Points }),
            } : null,
            karten = mine ? new Handlungen(s, me!).Alle() : null,
        }, Aus);
    }

    static object Gut(GameState s, Player p) => new
    {
        id = p.Id,
        name = p.Name,
        mensch = p.Ai is null,
        punkte = Js.Round(p.Points),
        ha = Market.TotalHectares(p),
        bekannt = Js.Round(p.Reputation),
        siegel = BioData.BioInfo(p)?.Name,
        bauten = p.Buildings,
        vinothek = p.HasVinothek,
        pleite = p.Bankrupt,
        merkmal = p.Ai is null || p.Level is null ? null : VillageVoices.Mark(p),
        charakter = p.Ai,
        stufe = p.Level is { } l ? Characters.LevelName(l) : null,
        gedanke = p.Thought,
        bekanntIst = VillageNews.Portrait(s, p).Select(t => new[] { t.Label, t.Text }),
        lagen = p.Plots.Select(plot => new
        {
            id = plot.Id, name = plot.Name, ha = plot.Hectares,
            sorte = plot.Grape is { } g ? Grapes.All[g].Name : null,
            rot = plot.Grape is { } c && Grapes.All[c].Color == GrapeColor.Rot,
            stand = plot.Grape is null ? "brache" : Rules.PlotAgeFactor(plot, s.Year) == 0 ? "jung" : plot.HarvestedThisYear ? "gelesen" : plot.IceWineGamble ? "eiswein" : "tragend",
            reife = plot.Oechsle, netz = plot.HailNet,
        }),
    };

    static object Kasse(GameState s, Player p)
    {
        var costs = Market.MonthlyCosts(p, s.Month);
        return new
        {
            id = p.Id,
            geld = p.Money,
            kredit = p.Loan,
            frei = Market.AvailableCredit(p),
            kosten = costs.Total,
            vermoegen = Market.NetWorth(p),
            bekannt = Js.Round(p.Reputation),
            tank = Rules.UsedTankHl(p),
            tankMax = p.TankCapacityHl,
            flaschen = p.Bottles.Sum(l => l.Bottles),
            absatz = RulesV2.DirectDemand(s, p),
            pleite = p.Bankrupt,
            effekte = p.Effects.Select(e => new { text = e.Label, monate = e.MonthsLeft }),
            rueckblick = p.Review,
        };
    }

    static object? Versteigerung(GameState s, Player? me)
    {
        if (s.Auction is not { } a) return null;
        var open = Auction.AwaitingLot(s);
        var mine = me is not null && open?.Awaiting == me.Id;
        return new
        {
            live = a.Phase == AuctionPhase.Live,
            monat = Game.MonthNames[a.Month - 1],
            lose = a.Lots.Where(l => me is null || l.RegionId == me.RegionId).Select(l => new
            {
                id = l.Id, name = l.Name, ha = l.Hectares, sorte = l.Grape is { } g ? Grapes.All[g].Name : "Brache", lage = Auction.SiteLabels.GetValueOrDefault(l.Site, ""),
                schaetzung = l.Estimate, ausruf = l.StartPrice, preis = l.Price, stand = l.Status,
                fuehrt = l.Leader is null ? null : Auction.BidderName(s, l.Leader),
                gebote = l.Status == LotStatus.Pending ? [] : l.Bids.Select(b => new { wer = Auction.BidderName(s, b.Bidder), betrag = b.Amount }).ToList(),
                zuruf = mine && l == open ? VillageVoices.Bid(s, l) : null,
                anteil = l.Estimate > 0 && l.Leader is not null ? Js.Round(l.Price / l.Estimate * 100) : (double?)null,
                dran = mine && l == open,
            }),
            knoepfe = mine ? Bieten(s, me!, open!) : null,
        };
    }

    static List<Knopf> Bieten(GameState s, Player me, AuctionLot lot)
    {
        var min = Auction.NextMinimum(lot);
        var max = Math.Floor(Auction.MaxAffordableBid(me) / 1000) * 1000;
        var bid = new A.AuctionBid(lot.Id, min);
        var problem = Game.ValidateAction(s, bid);
        return
        [
            new("Bieten", [bid], problem, null, new Menge("amount", min, Math.Max(min, max), 1000, min, "€"), null, false, true),
            new("Aussteigen", [new A.AuctionPass(lot.Id)], null, null, null, null, false, false),
        ];
    }

    /// <summary>Alle Handlungen eines Zugs, nach Bereichen geordnet</summary>
    sealed class Handlungen(GameState s, Player me)
    {
        Knopf K(string text, GameAction a, Menge? menge = null, Wahl? wahl = null, bool sicher = false, bool haupt = false)
        {
            var problem = Game.ValidateAction(s, a);
            return new(text, [a], problem, problem is null ? Wirkung(s, a) : null, menge, wahl, sicher, haupt);
        }

        static List<string[]> W(params (string, string)[] values) => values.Select(v => new[] { v.Item1, v.Item2 }).ToList();

        public object Alle() => new { hof = Hof(), weinberg = Weinberg(), keller = Keller(), verkauf = Verkauf(), buero = Buero() };

        // ---- Hof: Entscheidungen und Ziele ----

        List<Karte> Hof()
        {
            var cards = new List<Karte>();
            if (me.Decision is { } d)
            {
                cards.Add(new("entscheidung", "Entscheidung", d.Title, d.Text, [], d.Options.Select((o, i) =>
                    K(o.Label, new A.Decide(i), haupt: i == 0) with { Wirkung = string.Join(" · ", new[] { o.Hint, o.Cost > 0 ? E(o.Cost) : "" }.Where(t => t != "")) }).ToList()));
            }
            if (me.Goal is null && me.GoalOffers.Count > 0)
            {
                foreach (var g in me.GoalOffers.Select(RulesV2.Goal).OfType<GoalDef>())
                    cards.Add(new("ziel-" + g.Id, "Jahresziel wählen", g.Title, g.Text(s, me), W(("Für dein Gut", GoalRating.Label(me, g)), ("Bringt", $"{N(GoalRating.Points(me, g))} Punkte")), [K("Dieses Ziel nehmen", new A.ChooseGoal(g.Id), haupt: true)]));
            }
            else if (RulesV2.Goal(me.Goal) is { } goal)
            {
                var (v, t) = goal.Progress(s, me);
                cards.Add(new("ziel", "Jahresziel", goal.Title, goal.Text(s, me), W(("Stand", $"{N(v)} von {N(t)}"), ("Bringt", $"{N(GoalRating.Points(me, goal))} Punkte")), []));
            }
            foreach (var a in me.Ambitions.Select(RulesV2.Ambition).OfType<AmbitionDef>())
            {
                var (v, t) = a.Progress(s, me);
                cards.Add(new("ambition-" + a.Id, "Deine Ambitionen", a.Name, a.Text, W(("Stand", me.AmbitionsDone.Contains(a.Id) ? "geschafft" : $"{N(v)} von {N(t)}"), ("Bringt", $"{N(a.Points)} Punkte")), []));
            }
            if (me.Ambitions.Count < RulesV2.AmbitionCount && RulesV2.AmbitionsOpen(s))
            {
                foreach (var a in RulesV2.Ambitions.Where(a => !me.Ambitions.Contains(a.Id)))
                    cards.Add(new("ambition-" + a.Id, $"Ambition wählen (noch {RulesV2.AmbitionCount - me.Ambitions.Count})", a.Name, a.Text, W(("Bringt", $"{N(a.Points)} Punkte"), ("Einstufung", a.Difficulty)), [K("Diese Ambition nehmen", new A.ChooseAmbition(a.Id), haupt: true)]));
            }
            return cards;
        }

        // ---- Weinberg ----

        List<Karte> Weinberg()
        {
            var cards = new List<Karte>();
            var harvest = Rules.HarvestMonths.Contains(s.Month);
            var bearing = Defense.BearingPlots(s, me);
            if (harvest && bearing.Count(p => !p.IceWineGamble) > 1)
            {
                var all = bearing.Where(p => !p.IceWineGamble).ToList();
                cards.Add(new("alle-lesen", "Lese", "Alle Lagen auf einmal lesen", $"{all.Count} Lagen, zusammen etwa {N(all.Sum(p => Game.HarvestPreview(s, me, p).Hectoliters))} hl. Im Tank ist Platz für {N(Math.Max(0, me.TankCapacityHl - Rules.UsedTankHl(me)))} hl.", [],
                    [new("Alle lesen", all.Select(p => (GameAction)new A.Harvest(p.Id)).ToList(), null, $"−{E(all.Sum(p => Game.HarvestPreview(s, me, p).Cost))} Lesekosten", null, null, false, true)]));
            }
            foreach (var p in me.Plots)
            {
                var values = W(("Fläche", $"{N(p.Hectares, 1)} ha"), ("Lage", Auction.SiteLabels.GetValueOrDefault(p.Site, "")));
                var buttons = new List<Knopf>();
                string text;
                if (p.Grape is { } g)
                {
                    var grape = Grapes.All[g];
                    var factor = Rules.PlotAgeFactor(p, s.Year);
                    text = factor == 0 ? $"Junge Reben, tragen ab Jahr {p.PlantedYear + 2}." : p.HarvestedThisYear ? "Für dieses Jahr gelesen." : p.IceWineGamble ? $"Hängt für Eiswein. Chance auf Frost: {Prozent(Vineyard.IceWineChance(s, me.RegionId))}." : p.Oechsle > 0 ? "Trauben hängen und reifen." : "Trägt in diesem Jahr.";
                    values.Add(["Rebe", grape.Name]);
                    if (factor > 0 && !p.HarvestedThisYear)
                    {
                        if (p.Oechsle > 0) values.Add(["Mostgewicht", $"{N(p.Oechsle)} °Oe{(p.Botrytis ? ", Edelfäule" : "")}"]);
                        values.Add(["Gesundheit", Prozent(p.Health)]);
                        if (harvest)
                        {
                            var h = Game.HarvestPreview(s, me, p);
                            values.Add(["Jetzt gelesen", $"{N(h.Hectoliters)} hl {Quality.QualityInfo(h.Level).Name}, Güte {N(h.Quality)}"]);
                            var next = Quality.QualityLevels.FirstOrDefault(q => !q.Special && q.MinOechsle > p.Oechsle);
                            if (next is not null) values.Add(["Nächste Stufe", $"{next.Name} ab {N(next.MinOechsle)} °Oe"]);
                        }
                        buttons.Add(K("Lesen", new A.Harvest(p.Id), haupt: true));
                        if (grape.Color == GrapeColor.Rot) buttons.Add(K("Als Rosé lesen", new A.Harvest(p.Id, true)));
                        buttons.Add(p.IceWineGamble
                            ? K("Doch kein Eiswein", new A.GambleIceWine(p.Id, false))
                            : K($"Für Eiswein hängen lassen (Frost {Prozent(Vineyard.IceWineChance(s, me.RegionId))})", new A.GambleIceWine(p.Id, true)));
                    }
                }
                else
                {
                    text = p.ForAuction ? "Zur Versteigerung angemeldet." : "Brache. Gepflanzt wird im März und April.";
                    var region = Regions.All[me.RegionId];
                    string Fit(double v) => v >= 2 ? "passt sehr gut" : v >= 1 ? "passt gut" : v >= 0 ? "geht" : "passt schlecht";
                    var options = Grapes.All.Values.OrderByDescending(x => region.Suitability[x.Id]).ThenByDescending(x => x.QualityPotential)
                        .Select(x => new Option(x.Id, $"{x.Name}, {(x.Color == GrapeColor.Rot ? "rot" : "weiß")}, {Fit(region.Suitability[x.Id])}, {E(x.PlantCostPerHa * p.Hectares)}")).ToList();
                    buttons.Add(K("Pflanzen", new A.Plant(p.Id, (GrapeId)options[0].Wert), wahl: new("grape", options), haupt: true));
                }
                if (p.HailNet) values.Add(["Hagelnetz", "gespannt"]); else buttons.Add(K("Hagelnetz spannen", new A.InstallHailNet(p.Id)));
                if (p.Irrigation) values.Add(["Bewässerung", "verlegt"]); else buttons.Add(K("Bewässerung verlegen", new A.InstallIrrigation(p.Id)));
                buttons.Add(p.ForAuction ? K("Von der Versteigerung zurückziehen", new A.WithdrawPlot(p.Id)) : K("Zur Versteigerung anmelden", new A.OfferPlot(p.Id), sicher: true));
                buttons.Add(K("Sofort verkaufen", new A.SellPlot(p.Id), sicher: true));
                if (p.Grape is not null) buttons.Add(K("Roden", new A.ClearPlot(p.Id), sicher: true));
                cards.Add(new("lage-" + p.Id, "Lagen", p.Name, text, values, buttons, p.Grape is null ? "brache" : p.HarvestedThisYear ? "gelesen" : Grapes.All[p.Grape.Value].Color == GrapeColor.Rot ? "rot" : "weiss"));
            }
            var label = BioData.BioInfo(me);
            var protection = new List<Knopf>();
            foreach (var kind in new[] { ProtectionStrategy.Conventional, ProtectionStrategy.Bio, ProtectionStrategy.None })
                if (kind != me.Protection) protection.Add(K($"Umstellen auf: {Economy.Protection[kind].Name}", new A.SetProtection(kind), sicher: me.Protection == ProtectionStrategy.Bio || kind == ProtectionStrategy.None));
            protection.Add(K(Bio.NextBioLabel(me) is { } nextLabel ? $"Siegel {BioData.BioLabels[nextLabel].Name} beantragen" : "Nächstes Bio-Siegel", new A.ApplyBioLabel()));
            var info = Economy.Protection[me.Protection];
            cards.Add(new("schutz", "Schutz für alle Lagen", $"Pflanzenschutz: {info.Name}", "Gespritzt wird von Mai bis August. Bio schützt etwas schwächer und kostet mehr, führt aber nach zwei Jahren zum ersten Siegel.",
                W(("Wirkung", Prozent(info.Protection)), ("Kosten im Jahr", $"{E(info.CostPerHa)} je ha"), ("Siegel", label?.Name ?? "keins")), protection));
            var frost = Defense.FrostChance(s, me);
            cards.Add(new("wetter", "Schutz für alle Lagen", "Wetter abwehren", "Frostkerzen helfen im April und Mai gegen Spätfrost. Die Versicherung ersetzt 80 % eines Ernteschadens und wird von Januar bis April abgeschlossen.",
                W(("Frostgefahr jetzt", Prozent(frost)), ("Hagel im Sommer", Prozent(Defense.HailChance(s)) + " je Monat"), ("Versichert", Defense.IsInsured(s, me) ? "ja" : "nein")),
                [K("Frostkerzen aufstellen", new A.FrostCandles(), haupt: frost > 0), K("Ernte versichern", new A.InsureHarvest())]));
            return cards;
        }

        // ---- Keller ----

        static double Half(double v) => Math.Floor(v * 2) / 2;

        Menge Hl(WineBatch b, double costPerHl = 0, double limit = double.MaxValue)
        {
            var max = Math.Min(b.Hectoliters, limit);
            if (costPerHl > 0 && me.Money < max * costPerHl) max = Math.Max(1, Half(me.Money / costPerHl));
            max = Math.Max(Math.Min(1, b.Hectoliters), Math.Min(max, b.Hectoliters));
            return new("hectoliters", Math.Min(1, max), max, 1, max, "hl");
        }

        List<Karte> Keller()
        {
            var cards = new List<Karte>();
            var ready = me.Cellar.Where(b => b.MonthsUntilReady == 0).ToList();
            if (ready.Count > 1)
            {
                var cost = ready.Sum(b => Market.HlToBottles(b.Hectoliters) * Cellar.BottleCost(me));
                cards.Add(new("alle-abfuellen", "Im Tank und im Fass", "Alles Fertige abfüllen", $"{ready.Count} Weine, {N(ready.Sum(b => b.Hectoliters))} hl.", [],
                    [new("Alles abfüllen", ready.Select(b => (GameAction)new A.Bottle(b.Id, b.Hectoliters)).ToList(), me.Money < cost ? $"Dafür braucht es {E(cost)}. Einzeln geht auch weniger." : null, $"−{E(cost)}", null, null, false, true)]));
            }
            foreach (var b in me.Cellar)
            {
                var values = W(("Menge", $"{N(b.Hectoliters, 1)} hl"), ("Güte", N(b.Quality)), ("Reife", b.MonthsUntilReady == 0 ? "fertig" : $"noch {b.MonthsUntilReady} Monate"), ("Liegt im", b.Barrique ? "Barrique" : "Tank"));
                var bottle = Hl(b, Economy.BottlesPerHl * Cellar.BottleCost(me));
                var sekt = Hl(b, Economy.BottlesPerHl * Cellar.SektCost(me)); // zehn Hektoliter reichen für die Punkte
                sekt = sekt with { Start = Math.Min(10, sekt.Start) };
                var buttons = new List<Knopf>
                {
                    K("Abfüllen", new A.Bottle(b.Id, bottle.Start), bottle, haupt: true),
                    K("Sekt ansetzen", new A.MakeSekt(b.Id, sekt.Start), sekt),
                    K("Ins Barrique legen", new A.ToBarrique(b.Id)),
                };
                if (Products.IsFreshMust(s, b))
                {
                    var most = Hl(b, 0, Math.Max(1, Products.FederweisserCapacity(me)));
                    buttons.Add(K($"Als {Products.FederweisserName(b)} verkaufen", new A.SellFederweisser(b.Id, most.Start), most));
                }
                var tricks = Economy.Adulteration.Select(t => new Option(t.Key, $"{t.Value.Name}, {Prozent(t.Value.Detection)} Risiko bei der Prüfung")).ToList();
                buttons.Add(K("Heimlich nachhelfen", new A.Adulterate(b.Id, AdulterationMethod.Wasser), wahl: new("method", tricks), sicher: true));
                cards.Add(new("wein-" + b.Id, "Im Tank und im Fass", Rules.WineLabel(b), b.Adulterated is null ? "" : "An diesem Wein wurde gedreht.", values, buttons, Farbe(b)));
            }
            var testable = me.Bottles.Where(l => Game.ValidateAction(s, new A.Register(l.Id)) is null).ToList();
            if (testable.Count > 1)
                cards.Add(new("alle-pruefen", "In Flaschen", "Alle Posten prüfen lassen", $"{testable.Count} Posten warten auf die amtliche Prüfung.", [],
                    [new("Alle prüfen lassen", testable.Select(l => (GameAction)new A.Register(l.Id)).ToList(), null, $"−{E(testable.Count * Economy.RegisterFee)}", null, null, false, true)]));
            foreach (var l in me.Bottles.Where(l => !l.Registered))
                cards.Add(new("flasche-" + l.Id, "In Flaschen", Rules.WineLabel(l), "Ohne Prüfung bleibt Prädikatswein liegen. Mit ihr bringt er Punkte und darf in Handel, Export und Prämierung.", Los(l), [K("Prüfen lassen", new A.Register(l.Id), haupt: true)], Farbe(l), FarmShop.StatusText(s, me, l), FarmShop.Sellable(me, l)));
            var tank = new Menge("hectoliters", 10, 500, 10, 50, "hl");
            var oak = new Menge("hectoliters", 5, 100, 5, 20, "hl");
            cards.Add(new("tanks", "Ausstattung", "Tanks und Fässer", "Ein Hektoliter Tank kostet 200 €, im Barrique 600 €. Was bei der Lese nicht in den Tank passt, geht billig weg.",
                W(("Tank", $"{N(Rules.UsedTankHl(me))} von {N(me.TankCapacityHl)} hl belegt"), ("Barrique", $"{N(Rules.UsedBarriqueHl(me))} von {N(me.BarriqueCapacityHl)} hl belegt")),
                [K("Tanks kaufen", new A.ExpandTank(50), tank), K("Barriquefässer kaufen", new A.ExpandBarrique(20), oak)]));
            string Skills(CellarMaster m) => string.Join(", ", m.Skills.Select(k => CellarMasters.Skills[k].Name));
            if (me.CellarMaster is { } master)
                cards.Add(new("kellermeister", "Kellermeister", master.Name, master.Settling > 0 ? $"Arbeitet sich noch {master.Settling} Monate ein." : "Arbeitet für dich.",
                    W(("Güte", $"+{N(master.Talent + CellarMasters.Experience(master, s.Year))}"), ("Kann", Skills(master)), ("Gehalt", $"{E(master.Salary)} im Monat")), [K("Entlassen", new A.FireCellarMaster(), sicher: true)]));
            for (var i = 0; i < s.CellarMasterCandidates.Count; i++)
            {
                var c = s.CellarMasterCandidates[i];
                if (c.Name == me.CellarMaster?.Name) continue;
                cards.Add(new("bewerber-" + i, "Kellermeister", c.Name, me.CellarMaster is null ? "Bewirbt sich bei dir." : $"Würde {me.CellarMaster.Name} ablösen.",
                    W(("Güte", $"+{N(c.Talent)}"), ("Kann", Skills(c)), ("Gehalt", $"{E(c.Salary)} im Monat")), [K("Einstellen", new A.HireCellarMaster(i), sicher: me.CellarMaster is not null)]));
            }
            return cards;
        }

        static string Farbe(WineInfo w) => w is BottleLot { Sparkling: true } ? "sekt" : w.Rose ? "rose" : Grapes.All[w.Grape].Color == GrapeColor.Rot ? "rot" : "weiss";

        List<string[]> Los(BottleLot l)
        {
            var values = W(("Menge", $"{N(l.Bottles)} Flaschen"), ("Güte", N(l.Quality)));
            if (l.MonthsUntilReady > 0) values.Add(["Reift noch", $"{l.MonthsUntilReady} Monate"]);
            values.Add(["Ab Hof", $"{Cent(Market.BottlePrice(l, me, s) * RulesV2.DirectPriceFactor(s, me))} je Flasche"]);
            foreach (var a in l.Awards) values.Add([Economy.MedalNames[a.Medal], $"{Economy.Competitions[a.Competition].Name}, Jahr {a.Year}"]);
            return values;
        }

        // ---- Verkauf ----

        List<Karte> Verkauf()
        {
            var cards = new List<Karte>();
            var shop = FarmShop.Of(s, me);
            var months = FarmShop.MonthsThisTurn(s);
            var shopRows = W(("Jetzt", $"{Vorzeichen(me.PriceLevel * 100)} %"), ("Nachfrage", $"{N(shop.Demand)} Flaschen im Monat"),
                ("Verkäuflich", $"{N(shop.Ready)} Flaschen{(shop.Demand > 0 && shop.Ready > 0 ? $", reicht {N(shop.Ready / shop.Demand, 1)} Monate" : "")}"),
                (months == 2 ? "Verkauf im Winter (2 Monate)" : "Verkauf am Monatsende", months == 0 ? "erst nach der zweiten Monatshälfte" : $"{N(shop.Sold)} Flaschen"));
            if (shop.Entered > 0) shopRows.Add(["Für die Jury", $"{N(shop.Entered)} Flaschen"]);
            if (shop.Held > 0) shopRows.Add(["Von dir zurückgehalten", $"{N(shop.Held)} Flaschen"]);
            if (shop.Untested > 0) shopRows.Add(["Wartet auf amtliche Prüfung", $"{N(shop.Untested)} Flaschen"]);
            cards.Add(new("preis", "Ab Hof", "Preisniveau im Hofladen", "Der Hofladen verkauft am Monatsende von selbst, die ältesten Weine zuerst. Höhere Preise kosten Kundschaft, bekannte Güter verlieren weniger. Günstiger Wein verkauft sich fast von selbst, teurer braucht Werbung: Je 10 % Aufschlag gehen 5 % mehr vom Erlös an den Vertrieb.",
                shopRows,
                [K("Preisniveau setzen", new A.SetPriceLevel(me.PriceLevel), new Menge("level", -20, 20, 5, Js.Round(me.PriceLevel * 100), "%", 0.01))]));
            foreach (var o in me.Orders)
                cards.Add(Auftrag(o, "Aufträge", $"Liefern bis {Orders.DeadlineText(o)}.", [K("Liefern", new A.DeliverOrder(o.Id), haupt: true)]));
            foreach (var o in me.OrderOffers)
                cards.Add(Auftrag(o, "Aufträge", $"Anfrage. Liefern bis {Orders.DeadlineText(o)}. Wer den Termin verpasst, zahlt {Prozent(Orders.OrderPenaltyShare)} Strafe.", [K("Annehmen", new A.AcceptOrder(o.Id), haupt: true), K("Ablehnen", new A.DeclineOrder(o.Id))]));
            if (me.ExportOffer is { } x)
                cards.Add(new("export", "Export", $"Anfrage aus {x.Country}", "Gilt nur in diesem Zug. Fehlende Flaschen kosten 2 € Strafe je Stück; ein Jahr ohne Lücke bringt 15 Punkte.", Ausfuhr(x, x.Months), [K("Vertrag annehmen", new A.AnswerExport(true), haupt: true), K("Ablehnen", new A.AnswerExport(false))]));
            if (me.ExportContract is { } c)
                cards.Add(new("export", "Export", $"Vertrag mit {c.Country}", c.MissedMonths > 0 ? $"In {c.MissedMonths} Monaten fehlten Flaschen." : "Bisher ohne Lücke geliefert.", Ausfuhr(c, c.MonthsLeft), []));
            var show = Market.UpcomingCompetition(s.Month);
            foreach (var l in me.Bottles.Where(l => l.Registered).OrderBy(l => FarmShop.Sellable(me, l) ? 0 : 1))
            {
                var values = Los(l);
                values.Add(["Großhandel", $"{Cent(Market.WholesalePrice(l, me, s))} je Flasche"]);
                values.Add([show.Name, $"Wertung um {N(Market.CompetitionBaseScore(l))}; Gold ab {N(show.Thresholds[Medal.Gold])}, Bronze ab {N(show.Thresholds[Medal.Bronze])}"]);
                var amount = new Menge("bottles", Math.Min(RulesV2.MinWholesaleBottles, l.Bottles), l.Bottles, 1, l.Bottles, "Flaschen");
                cards.Add(new("handel-" + l.Id, "Geprüfte Weine", Rules.WineLabel(l), me.CompetitionEntries.Contains(l.Id) ? $"Angemeldet zur {show.Name} im {Game.MonthNames[show.Month - 1]}. Er wird trotzdem verkauft, wenn du ihn nicht zurückhältst. Mit Medaille kostet er mehr: Gold 15 %, Silber 8 %, Bronze 4 %." : "", values,
                    [K($"Zur Prämierung im {Game.MonthNames[show.Month - 1]} anmelden", new A.EnterCompetition(l.Id), haupt: true), K(l.HoldBack ? "Für den Verkauf freigeben" : "Zurückhalten", new A.HoldWine(l.Id, !l.HoldBack)), K("An den Großhandel", new A.SellWholesale(l.Id, l.Bottles), amount)], Farbe(l), FarmShop.StatusText(s, me, l), FarmShop.Sellable(me, l)));
            }
            foreach (var b in me.Cellar)
            {
                var amount = Hl(b);
                cards.Add(new("fass-" + b.Id, "Fasswein an Kellereien", Rules.WineLabel(b), "Bringt sofort Geld, aber keine Punkte.", W(("Menge", $"{N(b.Hectoliters, 1)} hl"), ("Güte", N(b.Quality)), ("Preis", $"{E(Market.BulkPricePerHl(b, s, me))} je hl")), [K("Als Fasswein verkaufen", new A.SellBulk(b.Id, amount.Start), amount)], Farbe(b)));
            }
            var trends = Trends.TrendKeys.Where(k => k is TrendKey.Sekt or TrendKey.Rose || me.Plots.Any(p => p.Grape is { } g && (int)g == (int)k) || Regions.All[me.RegionId].Suitability.TryGetValue((GrapeId)(int)k, out var v) && v >= 1)
                .Select(k => new[] { Trends.TrendName(k), $"{Prozent(s.Trends[k].Value)}, {(Trends.TrendDirection(s.Trends[k]) switch { TrendDirectionKind.Up => "steigt", TrendDirectionKind.Down => "fällt", _ => "gleich" })}" }).ToList();
            cards.Add(new("trends", "Markt", "Was gerade gefragt ist", "Alle Verkaufspreise hängen daran. Neue Reben tragen erst nach zwei Jahren.", trends, []));
            return cards;
        }

        Karte Auftrag(CustomerOrder o, string group, string text, List<Knopf> buttons) => new("auftrag-" + o.Id, group, o.Customer, text,
            W(("Will", $"{N(o.Bottles)} Flaschen {Orders.DescribeWine(o)}{(o.BioLabel is null ? "" : ", Bio-Siegel")}"), ("Zahlt", $"{E(Orders.OrderValue(o))} und {N(o.Points)} Punkte"), ("Lieferbar", $"{N(Orders.EligibleBottles(me, o))} Flaschen"), ("Passend samt Keller", $"{N(Orders.WineFor(me, o))} Flaschen{(Orders.WineFor(me, o) >= o.Bottles ? "" : ", zu wenig")}")), buttons);

        List<string[]> Ausfuhr(ExportOffer x, int months) =>
            W(("Menge", $"{N(x.BottlesPerMonth)} Flaschen im Monat"), ("Dauer", $"{months} Monate"), ("Preis", $"{Cent(x.PricePerBottle)} je Flasche"),
                ("Verlangt", $"mindestens {Quality.QualityInfo(x.MinLevel).Name}, Güte ab {N(x.MinQuality)}"), ("Passend im Lager", $"{N(Exports.ExportEligible(me, x).Sum(l => l.Bottles))} Flaschen"));

        // ---- Büro ----

        List<Karte> Buero()
        {
            var cards = new List<Karte>();
            var free = Market.AvailableCredit(me);
            var borrowMax = Math.Max(1000, Math.Floor(free / 1000) * 1000);
            var repayMax = Math.Max(1000, Math.Floor(Math.Min(me.Loan, Math.Max(0, me.Money)) / 1000) * 1000);
            if (me.Loan > 0 && me.Loan < 1000) repayMax = me.Loan;
            var costs = Market.MonthlyCosts(me, s.Month);
            cards.Add(new("bank", "Geld", "Kredit", "6 % Zinsen im Jahr, im Minus 12 %. Wer drei Monate lang im Minus steht und keinen Kredit mehr bekommt, scheidet aus.",
                W(("Kredit", E(me.Loan)), ("Noch frei", E(free)), ("Laufende Kosten", $"{E(costs.Total)} in diesem Monat"), ("Reinvermögen", E(Market.NetWorth(me)))),
                [K("Kredit aufnehmen", new A.Borrow(Math.Min(20000, borrowMax)), new Menge("amount", 1000, borrowMax, 1000, Math.Min(20000, borrowMax), "€")),
                 K("Kredit tilgen", new A.Repay(repayMax), new Menge("amount", Math.Min(1000, repayMax), repayMax, 1000, repayMax, "€"))]));
            cards.Add(new("werbung", "Werbung", "Bekannter werden", "Bekannte Güter verkaufen mehr und teurer. Jeden Monat geht ein wenig davon verloren.", W(("Bekanntheit", $"{N(me.Reputation)} von 100")),
                [.. Economy.Marketing.Values.Select(m => K(m.Name, new A.Marketing(m.Kind))), K("Straußwirtschaft öffnen (vier Monate mehr Gäste)", new A.OpenStrausswirtschaft())]));
            cards.Add(new("shop", "Ausbauten", "Online-Shop", "Verkauft zusätzlich ins ganze Land, je bekannter, desto mehr.", W(("Stand", me.HasOnlineShop ? "läuft" : "fehlt")), me.HasOnlineShop ? [] : [K("Einrichten", new A.BuyOnlineShop())]));
            cards.Add(new("vinothek", "Ausbauten", "Vinothek", "Probierstube am Hof: 30 % mehr Absatz, 1.000 € laufende Kosten im Monat.", W(("Stand", me.HasVinothek ? "steht" : "fehlt")), me.HasVinothek ? [] : [K("Bauen", new A.BuildVinothek())]));
            foreach (var b in RulesV2.Buildings)
            {
                var has = me.Buildings.Contains(b.Id);
                cards.Add(new("bau-" + b.Id, "Ausbauten", b.Name, b.Text, W(("Stand", has ? "steht" : "fehlt")), has ? [] : [K("Bauen", new A.Construct(b.Id))]));
            }
            cards.Add(new("spende", "Stiftung", "Für die Weinkultur spenden", "Jede Spende bringt 5 Punkte. Die nächste kostet jeweils ein Viertel mehr.", W(("Bisher", $"{me.Donations} Spenden"), ("Nächste", E(RulesV2.DonationCost(me)))), [K("Spenden", new A.Donate())]));
            var targets = s.Players.Where(p => p != me && !p.Bankrupt).Select(p => new Option(p.Id, p.Name)).ToList();
            if (targets.Count > 0)
                cards.Add(new("sabotage", "Unter der Hand", "Einem Nachbarn schaden", $"In 30 % der Fälle fliegst du auf und zahlst {E(Economy.SabotageFine)}. Die Ambition Saubermann ist danach verloren.", [],
                    [.. Economy.Sabotage.Select(k => K($"{k.Value.Name} ({E(k.Value.Cost)})", new A.Sabotage((string)targets[0].Wert, k.Key), wahl: new("targetId", targets), sicher: true))]));
            return cards;
        }
    }
}
