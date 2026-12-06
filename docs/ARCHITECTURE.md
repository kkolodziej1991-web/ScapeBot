# Architektur und Arbeitsbereiche

`BotEntry` wertet Startparameter aus, reserviert einen Arbeitsbereich und bereitet dort die Daten vor. Danach startet `MainForm`. Installationsassets, Benutzerzustand und das Spielverzeichnis sind getrennt. Zur Laufzeit werden Lua-Bibliotheken und unveränderliche Standardlisten aus dem eigenen Paket aktualisiert; vorhandene Benutzerprofile werden beim Vorbereiten nicht überschrieben.

Ein benannter Windows-Mutex schützt jeden absoluten Arbeitsbereichspfad. Bei belegtem Namen wird für ein weiteres Fenster ein freier Suffix gewählt. Der Client wird weiterhin ausdrücklich pro Fenster gebunden; ein Arbeitsbereich ist keine automatische Charakterwahl. Ein Neustart übergibt denselben Pfad und wartet auf das Ende des alten Prozesses.

`MainForm.Session` verwaltet Entwurf und Sitzung. `MainForm.Readiness` zeigt den nächsten Einrichtungsschritt. `ViewCalibration` wertet ausschließlich Größenliterale aus und erfindet keine Kalibrierung. Fachansichten bearbeiten dieselben Lua-Profildaten; sie starten keine parallelen Eingabeschreiber.

`ClientData`/`ClientProfile` bilden die lesende, buildspezifische Grenze. `Runner` liefert Lua beobachtete Zustände und eng begrenzte Aktionen. `LiveSink`, `PausableSink` und die verifizierten Eingabeverträge kontrollieren Fokus, Prozess, Position, Abbruch und Identitäten. Eine UI-Bereitschaftsanzeige kann aufgrund der nicht atomaren Prozessbeobachtung veralten; vor Eingaben gelten die vorhandenen frischen Prüfungen.

`Build.ps1` kompiliert nur `src`; `Test.ps1` baut zusätzlich die C#-Tests und aktiviert `TESTS`. Die Testausgabe enthält eigene Skript-/HTML-/Addon-Fixtures, die nicht mit der normalen Anwendung ausgeliefert werden. Der historische Addon-Installer ist deaktiviert. `src/Compatibility` enthält kleine weiterhin benötigte gemeinsame DTOs, keinen zweiten Anwendungseinstieg.

Persönliche Routen stehen in den lokalen Arbeitsbereichen unter `scripts/caves`; die versionierten Skripte sind mitgelieferte Beispiele/Diagnosen. Der Import wird ausdrücklich aufgerufen und kopiert bekannte Einstellungen und Routen, keine Spielinstallation oder beliebige Verzeichnisinhalte.
