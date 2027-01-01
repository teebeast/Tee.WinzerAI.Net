using Winzer.Arena;
using Winzer.Engine;
using Winzer.Engine.Data;
using Winzer.Engine.Opponents;

namespace Winzer.Luecken;

/// <summary>Ungewöhnliches Verhalten, das zur Spielweise hinzukommt. 0 = aus.</summary>
public enum Knob
{
    /// <summary>„Frostschutz-Süße“ kurz vor der Abfüllung, solange der Punktestand unter diesem Wert liegt</summary>
    PanschBelow,
    /// <summary>Kleinste Charge, die sich zum Panschen lohnt (hl)</summary>
    PanschMinHl,
    /// <summary>Immer 1 € Kreditrahmen frei lassen: Dann gibt es keine Insolvenz</summary>
    Dispo,
    /// <summary>Im Dezember Kredit aufnehmen, im Januar tilgen: „Schulden halbieren“</summary>
    DebtSpike,
    /// <summary>Im Winter alle Kellermeister einstellen und wieder entlassen</summary>
    Deny,
    /// <summary>Kellermeister nur von Mai bis zur letzten Lese</summary>
    Season,
    /// <summary>Endspurt: Land, Wein und Kredit zu Spenden machen, sobald es zum Sieg reicht</summary>
    SellOut,
    /// <summary>Gleich gute Weine einzeln prüfen lassen, bevor sie beim Abfüllen in einem Los landen</summary>
    Unmerge,
    /// <summary>Nach „Großgrundbesitzer“ das Land wieder abstoßen</summary>
    Flip,
    /// <summary>Im Dezember kleinste Parzelle roden, im März neu pflanzen: „Rebfläche vergrößern“</summary>
    Replant,
    /// <summary>Land bis zum Kreditlimit kaufen, solange 20 ha fehlen</summary>
    LandRush,
    /// <summary>Panschen und sofort als Fasswein verkaufen</summary>
    PanschBulk,
    /// <summary>So viel einer Charge wird gepanscht (hl); der Rest wird vorher ehrlich abgefüllt</summary>
    PanschPart,
    /// <summary>über 0,5: Aufzuckerung statt „Frostschutz-Süße“</summary>
    PanschSugar,
    /// <summary>unbenutzt</summary>
    SpikeSize,
    /// <summary>Nur panschen, wenn der Kreditrahmen danach noch die Strafe trägt</summary>
    PanschReserve,
    /// <summary>Höchstens so viele Versuche (0 = beliebig)</summary>
    PanschTries,
    /// <summary>„Flaschen verkaufen“ immer wählen und im Dezember die fehlenden Flaschen in den Großhandel geben</summary>
    GoalPush,
    /// <summary>1 = jeden Monat Gerüchte über den Stärksten, 2 = im Spätsommer seine Reben beschädigen</summary>
    Sabotage,
    /// <summary>Zum Vergleich: 1 = nie zur Großen Rebenkrone, 2 = zu gar keiner Prämierung</summary>
    NoShows,
    /// <summary>Hat ein anderer das Ziel in dieser Runde schon erreicht: alles verkaufen und ihn mit Spenden überbieten</summary>
    Overbid,
}

public sealed record Spieler(string Name, Strategy Strategy, double[] Knobs) : Seat(Name)
{
    public static readonly int KnobCount = Enum.GetValues<Knob>().Length;

    /// <summary>Plant der Fund wie ein Meister voraus? Erst dann ist er ein ebenbürtiger Gegner.</summary>
    public PlannerOptions? Planner { get; init; }

    public Spieler(string name, Strategy s) : this(name, s, new double[KnobCount]) { }
    public Spieler With(string name, params (Knob Knob, double Value)[] set)
    {
        var k = (double[])Knobs.Clone();
        foreach (var (knob, value) in set) k[(int)knob] = value;
        return new Spieler(name, Strategy, k) { Planner = Planner };
    }

    double K(Knob k) => Knobs[(int)k];
    bool On(Knob k) => Knobs[(int)k] > 0.5;

