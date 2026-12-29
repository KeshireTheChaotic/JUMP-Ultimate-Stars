# Native port

The Windows host now uses external game data by default. Point it at the extracted
filesystem root containing `copyright/`, `title/`, `opening/`, `topmenu/`, etc.
Keep `.aar` archives intact, including their nested members. No game assets are shipped.

From this directory:

```powershell
dotnet run --project src/Jus.Host -- --data "D:\Library\Development\JUS\data"
```

Data selection order is `--data <directory>`, then `Data` beside `JUS.exe` if
that directory exists, then `JUS_DATA_ROOT`. Use `--data` to override bundled data.
Explicit relative paths resolve against the working directory.
Missing directories/files are errors; there is no automatic ROM fallback.
`--rom <file>` explicitly selects the ROM provider, ignoring `JUS_DATA_ROOT`.
Combining `--rom` and `--data` is an error. `JUS_ROM` and ancestor ROM discovery
are no longer used by the game host. The separate ROM tooling retains its discovery.

To extract your own ROM to a **new** directory (the extractor overwrites existing files):

```powershell
dotnet run --project src/Jus.Port -- extract "D:\JUS-Data" "D:\MyGames\JUS.nds"
```

This also copies the `.sav` beside the ROM (the ROM's name, or `JUS.sav`) to
where the port keeps its save: `%LOCALAPPDATA%\JUS\JUS.sav`, or `Save` from
`jus.json`. A save the port already has is kept; `--replace-save` uses the ROM's
instead and keeps the old one as `JUS.sav.bak-<time>`. `--no-save` leaves saves
alone, `--save-to <file>` copies elsewhere. The ROM's save is never changed.

Saves and logs default to `%LOCALAPPDATA%\JUS`. Use `--save <path>` to select a
different save file. Use `--save-seed <JUS.sav>` to
seed a first run from an existing save. An existing local save takes precedence;
the seed is never written. External mode does not search for a ROM or save.
Explicit ROM mode retains the adjacent `JUS.sav` seed when no seed is specified.
Startup data-source errors are recorded in `jus.log` and return exit code 2.

## Host settings and release build

`%LOCALAPPDATA%\JUS\jus.json` is created on the first interactive run. It holds
`Renderer` (vulkan, d3d12, gdi), `Draw` (gpu, cpu), `Scale` (initial window size, 1–8 × 256x384),
`Fullscreen`, `Mute`, `PlayerName`, and the paths `Data`, `Rom`, `Save` and `SaveSeed` (null =
the defaults above; environment variables are expanded). Command-line options
(`--renderer`, `--draw`, `--scale N`, `--fullscreen` / `--windowed`, `--mute`, `--data`,
`--rom`, `--save`, `--save-seed`, `--player-name`) override it. Scripted `--frames` runs ignore the
file. Key bindings stay in `controls.json` (F1).

`Draw` says who draws the game: the graphics card (`gpu`, the default) or the processor (`cpu`). The pictures are the
same. With `gpu` the app compares a few test pictures when it starts and uses the processor by itself when the card
cannot do it; `jus.log` then says why. The `gdi` renderer always draws on the processor.

`PlayerName` is your name in the game, up to 10 characters. A DS takes it from its own settings, so there is no screen for
it in the game. It replaces the name in the save at every start, and other players see it when you play together. With
`null`, or without the entry, the name in the save stays; a new game then has no name. Example: `"PlayerName": "Luffy",`

## Playing together

Battles between machines use rollback netcode. Only copies of this port can play with each other; a DS cannot join.

- **Local wireless** is the local network. Hosts use UDP ports 23720-23727 (allow `JUS.exe` in the firewall when Windows
  asks). Two copies on one computer find each other too; give the second one its own save with `--save <file>`.
- **Wi-Fi** uses WiiLink WFC (<https://wfc.wiilink.ca>) in place of Nintendo's closed service. `WifiServer` in `jus.json`
  or `--wifi-server` selects another one: `dns:1.2.3.4` is a DNS server that answers the game's host names, anything else
  is one address for everything (for example a `wfc-server` of your own). This has only been tested against the test
  server in `tests/Jus.Net.Tests`, not against the live service.
- If the host leaves, the whole group ends. Voice chat and sending the game to a DS (download play) are not supported.
- The connection settings in the communication menu only restart into that menu: Windows handles the network.

F11 or Alt+Enter toggles borderless fullscreen on the window's monitor (no
display-mode change; the flip-model swap chains get independent flip there).

In an interactive run, missing game data or an unexpected error opens an error
dialog (the details stay in `jus.log`) instead of exiting silently.

Release build (self-contained single `JUS.exe`, no .NET install needed, no game
data included):

```powershell
dotnet publish src/Jus.Host -p:PublishProfile=Release-win-x64
```

The output is `artifacts/publish/JUS-win-x64`. Put an extracted `Data` folder
beside `JUS.exe`, or set `Data` in `jus.json`.

This first implementation replaces the file source, not the asset formats or
game logic. ALAR/DSCP decoding and resource IDs are unchanged. Changes to external
archives take effect when they are loaded again; restart the host for a clean reload.
There is no loose-member override, live reload, pack manifest, or Editor launch integration yet.

Validation:

```powershell
dotnet test Jus.slnx -m:1
```

Synthetic source-selection and path tests need no assets. Existing integration
tests and the extraction/parity test use your local `JUS.nds` (ancestor lookup or
`JUS_ROOT`); some existing save tests also need `JUS.sav`. The parity test extracts
to a temporary directory and compares every named file and Copyright rendering.

## Host controls

Press F1 anywhere during normal play to open the host-only controls overlay.
The translated game frame loop pauses while it is open (not while you are in a group with other players). Select a DS button in
the left (keyboard) or right (controller) column using the arrow keys, D-pad,
or mouse. Enter / physical controller A begins capture; click a binding to
capture directly. Release controller inputs before pressing the new control.
Esc cancels capture (or closes the panel); F1 closes; F2 restores defaults.
Changes save immediately to %LOCALAPPDATA%\JUS\controls.json, independently of
the cartridge save. Assigning a control already in use swaps the assignments.

Keyboard defaults remain arrows, X/Z/S/A for DS A/B/X/Y, Q/W for L/R,
Backspace for Select and Enter for Start. XInput defaults preserve Nintendo
face-button positions: Xbox B/A/Y/X for DS A/B/X/Y, D-pad or left stick for
directions, LB/RB for L/R, Back/View and Start/Menu for Select and Start.
Triggers, stick clicks and left-stick directions can also be bound. An
explicit stick-direction binding takes precedence over the D-pad alias.
The first connected XInput controller is used; reconnecting is automatic.
Native non-XInput devices require a compatible XInput mapping layer.
Mouse input remains the DS touchscreen. No virtual touch cursor is provided.
Scripted --frames runs accept only injected input, independent of live devices
and physical remappings.

The host translates only physical controls into the existing PadButtons word
(0x0203A610); battle input interpretation remains FUN_02161148.
