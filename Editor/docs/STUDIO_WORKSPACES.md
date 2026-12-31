# JUS Studio workspaces — preliminary layouts (2026-11-05)

One application, one shell, separate workspaces (docs `01_CLAUDE_KICKOFF_PROMPT.md`,
`04_STUDIO_ARCHITECTURE.md`). Every workspace uses the same engine-editor layout as
the Move Lab (Unity Animation/Sprite Editor + Inspector, Godot AnimationPlayer/Scene
dock/SpriteFrames, Unreal Paper2D):

```
┌ toolbar: workspace tabs · undo/redo · Apply · Save · packages · unapplied/unsaved note ┐
├ browser ──────┬ viewport (zoom ¼×–12×, pan) ─────────┬ layers dock (where useful) ──────┤
│ this          │  header: tools · toggles · Frame     │ inspector (named settings with   │
│ workspace's   │                                      │ their own controls)              │
│ assets,       ├──────────────────────────────────────┴──────────────────────────────────┤
│ filter        │ bottom dock: tabs (timeline / frames / tiles / files / problems) + tools│
└───────────────┴──────────────────────────────────────────────────────────────────────────┘
```

Shared pieces (`app/`): `theme.py` (colours, tool toggles, `Flow`: toolbars that wrap),
`widgets/viewport.py`, `widgets/inspector.py`, `widgets/number_form.py` (dialogs with named numbers),
`widgets/filmstrip.py`, `widgets/dopesheet.py`, `widgets/tabs.py` (bottom dock),
`widgets/layers.py` (eye-toggle layer list), `workspaces/base.py` (`SuiteWorkspace`: the
layout, browser swap, undo snapshot hooks, Apply). Undo/redo goes through the shell's
`History` keyed per document; Apply writes into the in-memory archive tree; Save
rebuilds archives as before.

**Wording (2026-12-30).** The window uses plain words only: no addresses, no names of
file formats or stored fields, no hexadecimal numbers and no hex dumps.

* The words live in `app/ui_copy.py` and the `app/*_copy.py` modules (events, hits,
  projectiles, moves, lists, upgrades, abilities, missions, stages, tutorials, screens), names of
  animations, images, stages and Koma in `app/names.py`.
* Reasons in error boxes come from `app/problems.py`. A message of `jus_formats` or
  `jus_package` is never shown as it is.
* Where a fact comes from stays in the code: `Inspector.evidence(label, grade, note)`
  draws nothing and fills `Inspector.references`, which the tests read. Grades:
  **Direct** (traced, or byte-exact on every file), **Cross-checked**, **Inferred**,
  **Limited** and **Unknown**.
* A value that is not understood is not offered for editing. It is kept unchanged.
* `tests/test_plain_wording.py` scans the source; `tests/gui_plain_wording_smoke.py`
  opens the workspaces and reads every visible text.

**Values taken over from the port (2026-12-30).** The port knows more fields than the
Editor used to name. These are named settings now; the address of the reading function
is in the module that words them. `tests/test_port_values.py` and
`tests/gui_port_values_smoke.py` cover them.

| Where | Settings | Source |
|---|---|---|
| Projectiles | options per behaviour (gravity, start on the floor, shadow…), animation after a hit, the projectile that follows after the end, a hit, a guard or a landing | `app/shot_copy.py` |
| Hits | picture and sound word with size and colour, extra guard time, options | `app/hit_copy.py`, `jus_formats/chrbin.py` |
| Missions | items, teams, deck of the player, the number and item of the rule; per computer player deck, personality, team and what it does not use | `app/mission_copy.py`, `BattleDefinition` in `jus_formats/progression.py` (0x0207538C, ov11 0x0217329C) |
| Stage items | what each chance drops, items inside each of the three boxes | `app/stage_copy.py` (0x0216646C, 0x02165944) |
| Koma upgrades | all kinds, not only Koma, and what is needed before | `app/upgrade_copy.py`, `jus_formats/jpower.py` (0x0216458C, 0x021646F4) |
| Archive lists | upgrades, secrets (battles and Koma can be changed), message windows (width can be changed), ends of pages in the staff roll | `app/table_copy.py` |
| Archive, deck profiles | name, comment, profile title, place, battles, wins of a rival | `jus_formats/deckcompanion.py` |