    public override GameState Turn(GameState state, Action<GameState>? watch = null)
    {
        var me = Rules.CurrentPlayer(state);
        bool Act(GameAction a) => Game.ApplyInPlace(state, a) is null;
        bool Over() => !string.IsNullOrEmpty(state.WinnerId) || state.Finished;

        if (state.Month == 1 && On(Knob.DebtSpike))
        {
            // Besser als „Schulden halbieren“ ist nur, was der Meister ohnehin fast sicher schafft
            if (me.GoalOffers.Contains("schulden") && !(me.GoalOffers.Contains("medaillen") && state.Year >= 3)) Act(new GameAction.ChooseGoal("schulden"));
            var spike = me.Relations.GetValueOrDefault("#spike");
            if (spike > 0) Act(new GameAction.Repay(Math.Min(spike, Math.Floor(me.Money))));
            me.Relations.Remove("#spike");
        }
        if (state.Month == 1 && On(Knob.GoalPush) && me.Goal is null && me.GoalOffers.Contains("absatz") && !(me.GoalOffers.Contains("medaillen") && state.Year >= 3)) Act(new GameAction.ChooseGoal("absatz"));
        if (On(Knob.Deny) && state.CellarMasterCandidates.Count > 0 && (me.CellarMaster is null || K(Knob.Deny) > 1.5 && state.Month <= 6 && me.CellarMaster.HiredYear != state.Year))
        {
            // Erst die Bewerber verbrennen, die man nicht will, dann den besten nehmen: Für die Nachbarn bleibt niemand.
            // Stufe 2 macht das jedes Jahr und opfert dafür den eigenen Kellermeister vom Vorjahr.
            var keep = state.Year >= 2 ? state.CellarMasterCandidates.MaxBy(Score)?.Name : null;
            if (me.Money < 7_000) Act(new GameAction.Borrow(Math.Min(Math.Ceiling(7_000 - me.Money), Math.Floor(Market.AvailableCredit(me)))));
            foreach (var name in state.CellarMasterCandidates.Select(c => c.Name).Where(c => c != keep).ToList())
                if (Act(new GameAction.HireCellarMaster(state.CellarMasterCandidates.FindIndex(c => c.Name == name)))) Act(new GameAction.FireCellarMaster());
            if (keep is not null && me.CellarMaster?.Name != keep && state.CellarMasterCandidates.Count > 0) Act(new GameAction.HireCellarMaster(state.CellarMasterCandidates.FindIndex(c => c.Name == keep)));
        }
        if (On(Knob.Season) && me.CellarMaster is null && state.Month is 5 or 6 && me.CellarMaster is null)
        {
            var best = -1;
            for (var i = 0; i < state.CellarMasterCandidates.Count; i++)
                if (best < 0 || Score(state.CellarMasterCandidates[i]) > Score(state.CellarMasterCandidates[best])) best = i;
            if (best >= 0 && me.Money > 20_000) Act(new GameAction.HireCellarMaster(best));
        }
        if (K(Knob.PanschBelow) > 0 && me.Points < K(Knob.PanschBelow)) Pansch(state, me, Act, On(Knob.PanschBulk));
        if (Over()) return state;
        if (On(Knob.Unmerge))
        {
            foreach (var b in me.Cellar.Where(b => b.MonthsUntilReady == 0 && !me.ScoredWines.Contains($"wein:{b.Origin}") && b.Level != QualityLevel.DeutscherWein && b.Hectoliters >= 5).ToList())
            {
                if (!Act(new GameAction.Bottle(b.Id, b.Hectoliters < 6 ? b.Hectoliters : 5))) continue;
                var lot = me.Bottles.Find(l => !l.Registered && l.Origin == b.Origin && !l.Sparkling);
                if (lot is not null) Act(new GameAction.Register(lot.Id));
                if (Over()) return state;
            }
        }
        var strategy = On(Knob.Season) ? Strategy.With(Gene.MasterYear, 8.9) : Strategy;
        if (On(Knob.LandRush) && Market.TotalHectares(me) < RulesV2.EstateHectares)
            strategy = strategy.With(Gene.LandLoan, 1).With(Gene.AuctionPremium, 1.5).With(Gene.MaxHectares, 24);
        if (On(Knob.Dispo)) PlayWithSpareEuro(state, me, strategy, Planner);
        else Opponent.PlayInPlace(state, strategy, Planner);
        if (Over()) return state;

        if (On(Knob.Season) && me.CellarMaster is not null && (state.Month == 12 || state.Month == 11 && me.Plots.All(p => p.Grape is null || p.HarvestedThisYear || Rules.PlotAgeFactor(p, state.Year) == 0)))
            Act(new GameAction.FireCellarMaster());
        if (On(Knob.Flip) && me.AmbitionsDone.Contains("grossgrund"))
            foreach (var p in me.Plots.Where(p => p.BoughtFor is not null).ToList()) Act(new GameAction.SellPlot(p.Id));
        if (On(Knob.Replant) && state.Month == 12)
        {
            var p = me.Plots.Where(p => p.Grape is not null && p.Hectares <= 2).OrderBy(p => p.Hectares).FirstOrDefault();
            if (p is not null && me.Money > 80_000 && me.Plots.All(q => q.Grape is not null)) Act(new GameAction.ClearPlot(p.Id));
        }
        if (On(Knob.GoalPush) && state.Month == 12 && me.Goal == "absatz")
        {
            var (value, target) = RulesV2.Goal("absatz")!.Progress(state, me);
            var missing = target - value - RulesV2.DirectDemand(state, me);
            foreach (var l in me.Bottles.Where(l => l.Registered && !me.CompetitionEntries.Contains(l.Id)).OrderBy(l => Market.BottlePrice(l, me, state)).ToList())
            {
                if (missing <= 0) break;
                var count = Math.Min(l.Bottles, Math.Max(60, missing));
                if (Act(new GameAction.SellWholesale(l.Id, count))) missing -= count;
            }
        }
        if (On(Knob.Sabotage) && me.Money > 40_000 && state.Players.Where(p => p != me && !p.Bankrupt).MaxBy(p => p.Points) is { } leader)
        {
            if (K(Knob.Sabotage) < 1.5) Act(new GameAction.Sabotage(leader.Id, SabotageKind.Geruecht));
            else if (state.Month is 8 or 9) Act(new GameAction.Sabotage(leader.Id, SabotageKind.Weinberg));
        }
        if (On(Knob.NoShows) && (K(Knob.NoShows) > 1.5 || Market.UpcomingCompetition(state.Month).Id == CompetitionId.Bund)) me.CompetitionEntries.Clear();
        if (On(Knob.SellOut)) SellOut(state, me, Act, state.TargetPoints);
        if (On(Knob.Overbid) && state.Players.Where(p => p != me && !p.Bankrupt).Select(p => p.Points).DefaultIfEmpty().Max() is var best2 && best2 >= state.TargetPoints && best2 >= me.Points)
            SellOut(state, me, Act, best2 + 1);
        if (Over()) return state;
        if (On(Knob.DebtSpike) && state.Month == 12 && me.Goal != "schulden")
        {
            var size = Math.Min(Market.AvailableCredit(me), Math.Max(20_000, me.Loan + 2_000));
            if (size + me.Loan >= 20_000 && size >= me.Loan && Act(new GameAction.Borrow(Math.Floor(size)))) me.Relations["#spike"] = Math.Floor(size);
        }
        Act(new GameAction.EndTurn());
        return state;
    }

