#!/bin/sh
# Baut die Seite nach artifacts/probe/wwwroot. Der Ordner _framework heißt dort „laufzeit“, weil Pfade mit Unterstrich reserviert sind.
set -e
cd "$(dirname "$0")/../.."
rm -rf artifacts/probe
dotnet publish src/Winzer.Probe -c Release -o artifacts/probe -v q --nologo -m:2 "$@" > artifacts-probe.log 2>&1 || { grep -E "error" artifacts-probe.log; exit 1; }
rm -f artifacts-probe.log
ZIEL=artifacts/probe/wwwroot
mv $ZIEL/_framework $ZIEL/laufzeit
# Gesamtgröße für die Ladeanzeige
printf '{"bytes":%s}\n' "$(cat $ZIEL/laufzeit/*.wasm $ZIEL/laufzeit/*.dat 2>/dev/null | wc -c | tr -d ' ')" > $ZIEL/laufzeit/groesse.json
du -sh $ZIEL
ls -la $ZIEL $ZIEL/laufzeit
