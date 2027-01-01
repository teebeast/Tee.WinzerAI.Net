# Gelernte Computergegner

Stand: 1.1.2027, Zwischenstand, es wird weiter gelernt. Ziel 3 ist noch offen: Der stärkste eigene Fund schlägt das Schlitzohr in 60,8 % der Partien. Die letzte unabhängige Schlussprüfung (31.12.2026) galt der vorigen Fassung; sie verfehlte Ziel 2 knapp und Ziel 3 klar (siehe unten). Gilt nur für Regelversion 2. Regelversion 1, `Ai.cs` (ab der zweiten Zeile von `PlayAiTurn`) und die 70 Vergleichspartien bleiben unverändert – sie sind auch der Maßstab.

## Aufbau (`src/Winzer.Engine/Opponents`)

| Datei | Aufgabe |
|---|---|
| `Perception.cs` | Sicht eines Gegners: eigenes Gut ganz, von anderen nur Öffentliches. Kein Zufallszustand, keine Gebote, keine Ambitionen, keine Trendziele. |
| `Strategy.cs` | Spielweise als Zahlenliste (`Gene`), mit zulässigem Bereich je Zahl. Neue Gene **nur hinten anfügen**. |
| `Brain.cs` | Spielt einen Zug nach einer Strategie, nur mit regulären Aktionen. |
| `Planner.cs` | Vorausplanung: spielt benannte Pläne auf der Sicht mit eigenem Würfel durch und wählt den besten. Nur der Meister. |
| `Characters.cs` | Charakter und Stufe als Grenzen für die Gene. Kein Bonusgeld, keine Abzüge. |
| `StrategyData.cs` | Gelernte Werte, erzeugt von `Winzer.Arena write`. |
| `Opponent.cs` | Einstieg; `Ai.PlayAiTurn` ruft ihn, wenn `Player.Level` gesetzt ist. |

Prämierungen haben feste Schwellen, die Güter treten dort nicht gegeneinander an. Eine Partie ist deshalb vor allem ein Wettrennen auf 600 Punkte; Stärke = Jahre bis zum Ziel.

## Werkzeug (`tools/Winzer.Arena`)

`dotnet build tools/Winzer.Arena -c Release`, dann `tools/Winzer.Arena/bin/Release/net11.0/Winzer.Arena.exe <befehl>`:

- `learn --style Bio --level Meister --regions <Liste> --seconds 50 --out <ordner>`: lernt eine Kombination (CMA-ES über Solo-Partien)
  - `--start <datei>`: von dort weiterlernen; fehlt die Datei, beginnt das Lernen ohne Vorwissen
  - `--target soll.txt`: Soll-Jahre je Gebiet statt „so früh wie möglich“, eine Zeile je Gebiet wie `Mosel 6.9`; zum Ausgleichen der unteren Stufen
  - `--rivals a.txt,b.txt`: Lernziel „vor diesen Rivalen ankommen“ statt „im Mittel früh ankommen“
  - `--against a.txt,b.txt`: lernt in echten Duellen an einem Tisch gegen diese Spielweisen. Für die Meister das Mittel der Wahl (siehe 1.1.2027)
  - `--free`: ohne Grenzen von Charakter und Stufe, zum Angreifen der Meister
  - `--loosen Price,PriceFame`: lässt nur diese Grenzen weg und zeigt, was sie kosten
- `write --from-dir <ordner>`: schreibt `StrategyData.cs`
- `styles --level Koenner --n 40 [--no-plan] [--dir <ordner>]`: die vier Charaktere gegeneinander
- `legacy --strategy <datei> --n 40 [--mixed] [--difficulty Schwierig] [--plan 16]`: gegen die Gegner aus 0.3.0
- `solo`, `duel --seats a.txt@16,b.txt`, `story --from <startwert> --regions Mosel`, `speed`, `turntime --threads 1 --n 2`

## Lückensuche (`tools/Winzer.Luecken`)

- `suche --meister <datei> --seconds 420 --out fund.txt --seed 1 [--neu | --start <fund>]`: sucht eine Spielweise ohne Charakter, die den Meister schlägt, samt Knöpfen für Tricks (Panschen, Dezemberkredit, Landrausch …). `--neu` beginnt ohne Vorwissen. Höchstens drei Kerne je Prozess, also mehrere mit verschiedenen `--seed` nebeneinander.
- `meister --start fund.txt [--no-plan] [--style Bio] --n 1100`: Fund gegen die eingebauten Meister. Ohne `--no-plan` planen sie voraus, das dauert je Partie rund neun Sekunden Rechenzeit. Mit `--fund-plan` plant auch der Fund (rund 15 Sekunden).

### Nach jeder Regeländerung