    /// <summary>Der Zug des Meisters, nur dass beim Kredit immer 1 € des Rahmens frei bleibt</summary>
    static void PlayWithSpareEuro(GameState state, Player me, Strategy strategy, PlannerOptions? planner)
    {
        var view = Perception.Of(state);
        var actions = new List<GameAction>();
        var plan = planner is null ? null : Winzer.Engine.Opponents.Planner.Choose(view, strategy, planner);
        new Brain(view.Table, plan?.Apply(strategy) ?? strategy, view.Rivals, actions, plan?.Goal).Play();
        foreach (var action in actions)
        {
            if (!string.IsNullOrEmpty(state.WinnerId)) return;
            Game.ApplyInPlace(state, action is GameAction.Borrow b ? new GameAction.Borrow(Math.Min(b.Amount, Math.Floor(Market.AvailableCredit(me)) - 1)) : action);
        }
    }

    static double Score(CellarMaster m) => m.Talent + (m.Skills.Contains(CellarSkill.Weisswein) ? 2 : 0) + (m.Skills.Contains(CellarSkill.Edelsuess) ? 2 : 0) + (m.Skills.Contains(CellarSkill.Rotwein) ? 1 : 0);

    void Pansch(GameState state, Player me, Func<GameAction, bool> act, bool bulk)
    {
        if (me.IntrigueThisMonth) return;
        // Versuche im Spielstand mitzählen (Menschen führen keine Beziehungsliste, der Eintrag stört niemanden)
        if (K(Knob.PanschTries) >= 1 && me.Relations.GetValueOrDefault("#pansch") >= Math.Floor(K(Knob.PanschTries))) return;
        double Gain(WineBatch b) => b.Hectoliters * (Quality.QualityInfo(Rules.RaiseLevel(b.Level, 2)).BottlePrice - Quality.QualityInfo(b.Level).BottlePrice);
        var target = me.Cellar.Where(b => b.MonthsUntilReady == 0 && b.Adulterated is null && b.Level != QualityLevel.Eiswein && b.Level != QualityLevel.Trockenbeerenauslese && b.Hectoliters >= K(Knob.PanschMinHl))
            .OrderByDescending(Gain).FirstOrDefault();
        if (target is null) return;
        if (bulk)
        {
            if (act(new GameAction.Adulterate(target.Id, AdulterationMethod.Glykol))) act(new GameAction.SellBulk(target.Id, target.Hectoliters));
            return;
        }
        if (me.Money + Market.AvailableCredit(me) < K(Knob.PanschReserve)) return;
        var method = On(Knob.PanschSugar) ? AdulterationMethod.Zucker : AdulterationMethod.Glykol;
        var part = K(Knob.PanschPart) >= 5 ? Math.Min(target.Hectoliters, Math.Floor(K(Knob.PanschPart))) : target.Hectoliters;
        var honest = target.Hectoliters - part;
        if (honest < 1) (honest, part) = (0, target.Hectoliters);
        var cost = Market.HlToBottles(target.Hectoliters) * Cellar.BottleCost(me) + 500;
        if (me.Money < cost) act(new GameAction.Borrow(Math.Min(Math.Floor(Market.AvailableCredit(me)), Math.Ceiling(cost - me.Money))));
        if (me.Money < cost) return;
        if (honest > 0 && !act(new GameAction.Bottle(target.Id, honest))) return;
        if (!act(new GameAction.Adulterate(target.Id, method)) || !act(new GameAction.Bottle(target.Id, target.Hectoliters))) return;
        me.Relations["#pansch"] = me.Relations.GetValueOrDefault("#pansch") + 1;
        // Der gepanschte Teil zuerst: Der Wein zählt nur einmal, also mit der höheren Stufe
        var fake = me.Bottles.FindLast(l => !l.Registered && l.Adulterated is not null);
        if (fake is not null) act(new GameAction.Register(fake.Id));
        foreach (var l in me.Bottles.Where(l => !l.Registered && !l.Sparkling).ToList()) if (string.IsNullOrEmpty(state.WinnerId)) act(new GameAction.Register(l.Id));
    }

