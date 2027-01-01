# WinzerAI (.NET)

[Deutsch](README.md) · **English**

A turn-based winery simulation – a remake of [Tee.WinzerAI](https://github.com/teebeast/Tee.WinzerAI) on .NET 11 with a drawn user interface (DrawnUi) as a Windows app. A browser head (Blazor WebAssembly) is prepared and will follow as soon as DrawnUi and SkiaSharp build for WebAssembly under .NET 11.

![The estate in May of the second year](docs/screenshot.en.png)

> **The original:** [Tee.WinzerAI](https://github.com/teebeast/Tee.WinzerAI) is the original game in TypeScript and Svelte, available as a browser game (PWA) and Windows app. Its rules are “rules version 1” here and are checked turn by turn against its games. Saved games from there can be continued here.

The detailed documentation is available in German only:

- [docs/konzept.md](docs/konzept.md) – architecture, user interface, game concept, phases, risks and state of implementation
- [docs/portierung.md](docs/portierung.md) – rules for the 1:1 port of the TypeScript engine
- [docs/gegner.md](docs/gegner.md) – the trained computer opponents and the tooling for them
- [docs/oberflaeche.md](docs/oberflaeche.md) – building blocks and rules of the user interface
- [docs/leistung-drawnui.md](docs/leistung-drawnui.md) – frame rates with DrawnUi 1.10.8.25, 1.10.8.26 and 1.11.0.16, and why the game skipped 1.10.8.26
- [docs/mockups](docs/mockups) – design drafts

## Development

```powershell
dotnet build Winzer.slnx
dotnet test Winzer.slnx                                   # rule tests, comparison games against the original, complete games
dotnet run --project src/Winzer.Desktop                   # start the game
dotnet run --project tools/Winzer.Sim -c Release          # balancing report (options: --seeds N --years N --rules 1|2)
dotnet run --project tools/Winzer.Texte                   # reports texts without an English translation
```

Screenshot without clicking (developer aid, saves nothing to your games):

```powershell
src\Winzer.Desktop\bin\Debug\net11.0-windows\WinzerAI.exe --shot image.png --scene Keller --months 33 --play --sprache en
```

Let a complete game play itself in the real window (report and images end up in the folder):

```powershell
src\Winzer.Desktop\bin\Debug\net11.0-windows\WinzerAI.exe --selbstspiel check --rules 2 --sprache en
```

Measure the frame rate. The run redraws every view continuously for a few seconds and writes frames per second and drawing times to the report. Only measure release builds. Compare with the previous version before every DrawnUi update, see [docs/leistung-drawnui.md](docs/leistung-drawnui.md):

```powershell
dotnet build src\Winzer.Desktop -c Release
src\Winzer.Desktop\bin\Release\net11.0-windows\WinzerAI.exe --messen report.txt
```

## Languages

The game is available in German and English. On first start the Windows language decides; you can switch at any time in the main menu and in the in-game menu. Rules, saved games and the logbook stay German; translation happens only on display (`Translator`), so even an old saved game appears entirely in English.

New texts are still written in German in the code. Their translation goes into `src/Winzer.Presentation/Texte/en.txt`; `tools/Winzer.Texte` reports what is missing, also in CI. `--sprache en` starts the game and the developer aids in English; `--selbstspiel` then also writes all displayed texts with their translation (`uebersetzt.txt`) and the gaps (`ohne-uebersetzung.txt`) to the folder, and in either language any truncated texts (`zu-breit.txt`).

## Distribution

```powershell
pwsh installer\build.ps1          # tests, publishes and packs into artifacts\
```

For each architecture (x64, ARM64) this creates a ZIP to unpack and run; the app brings .NET with it. If Inno Setup 6 is installed (`winget install JRSoftware.InnoSetup`), an installer is created as well (`installer/WinzerAI.iss`), which installs for the current user without administrator rights. When updating, the installer deletes only files that an earlier version created itself (`dateien.txt`).

## Structure

| Project | Contents |
|---|---|
| `src/Winzer.Engine` | Game rules without any UI dependency. `Game.ApplyAction(state, action)` is a pure function, randomness is seed-based. One file per module of the original; `RulesV2.cs` contains the extended rules. |
| `src/Winzer.Presentation` | `GameSession` (turns, computer opponents in the background, fast-forward, saving), `OpponentInfo` and `RuleTexts` (levels, quantities and hints for the extended rules), `Navigator` (UI state), `FileSaveStore`, `AutoPilot` (plays for the human in checks), lexicon, `Translator` (English display), interfaces for saved games and sound |
| `src/Winzer.Ui` | User interface made of DrawnUi controls in C#: `Kit` (building blocks), `Shell` (frame), `Scenes/` (estate, vineyard, cellar, market, office, village, main menu, auction, lexicon) |
| `src/Winzer.Desktop` | WPF window with one drawn surface, sounds, developer aids (`--shot`, `--selbstspiel`); saved games are stored in `%LOCALAPPDATA%\WinzerAI\Spielstände` |
| `tests/Winzer.Engine.Tests` | Ported rule tests, `TraceTests` (70 AI games of the original, turn by turn), `SaveCompatTests` (saved games of the old game), `RulesV2Tests`, `WinnerTests` |
| `tests/Winzer.Presentation.Tests` | Complete games through the game session with the autopilot, hot seat, opponent turns in the background, rule hints, saved games on disk |
| `installer` | Build script for distribution and Inno Setup script |
| `tools/Winzer.Sim` | Balancing report |
| `tools/Winzer.Texte` | Compares the texts in the source code with the English translation |

## Rules versions

- **1 – Original:** behaves like the TypeScript game (for deliberate deviations see [docs/portierung.md](docs/portierung.md)). The comparison logs in `tests/Winzer.Engine.Tests/Traces` are created by `npm run trace` in the old repository.
- **2 – Extended:** set your own cellar-door prices, annual goals with a yearly review, ambitions, estate expansion and foundation, awards with three judges, put your own plots up for auction, harvest in half-months and a joint winter turn for January and February. Each wine earns inspection points and medals only once, no matter how many lots it is spread over.

## Computer opponents

With the extended rules every opponent has a character (traditional winemaker, cooperative type, organic pioneer, trickster) and a level: beginner, advanced, expert or master. The default follows the difficulty (easy → beginner, normal → advanced, hard → expert); the master is only available by explicit choice. With the original rules and in older saved games the previous opponents play.

## Pipeline

- **CI** (`.github/workflows/ci.yml`): build and test on every push to `main` and every pull request.
- **Release** (`.github/workflows/release.yml`): a version tag (`v0.3.0`) runs `installer/build.ps1`, builds ZIP and installer for x64 and ARM64 and creates a draft release. The version is set in `Directory.Build.props`.

## Legal

- Like the original, WinzerAI is released under the [MIT licence](LICENSE).
- `installer/build.ps1` adds `LICENSE.txt` and `THIRD-PARTY-NOTICES.txt` to every distribution. The second file is generated by `tools/third-party-notices.ps1` from the package list of the published app (`WinzerAI.deps.json`). It contains the licence texts of all bundled third-party packages and the third-party notices that come with .NET, Skia and HarfBuzz. The licence page in the main menu shows an overview and opens the file.
- Packages without their own licence file get their text from `tools/licenses`, taken from the respective repository at the commit of the shipped version. If such a package is added, the script aborts until its licence text is there and registered.
- Estates, people, organic labels and awards in the game are fictitious.
