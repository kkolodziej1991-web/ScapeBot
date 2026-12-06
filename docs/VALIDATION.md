# Validierung

Die Ergebnisse werden mit den Skripten aus dem neuen Projekt erzeugt. Laufprotokolle und Screenshots bleiben unter `artifacts/` und sind von Git ausgeschlossen. Die Prüfungen verwenden keine Spieleingaben.

Prüfumfang:

- Produktbuild ohne C#-Testsuite und ohne alte Installationspfade.
- Getrennte Prüfanwendung mit bisherigen Hunt-/Loot-/Heilungs-/Routen-/Runtime-Regressionen.
- Zusätzliche Prüfungen für geschützte Benutzerprofile beim Aktualisieren der Assets, isolierte gleichzeitige Arbeitsbereiche und ungültige Arbeitsbereichsnamen.
- UI-Prüfung: Clientauswahl vor Start, gesperrte leere Hunt-Route, davon unabhängiges Skilling, gesperrte falsche Fenstergröße und eindeutige Charakter-/PID-Anzeige.
- UI-Smoke für Home, minimale Fenstergröße, Fachansichten, Routenaufnahme und Profiler; manuelle Sichtprüfung der erzeugten Bilder.
- Synthetische Performance-Fixtures. Sie messen lokale Planungsarbeit, keine Serverlatenz, Live-CPU-Prozentwerte, Stromaufnahme oder reale Hunt-Geschwindigkeit.

Nicht ausgeführt: ein Live-Hunt, eine neue native Client-Integration, ein GitHub-Push oder der Workflow auf GitHub selbst. Die lokale Validierung kann diese Ergebnisse nicht ersetzen.

## Lokaler Stand nach dem Umbau

- Regressionen: 2.600 `PASS`-Zeilen im vollständigen Lauf einschließlich der ergänzten Projekt-/Bereitschaftsprüfungen.
- UI-Smoke: erfolgreich; Home und die minimale Fenstergröße wurden als Bild angesehen. Die Aufnahme- und Fachansichten werden ebenfalls gerendert.
- Produktbuild: erfolgreich über `Build.ps1`. Die Solution kompiliert hier ebenfalls; das ältere System-MSBuild meldet das lokal fehlende .NET-4.8-Targeting-Pack und verwendet GAC-Referenzen. Für IDE-Entwicklung das Targeting-Pack installieren; der geprüfte Build-Pfad benötigt es nicht.
- Eine Kopie der Anwendung wurde außerhalb des bisherigen Spiel-/Projektordners mit `--check-install` gestartet. Prozessende, erfolgreicher Exitcode und angelegte Runtime-Assets wurden geprüft. Sie benötigt den alten Ordner nicht.
- Beispielmessungen aus diesem synthetischen Lauf: Planner-Median 4 ms, Kiting-Median 5 ms, Combat-plus-Loot-Median 7 ms. Warm wiederverwendete Routenpfade lagen in den offenen bzw. Kardinal-Umweg-Fixtures bei 2 ms Median. Die Ergebnisse begründen keine Aussage über Live-Serverlatenz oder einen Geschwindigkeitsgewinn gegenüber dem alten Projekt.

Die Rohdaten stehen lokal unter `artifacts/regression.log`, `artifacts/ui.log` und `artifacts/performance.log`. Die GitHub-CI-Konfiguration wurde vorbereitet, aber nicht auf dem Server ausgeführt.
