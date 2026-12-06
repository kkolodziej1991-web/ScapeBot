# TibiaScape Bot

Eigenständiger Windows-Bot für Routen, Kampf, Loot/Skinning und Skilling. Der Hauptbot benötigt weder seinen alten Installationsordner noch die separat startbare Loot-Companion-App. Der Spielclient wird separat installiert und gestartet.

## Start

Windows x64 mit .NET Framework 4.8 und Windows PowerShell 5.1:

```powershell
.\Start.ps1
```

Die Startdatei baut die Anwendung mit dem vorhandenen Windows-Compiler. Ein .NET SDK, NuGet-Restore oder eine Internetverbindung sind dafür nicht nötig. Alternativ `Build.ps1` ausführen und `artifacts/app/TibiaScape.Bot.exe` starten. Die Solution lässt sich mit Visual Studio und dem .NET-Framework-4.8-Targeting-Pack öffnen.

1. Oben den gewünschten Charakter auswählen. Bei mehreren Clients wird keiner automatisch gewählt.
2. Auf **Home** eine Route öffnen oder über **Record / edit route** aufnehmen. Stockwerkswechsel vor dem Anwenden kontrollieren.
3. Heilung und Loot einrichten. Für Kartenklicks **Calibrate view** aktivieren, im Spiel auf die Mitte des Feldes direkt rechts vom Charakter zeigen und die angezeigte F6-Kombination drücken. Fenstergröße und Zoom anschließend beibehalten.
4. Die Rückmeldung auf Home prüfen, **Start hunt** wählen und in genau dieses Spielfenster wechseln. Pause und Stop bleiben oben erreichbar.

**Skilling** hat einen eigenen Start und benötigt keine Hunt-Route. Erweiterte Kampfoptionen, der Lua-Editor, Kartenansicht und Performance-Messung bleiben erreichbar; sie müssen für den normalen Start nicht geöffnet werden.

**More > Undo last route clear** nimmt das letzte Leeren der aktuellen Route zurück. Eigene Lua-Skripte können weiterhin ausdrücklich über **Tools > Lua > Run Lua live** ausgeführt werden; der gewöhnliche Hunt-Start bleibt an eine eingerichtete Route gebunden.

## Mehrere Bot-Fenster und private Daten

Beim Start aus dem Repository liegen Einstellungen, Logs und persönliche Routen unter `.local/workspaces/`. Ein zweites gleichzeitig gestartetes Fenster erhält einen freien, eigenen Arbeitsbereich (`default-2` usw.). Gezielter Start: `Start.ps1 -Profile knight` oder `Start.ps1 -Profile mage`.

Beim direkten Start der EXE wird standardmäßig `%LOCALAPPDATA%/TibiaScape-Bot/workspaces/` verwendet. Mit `--data-root` und `--profile` lässt sich das ausdrücklich festlegen. Arbeitsbereiche werden gegen gleichzeitige Nutzung gesperrt. Jeder speichert eigene Client-Auswahl, Entwürfe, Loot-Einstellungen, Logs und Diagnosen.

Bestehende Einstellungen einmalig lokal importieren:

```powershell
.\tools\Import-LegacyProfile.ps1 -Source 'C:\Pfad\zum\lua-action-prototype' -Profile default
```

Der Import kopiert eigene Routen und bekannte Einstellungen und passt interne Profilpfade an. Er verändert die Quelle nicht und überschreibt keine bestehende Zielsitzung. Persönliche Daten und Build-Ergebnisse werden von Git ausgeschlossen.

## Prüfen

```powershell
.\Build.ps1
.\Test.ps1                  # vollständige Regressionen, simulierte Eingaben
.\Test.ps1 -Mode UI         # UI-Abläufe und Screenshots unter artifacts/tests/
.\Test.ps1 -Mode Input      # Eingabereihenfolge, Abbruch, Identität, Heilung
.\Test.ps1 -Mode Performance
```

Eine kopierte Build-Ausgabe lässt sich mit `TibiaScape.Bot.exe --check-install --data-root <Testordner>` ohne Oberfläche und Spieleingaben auf vollständige Assets und Lua-Interpreter prüfen.

Die Prüfanwendung wird separat mit `TESTS` gebaut; die Produktanwendung enthält keine C#-Testsuite. Prüfungen senden keine Spieleingaben. GitHub Actions führt Build, Regressionen und UI-Prüfungen auf Windows aus. Ein bestandenes Fixture ist kein Nachweis für erfolgreiches Live-Targeting, Looten oder einen sicheren unbeaufsichtigten Hunt.

## Projektstruktur

| Bereich | Zweck |
|---|---|
| `src/App` | Einstieg, Arbeitsbereiche, Home, Sitzung und Startbereitschaft |
| `src/Client` | lesender Client-Adapter und UI-/Weltbeobachtung |
| `src/Runtime` | Lua-Ausführung, Planungsschnittstelle, Eingaben, Abbruch, Messungen |
| `src/Features` | Hunt-Einstellungen, Loot, Heilung, Sortierung und Hilfsfunktionen |
| `src/UI` | Fachansichten, Routenaufnahme, Overlay und Editoren |
| `lib` | Lua-Policy ohne ausführbare Client-Adressen |
| `tests` | C#-/Lua-Regressionen und isolierte historische Kompatibilitätsfixtures |
| `vendor/MoonSharp` | gepinnter Interpreter samt Lizenz und Herkunft |
| `docs` | Review, Architektur, Validierung und GitHub-Vorbereitung |

## Grenzen

Der Hunt benötigt weiterhin den ausgewählten Spielclient im Vordergrund. Hintergrund- und minimierter Betrieb sind nicht implementiert. Virtuelle Mausklicks ändern diese Einschränkung nicht. Der Client-Adapter akzeptiert nur die verifizierten ausführbaren Layouts; neue Spielversionen können einen Adapter-Abgleich erfordern. Der historische native Addon-Installer bleibt gesperrt.

Siehe [Review und Umbauten](docs/REVIEW.md), [Architektur](docs/ARCHITECTURE.md), [Validierung](docs/VALIDATION.md) und [GitHub hochladen](docs/GITHUB.md). Fremdkomponenten sind in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) dokumentiert. Für den eigenen Code wurde bei dieser Auslagerung keine neue Open-Source-Lizenz festgelegt.
