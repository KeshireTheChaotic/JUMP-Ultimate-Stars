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

### Resolution and pixel scaling

Press **F7** for Display. Use the arrows or D-pad to change rows and values, then
Enter or controller A to apply. Click the arrows and Apply with the mouse. Escape
or controller B cancels. The preview shows the dual-screen and deck-hidden layouts.
Changes from the panel last for the session. Use these settings in `jus.json` or
the corresponding launch options to choose startup defaults.

| Setting | Launch option | Behavior |
| --- | --- | --- |
| `"Resolution": "3840x2160"` | `--resolution 3840x2160` | Client area in physical pixels. Omit it to use `Scale`. A command-line `--scale` overrides a saved resolution. |
| `"Screens": "Auto"` | `--screens auto` | Side by side for windows wider than 4:3, stacked otherwise. Force `stacked` or `side-by-side` when preferred. |
| `"Upscaler": "Integer"` | `--upscaler integer` | Largest whole-number pixel blocks, centred. Use `fit` for fractional scaling. |
| `"WideBattle": true` | `--wide-battle` | Extend the shared battle camera with the deck hidden. Use `--original-aspect` for a centred 4:3 battle. |

Presets include 4:3, 16:9, 16:10, 21:9 and 32:9 windows. Common choices include
1280x720, 1920x1080, 2560x1440, 3840x2160, 3440x1440, 5120x2160 and 7680x2160.
Custom sizes from 256x192 to 8192x8192 are also accepted. F11 or Alt+Enter uses the
monitor's desktop resolution and restores the selected window size on exit.

At 3840x2160, integer mode displays each 256x192 screen at 7× side by side. With the
deck hidden, each native pixel becomes an 11×11 block. A zoomed 512x384 battle uses
5×5 blocks. The upscaler preserves the source colors and keeps complete blocks, with
black borders for leftover space. The camera's own sampling happens before upscaling.
Windows too small for native pixels use fit mode. In wide shared battles, the scenery
continues past the stage walls, the HUD stays in the corners and the floor keeps its
original bounds. Classic, tutorial and network cameras keep their original field of view.

```powershell
.\JUS.exe --resolution 3840x2160 --upscaler integer --shared-camera --hide-deck
.\JUS.exe --resolution 3440x1440 --screens side-by-side
```

### Battle HUD

Open **F7 → Battle HUD** or use **Tab** inside Display. Apply with Enter or
controller A. Escape or B discards both pages' edits. These options start enabled
in interactive games. They work with the deck shown or hidden.

| Control | Startup setting in `jus.json` | Effect |
| --- | --- | --- |
| Outlines | `"PlayerOutlines": true` | One pixel around visible fighters. P1 is red, P2 blue, P3 yellow and P4 green. |
| Supports | `"SupportIndicators": true` | Show the local players' support koma and assigned DS buttons near their HP bars. |
| HP trail | `"DamageTrail": true` | A red segment holds recent damage for 24 battle frames after the latest hit, then shrinks. Healing, a switch or a knockout clears it. |
| HUD size | `"HudScale": 100` | Request 75–150% in 5% steps. Player panels and clock fit the visible width automatically. |
| Margin | `"HudMargin": 2` | Inset the HUD by 0–10 native pixels from the visible edges. |

Support badges use **green** for ready, **gold** for in play and **gray** for
unavailable. A **blue** bar tracks the next gauge level or a timed deck input
lockout. A support can stay active for a variable duration. Its badge stays gold
until it ends. Labels show the assigned shoulder combination first, then an
original shoulder seal, then the support's number in deck order. Decks with
more than four supports use compact labels without thumbnails.

Settings are local, including during network battles. Tutorials keep the original
display. Damage trails have no effect on HP or regeneration. To restore the
original widgets, disable all three toggles, set HUD size to 100% and margin to 0.
Scripted frame comparisons use the original presentation by default.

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

## Local play and controller layouts

In **J Arena → VS CPU**, set the opponent count on the rules screen. Tap **2P COM**, **3P COM**
or **4P COM** to switch that slot between a controller and the CPU. With a pad, move left from
the deck name to the tag and press **A**. The deck name still opens deck selection. **F5**
cycles presets that assign the first one to four slots to humans.

Connect controllers before starting. The game assigns pads in player-number order, skipping
CPU slots. With three pads and four players, use the keyboard for P1 and the pads for P2–P4.
With fewer devices, unoccupied human slots stay idle.
Unplugging a controller leaves the other players in their seats. P1 controls the menus and pause.

| Key | Effect | Startup option |
| --- | --- | --- |
| F1 | View the detected controller and change bindings | |
| F3 | Cycle auto, Xbox, Nintendo and PlayStation art for adapters | `--controller-layout auto` |
| F4 or unbound L3 | Hide or show the deck during battles. Menus, pause and tutorials retain both screens. | `--hide-deck` or `--show-deck` |
| F5 | Cycle local seats before a match | `--local-players 4` |
| F6 | Switch between the shared and classic cameras | `--shared-camera` or `--classic-camera` |
| F7 | Set resolution, screen layout, pixel scaling and wide battle view | `--resolution 3840x2160` |

The shared camera follows active fighters and zooms as they separate. Local multiplayer always
uses it. Network battles and tutorials retain the original camera. At wider zooms the host draws
the stage at 512 × 384, with Scale2x for enlarged artwork and filtered sampling for distant views.
The camera stays inside the arena where possible and follows fighters through broken walls.

In offline multiplayer, each fighter gets the original portrait, HP bar, gauge and a player
marker in the corner closest to their starting position. Corners stay assigned through knockouts.
The match clock appears once. The lower screen keeps the decks in player order, left to right.