Still unknown, in the port too: the condition of “Jump when hit”, animation numbers 9, 17,
25, 26 and most from 56 up, hit option bits 0x10, 0x100, 0x20000 and 0x800000, computer
player switches 9, 15 and 16, and the last 8 bytes of a stage file.

## Move Lab — Animation, Sprite (Ctrl+1 / Ctrl+2)

Existing workspaces. New in this round: **spawned effects** in the Animation viewport
and timeline (`jus_package/spawns.py`): every keyed GenerateID (exact-tick spawn,
distinct per key and occurrence), character and common `efc/` effects, one level of
nested spawns in the timeline and full nesting in the viewport, a front/behind layer
choice (among themselves effects are drawn in the game's order and opacity; see
`jus_package/draworder.py`), origin markers, an Inspector, and
double-click to open the effect's own move.

Next: Authored vs Visual Playback modes (scenario-selectable branches), loop-aware
projection.

## Koma (Ctrl+4) — `app/workspaces/koma.py`

| Area | Content |
|---|---|
| Browser | `koma/koma.aar`, grouped by series prefix, panel counts |
| Viewport | Card mode: panels on the card's 5×4 shape grid (5 columns × 4 rows, the deck board width) (repeated/missing labels in red); Strip mode: art order; Select/Pencil/Picker, pixel grid ≥6× |
| Inspector | name, number and kind of the Koma; same-size shape picker; moves or ability; upgrades with what they unlock, their costs and what is needed before; colours (colour picker) |
| Tools menu | edit/create/remove shapes of the same size; panel and Koma PNG export, panel PNG import. Problems are listed in the Inspector |

Codecs: `jus_formats/koma.py` (art, 898/898 byte-exact), `jus_formats/kshape.py` (shapes +
cards, byte-exact), `jus_package/komacards.py` (card ↔ art, Inferred). Apply writes art into `koma.aar` and stages `bin/kshape.bin` and/or `bin/koma.bin`; Save writes
all changed files. New dictionary counts have valid offsets but unverified runtime limits.
Next: a graph of the upgrades and new-card runtime constraints. Mission rewards are editable in the Level workspace; deck placement is explicitly out of scope.

## Level (Ctrl+5) — `app/workspaces/level.py` + `missions.py` + `mapobjects.py`

The Level Workspace now mirrors the original J-Galaxy map navigation. The
left-hand tree is **space node → galaxy cluster → world/planet → mission**,
using the three explicit child-ID arrays in `jgalaxy.bin` rather than inferring
relationships from display names. The four graph section sizes are 0x3C,
0x48, 0x40 and 0x88 bytes respectively. Their runtime traversal is traced in
ARM9 overlay 00 at 0x02153CFC. Unlinked records appear in a diagnostic branch
rather than being silently hidden. A filter searches the whole hierarchy.

| Area | Content |
|---|---|
| Left browser | Space nodes (J-Space etc.) > galaxy clusters (Demoniac etc.) > planets > missions. Shows the original titles. |
| Viewport | Mission's assigned stage, background layers, tile Select/Paint/Picker tools, collision and spawn projections. |
| Right inspector | **Mission**: name, world, type, stage, rule and its number, fighters, time, items, teams, deck of the player, the computer players, goals and rewards, all as named lists or numbers; duplicate/delete. **Stage**: stage, layer and tile, and the camera of the stage selection. |
| Bottom dock | **Layers**, **Objects** (item spawners, items, switches and hazards with timers, collision shapes, moving platforms with paths, conveyors), **Tiles**, **Tutorials**, **Problems**. |
| Persistence | In-memory edit → Undo/Redo → Apply (reparse, validate name/reference integrity, stage codecs) → Save archive. Structural cloning modifies known binary counts and offsets but remains emulator-unverified. |