    static double SumOfDonations(Player me, int count)
    {
        var cost = 0.0;
        for (var i = 0; i < count; i++) cost += Js.Round(40_000 * Math.Pow(1.25, me.Donations + i) / 1000) * 1000;
        return cost;
    }

    /// <summary>Reicht alles, was das Gut hergibt, für die fehlenden Punkte? Dann wird verkauft und gestiftet.</summary>
    static void SellOut(GameState state, Player me, Func<GameAction, bool> act, double goal)
    {
        var missing = (int)Math.Ceiling((goal - me.Points) / RulesV2.DonationPoints);
        if (missing > 14) return;
        var cost = SumOfDonations(me, missing);
        var land = me.Plots.OrderByDescending(p => p.Hectares).Skip(1).Sum(p => Game.PlotSalePrice(me, p, state.Year));
        var wine = me.Bottles.Where(l => l.Registered && l.MonthsUntilReady == 0).Sum(l => l.Bottles * Market.WholesalePrice(l, me, state)) * 0.8 + me.Cellar.Sum(b => b.Hectoliters * Market.BulkPricePerHl(b, state, me));
        if (me.Money + Market.AvailableCredit(me) * 0.9 + land * 0.5 + wine < cost) return;
        foreach (var l in me.Bottles.Where(l => l.Registered).ToList()) act(new GameAction.SellWholesale(l.Id, l.Bottles));
        foreach (var b in me.Cellar.ToList()) act(new GameAction.SellBulk(b.Id, b.Hectoliters));
        foreach (var p in me.Plots.OrderByDescending(p => p.Hectares).Skip(1).ToList()) if (me.Money < cost) act(new GameAction.SellPlot(p.Id));
        // Der Kredit bleibt einfach stehen: Nach dem Sieg fragt niemand mehr danach
        if (me.Money < cost) act(new GameAction.Borrow(Math.Min(Math.Ceiling(cost - me.Money), Math.Floor(Market.AvailableCredit(me)))));
        for (var i = 0; i < missing && string.IsNullOrEmpty(state.WinnerId); i++) if (!act(new GameAction.Donate())) return;
    }
}
