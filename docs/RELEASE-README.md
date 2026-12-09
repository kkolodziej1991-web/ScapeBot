# TibiaScape Bot — Windows x64

Start `TibiaScape.Bot.exe`. Windows x64 and .NET Framework 4.8 are required. The game client is installed and started separately.

1. Select the intended character in the Client selector.
2. Open or record a route from Home.
3. Configure healing and loot. For map clicks, arm Calibrate view, hover the centre of the tile directly right of your character and press this window's assigned F6 shortcut.
4. Read the readiness message, choose Start hunt and switch to that game window.

Pause and Stop stay at the top. Background/minimized hunting is not supported. Skilling starts independently of the hunt route. More > Undo last route clear restores cleared points.

Private settings, routes and logs live in `%LOCALAPPDATA%/TibiaScape-Bot/workspaces/`. Concurrent bot windows reserve separate workspaces. To select a named workspace, run `TibiaScape.Bot.exe --profile knight`. A different data directory can be passed with `--data-root`.

## Backpack batches

Open **Tools > Vial packing**. Assign three different, separately opened bags: **Pull storage**, **Main backpack** and **Processed storage**. Keep the two storage trees outside Main. **Pull backpacks** moves up to the maximum (default 5) into Main. Buy/fill or sell manually, then **Put back** deposits the batch into Processed storage. Processed backpacks are excluded from later searches. **Swap storage bags and switch mode** reverses the workflow for the next NPC trip.

**Holder levels** describes the storage layout: 0 = storage -> payload, 1 = storage -> holders -> payload, 2 = storage -> sections -> holders -> payload. Pull also accepts -1 for automatic traversal. Processed defaults to 0; set it to the prepared folder depth for a larger tree. For 500 payload backpacks, prepare 5 sections with 5 holders each, each holder containing space for 20 payload backpacks, and use level 2 on both storage sides. Prepare processed-side holders before starting. Its first use maps holder space; subsequent batches reuse that map. Expand container windows to show all slots and reduce scrolling.

Transport uses virtual mouse input, allowing physical cursor movement. Put back the outstanding batch before closing the tool or restarting the bot; receipts and cached folder roles are retained while the tool is open. Use **Rescan / change bags** after external storage edits.

At the vendor, open NPC Trade and press **Sell vials** in the overlay. It selects only the recognized empty vial, adjusts its quantity and uses Sell, confirming the owned count decreases. It never presses the client's All button. F8 stops selling. Use Put back afterward to deposit the emptied backpacks.

**Pull + sell + store** combines those steps for one batch at the configured maximum, automatically choosing Vial mode. Keep NPC Trade open. A failed step or F8 stops the sequence and retains any outstanding batch for recovery. The separate buttons remain available.

**Pull + buy + store** runs the buying trip: pulls empty backpacks, selects the empty vial on Buy, purchases their total capacity (normally 100 vials for five backpacks), then deposits the filled batch in Processed storage. Keep the same NPC purchase options that automatically fill your carried backpacks when buying manually. The bot checks the exact vial name, quantity, price and gold deduction. Failed or unconfirmed purchases stop with the batch in Main.

Do not resize the game or change its zoom after calibration. Client executable updates may require a new verified adapter. Input-sent logs do not prove that the server accepted an attack, spell or item transfer.

The bundled Lua interpreter's license is in `LICENSE-MoonSharp.txt`; see `THIRD_PARTY_NOTICES.md`. The project has not assigned a new open-source license to its own code.