**Encoding safety:** all graph and mission/battle names are displayed as strict
CP932 (Windows Shift-JIS) with exact re-encoding; noncanonical or malformed
names are left untouched. Explicit title edits must
round-trip in CP932 and fit the existing 0x70-byte name field. The Apply path
checks changed title fields without requiring malformed originals to be
rewritten. `tools/verify_cp932_names.py --data <extracted data root>` produces
a per-title comparison of CP932 and strict `shift_jis` against exact name
bytes. **The full original-data audit must be run with the actual game data;
no original name corpus was mounted for this patch**. The two codecs are not
interchangeable for CP932 extensions.

**Scope / known gaps:** map tree items use text/glyph labels; exact in-game
space/galaxy/world sprites cannot be bound until the corresponding asset atlas
and ID-to-sprite mapping are located in the game data. Stage object cloning
is not proven safe for savegame or runtime references. Battle rules carry the
game's own names and texts. Triggers are labeled from currently understood gimmick
classes; fields that are not understood are kept and not shown. Test with a fresh
save in melonDS.

## Screen (Ctrl+6) — `app/workspaces/screen.py`

Three modes: **Menus** (default; internally `Scenes`), **Backgrounds** (`Screens`) and
**Sprites** (`Elements`; sprite frames and tile panels). The header shows only the boxes
that have an effect: Version, Series and Frame.

| Area | Content |
|---|---|
| Browser | Menus: the 46 screens by name with the screens they open; Backgrounds and Sprites: the archives |
| Viewport | Two 256×192 DS screens with the traced sprites; in Sprites mode only the chosen sprite or panel |
| Layers | backgrounds and traced sprites; nothing is placed by guess |
| Inspector | what is selected, its screen, position and picture; PNG export/import per background; click a tile of a panel to change it |
| Bottom | **Files** (list; Export… / Replace… whole files, checked before they are used), **Frames**, **Problems** |

**View → Demo scenes…** lists what appears in the opening and the other demo scenes, by
name and time (`app/inspectors/mdf.py`).

`jus_package/screen_metadata.json` embeds read-only metadata extracted from the original ARM9 scene table and overlays. TopMenu (8 widgets) and J-Arena (4 widgets) currently have verified per-widget origins and move IDs. Their actual sprites and initial ALMT frames are loaded from original nested AARs at runtime. Double-clicking a composed sprite (or choosing **Edit selected sprite**) opens the corresponding frame in the existing source-aware Sprite workspace; Apply Sprite/Save persist the **resource edit**, while layout metadata stays immutable. See `SCREEN_SCENE_COMPOSITION_20261107.md`.

**Hardware routing traced 2026-11-08:** ARM9 `FUN_02043264` writes the display-swap bit in `POWCNT1` (0x04000304). Main graphics engine A is on Bottom when bit15=0, on Top when bit15=1. TopMenu and J-Arena's 12 mapped sprite widgets render with the main-engine context and are **verified Bottom**. Ten scene-entry swap configurations are metadata-backed; RuleSelect dynamically swaps later. The Scenes inspector shows confirmed engine/LCD mappings. See `D:\Library\Development\JUS\reverse_engineering\docs\SCREEN_DISPLAY_ROUTING_TRACE_20261108.md`.

