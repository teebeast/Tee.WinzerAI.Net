# WinzerAI (.NET)

**Deutsch** · [English](README.en.md)

Rundenbasierte Weingut-Simulation – Neuauflage von [Tee.WinzerAI](https://github.com/teebeast/Tee.WinzerAI) auf .NET 11 mit einer gezeichneten Oberfläche (DrawnUi) als Windows-App. Ein Browser-Kopf (Blazor WebAssembly) ist vorbereitet und folgt, sobald DrawnUi und SkiaSharp unter .NET 11 für WebAssembly bauen.

![Das Gut im Mai des zweiten Jahres](docs/screenshot.png)

> **Das Original:** [Tee.WinzerAI](https://github.com/teebeast/Tee.WinzerAI) ist das ursprüngliche Spiel in TypeScript und Svelte, als Browsergame (PWA) und Windows-App. Seine Spielregeln gelten hier als „Regelversion 1“ und werden Zug für Zug gegen seine Partien geprüft. Spielstände von dort lassen sich hier weiterspielen.

- [docs/konzept.md](docs/konzept.md) – Architektur, Oberfläche, Spielkonzept, Phasen, Risiken und Stand der Umsetzung
- [docs/portierung.md](docs/portierung.md) – Regeln für die 1:1-Übertragung der TypeScript-Engine
- [docs/gegner.md](docs/gegner.md) – die gelernten Computergegner und das Werkzeug dazu
- [docs/oberflaeche.md](docs/oberflaeche.md) – Bausteine und Regeln der Oberfläche
- [docs/leistung-drawnui.md](docs/leistung-drawnui.md) – Bildrate mit DrawnUi 1.10.8.25, 1.10.8.26 und 1.11.0.16, warum das Spiel 1.10.8.26 übersprungen hat
- [docs/mockups](docs/mockups) – Entwürfe

## Entwicklung

```powershell
dotnet build Winzer.slnx
dotnet test Winzer.slnx                                   # Regeltests, Vergleichspartien gegen das Original, ganze Partien
dotnet run --project src/Winzer.Desktop                   # Spiel starten
dotnet run --project tools/Winzer.Sim -c Release          # Balancing-Report (Optionen: --seeds N --years N --rules 1|2)
dotnet run --project tools/Winzer.Texte                   # meldet Texte ohne englische Übersetzung
```

Bildschirmfoto ohne Klicken (Entwicklerhilfe, sichert nichts):

```powershell
src\Winzer.Desktop\bin\Debug\net11.0-windows\WinzerAI.exe --shot bild.png --scene Keller --months 33 --play
```

Eine ganze Partie von selbst im echten Fenster spielen lassen (Bericht und Bilder im Ordner):

```powershell
src\Winzer.Desktop\bin\Debug\net11.0-windows\WinzerAI.exe --selbstspiel pruefung --rules 2
```

Bildrate messen. Der Lauf zeichnet jede Ansicht einige Sekunden lang ständig neu und schreibt Bilder/s und Zeichenzeiten
in den Bericht. Messen nur im Release-Build. Vor jedem DrawnUi-Update gegen die bisherige Version vergleichen, siehe
[docs/leistung-drawnui.md](docs/leistung-drawnui.md):

```powershell
dotnet build src\Winzer.Desktop -c Release
src\Winzer.Desktop\bin\Release\net11.0-windows\WinzerAI.exe --messen bericht.txt
```

## Sprachen

Das Spiel gibt es auf Deutsch und Englisch. Beim ersten Start entscheidet die Sprache von Windows, umschalten lässt sie sich jederzeit im Hauptmenü und im Menü der Partie. Regeln, Spielstände und Logbuch bleiben deutsch; übersetzt wird erst bei der Anzeige (`Translator`), deshalb erscheint auch ein alter Spielstand vollständig auf Englisch.

Neue Texte stehen wie bisher auf Deutsch im Code. Ihre Übersetzung kommt in `src/Winzer.Presentation/Texte/en.txt`; `tools/Winzer.Texte` meldet, was fehlt, auch in der CI. `--sprache en` startet das Spiel und die Entwicklerhilfen auf Englisch; `--selbstspiel` schreibt dann zusätzlich alle gezeigten Texte mit Übersetzung (`uebersetzt.txt`) und die Lücken (`ohne-uebersetzung.txt`) in den Ordner, in jeder Sprache außerdem abgeschnittene Texte (`zu-breit.txt`).

## Auslieferung

```powershell
pwsh installer\build.ps1          # testet, veröffentlicht und packt nach artifacts\
```

Es entsteht je Architektur (x64, ARM64) ein ZIP zum Entpacken und Starten; die App bringt .NET mit. Ist Inno Setup 6 installiert (`winget install JRSoftware.InnoSetup`), entsteht zusätzlich ein Installer (`installer/WinzerAI.iss`), der ohne Administratorrechte für den angemeldeten Benutzer installiert. Beim Update löscht der Installer nur Dateien, die eine frühere Fassung selbst angelegt hat (`dateien.txt`).

## Aufbau

| Projekt | Inhalt |
|---|---|
| `src/Winzer.Engine` | Spielregeln ohne UI-Abhängigkeit. `Game.ApplyAction(state, action)` ist eine reine Funktion, der Zufall ist Seed-basiert. Eine Datei je Modul des Originals; `RulesV2.cs` enthält die erweiterten Regeln. |
| `src/Winzer.Presentation` | `GameSession` (Züge, Computergegner im Hintergrund, Vorspulen, Sichern), `OpponentInfo` und `RuleTexts` (Stufen, Mengen und Hinweise zu den erweiterten Regeln), `Navigator` (Zustand der Oberfläche), `FileSaveStore`, `AutoPilot` (spielt zum Prüfen für den Menschen), Lexikon, `Translator` (englische Anzeige), Schnittstellen für Spielstände und Ton |
| `src/Winzer.Ui` | Oberfläche aus DrawnUi-Steuerelementen in C#: `Kit` (Bausteine), `Shell` (Rahmen), `Scenes/` (Gut, Weinberg, Keller, Markt, Kontor, Dorf, Hauptmenü, Versteigerung, Lexikon) |
| `src/Winzer.Desktop` | WPF-Fenster mit einer gezeichneten Fläche, Klänge, Entwicklerhilfen (`--shot`, `--selbstspiel`); Spielstände liegen unter `%LOCALAPPDATA%\WinzerAI\Spielstände` |
| `tests/Winzer.Engine.Tests` | Übertragene Regeltests, `TraceTests` (70 KI-Partien des Originals Zug für Zug), `SaveCompatTests` (Spielstände des alten Spiels), `RulesV2Tests`, `WinnerTests` |
| `tests/Winzer.Presentation.Tests` | Ganze Partien über die Spielsitzung mit dem Autopiloten, Hot-Seat, Gegnerzüge im Hintergrund, Regelhinweise, Spielstände auf der Platte |
| `installer` | Build-Skript für die Auslieferung und Inno-Setup-Skript |
| `tools/Winzer.Sim` | Balancing-Report |
| `tools/Winzer.Texte` | Abgleich der Texte im Quellcode mit der englischen Übersetzung |

## Regelversionen

- **1 – Original:** verhält sich wie das TypeScript-Spiel (bewusste Abweichungen siehe [docs/portierung.md](docs/portierung.md)). Die Vergleichsprotokolle in `tests/Winzer.Engine.Tests/Traces` erzeugt `npm run trace` im alten Repository.
- **2 – Erweitert:** Ab-Hof-Preise selbst setzen, Jahresziele mit Jahresrückblick, Ambitionen, Gutsausbau und Stiftung, Prämierung mit drei Juroren, eigene Parzellen zur Versteigerung geben, Lese in Halbmonaten und ein gemeinsamer Winterzug für Januar und Februar. Jeder Wein bringt Prüfpunkte und Medaillen nur einmal, egal auf wie viele Posten er verteilt ist.

## Computergegner

Mit den erweiterten Regeln hat jeder Gegner einen Charakter (Traditionswinzer, Genossenschafts-Typ, Biopionier, Schlitzohr) und eine Stufe: Anfänger, Fortgeschritten, Könner oder Meister. Voreingestellt ist sie nach dem Schwierigkeitsgrad (Leicht → Anfänger, Normal → Fortgeschritten, Schwierig → Könner); den Meister gibt es nur auf ausdrückliche Wahl. Mit den Originalregeln und in älteren Spielständen spielen die bisherigen Gegner.

## Pipeline

- **CI** (`.github/workflows/ci.yml`): Bauen und Testen bei jedem Push auf `main` und jedem Pull Request.
- **Release** (`.github/workflows/release.yml`): Ein Versions-Tag (`v0.3.0`) ruft `installer/build.ps1` auf, baut ZIP und Installer für x64 und ARM64 und legt einen Release-Entwurf an. Die Version steht in `Directory.Build.props`.

## Rechtliches

- WinzerAI steht wie das Original unter der [MIT-Lizenz](LICENSE).
- `installer/build.ps1` legt jeder Auslieferung `LICENSE.txt` und `THIRD-PARTY-NOTICES.txt` bei. Die zweite Datei erzeugt `tools/third-party-notices.ps1` aus der Paketliste der veröffentlichten App (`WinzerAI.deps.json`). Sie enthält die Lizenztexte aller mitgelieferten Fremdpakete und die Drittanbieter-Hinweise, die .NET, Skia und HarfBuzz mitbringen. Die Lizenzseite im Hauptmenü zeigt ihre Übersicht und öffnet sie.
- Pakete ohne eigene Lizenzdatei bekommen ihren Text aus `tools/licenses`, übernommen aus dem jeweiligen Repository am Commit der ausgelieferten Version. Kommt ein solches Paket hinzu, bricht das Skript ab, bis sein Lizenztext dort liegt und eingetragen ist.
- Weingüter, Personen, Bio-Siegel und Prämierungen im Spiel sind frei erfunden.
