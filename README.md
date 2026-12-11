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

## Automatic timing and route insights

Die Live-Performance-Messung trennt innerhalb von `Hunt.next` Kartenpflege, Routenverwaltung, Gegner-/Leichenverfolgung, Aktionsauswahl, Zusatzregeln, Schutzprüfungen und Zielabschluss. Der Messungsexport enthält außerdem `PlanningDecisions`, die letzten 32 vollständigen Planungen (`RecentPlanning`) und die letzten 32 langsamen Planungen ab 50 ms (`SlowPlanning`). Diese Proben enthalten Teilzeiten sowie Tile-, Gegner-, Leichen- und Suchzähler; Sichtlinienabfragen und tatsächliche Neuberechnungen werden getrennt gezählt. Die Proben bleiben bis zum Zurücksetzen bzw. Beginn einer neuen Messung erhalten und sind unabhängig von der Rangliste der letzten fünf Sekunden. Es handelt sich um verstrichene Zeit einschließlich möglicher Thread-Unterbrechungen, nicht um CPU-Zeit. Ausgeschaltet werden keine Planungsproben oder Arbeitszähler gesammelt; die Messung ändert keine Hunt-Regeln und liest keine zusätzlichen Client-Daten.

Die Aktionsauswahl wird zusätzlich in Leichenabgleich, Entdeckung, Kampf-/Loot-Prioritäten, Zielbewertung und Routenentscheidung unterteilt. Planungsproben enthalten separat `ThreadCpuMs` (Windows-Thread-CPU-Zeit, gröber aufgelöst und für kurze Aufrufe gegebenenfalls gerundet), `OutsideLuaMs` (Zeit zwischen Coroutine-Ausführungen) und `BudgetYields`. GC-Zähler zeigen prozessweite Collections während der Entscheidung, keine GC-Pausendauer. `CorpseHistoryEntries` zählt Einträge bei einer tatsächlich ausgeführten Speicherpflege, sonst ist der Wert -1. Die periodische Pflege überspringt Sortierung und temporäre Tabellen pro Eintrag, solange höchstens 4.096 Historieneinträge vorhanden sind. Bei Überlauf bleiben die bisherige Auswahl und Reihenfolge der zu löschenden Einträge erhalten.

Open **Performance > Hunt insights** before starting a hunt. **Automatic input timing (experimental)** learns from confirmed movement, selected target IDs, opened containers and verified transfers. After at least eight response samples it adapts container timings, movement polling and initial target retries within fixed bounds. Each run starts fresh, so foreground and background samples are never mixed. Healing, spell cooldowns, movement key holds and input identity checks retain their existing rules. Disable the option to use the manually selected timings.

**Analyze route problem spots** records repeated movement, target-selection and loot issues, with positions, waypoints, observed active time and review suggestions. The map can be filtered by floor. Double-click a problem to select its waypoint in Cavebot; **Cavebot > Route report...** returns to the report. Reports do not change routes or send game inputs. The latest report is saved under the private workspace's `diagnostics/route-insights-latest.json` when the run stops; export it to keep a separate copy. Matching route, character and mode accumulate observations across runs; another route or mode starts a new report. Closely repeated messages are grouped to avoid counting log spam as separate incidents.

## Backpack batches

Select your character and open **Tools > Vial packing > Open vial packing**. Open three different containers in separate game windows, click **Detect open bags**, and assign **Pull storage**, **Main backpack** and **Processed storage**. Keep the two storage trees outside Main and separate from one another; they can be separate ground bags or sibling storage branches. Ground/equipment detection can suggest Pull and Main; review the assignments and select Processed storage explicitly.