**Native 46-ID renderer coverage (2026-11-08, supersedes the earlier 18-ID BG-count paragraph below):** The complete original ARM9 scene table has **46/46 classified native IDs** in jus_package/screen_native_registry.json. **28 IDs** now have at least one source-verified ALTM/DIG background binding; the remaining **18** are native movie, battle/stage, 3D, runtime sprite/result, or indirect callback renderers without verified static BG composition. All six original JQuiz, Communication, JGalaxy and JArena ROM callback families are indexed. Scenes9/10/33 use real KomaList/KomaState backgrounds, 17/19 conditional JGalaxy ClearList variants, 20 Ending variants, 22/28 J-Arena maps, 37/42 conditional Communication maps. No characters are rendered: these belong to the player saved decks. All original assets remain editable; native hardware positions/routing stay hard-coded; unresolved visuals are not invented. Original ROM source citations, exact per-ID status and tests are in reverse_engineering/docs/SCREEN_ALL_46_NATIVE_RENDERERS_TRACE_20261108.md.

**Indirect callback/render trace (2026-11-08):** Scene backgrounds are now source-backed for **18/46** IDs (00,02,03,04,05,06,07,08,15,18,21,29,30,32,34,36,38,40), from the original scene dispatch table, overlay ROM function-pointer words and loader functions. Scene0 Copyright loads original loose BGs without an invented archive; JQuiz18/40 uses verified post-dispatch callback states; Scene29 CommonInfo binds editable InfoDeck record 0x44; Communication36/38 preserves source-hidden BG2 instances. All 46 scene code paths, 35 original JQuiz/Commu selector table entries, CharaData action ID offsets and per-scene GPU-site evidence can be inspected in the Screen inspector and ARM9 Code References dock. Unknown scene BGs are neither displayed nor rasterized in Scenes mode. GPU blend/scroll phase and 28 scene compositions are still unresolved, not emulated. Complete source and ROM references: SCREEN_INDIRECT_RENDER_CALLBACK_TRACE_20261108.md in reverse_engineering/docs.

**Earlier source authority & editability (2026-11-08; superseded counts):** Original ARM9 code, not melonDS or filename heuristics, determines engine layout and initial BGxCNT priorities. 12 scene IDs (02,03,04,05,06,07,08,15,21,30,32,34) now have source-backed backgrounds, including DeckCheck, Input modes, VsCall and JPower. All 46 scenes have per-resource code references and function line citations; referenced resources are not automatically classified as on-screen. Source pixel, tile, animation, palette, font and binary data and all 146 InfoDeck records are editable via Edit source data / Edit InfoDeck text, with staged save and validation. Hard-coded positions, BG slots, LCD routing, priority, callbacks, scene transitions and collision remain read-only. See SCREEN_CODE_AUTHORITY_EDITING_TRACE_20261108.md in the RE docs.

**Scene variants and original explanation text (2026-11-08):** Scenes mode now reconstructs **source-backed BG instances and both physical LCDs** for scenes 02 Title, 03 TopMenu, 04 DeckSelect, 06 StageSelect, 07 RuleSelect, 21 J-Arena, 32 Database, and 34 Options. The top-screen CommonInfo backgrounds and optional per-series manga image are explicit sources, not duplicated/guessed thumbnails. Variant dropdowns separate solo/communication, runtime LCD swaps, character/series pictures, and Database subviews. Original NCCL `.ncl` palette banks decode correctly; the still preview can apply matching engine palette banks. **Original three-line explanation text** is linked to selectable TopMenu/J-Arena widgets and RuleSelect/Options mode records, and edits are staged safely in all 42 byte-identical `bin/info/*.bin` entries inside `bin/InfoDeck.aar`. Scroll/space animation remains frozen but is labeled in the Layers dock and inspector. Hard-coded layout cannot be edited. See `D:\Library\Development\JUS\reverse_engineering\docs\SCREEN_NCL_TEXT_VARIANT_TRACE_20261108.md`.