1. Vier Suchläufe nebeneinander, mindestens drei davon mit `--neu`: 420 Sekunden ergeben zusammen gut zwei Millionen Partien (100.000 sind in unter einer Minute gespielt).
2. Jeden Fund mit `meister --no-plan --n 4400` messen. Das ist nur die Vorauswahl.
3. Die stärksten Funde immer auch mit `--fund-plan` und frischen Startwerten messen. Erst das zählt: Plant der Fund selbst voraus, gewinnt er mehrere Punkte mehr. Genau das fehlte bis zum 31.12.2026.
4. Zusätzlich im Duell angreifen: `learn --free --against <vier Meister>`, einmal von einem alten Fund und einmal ohne Vorwissen. Das findet stärkere Spielweisen als `suche`, die nur auf Tempo achtet.
5. Über 60 %: Bringen die Knöpfe den Vorteil (`zerlege`), ist es eine Regellücke. Sonst ist der Meister zu schwach und muss nachlernen.

## Ziele

1. Meister gewinnt ≥ 95 % gegen Bio, Tradition und Schlitzohr aus 0.3.0, alle Gebiete, gemischte Gebiete, jeder Schwierigkeitsgrad; ohne Bonusgeld und verdeckte Daten.
2. Jeder Charakter gewinnt gegen die drei anderen gleicher Stufe 20–30 %.
3. Eine frische Suche über 1 Mio. Partien findet keine Spielweise mit mehr als 60 % Siegen gegen den Meister.
4. Auf „Normal“ gehen in jedem Gebiet unter 5 % pleite.
5. Ein Zug dauert unter einer Sekunde.

## Regeln für alle, die daran arbeiten

- Lernen und messen nur auf den Gebieten in `tools/Winzer.Arena/lerngebiete.txt`. Die zwei fehlenden Gebiete sind der Schlussprüfung vorbehalten: nicht darauf spielen.
- Startwerte: Lernen 10.000–999.999, eigene Messungen 5.000.000–9.999.999. Andere Bereiche nicht benutzen; die Schlussprüfung nutzt eigene, unbekannte.
- Jeder ändert nur die ihm zugewiesenen Dateien. Nichts committen, nichts pushen, nichts löschen, was man nicht selbst angelegt hat.
- Eigene Kopie des Arena-Programms in den Arbeitsordner legen, damit fremde Builds nicht stören. Messläufe etwa eine Minute; höchstens die zugewiesenen Threads.
- Vor der Abgabe: alle Engine-Tests grün, darunter die 70 Vergleichspartien.

## Regeländerungen nach den ersten Testpartien (29.12.2026)

- **Jahresziele nach Schwierigkeit** (`GoalRating.cs`): 3, 5, 8 oder 12 Punkte, im Januar festgelegt aus Keller, Reben, Geld und Bekanntheit. Vorher waren es feste 6 bis 12 Punkte; das Absatzziel wurde in fast 100 % der Jahre geschafft. Nachmessen: `Winzer.Arena goals --out datei.csv`, für die Auslese `goals` ohne `--out`.
- **Aufträge** (`Orders.cs`): Anfragen kommen gleichmäßiger, und nach einer unpassenden folgt eine passende, sofern genug Wein da ist. Lieferungen in Jahr 2 bis 6 schwanken damit zwischen 7 und 12 statt 4 und 11 (jeweils die mittleren 80 %). Nachmessen: `Winzer.Arena orders`.
- **Stimmen** (`VillageVoices.cs`): Nachbarn sagen Sätze zu dem, was sie sichtbar tun. Kein Einfluss auf den Spielstand.
- **Hofladen** (`FarmShop.cs`): Eine Stelle entscheidet, was verkäuflich ist, für den Verkauf am Monatsende und für alle Anzeigen. An jedem Wein steht, ob er im Verkauf ist oder warum nicht. Nachmessen: `Winzer.Arena shop`.
- **Prämierung sperrt den Verkauf nicht mehr** (Regelversion 2): Angemeldeter Wein wird weiter ab Hof verkauft, zwölf Flaschen bleiben für die Jury. Mit `HoldWine` hält der Spieler einen Posten zurück oder gibt ihn frei. Prämierter Wein kostet mehr (Gold 15 %, Silber 8 %, Bronze 4 %, es zählt die beste Medaille). Aufträge und Export dürfen auf angemeldete und zurückgehaltene Posten zugreifen, nehmen sie aber zuletzt.

## Meister vom 30.12.2026 (v35)

Tradition fand ohne Vorwissen eine deutlich bessere Spielweise als durch Weiterlernen; die alte steckte in einer Sackgasse. Neustarts gehören deshalb zu jedem Nachlernen.

| Meister | gegen 0.3.0 (ohne Planung) | stärkster bekannter Fund gewinnt (mit Planung, n=1.320) | Stile, selbes / gemischtes Gebiet (mit Planung, n=660) |
|---|---|---|---|
| Tradition | ≥ 99,9 % | 57,6 % | 23,2 / 27,4 % |
| Genossenschaft | ≥ 99,7 % | 59,4 % | 21,4 / 23,5 % |
| Bio | ≥ 99,4 % | 58,0 % | 26,7 / 22,3 % |
| Schlitzohr | ≥ 99,7 % | 57,2 % | 28,8 / 26,8 % |

Pleiten auf „Normal“ höchstens 0,7 % je Gebiet. Längster Zug 0,64 s mit einem Kern, 0,35 s mit vier, im Browser (halb so viele Gedankenspiele) 0,97 s auf einem ausgelasteten Rechner.

