# TibiaScape Bot — Windows x64

Start `TibiaScape.Bot.exe`. Windows x64 and .NET Framework 4.8 are required. The game client is installed and started separately.

1. Select the intended character in the Client selector.
2. Open or record a route from Home.
3. Configure healing and loot. For map clicks, arm Calibrate view, hover the centre of the tile directly right of your character and press this window's assigned F6 shortcut.
4. Read the readiness message, choose Start hunt and switch to that game window.

Pause and Stop stay at the top. Background/minimized hunting is not supported. Skilling starts independently of the hunt route. More > Undo last route clear restores cleared points.

Private settings, routes and logs live in `%LOCALAPPDATA%/TibiaScape-Bot/workspaces/`. Concurrent bot windows reserve separate workspaces. To select a named workspace, run `TibiaScape.Bot.exe --profile knight`. A different data directory can be passed with `--data-root`.

Do not resize the game or change its zoom after calibration. Client executable updates may require a new verified adapter. Input-sent logs do not prove that the server accepted an attack, spell or item transfer.

The bundled Lua interpreter's license is in `LICENSE-MoonSharp.txt`; see `THIRD_PARTY_NOTICES.md`. The project has not assigned a new open-source license to its own code.