**AFT font rasterization traced 2026-11-08:** `jus_formats/aft.py` now extracts the original game glyph pixels from all four ALFT/AFT fonts (`jskfont`, `js8font`, `jskfont_q`, `DSFont`). The Screen workspace renders explanation text with original 6×14 `jskfont.aft` bitmap pixels, CP932 source string mapping, and the real intentionally blank `|` glyph, at code-backed 224×16 CommonInfo line positions. No system-font substitution. Original runtime palette/tint, hardware BG compositing, and some conditional font-draw branches remain to confirm. See `D:\Library\Development\JUS\reverse_engineering\docs\AFT_FONT_RASTERIZATION_TRACE_20261108.md`.

**TopMenu source authority:** The original ARM9 overlay0 function arm9_ov00_02153cfc.c proves the eight icon coordinates at y50/102, eight separate captions y+20, and two right-side widgets. arm9_ov12_021bcf1c.c proves the source icon/speech objects. The original ARM9 priority writer arm9_main_02042d14.c sets sub BG3 priority0 (front), BG2 priority1, BG1 priority2; no emulator-based draw-order rule is used. The first source-authoritative variant is the original constructor mode0; the JUS.ml2 screenshot and state are separately selectable secondary observations only (selected J-Quiz and dynamic character roster), not native geometry authority. Original character DSTX/ALMT and texture sources are editable, while their unknown live poses and Y remain unplaced. See TOPMENU_WYSIWYG_ELEMENT_TRACE_20261108.md and SCREEN_CODE_AUTHORITY_EDITING_TRACE_20261108.md in RE docs.

**Not fully reconstructed:** original active ALMT poses and Y of the two dynamic TopMenu characters, frame-by-frame galaxy effects, 28 other scenes' native BG composition, most scenes' widget placements, hardware font palette tint, runtime BG-priority callbacks/blend and scroll timing. `Screens` mode retains the existing unsaved background preview controls. Unverified widgets and screenshots are not fabricated. ALMT time-driven UI animation and DSTX 0x05/0x06 auxiliary placement still await tracing. See `NESTED_AAR_SCREEN_AUDIT_20261105.md`.

## Not done / open

* The References workspace was dropped (2026-11-05): where-used browsing is not an edit.
  `jus_package/registry.py` stays as a library (tests, save checks) for future
  dependency-driven invalidation.
* Level `.cam` holds the camera of the stage selection (traced with the port: ov12
  `021C4D40`/`021C4D68`, speeds at `021D0218`): speed, limits and points are editable with
  undo/redo and Apply. Unclassified `.mob`/`.bin` fields are kept and not shown; known spawner, physics, collider and gimmick fields have bounded editing.
  Screen native BG instances are source-backed where the ARM9 trace proves routing;
  untraced scenes stay hidden rather than acquiring fabricated layer placements.
* Emulator verification of ALTM rendering, effect draw order and pursuer motion.

### DSTX 0x05/0x06 diagnostic (2026-11-05)

The Screen workspace reads original four-byte tile-panel descriptors and complete u8/u16
panel-local maps, with bounded editing of individual source tilemap cells, undo/redo,
and Apply staging. See `docs/EFFECT_AND_FORMATS_TRACE_20261105.md` and the 2026-11-10
reconciliation below. Engine-defined screen placement remains untraced/read-only;
local tilemap editing does not claim to position widgets on either physical LCD.


## Tutorial script editing and normal-path mission links (2026-11-07)

Before other Level P0 tasks, the Level workspace now has a **Tutorial scripts**
bottom tab (**Tutorials**) for all seven original script files: battle/tutorial0..5.bin
and deckmake/tutorial.bin. Every step has a name and its own controls; steps can be
added and removed, and texts can be edited.
No automatic skip/bypass buttons exist. The native opcode 13 terminal cleanup
is retained, and original files remain unchanged until Level Apply / Save.