- **Pull backpacks** searches only Pull storage and transfers up to the configured maximum into Main. Empty mode selects empty payload backpacks; Vial mode selects backpacks containing only recognized vials. The first pull maps processed-storage holders and checks available space before transferring anything. Later pulls reuse both indexes.
- Perform your actions manually. Keep this batch in the main backpack in the same container order, and return the main window to the main backpack when finished. Selling loose vials or receiving coins can change ordinary item slots without breaking the batch return.
- **Sell vials** in the overlay selects the empty-vial entry in an open NPC Trade window, adjusts that item's quantity and clicks Sell until its owned count reaches zero or a bounded limit is reached. Every click checks the current trade controls and selected vial ID. It never uses **All**, which sells all item types in this client. Each sale requires an observed reduction in the NPC vial count; an unconfirmed sale stops without repeating the click. F8 stops selling. Then use **Put back** for the emptied backpacks.
- **Pull + sell + store** runs one complete batch at the selected maximum: switches to Vial mode, pulls backpacks, sells their vials and deposits the backpacks in Processed storage. Open NPC Trade first. Separate buttons remain available. Failed or unconfirmed steps and F8 stop the sequence; unsold or interrupted batches remain in Main for manual recovery. It does not loop through the entire stock automatically.
- **Pull + buy + store** switches to Empty mode, pulls a batch, selects the exact empty-vial entry on Buy, purchases enough vials for the actual backpack capacity and deposits the batch in Processed storage. Five 20-slot backpacks require 100 vials; a smaller batch buys fewer. It uses the client's existing purchase options and automatic filling of carried empty backpacks, as in the manual workflow. Keep those purchase settings configured for your existing backpacks. Purchases check the selected item name as well as ID (fluid variants share the ID), the exact quantity, available gold and the resulting gold deduction. A failed or unconfirmed purchase leaves the batch in Main without automatically repeating Buy or depositing it.
- **Put back** deposits the batch into Processed storage, even if its contents changed while buying/filling or selling. Deposits fill the configured holder level and reuse a holder until it is full. Deposited payload backpacks stay closed and are excluded from later searches. The three root windows are restored when the action finishes.
- **Swap storage bags and switch mode** exchanges Pull and Processed, swaps their layout settings and switches Empty/Vial mode. Use it at the other NPC after depositing the outstanding batch. Stored folder roles are carried across the swap so empty holders stay in place.
- **Stop (F8)** interrupts work. **Put back** can reconcile interrupted moves and return a partially pulled batch without repeating confirmed drags. Complete the return before pulling another batch or changing mode.

Set **Holder levels** to describe each storage tree: **0** means `storage -> payload`, **1** means `storage -> holders -> payload`, and **2** means `storage -> sections -> holders -> payload`. Pull defaults to **-1 (automatic)** for an existing mixed tree; an explicit level also protects unused empty holders after reopening the tool. Processed defaults to **0**, depositing directly into the selected bag. It never descends into payload at the configured level, including old empty payload from a previous session.

For **500 payload backpacks**, prepare each storage side with **5 sections**, each containing **5 holders**, each holding up to **20 payload backpacks** (`5 * 5 * 20 = 500`). Set both holder levels to **2**. Prepare the processed-side folders manually before starting and leave space inside its holders. For a smaller setup, one root with 20 holders supports 400 payload backpacks at level 1. Expand the active container windows to show all 20 slots to reduce scrolling.

The maximum defaults to **5** and applies per pull in both modes. Main capacity, processed-storage space or exhausted matching stock can stop a pull earlier; status explains the reason. Both modes use Max virtual mouse input with verified navigation and transfer acknowledgements. Physical cursor movement does not pause transport or reposition the cursor. Focus, held controls, F8 and target checks remain active. The overlay buttons preserve game focus. Navigation can recreate native addresses; confirmed navigation adopts the new identities.

Between batches, **Detect open bags** preserves the indexes when both storage roots and their layouts still match. **Rescan / change bags** clears them for new assignments or external edits. Closing the overlay only hides it; **Show / reopen in-game buttons** restores it without losing batch receipts. The indexes and receipts last while this tool remains open. Complete Put back before closing or restarting it; otherwise deposit outstanding backpacks manually.

Status observations use fresh native container data; actual inputs still receive fresh UI verification. Logs include timing and scan/read counts. In a simulated 500-backpack workflow across 100 batches of five, every payload was inspected once and moved once each way. A subsequent exhausted-stock check required zero additional opens. These are fixture operation counts, not measured live speedups.

Transfers confirm source removal and destination insertion while preserving previous items' relative order. The client inserts at the front; receipts and holder paths track those shifts. Existing Main items are not part of the batch. Interrupted inputs retain recovery state and never blindly repeat a drag.

Vial types are detected from client item names. If unavailable, Vial mode exposes **Learn vial type from open main window**: open a sample vial backpack there, learn it, then return to Main. Put back uses the batch receipts and does not require vial recognition. Scans are bounded to 128 levels and 8192 bags and require complete first-page contents. Hunting, buying and selling remain manual.

## Loot killed mobs first

For melee looting, enable **Hunt > Loot / Skin > Loot killed mobs before selecting the next target**. Once stationary, adjacent accessible corpses and their open loot transactions take priority over acquiring another monster. During a fresh-kill movement-settlement wait, the bot may select a visible eligible monster through the keyboard while the current step finishes; it keeps the corpse's priority before another approach step. Before selecting a new target, the bot can also approach a nearby corpse within three tiles using at most two walking steps. Healing and emergency recovery still win; blocked or deferred corpses do not block combat. This option is separate from looting before continuing the route and is saved with the hunt settings.

