# Der Browser-Kopf (`src/Winzer.Web`)

Dieselbe Oberfläche wie die Windows-App als Blazor WebAssembly. Alles Sichtbare kommt aus `Winzer.Ui`; der Kopf stellt
nur Fläche, Tasten, Ablage, Ton und Schriften.

## Bauen und starten

```
dotnet workload install wasm-tools        einmalig
dotnet run --project src/Winzer.Web       Entwicklerbau, ohne Vorabübersetzung (Meister rechnet 2–4 s je Zug)
pwsh installer/build-web.ps1              Auslieferung: artifacts/publish/web/wwwroot und WinzerAI-<version>-web.zip
```

Die Auslieferung besteht aus statischen Dateien und läuft auf jedem Webserver, auch in einem Unterordner. Der Download
beträgt rund 17 MB, wenn der Server die mitgelieferten Brotli-Dateien (`.br`) ausliefert. Nach dem ersten Besuch startet das
Spiel ohne Netz und lässt sich als App installieren. Veröffentlicht wird nirgends automatisch.

## Unterschiede zum Desktop

| | Umsetzung |
|---|---|
| Spielstände | IndexedDB, Format wie die Dateien der Desktop-App; beim Start ganz in den Speicher geladen, danach geschrieben |
| Einstellungen | `localStorage` |
| Ton | dieselben Tonfolgen (`Scores`) über Web Audio |
| Computergegner | kein zweiter Thread: Sie ziehen auf dem Thread der Oberfläche, dazwischen wartet das Spiel kurz auf ein Bild (`GameSession.Pause`). Während ein Meister überlegt, steht das Bild rund eine halbe Sekunde |
| Beenden | entfällt, der Spieler schließt den Tab |

## Worauf zu achten ist

- **`Canvas.Content` nie austauschen.** Unter DrawnUi 1.11.0.16 bleibt die Fläche danach schwarz. `App.razor` behält ein
  festes Wurzelelement und tauscht dessen Kind.
- **Schriften:** Der Browser kennt keine Systemschriften. Selawik und Gelasio haben die Laufweiten von Segoe UI und
  Georgia. Symbole und Emojis liegen als Auswahl bei: Kommt im Spiel ein neues Zeichen dazu, `tools/webschriften/schriften.py`
  aufrufen, sonst bleibt es leer. `--pruefen` meldet Lücken.
- **`InvariantGlobalization` bleibt aus,** sonst stürzt der Markt ab (Kultur `de-DE`).
- **Mit und ohne AOT nicht im selben `obj` mischen:** Der AOT-Lauf entfernt den IL-Code; ein folgender Release-Lauf mit
  `-p:RunAOTCompilation=false` stürzt beim Start ab. Vorher `src/Winzer.Web/obj` löschen.

## Geprüft und nicht geprüft

Geprüft in Edge (headless, 2.1.2027) mit der veröffentlichten Fassung aus einem Unterordner: neue Partie über das Menü, Züge,
alle sechs Szenen, Sichern, Neuladen und Weiterspielen, Größenwechsel, doppelte Pixeldichte, Start ohne Netz.

Nicht geprüft: eine ganze Partie, Firefox und Safari, Touch, Ton mit den Ohren, Leistung auf einer echten Grafikkarte,
CI und Release-Workflow auf GitHub.