A J-Galaxy **battle** definition with rule 3 selects tutorial battle mode
0x0C on the normal scene path. Definition +0x70 chooses an existing script
slot 0–5. The right Mission Inspector shows this selector and lets it be
changed for rule-3 battle definitions (including clones); shared definition
warnings still apply. Original seven tutorial definitions: battle IDs
0,1,2,3,72,73,74, selecting slots 0,1,2,0,3,4,5. J-Galaxy contains 18
node references, including travel/warp nodes sharing definition 0: reference
alone does not prove the tutorial fight actually runs. None of the 56 original
mission.bin definitions use tutorial rule3. Other scene launch modes may
override normal battle type.

Additional *new* tutorial script slots are **not supported by mission data
alone**: original overlay6 uses six hardcoded pointer entries at 0x02171C20.
An extra .bin file or a new mission definition does not extend that table.
Deckmaking's one tutorial script is loaded via a separate overlay5 path.

New Editor tests/test_tutorial_workspace.py; full regression suite passed
327 tests, 1 skipped. No original Data, ROM, or Ghidra source was modified.

## 2026-11-10 — D-pad movement and defender reactions (Roster categories)

**Scope:** Separate native D-pad-only movement/stance ALMTs and defender
reactions from the old `Other / scripted animations` Roster branch.
Battle AI, Koma activation hotkeys, original game data, ROM and
reverse-engineered exports are **out of scope and unmodified**.

**D-pad/stance (four resources per original battle form):**

| ALMT offset | Editor label | Native source path |
| --- | --- | --- |
| `0x00` | Neutral / idle | ov06 `0215D2E4 → 02157450(0)` |
| `0x01` | Horizontal movement | ov06 `0215D6F8 → 0215D760 → 02157450(1)`; actor +0x6C &0x0C |
| `0x02` | Directional dash / faster movement | ov06 `0215DA84 → 0215D860 → 0215D91C → 02157450(2)`; facing-direction input + state thresholds |
| `0x03` | Down / guard | ov06 `0215E9A0 → 0215EAEC → 02157450(3)`; actor +0x6C &0x02 |

Neutral is default/no-input. Horizontal and faster movement can be
engine-driven in addition to D-pad controls. Faster movement is
conditional on existing runtime state; no unverified double-tap timing
or precise physical-key adapter is asserted. The jump/airborne ALMTs
`0x04–0x06` require jump-state predicates (including actor bit0x10
in `0215DB50`) and intentionally remain in Other/Scripted. This does
not falsely promote A-button actions to D-pad-only moves.

**Reaction branch:**

- The 16 original defender state pairs at ov06 ROM `0x021713E8` and
  handlers at `0x021721A0`, dispatched by `0215AF34`, define
  the main reaction-resource set. Code-backed meanings are presented
  with generic roles, not unverified human-readable hit-type names.
- Reaction-state 6 has an explicit callback override:
  `0215BA40 → 02157450(0x13)`; the ordinary table's 0x10/0x12 pair
  does not capture this alternate target.
- Impact/recovery offsets `0x07` and `0x08` come from
  `0215D2E4` via actor+0x1E6, as well as `0215BF70` and
  `0215BD50`. **0x08 has additional movement/landing paths** and is
  therefore marked dual-purpose, not exclusively a hit reaction.
- Terminal grabbed-victim poses `0x33–0x36` belong to the Reaction
  branch (reaction table states 9–12), preserving original IDs.

**Original corpus validation:** 74 battle forms, 2,220 original
unmapped resource entries, partitioned into 296 Movement, 1,110
Reaction, and 814 Other/Scripted. A source-corpus regression compares
all original ALMT move IDs minus the Koma-mapped normal/special moves
against the three groups and checks for duplicates; no resources are
discarded or generated.

**Implementation:** `jus_formats/animroles.py` contains source-backed
roles and exact ROM-pair-derived reaction offsets.
`app/workspaces/roster.py` displays three separately lazy-loaded
branches, retains original ALMT member navigation and expands the
correct nested group during selection. `app/inspectors/move.py`
surfaces the native movement/reaction paths, dual-purpose notes and
non-button reaction handling. The original ALMT binary and serialization
logic are unchanged. `tests/test_unified_roster.py` and
`tests/gui_battleinput_source_trace_smoke.py` cover source completeness,
group navigation and real inspector rendering. No speculative thumbnails.