An exposed corpse on the player's own tile can also be looted while stationary. Only the actual self creature is excluded from loot-cover checks; another creature, an ambiguous item stack, movement or changed identity still blocks input. Skin tools retain their own-tile restriction. Live behavior of the own-tile right-click still needs verification in the selected client. Ground drags retain their existing narrow contract for separating processed upper corpses; an arbitrary failed loot attempt does not authorize moving an unopened corpse.

**Hunt > Loot / Skin > Rechtsklick-Loot beim Laufen (experimentell, nur Gold)** is off by default and saved with the hunt profile. It permits a short verified right-click during an existing movement step only for the basic gold/right-click path. The current native camera offset is scaled with the F6 tile pitch; player position, walk direction, corpse/top-item identity, threats, visible map and projection drift are checked before pressing and before completing the click. Missing movement data or uncertain projection defers the attempt. Selected-item transfers, special-corpse transfers, skinning and corpse drags retain stationary checks. Sent moving clicks remain unverified until a client loot-state change or a later stationary interaction; uncertain pickups stay queued for the next safe pass without starting a new loot detour while this mode is active. Movement projection still requires live acceptance in the selected client.

**Trade macros** is a separate main tab in the same application. Buy/F1 and Sell/F2 share the **Buy / Sell loops** count (20 by default, using the existing saved Buy count). Each Buy loop has six purchase clicks by default; each Sell loop has three recorded clicks. Both return the backpack before the next loop. Counts and function-key combinations are configurable. Record each point with **Capture (3s)** while hovering its target in the selected game; coordinates are stored relative to the client window. **Import original AHK positions** translates the original F1 screen coordinates and F2 window coordinates separately, including the window border offset, and refuses points outside the current client. **Reset points** permits calibration for a changed window size. Virtual input rechecks focus, stationary player state, visible UI controls, source item identity and drag targets. Original explicit pauses are retained; verification and drag handshakes can add elapsed time. These coordinate sequences do not verify NPC prices, inventory receipt or trade acceptance. Keep the intended item and amount selected; an interrupted drag may require a manual backpack return.

The Trade macros activation starts disarmed after every app restart. F8 / Stop disables the helper and cancels pending work. Buy/Sell hotkeys are released and trading is suspended while a hunt runs. The independent coin option right-clicks only visible, unobstructed stacks of exactly 100 gold (3031) or optionally platinum (3035); crystal coins are excluded. It does not open or scroll bags and excludes corpse windows. Idle helper scans and hunt scans share input ownership: during hunts, coin work runs on the hunt thread between actions, yielding to movement, targets, nearby monsters, HP recovery and active loot transfers. Checks are limited to once per second, with no UI scans when disabled or when no eligible full stack exists. A sent click is not confirmation; an unchanged stack is not repeatedly clicked. Preferences and calibration are saved in the workspace's `trade-macros.json`.

An opening-related ground address refresh retains the active loot transaction. Failed completion closes receive two retries; recently owned corpse windows can be cleaned up on a later attempt only while their exact window and root identities still match. `Loot cancellation` messages record the planner's reason; movement/identity/deadline cancellations also include player position, corpse position, expected identity and transaction phase.

Temporary UI changes, including changes around a level-up, retry complete verified map/container UI reads at 25 ms intervals for up to 1.5 seconds. Partial snapshots are discarded; invalid stats, profile errors and Stop still take effect. A valid increase in maximum HP or mana does not stop the hunt.

## Experimental unfocused hunts

On **Home**, under **View calibration & input**, enable **Unfocused hunt (experimental, not minimized)** before starting a hunt. This enables window-directed mouse input and native client data. Start the hunt, then use another application while leaving the game window open and non-minimized. **F8** stops; the bot's Pause / Resume controls remain available. Minimized or unavailable clients and an open game chat input pause background input. Close the game chat and restore the window before resuming; restart after changing its size or position.

This mode currently supports native-data Hunts. Calibrate with the game in the foreground first. Window-directed keys and mouse messages have isolated Windows-window tests; acceptance by the game and actual background combat still require a live trial.

## Rope / multi-tool floor changes

On **Cavebot**, open **Floor changes / special steps**, then **Choose rope/tool...**. Select one rope or multi-tool (such as a sneaky stabber of eliteness) from an open backpack. Stand on the rope spot and choose **+ Rope up**. Keep the tool visible in an open backpack during replay. The bot right-clicks the selected item, then left-clicks the tile under the character and waits for an observed move up one floor.

To convert an existing F2 point, select the tool first, then change that row's **Action** to **ROPE**, keeping its destination one floor above. For recorded routes, select the tool before opening **Record route...**, and confirm the corresponding floor change as **ROPE** before applying. Each rope point saves its own item choice.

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
