# Technische und UX-Prüfung — 6. Dezember 2026

Die Bewertung stützt sich auf die bestehenden Hauptansichten, ihre Ereignisse und Startpfade, Sitzungs-/Dateiverwaltung, Client-Bindung, Lua-/Eingabegrenze und Laufzeitdiagnostik sowie auf Regressionen und UI-Screenshots. Es handelt sich um eine Prüfung aus Software-, UX- und Performance-Sicht durch den ausführenden Agenten, nicht um mehrere unabhängige menschliche Gutachten. Ein Live-Hunt wurde dafür nicht ausgeführt.

## Befunde und umgesetzte Änderungen

| Priorität | Befund | Auswirkung | Umsetzung |
|---|---|---|---|
| Hoch | Home verwirft den übergebenen Profil-Aktionsbereich mit `Dispose`; Statuslabels werden nicht eingehängt. | Route öffnen/speichern und relevante Zustände fehlen im Einstieg. | Profilaktionen bleiben sichtbar; Home zeigt Ziel, Routenzahl, Einrichtung, Startblocker und Beobachtungen. |
| Hoch | Automatische Auswahl des ersten Clients und gemeinsame Sitzung zweier Bot-Fenster. | Falscher Charakter ist leicht zu übersehen; Einstellungen überschreiben sich. | Explizite Wahl bei mehreren Clients, Arbeitsbereichssperre mit getrennten Folge-Arbeitsbereichen, Charakter/PID im Titel und Log sowie Abbruch vor Eingaben bei abweichender Prozess-/Charakteridentität. |
| Hoch | Kalibrierung passt erst beim späteren Klick nicht zur Fenstergröße. | Hunt startet scheinbar erfolgreich und stoppt beim Looten. | Frühe Größenprüfung vor dem Hunt und sichtbare Rückmeldung; die Eingabegrenze prüft weiterhin frisch. |
| Hoch | Anwendungs-, Test-, Einstellungs- und Spieldateien liegen im selben Projektbaum. | Ein Upload könnte private Profile/Logs oder Spielbestandteile enthalten. | Eigenes Repository, `src`/`tests`/`vendor`, lokaler Import, ignoriertes `.local`, keine Spiel-EXE/-Daten/-Sprites. |
| Hoch | Release-Build benötigt Testklassen. | Unklare Auslieferung, unnötige Kopplung. | Eigener Produkt-Einstieg; Prüfausgabe mit bedingt übersetzten Testhelfern, separaten C#-Fixtures und Test-Einstieg. |
| Mittel | Startbereitschaft hat keinen konkreten nächsten Schritt; leere Routen zeigen Start an. | Fehlversuche und Suche im Log. | Fehlender Client, leere Route, Kalibrierung und laufende Aufnahme werden auf Home erklärt. Leere Hunt-Routen sperren Hunt-Start, Skilling bleibt unabhängig. |
| Mittel | Routenaufnahme, Spezialschritte und sämtliche Optionen konkurrieren auf engem Raum. | Hohe kognitive Last, abgeschnittene Schaltflächen. | Gewöhnliche Route/Aufnahme zuerst; Stockwerks-/Diagonalwerkzeuge ausklappbar, Zeilen umbrechen, größere sinnvolle Mindestgröße. |
| Mittel | Profil und Kampfoptionen sind vor dem einfachen Start unnötig prominent. | Viele Klickziele ohne erkennbare Reihenfolge. | Home gliedert Route, Einrichtung und Start; detaillierte Schnelloptionen sind einklappbar, Fach-Tabs bleiben verfügbar. |
| Mittel | Route leeren besitzt keine gezielte Rücknahme. | Versehentliche Änderungen lassen sich schwer korrigieren. | Eine Rücknahme unter More stellt die zuletzt geleerten Punkte wieder her, ohne zwischenzeitliche Profiländerungen zu überschreiben. |
| Mittel | Restart setzt die alte Skript-Installation voraus. | Ausgelagerte Anwendung kann nicht neu starten. | Neustart der eigenen EXE mit demselben Daten-/Profilpfad; neuer Prozess wartet auf das Schließen des bisherigen. |
| Mittel | Spielgrafiken als UI-Abhängigkeit, fehlende eigene Projektmetadaten. | Unnötige Kopplung und unklare Weitergabe. | Kleine eigene, im Code gezeichnete Symbole; Projektdatei, Build, CI und Fremdkomponentenhinweise. |
| Performance | Wiederholtes Zuweisen unveränderter Home-Texte und potenziell erneutes Parsen. | Vermeidbare UI-Arbeit im 75-ms-Timer. | Home-Texte ändern sich nur bei neuem Inhalt; Profil-/Kalibrierungsdaten werden bei Quellenänderung gelesen; Fenstergrößenprüfung im UI höchstens alle 500 ms. |

## Performance und Funktionalität

Pfad-/Terrain-Caches, begrenzte Suchbudgets, frische nächste-Schritt-Prüfungen, asynchron gepufferte Logs, die bedarfsgesteuerte Kartenaufbereitung und die standardmäßig ausgeschaltete Live-Messung bleiben erhalten. Die UI-Kalibrierungsprüfung ersetzt keine unmittelbare Eingabeprüfung und liest keinen zusätzlichen Kartenbaum im UI-Timer.

Die bisherigen Hunt-, Kampf-, Loot-, Skin-, Heilungs-, Skilling-, Routenaufnahme-, Sortier- und Diagnosepfade des Hauptbots bleiben vorhanden. Der separat startbare Loot Companion mit seiner Alchemy-Oberfläche und seinem Updater ist nicht Teil dieser Anwendung. Einige gemeinsam entwickelte Daten-/Eingabeverträge werden aus Kompatibilitätsgründen weiterverwendet; historische Alchemy-Regressionen liegen ausschließlich im Prüfbereich.

## Bewusste Grenzen der Umstrukturierung

`MainForm` bleibt WinForms-Ereignissteuerung; Sitzung und Bereitschaft wurden in eigene Partial-Dateien ausgelagert. `WorldRuntime` und `Hunt.lua` bleiben umfangreich und benötigen bei künftigen Policy-Änderungen weiterhin kleine, durch Fixtures gedeckte Schritte. Das Projekt wurde nicht gleichzeitig auf eine neue UI-Technik oder ein neues Laufzeitframework portiert: Das hätte Fehlerursachen und Eingabetiming mit dem eigentlichen Bedienumbau vermischt.

Die Prüfung bestätigt keine Verträglichkeit mit unbekannten Client-Updates, keinen Hintergrundbetrieb und keine Live-Zuverlässigkeit der bisherigen virtuellen Eingaben. Die zuvor untersuchten Targeting-Probleme benötigen weiterhin eine Live-Abnahme im betroffenen Client. Diese Einschränkungen werden im Einstieg/README nicht als vorhandene Fähigkeiten ausgegeben.