Tap **Up** alone to jump in battle. The game receives a single jump press. Holding Up won't
repeat the jump. Up with another button or direction still performs directional commands.

Move a deck cursor with the right stick and tap with R3. P1 can also use numpad 4/6/8/2 and
5 with Num Lock on. Assigned game bindings take priority. Mouse and phone touches work on each
deck's own panel. F4 hides only the local presentation, so the phone keeps receiving the deck.

Hotkeys apply to the current session. The corresponding `jus.json` defaults are
`"LocalPlayers": 1`, `"HideDeck": false`, `"SharedCamera": true`, `"ControllerLayout": "auto"`
and `"BluetoothDeck": null`. For example, to play on a single screen with four local seats:

```powershell
dotnet run --project src/Jus.Host -- --data Data --local-players 4 --hide-deck --fullscreen
```

### Deck builder

Hold the left shoulder (DS L, default Q on the keyboard) to see the shortcut guide with the
current controller's button names. A tap of L by itself opens the normal filter tabs on release.
The table uses DS button names. Grid shortcuts require focus on a grid cell. When carrying
a piece, only the page shortcut is available. Complete modal prompts normally.

| With L | Koma list | Deck grid |
| --- | --- | --- |
| Up / Down | Help / finish | Top / bottom row |
| Left / Right | Filter / sort | First / last column |
| A / B | Last row / test battle | Seals / back to list |
| X / Y | Edit / first row | Help / next page |

### Koma shortcuts

1. Focus a cell in the deck grid and open the seal panel with **L + A**, a shoulder tap
   or the L·R tool. Leader, L and R still work as before.
2. Choose a blue **L + A/B/X/Y** seal on the top row or an orange **R + A/B/X/Y** seal
   on the bottom row. Use the D-pad and A, tap a seal, or press the combination directly.
   Hold either shoulder in the panel to see its controller bindings on the top screen.
3. Place the seal on a battle or support koma with A or touch. B cancels. Passive help
   komas have no touch action. Place the same seal on the same koma again to clear it.
   A new combination replaces that koma's previous combination. The original shoulder
   assignments stay independent.
4. Save the deck. Test battles use the current edits. Saved combinations live beside the
   save in `<save filename>.shortcuts.json`. Keep both files when moving saves.

In battle, hold the shoulder and press the face button to tap the marked koma once.
Normal gauge, cooldown and switch rules apply. If a shoulder has any combinations assigned,
its original solo action fires on release. The panel labels use DS buttons. For example,
with default bindings DS A is the right face button (Nintendo A, Xbox B or PlayStation Circle).

The port's menu, disabled and placed sprites are in `src/Jus.Game/Assets/KomaSeals.dtx` and
`KomaSeals.amt`. Rebuild both from the pixel artwork with `node tools/build-koma-seals.mjs`.
The new badges use the same deck object and positioning code as the L and R seals.

SDL3 identifies connected gamepads. The host reads the matching image from the embedded
`src/Jus.Host/controller-layouts.pack` archive for F1 and the shortcut guide. Run
`./tools/New-ControllerLayouts.ps1` on Windows to rebuild the archive. In-game DS artwork
keeps its original button labels.

### Bluetooth deck on Android

1. Use a Windows PC with classic Bluetooth and Android 8 or newer. Pair the devices in their
   system settings. The Windows host targets Windows 10 build 19041 or newer.
2. Build the companion with a JDK and Android SDK platform 36 and build tools 36.0.0 using
   `./companion/Build.ps1 -Sdk "$env:ANDROID_HOME"` from this directory. Install
   `artifacts/companion/JUS-Deck-debug.apk` on your phone or tablet.
3. Open **JUS Deck**, allow nearby device access and tap the paired PC. On Windows, start
   `JUS.exe --bluetooth-deck "Phone name" --hide-deck` with the phone's exact paired name.
   For subsequent launches you can set `BluetoothDeck` to that name in `jus.json`.
   Keep the app in front. Check the Windows log for connection status. If the link drops,
   tap the PC again. Use F4 to restore the local deck.

The opt-in RFCOMM link sends only the rendered lower screen, including menu screens, and
receives one pointer. Pair with a device you trust. The host ignores remote input while unfocused
or while F1 is open. No Wi-Fi server or port forwarding is needed. Scripted runs disable the link.

## Host controls

Press F1 anywhere during normal play to open the host-only controls overlay.
The translated game frame loop pauses while it is open (not while you are in a group with other players). Select a DS button in
the left (keyboard) or right (controller) column using the arrow keys, D-pad,
or mouse. Enter or the bottom face button begins capture. Click a binding to
capture directly. Release controller inputs before pressing the new control.
Esc cancels capture (or closes the panel); F1 closes; F2 restores defaults.
Changes save immediately to %LOCALAPPDATA%\JUS\controls.json, independently of
the cartridge save. Assigning a control already in use swaps the assignments.

Keyboard defaults remain arrows, X/Z/S/A for DS A/B/X/Y, Q/W for L/R,
Backspace for Select and Enter for Start. Controller defaults preserve Nintendo
face-button positions: Xbox B/A/Y/X for DS A/B/X/Y, D-pad or left stick for
directions, LB/RB for L/R, Back/View and Start/Menu for Select and Start.
Triggers, stick clicks and left-stick directions can also be bound. An
explicit stick-direction binding takes precedence over the D-pad alias.
The first connected controller operates the menus. XInput is the fallback if SDL3 cannot start.
The mouse continues to operate the visible touch screen.
Scripted --frames runs accept only injected input, independent of live devices
and physical remappings.

The host translates only physical controls into the existing PadButtons word
(0x0203A610); battle input interpretation remains FUN_02161148.