## 2026-11-10 — Physical-key to battle-action trace continuation

The original ARM7 037FEC3C and ARM9 main 0203A610 prove the 12-key
KEYINPUT/EXTKEYIN-to-HwPad mapping; ov06 proves actor+0x6C action
predicates, jump/guard state transitions and two Koma hotkey slots.
The two input masks **are not identical** (hardware Select → HwPad
0x4000, but actor 0x1000 selects Ultimate; actor 0x4000 is hotkey 1).
The intervening conversion remains untraced. Editor move inspection
now marks original-code evidence separately from guide-derived physical
button labels and displays five source-backed internal movement states.
See [BATTLE_INPUT_PHYSICAL_KEYS_TRACE_20261110.md](BATTLE_INPUT_PHYSICAL_KEYS_TRACE_20261110.md).

## 2026-11-10 — Level/Screen authoring and battle data cross-references

**Scope:** P1 GUI callback teardown and P2 native-data Level/Screen authoring.
Battle AI and Character Forge are excluded. Original game data and Ghidra
exports are read-only: edits stage through DataRoot and require Apply/Save.

### P1 — GUI callback lifecycle

`EditorApp.after` and `after_idle` now track Tk root-owned pending jobs,
unregister jobs on execution and cancel the remaining jobs before root
destruction. Deferred `SuiteWorkspace.init_sashes` timers and tooltips use
the root-owned callback lifecycle; Tooltip also cancels on widget destruction.
A four-cycle real GUI smoke test opened/switches through six workspaces
and closes without pending Tcl jobs or orphaned callback errors. No
alteration to the game's runtime. Test script:
`D:\Library\Development\JUS\.test_tmp\gui_teardown_regression.py`.

### P2 — Editing original Level and Screen source assets

Level's stage-camera inspector now edits original signed-16 header pairs
(+0x00/+0x04/+0x08) and source vertices (+0x10 onwards) using
`StageCamera.replace_vertex` and `replace_header_pair`. Bounds and
original file shape are validated before staging; Level history supports
undo/redo and Apply stages the existing .cam member. All 36 original .cam
records are byte-exact in the unedited parser. Camera mode, scroll, clamp,
and runtime projection are still code-owned or untraced. The preview is
NOT presented as a hardware-verifiable camera simulation.

Screen Elements' DSTX type 0x05/0x06 now edits individual source
panel-local tilemap cells with validated (panel,x,y,u8/u16 entry),
undo/redo and Screen Apply. The correct original auxiliary map offset is
`8+4*(panel_count+1)+panel_map.offset`, followed by row-major entries
of native entry width. `LayoutTable.replace_cell` patches only the
selected 1- or 2-byte cell. This is not engine widget placement: the
native screen X/Y, runtime affine transforms and active display branch
remain untraced. All 50 original map layouts continue byte-exact
unmodified; dedicated GUI smokes exercise edit/undo/redo/Apply.

### Move input, internal action IDs and combat record provenance

Original ov06 `0215A720` (ground), `0215A8C0` (air), `0215A8F8`
(crouch) and `02159EF8` prove the active button selector table at
`021712B8`. Previously verified B/Y, direction+B/Y and X special
actions remain mapped as before. No additional *physical-button*
assignments were proven among unlabelled offsets in this pass: do not
promote automatic movement/reaction states into input combinations.
Select/bit 0x1000's physical identity remains provisional.

