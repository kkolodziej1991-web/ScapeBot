# Third-party components

## MoonSharp 2.0.0

Vendored DLL: `vendor/MoonSharp/MoonSharp.Interpreter.dll`.

SHA-256: `1DB76110F21698639F55D28E21BDDB536C0C497CEB741DEE49FEDCCA9BCD1588`.

The upstream copyright and complete license are retained in `vendor/MoonSharp/LICENSE-MoonSharp.txt`; provenance is in `vendor/MoonSharp/SOURCE.md`. Build verifies the DLL hash. No interpreter package is fetched at application startup.

Compiled application packages include that license as `LICENSE-MoonSharp.txt` next to the executable.

## Parser fixtures

`development/dragon-library.html` and `development/wyvern-library.html` are small saved public website responses used by the existing loot catalog parser regression tests. They are test fixtures and are not shipped with the application or presented as original project artwork. Their original page links/attribution remain in the HTML. No live website access is necessary for these tests.

## Application artwork

The new project's small section icons are drawn by its own `SectionIcons` code. The sprites embedded in the old companion build, screenshots, game executable, game resources and experimental third-party projects are not included.
