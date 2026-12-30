# Battle AI data (overlay 11) and small bin tables — 2026-11-06

Static trace of the SHA-verified overlay 11 plus the shipped `chr/ChrBin.aar`. No
emulator capture. Parser: `jus_formats/battleai.py`; tests: `tests/test_battleai_bins.py`.

## Where the AI lives

Overlay 11 is the battle AI. Its source files are `BattleAI.cpp`, `BattleAI_Deck.cpp`,
`BattleAI_Move.cpp`, `BattleAI_State.cpp`, `BattleAI_JobAtkBrh.cpp` and
`BattleAI_JobAtkCmd.cpp`. `BattleAI_Create` (0x02172A60) loads `chr/ai/ai_param.bin`
and builds one AI object ('AOBJ') per player, each with a command node and a branch
node (`BattleAIObj_CreateCommandNode` / `BattleAIObj_CreateBranchNode`).

`Battle_Add` loads overlay 11 for battles with a CPU player (into slot 2, in place of ov10).

## chr/ai/&lt;id&gt;.bin — AIPM, AI attack profile (267 files)

`BattleAIDeck_Create` (0x02174330) opens `chr/ai/` + the character's roster name +
`.bin` for every deck card (battle table 0x020924B0, support 0x02092700), then reads
blocks with `FUN_02174F58(file, FUN_021733B4(selector))`.

| Bytes | Meaning | Evidence |
|---|---|---|
| +0 | `'AIPM'` | data |
| +4 | 00 01 FF FE in all files | data |
| +8 | 23 × s32 block offsets, −1 = none | `FUN_02174F58` |
| table 0x02181100 | selector n → index n−1 (0 → none) | overlay 11 bytes |

In battle the CPU tests at most the first four records of a block (`FUN_021751CC`);
65 shipped blocks have a fifth.

Index i is **input selector i+1** (`jus_formats.battleinput`). Indices 2–11 occur in
exactly the 74 battle-character files, and indices 12–21 in 55/51/41/16/11 files:
the characters with 4/5/6/7/8-koma specials. The other 193 files are support
characters, which use block 0 or 1.

**Block:** a 0x9C-byte header (+0x04 selector number, +0x0C u8 hit count), then
count × 0x20-byte hit records. One record slot stays reserved when the count is 0.

| Record field | Meaning | Evidence |
|---|---|---|
| +0..+7 s16 ×4 | attack box: centre x, y, half-width, half-height (facing right) | x + half-width gives the near/mid/far reach class (< 0x50 / < 0xA0) in BattleAIDeck_Create; matches the move's CollisionRect |
| +0x14 / +0x16 s16 | active ticks (first, last) | 0x02175AD0 tests the AI's frame counter +0xBE against them |
| +0x0C s32 | power: copy of the move's `chr/col` record +0x04 | data; the AI scores power × 2 + (+0x10) |
| +0x10 s32 | second score term | BattleAIDeck_Create |
| +0x18 / +0x19 u8 | copies of chr/col bytes 0 / 1 | data |
| +0x1A s8 | status; \|value\| indexes the 42-entry weight table 0x02181166 | BattleAIDeck_Create |
| +0x1B u8 | flag; with +0x18 < 4 → attack flag 0x80, else 0x100 | 0x02175AD0 |

**Cross-check (db_b_01, B neutral = selector 1, move 0x5C11E):**

| Source | Box | Active ticks | Power |
|---|---|---|---|
| AIPM record | (31, −26, 21, 14) | 9–12 | 8 |
| Move tracks / chr/col | CollisionRect1 [10, −40, 53, −11] | CollisionEnable1 on 9–12 | col record 0 +0x04 = 8 |

## chr/ai/move/&lt;stage&gt;/{f,n,s}_m.bin — AIMV, AI navigation graph (108 files)

`BattleAIMove_Create` (0x0217693C; path builder 0x02177060) reads the file as:

| Part | Content |
|---|---|
| +4 | 7 offsets to 7 movement rows of 0x28 bytes, one per link type (copied into the AI object) |
| +0x20 | node offsets |
| each 0x78-byte node | head s16 ×4 {1/2/4, 0, **collider index**, collider type}, then 7 lists (one per link type) of up to 16 reachable collider indices, ended by −1 |

A node is a collider a character can stand on (types 1, 2, 4, 5, 6, 10, 12:
`FUN_02083ACC`), in collider order. The file reserves one block per collider, so the
block count equals the collider count, but **node i is not collider i**: the head names
the collider, and the blocks after the last standable collider are zero and unused
(corrected 2026-12-30; the earlier overlay drew every link from the wrong platform).
All 108 files fit, with 19,435 links.

| Link type | What the CPU does (`0x02178250`) |
|---|---|
| 0 | walks across (0x02178BD0) |
| 1 | drops through a one-way platform (0x02178760) or walks off the edge |
| 2 | jumps (0x021788C8) |
| 3 / 4 | double jump, second press late / early |
| 5 / 6 | triple jump, extra presses late / early |

The letter f/n/s follows the character's walking speed (0x021811C8 → 0x02181858). A
second letter follows the jump height; only the `_m` files are shipped. Links to and
from moving platforms (collider type 12) are recomputed in battle every 16 frames.

## chr/ai/ai_param.bin

89 × 0x30-byte records, indexed with a per-character byte (+0x34). +0x2E is the CPU's
starting difficulty (`BattleAI::Bind` 0x02173024, at most 7); ov12 `JArena_ParamResult`
(0x021C56D0) also builds the scores of the fights it only simulates from it. s8 +0x2F is
the save flag a record needs before the after-battle rating (0x021793A8) may pick it
(−1 = none). The Editor does not read the other fields.

## Editor

Both overlays are off until their check box is set, and their data is read only then.
They show the stored data; nothing is simulated or edited.

* **Animation:** the **AI** check box in the viewport header (also under Show and View)
  draws the areas the CPU expects the attack to hit: dashed, solid with a label while
  active. The Inspector then gets an "AI attack areas" section.
* **Level:** the **AI** check box in the viewport header (also in Map objects) draws the
  CPU's routes between collider top centres. A bar appears with the movement (all, or one
  link type) and the character speed (fast / normal / slow = f / n / s). Dotted lines
  touch a moving platform. When the stage's colliders were changed, so that the routes no
  longer fit, a note is shown instead.

## Small tables (`jus_formats/bintables.py`)

* **Text tables** (self-relative CP932, `|` = space): `komatxt.bin` (890 Koma names,
  shown in the Koma inspector), `chr_s_t.bin` (193 × 9), `ability_t.bin` (57 × 3),
  `rulemess.bin` (22 × 3 messages + a number), `title.bin`, `infoname.bin`.
* **Deck presets** (`deck/Deck.aar`, 0x5C bytes, `FUN_02070A28`): 16 × {u16 Koma id,
  u16 placement} plus a 28-byte CP932 name. Placement bits 0–3 / 4–7 are the
  column / row on the 5×4 board: with the cards' shapes, all 1,788 cards in the 295
  presets fit the board. Bits 8–11 and 0x1000 are raw. The 0x40-byte `p*.bin` files
  are another format, not decoded.

## Still undecoded

* AIPM block header beyond +0x04/+0x0C; the ai_param fields other than +0x2E/+0x2F.

## Global tables (read-only views)

`jus_formats.gametables` reads jquiz.bin, StaffRoll / TitleOrder, commwin, demo,
piece, jpower, bgm, location, pname, secret and the 36 counted 8-byte
CommonPaletteAnime scripts (layouts from the 2026-11-06 research, re-checked here).
`tests/test_gametables.py` checks every record count on the shipped data, and that
every text slot is valid CP932. The loose files are listed under **Game tables** in
the Project panel. Archive members (jquiz, ending, palette scripts) get a table
section in the Archive inspector.

Not yet read: the tutorial command scripts, the deck p-files and the NitroFS
inside dwc/utility.bin.