New `battleinput.ENGINE_LITERAL_MOVE_DISPATCH` records exactly
**20 original ALMT offsets**, referenced from **41 direct literal
caller/function pairs** of ov06 `FUN_02157450`. It deliberately does not
assign button names to those runtime internal calls or pretend to include
indirect dispatch. The Move inspector records native call-site addresses
(`Inspector.references`, not shown), alongside existing 16-row defender reaction selectors
(ov06 `021713E8`/`021721A0`), differentiating engine-driven animations
from interactive attacks. The inspector also distinguishes grabbed-victim
poses from attack combos.

For selected battle ALMT moves, `movecombat.collisions_for_move`
resolves original `CollisionTypeN` track values through main
`0207D440`: 1..255 are ROM built-ins at the native table, 0x100+
indexes the character's `chr/ChrBin.aar|chr/col/<form>.bin` row at
(work-0x100). The Inspector shows them by name (`hit_copy.py`):

- signed byte +0x05 = contact magnitude; main `02080F14` scales this
  by 0x100 and performs further conditional runtime calculations
- signed byte +0x03 = status-channel selector (sign retained; 0 disables)
- signed byte +0x07 = contact accumulator delta
- signed bytes +0x0C/+0x0D = knockback coefficients
- +0x01 = native defender reaction route; +0x02 impact flash priority
- signed bytes +0x0E/+0x0F = effect routing (ov06 `02153CE8`)

These fields are **not final HP damage**, and numeric statuses are not
silently renamed poison/burn/etc. The Move inspector stages
a change of a hit with full-row validation. The original
`ColRecord.replace_contact_values` preserves all other bytes (note
+0x05/+0x07 overlap the independently interpreted +0x04 signed32
AI scoring lane). The edits are staged in the existing ChrBin archive
and require Save to persist.

### Koma evolution / unlock families

Original `bin/jpower.bin` is 311 records of size 0x130; each root record
contains five groups of three 0x14-byte purchase cells (ov05
`02165398` and `021653AC`). Native `021646F4` proves cell kind=1
unlocks Koma id u16 at +0x04. The other kinds unlock something else: 2 a
branch in the upgrades of another Koma, 3 a planet, 4 a stage, 5 a helper, 6 a deck,
7 harder J-Quiz questions, 8 a demo scene, 9 music, 10 a page of the series
encyclopedia, 11 the hidden goals of a galaxy (messages 0 and 2..11 of commwin.bin). Source kind-1 links form
**311 unique roots and 565 distinct Koma targets** (876 referenced
cards of the 890 original Koma entries). All 565 source-target pairs
remain within their source series; roots and targets do not overlap.
Each cell includes **six u16 J-Power resource costs at +0x08**,
tested by ov05 `02164458`.

The Koma inspector shows every upgrade of the family, the costs, what is needed
before and navigation to root/target cards. Edit six costs stages only their
12 source bytes through the Koma history; Apply stages
`bin/jpower.bin`. Original IDs and family link structure are
validated prior to writing. Prerequisites (`0216458C`): the first column is
open; a cell of another column needs the cell of the column before it, in the row
moved by `0x0216D738[+0]` (0, +1, 0, −1). A cell with +1 ≠ 0 also needs the kind-2
cell with that number at +4. Kind 2 needs the Koma whose branch it opens, kind 7 one
finished J-Quiz, kind 8 the demo scene seen, kind 9 the music heard.

**Validation:** 36/36 CAM source files, 50/50 DSTX tile-panel layouts,
311/311 J-Power root records and 565/565 Koma target references
valid. Synthetic GUI Level/Screen authoring tests and native-source
Koma edit/undo/redo/Apply smokes pass. See:
`tests/gui_level_smoke.py`,
`tests/gui_screen_layout_smoke.py`,
`tests/test_stage_camera_structural.py`,
`tests/test_dstx_layout_0506.py`,
`tests/test_koma_cards.py`, and
`tests/test_chrbin_native_semantics.py`.

**Open:** final HP damage formula and status durations, full button
labels for movement/automatic states, ROM builtin collision record
editing, hardware scene
placements and original camera transform callback tracing. These are
explicitly not labelled complete.