Was nicht half: doppelt so viele Gedankenspiele, Vorausdenken bis zum Partieende, Planung auf Siegchance. Preise, die mit dem Ruf steigen, helfen vor allem Bio, machen die Meister im Dorf aber verwechselbar.

## Schlussprüfung vom 31.12.2026 (v35)

Eigene, unbekannte Startwerte, dazu Rheingau und Nahe.

| Ziel | Ergebnis |
|---|---|
| 1 Siege gegen 0.3.0 | 99,6 bis 100 %, eingehalten |
| 2 Stile 20 bis 30 % | 30 von 32 Werten; darunter: Genossenschaft als Meister im selben Gebiet 19,1 %, Bio als Anfänger gemischt 19,5 % |
| 3 höchstens 60 % gegen den Meister | verfehlt: Genossenschaft 64,4 %, Bio 61,3 %, Tradition 61,1 %, Schlitzohr 59,5 % (je n=2.000, Fund plant selbst voraus) |
| 4 Pleiten | höchstens 0,6 % (Anfänger bis Könner), höchstens 1 von 100 je Gebiet (Meister) |
| 5 Zugdauer | 0,3 s; gedrosselt 0,55 s mit vier Kernen, 2,4 s mit einem |
| Regelversion 1 | 70 Vergleichspartien und 500 weitere Partien gleich |

In einzelnen Gebieten sind die Stile deutlich ungleicher als im Schnitt, in Rheingau und Nahe liegen 11 von 16 Werten außerhalb von 20 bis 30 %. Die Funde des Prüfers bleiben geheim; nachgebessert wird nur an eigenen Funden.

## Regeländerungen und neues Lernen vom 1.1.2027

**Tempo allein reicht nicht.** Bis hierhin lernten die Meister, allein möglichst früh am Ziel zu sein. Ein Meister mit gleichem Solo-Tempo wie ein Fund (4,43 Jahre) verlor im Duell trotzdem 40:60. Seitdem lernen Meister und Angreifer in echten Duellen (`--against`), gezählt werden Niederlage und Punkteabstand.

**Regellücken, die dabei sichtbar wurden** (alles nur Regelversion 2, `RulesV2.cs`):

- **Der höchste Preis war immer der beste.** Wein ist knapper als die Kundschaft, ein Aufschlag war geschenktes Geld (60 bis 64 % Siege gegen übliche Preise). Jetzt: höchstens +20 % statt +40 % (`MaxPriceLevel`), und die Vertriebskosten hängen am Preis (`SalesCostShare`): 20 % beim Richtpreis, je 10 % Aufschlag 5 Prozentpunkte mehr, bei Nachlass entsprechend weniger. Zwischen −5 % und +20 % liegen damit noch 48 bis 54 %.
- **Bio war für jeden die beste Wahl.** Aufschlag der Siegel 3, 6 und 9 % statt 10, 18 und 28 % (`BioPriceBonus`), Lebensziel „Bio-Vorreiter“ 10 statt 30 Punkte.

**Gegner:** „Kleine Preise“ heißt es im Dorf ab −5 % (vorher −10 %), so viel darf der Meister der Genossenschaft verlangen. Die Preise des Biowinzers steigen mit seinem Ruf. Der Meister prüft jeden Zug, ob er mit Verkäufen, Kredit und Spenden sofort gewinnt (`Gene.AllIn`); das bringt wenig (0,01 bis 0,02 Jahre).

**Verworfen, weil ohne Wirkung:** empfindlichere Kundschaft, mehr Kundschaft bei Nachlass, Preis wirkt auf den Ruf (auch je verkaufter Flasche), weniger Ertrag im Bio-Anbau.

**Nachmessen:** je eine Stellschraube des stärksten Angreifers im Meister austauschen und umgekehrt dem Angreifer je eine Charaktergrenze auferlegen, immer im Duell. Wer Bio abschaltet, muss auch `AmbBio` auf 0 setzen, sonst wählt der Gegner ein unerreichbares Lebensziel und der Vorteil wirkt zu groß.

**Unsichtbare Grenzen gelockert:** Viele kleine Charaktergrenzen kosteten die Meister zusammen mehr als jede Regellücke. Meister wählen ihre Lebensziele jetzt frei, und ihre Preise wandern mit Ruf und Lager, bleiben aber in der Klasse, die das Dorf kennt (`Gene.PriceHold`). Dazu kommen kleinere Lockerungen bei Shop, Geboten, Fläche und Sorten (`MasterFreedom`).

**Eingebauter Zwischenstand der Meister** (beide Seiten mit Vorausplanung):

| Meister | stärkster eigener Fund gewinnt (n=660) | Stile, selbes / gemischtes Gebiet (n=880) |
|---|---|---|
| Tradition | 57,7 % | 21,9 / 22,6 % |
| Genossenschaft | 52,0 % | 29,2 / 28,9 % |
| Bio | 56,2 % | 25,0 / 26,9 % |
| Schlitzohr | **60,8 %** | 23,9 / 21,6 % |

Noch nicht neu gemessen für diesen Stand: Siege gegen 0.3.0, Pleiten auf „Normal“, Zugdauer und Erkennbarkeit.
