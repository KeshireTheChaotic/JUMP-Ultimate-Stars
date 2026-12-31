# Battle (overlay 6): function map

## Native local play on port/modern-qol

- Host F7 → Battle HUD sets `LocalPlay.Hud`. The original view remains the headless
  default. Player silhouettes use four one-pixel offsets of the current SP01 cell
  (0x0203F5C8), drawn behind the original within its own OBJ group (0x0215F578).
  Visibility, flips, cell offsets and the per-player group test still apply.
- `BattleHudReadout.cs` projects the original 0x02153F68 widgets into the visible
  area. The scale is bounded by the width of the panels and a single clock. Zoomed
  views sample the HUD directly per quadrant. At native resolution, shrinking a
  panel uses LinearOver with 6-bit fractions and half-coverage clipping. Support
  labels keep their minimum pixel height. The HP trail advances with 0x021548BC
  during window updates, including rollback, independently of the number of draws.
  Its 24-frame hold and decay are presentation choices only.
- Support availability reuses the bottom screen's 0x02152974 decision from
  0x02078038, including request 8 (0x021574CC) and the 0x020782F4 gauge check.
  The HUD reads this decision without calling another hook. The 8-frame lockout
  (+0x5FA, 0x02078A04 / 0x02078A30, ticked by 0x02076510) gates touch. The end
  callback 0x021579E0 clears +0x570. The HUD never estimates a support lifetime.

- `BattleScene.Local.cs` and `SharedCamera.cs` handle presentation. The camera task 0x02151E2C
  still consumes its original random numbers. The shared view fits the displayed positions from
  0x0208317C, excludes eliminated fighters (0x0215CD2C) and respects sudden-death ranks.
  The shared view uses the inner edges of the outer wall records (0x021671E8) or the scenery
  layer for a wall-less stage. It reads full stage maps with live wall and cell replacements
  instead of reusing a 64 × 64 streaming ring (0x0203C5AC) between tiles. Parallax and priority
  bands are reprojected without advancing animations.
- Four native-sized quadrants preserve a 512 × 384 view on GDI, Vulkan and Direct3D 12.
  The Scale2x and linear kernels use the same 6-bit fractional coordinates as the CPU filter.
  A one-pixel overlap supplies neighbour samples across tile boundaries. Native snapshots
  average the four samples before adding the HUD. Classic camera rendering is unchanged.
- In wide shared battles, DrawSides continues the tile coordinates on both sides of the
  centre view. Each strip uses the same 0x0203C5AC map data and live replacements. The
  stage layer ends at the outer wall bounds. Scenery wraps behind it. Corner HUD widgets
  are projected into each visible strip with a single clock at the centre. Classic,
  tutorial and online views keep the DS projection. The host's integer upscaler copies
  each presented source pixel into an equal square on GDI, Vulkan and Direct3D 12.
- Offline multiplayer creates a Battle_WindowCreate (0x02153F68) window per fighter.
  The port assigns unique corners once from the spawn points (0x02162B60), updates each
  from its own deck, and draws a single clock. Markers (0x021686D8) stay at screen scale.
  Reproject their latched world positions after each shared-camera zoom. At an edge,
  +0x20 selects the smaller arrow only beyond 208 pixels from (128, 120), the float at
  0x02168B84 compared by 0x021688AC. The close-range Naruto X replay exercises this boundary.
- HostPlatform converts saved L/R + face assignments into a pointer press at the first cell
  of the koma before 0x02161148. The original touch checks (0x02076510) decide whether to
  accept it. Up alone also supplies one A press to 0x0215DB50 / 0x0215E1D0. Neither feature
  changes the saved deck record or network packet.
- Offline VS (kind 3 and its retry) keeps the deck copies of 0x0207069C. At the device assignment
  in Battle_Add 0x0214CD20 the additional local slots receive independent pad and pointer states
  through 0x02161148 instead of the ov11 virtual pads. The opponent count in RuleSelect still
  determines the rows and deck copies. Selecting a row's 2P, 3P or 4P tag toggles the corresponding
  bit of LocalPlay.PlayerMask. BattleScene snapshots the slots at entry. Only the physical pad
  list is compacted, so the decks, AI, results and pointer quadrants retain their slot numbers.
- Training comparison with melonDS, Luffy 823 and Naruto 500. FUN_02074728 mounts the
  type-specific c.aar for the fighter. SP01.TextureID (0x0202507C) selects the active
  bank during a special and on each effect clone. The shot tree (FUN_0216E3D0) has its
  own GN tracks. For example, 0x6013D emits 0x60138 on frame 0 and 0x230000 on frames 1
  and 28. FUN_021554E0 dispatches command 3 before clearing the note track. The return
  to idle requests shot cleanup at 0x02157BE4 in time for 0x0216E5E4 on the same frame.
  See BattleTrainingEffectTests and BattleHitReportTests.
- Six Training replays with the classic camera covered attacks 1–14 per fighter, close
  specials, repeated koma presses and relays. Across 5,278 unshifted frames, all 326
  spawns agreed on tick, ID and position (236 world coordinates and 90 local offsets).
  The active fighter's motion, state, attack, position, facing and gauge also agreed.
  For the image comparison alone, pair melonDS capture n with native n−2 to account
  for display latency. All 181 pairs of battle and deck screens matched at 5 bits per
  channel. The largest 8-bit channel difference was 4. The comparison uses scratch saves.
  - ITCM 0x01FF82F0 applies MTX_SCALE to upright SP01 sprites. FlatPolygon projects
    their corners before sampling, including the 0xCCC hit marks from 0x02153CE8.
    Using the rotated triangle path for those marks changed 11 captures.
  - In Naruto's Up+X capture 78, 0x021686F4 uses camera node B for the bottom arrow.
    Node A carries the quake (0x02151F34) and the on-screen markers (0x0216892C).
- Each local deck uses its own 0x02152110 display. Mouse and phone coordinates map back to its
  256 × 192 panel. Right-stick controls target the 5 × 4 grid from 0x02076510. Only P1 operates pause.
  See `tests/Jus.Game.Tests/ModernPlayTests.cs` for the arena route, isolation and input checks.

**Status 2026-11-11:** `BattleScene` wires the translated parts together.
- Wired: character input + movement states (BattleCharacter), move objects (gravity 0x29), stage collision, the
  note track (movement notes, body boxes), camera, moving floors, rules/flow/pause and the HUD window,
  markers and touch deck.
- Verified on all 36 stages: the local character stands on the floor at start, walks, and jumps
  (74 px peak on bg_es) back to stand. The battle ends on time or through the pause menu.
- Attacks, hits and damage wired (2026-11-11): `BattleFighterLink` (one per character) implements the
  character hooks and the attack/damage hooks; `BattleColWorks` reads a motion's CollisionType/Enable/Rect 0–1
  tracks into hit boxes (built-in records 0x0209FC2C + flag tables 0x0209FB84/FBBC/FBF4 below type 0x100, else
  `chr/col/<name>.bin` from `chr/ChrBin.aar`; per-bit tables 0x0209FD44/DC4/E44); the scene runs
  BeginFrame → pairs → Classify → Resolve → Sum after the stage contact. Damage comes off the current koma's HP
  (FUN_020783B8 → FUN_02078488, clamped 0..max). Verified (test): B next to the opponent starts attack state 9
  with motion base+0x1E, the box turns on at frame 12 (keyed Enable1 12–15), one hit takes 384 HP
  (6656 → 6272), the opponent goes to damage state 8 and back to stand.
  Inferred / stand-ins at the time: the broad phase (all hurt × attack boxes of other objects); "one hit per victim per
  motion" (the scene ORs the victim's +0x14 low byte into the attack box +0x20 and keeps it for the motion);
  koma HP initialised from the battle params when the deck has none; obj +0x38 = 0; help type 3. (All superseded,
  checked 2026-12-16: the collision engine below replaced the pair search, koma HP comes from chr bin + links
  (`BattleDeckUi`), the help type from CharaData +0x174 → +0x8C (`BattleAttack.HelpType`).)
  Not wired: hit-stop, guard/clash effects, grip/wall/drop-through hooks.
- KO, koma switch and respawn wired (2026-11-11, `BattleFighterLink.Ko.cs`):
  - 0x18 down 0x0215C704 (from FUN_0215C690): FUN_0215CE28 bookkeeping → `BattleFlow.PlayerKo`, koma down
    (FUN_02078564), elimination FUN_0215CCD4 → 0x1B (FUN_0215CD2C / 0x0215CD84: all koma down, D-pad cycles the
    camera FUN_02152028), then the down counter FUN_0215C824 (+0x1E8: lie down 0xC, airborne 0x10 / 0x5A, get-up
    0xF at 0x2D with no body contact, done at 0x55; in a pit 0x5B…0x7C → respawn).
  - 0x18 wait 0x0215CA44: FUN_02078660(deck, 1, 0) switches to the next koma that is not down → 0x19; when none is
    left: score −(n+1) and FUN_020785B8(deck, 100) refills the deck (sudden death: the current koma gets up).
  - 0x19 switch-in 0x0215CC54 / 0x0215CCB0: down timer +0x110, motion 0x17, stand or fall; on exit body contact
    back and 0x28 invincible frames.
  - 0x17 pit 0x0215C488 (rules active) / 0x0215C5D4, exit 0x0215C664: HP 0, KO (fell), 0x21 frames, respawn at
    the start point (FUN_02157024: chara +0x1C4/+0x1C8/+0x1EA = the stage start position/facing) → 0x18 wait.
  - Deck callback FUN_021574CC code 1 → FUN_02157328: the fighter's sprite/motions/notes/collision records/params
    become the new koma's, keeping position, facing and motion number (≤ 0x17); SE 0x7A/0x36. Touch switching on
    the deck now changes the character too.
  - Collision object +0x3C bits FUN_0207CE7C/CEC8: 0x10000000 (attacks pass through: the engine mask skips the hurt
    records) and 0x20000000 (no body contact: B +0x1C bit 0x20000000 keeps the pair out of the body lists).
  - Verified (tests): a 1-HP koma hit → 0x18 (motion 0xC) → 0x19 with the next koma's character → stand
    (`AKoSwitchesToTheNextKomaAndTheCharacterGetsUp`); a fall into a pit cell → 0x17 → respawn at the start →
    0x18 → 0x19 → stand, the koma lost (`FallingIntoAPitRespawnsAtTheStartPoint`).
  - KO credit (FUN_0215CE28, corrected 2026-11-11): attackers are the players whose bit is in chara +0x106
    (set from col +0x150 & 0xFF by FUN_0215A978, cleared by FUN_0215D53C on stand/landing): 1 << i = their
    character, 0x10 << i = their support koma; +0x108 (status damage) is set by the doom status 0x17 (FUN_02159594).
    Bonus 1 when the attacker's current battle-koma index (CharaData entry +0x19, FUN_0215F3E0) is 0.
  - Koma HP (corrected 2026-11-11): `BattleDeck.InitBattleHp` = FUN_020772E4 ((chr_b HP byte + 8·links) << 6, cap
    0x4000; links = FUN_02077178 partner matches via the neighbour offsets 0x02092E34, +1 with the leader seal)
    then the FUN_02077768 HP abilities. The deck's current koma is FUN_02077E70's (leader-sealed slots are placed
    first by FUN_020769CC).
  - KO / pit entry now clears status slots 1 then 0 (FUN_0215911C via `BattleFighterLink.ClearStatusSlot`; slot 0
    cancels hit-stop for status 0xC, clears collision +0x40 bits 0x40000000 / 0x2000000 and deck +0x5CE).
  - The end wait 0x0214DF64 is exact: the wake message (delay 0x14) is delivered by the task tick FUN_020284C0 on
    frame F + 0x15, when 0x0214DF88 runs.
  - KO counters (2026-11-26): battle +0x6C / +0x9C (fell) / +0x8C (victim col +0x154 & 0xC0) of the victim count only
    when player 0 is an attacker (FUN_0215CE28's i == 0 branch, `BattleRules.Ko`).
  - KO pop-ups FUN_0215F744 (2026-11-26, `BattleKoPopup.cs`, `BattleScene.KoPopups.cs`): bank 0x500000 of the marker
    archive, motion 0x500044 + kind, DrawPrio 0x4C000, under camera node A (chara +0x1BC), only for the followed player
    (camera +0x30), slots chara +0x1E2..+0x1E4 at (x, y − 16) / (x − 0x18, …) / (x + 0x18, …), freed by the motion-end
    event FUN_0215FA6C; callers FUN_0215CE28 (attacker: bonus, victim: 2), 0x0215CA44 (2 / 6), note command 0xC (0, with
    FUN_02157FB0 / FUN_02157FD8 = +0x1C / +0x2C), all gated by work +0xC8 && +0xCB. FUN_0215FA80 never acts (DAT_02172980
    is only written 0). The support note's command 0xC added to +0x3C instead of +0x2C (FUN_02157FD8): fixed.
  - Since translated (checked 2026-12-16): the drops FUN_0215D258 (`BattleScene.Items.cs`), the camera hold bit
    DAT_02172968 +0x2E (`IBattleKoWorld.HoldCamera`), FUN_02161888 (`SnapPursuer`), the refusal codes (`BattleDeckUi`),
    chara +0xBC (`BattleFighterLink.Ability.cs`), FUN_0214E2BC / FUN_0214E284 (`BattleStatus`). Elimination (0x1B) is not covered by a test.
- Hit-stop and guard (2026-11-11, BattleHitStop.cs / BattleGuard.cs, by a subagent): hit-stop is only started by
  command note 8 (FUN_02157A44 → FUN_0214E22C; 2 notes in the ROM, both 120 frames) and status 0xC (handler 0x02159344, row table 0x02171168; the brief's "0x13" was 0xC); the main
  loop's FUN_02083810 freeze and FUN_02156F48 frozen task are wired. Guard: FUN_0215E9A0 start, state 3 0x0215EAEC,
  exit 0x0215EED8, FUN_0207FBD0 dispatch, FUN_020808C0, FUN_02081B20 / FUN_02081D68, clashes FUN_02080C70 /
  FUN_02080E5C. The +0x48 list is FUN_02081DDC's (direct contacts, BattleDirectContact.cs; its grabs go to BattleColJoint.cs), not a guard list.
- Collision engine translated (2026-11-11, `BattleColEngine.cs`), replacing the stand-in pair search, the
  "one hit per motion" mask and the KO hurt-box filter:
  - Props (BattleProp.cpp, Battle_CharaPropInit 0x0207AA7C): 7 slots of CollisionType / CollisionEnable /
    CollisionRect (0x0207A2F4 / 0x0207A424 / 0x0207A5A4, init FUN_02079DFC); slots of one type share a work, one
    rect each (add FUN_0207A098, remove FUN_02079F08, rect FUN_02079E40 with the node flip); the work table is
    set to type 0xFFFF by Battle_CharaPropChrInit 0x0207A744.
  - Motion binder (0x0201F11C): constant tracks once per motion start, keyed tracks every frame (Type/Enable step
    evaluator FUN_0201E1E4 because their prop +4 is 0; Rect FUN_0207A658, set only on change); unlisted props keep
    their value.
  - Engine (task 0x9D000, FUN_0207B3EC): FUN_0207B414 node boxes (rect union + the object origin unless +0x18 bit
    0x40) into 4×4 256-px buckets; FUN_0207B7F0 pairs with (A +0x14 & B +0x10) = 0 and inclusive overlap → rect
    contacts (2) and node contacts (6) from a 0xC0 pool; FUN_0207BAC8 keeps renewed contacts with bit 1
    (continuing) and frees the rest. Node +0x10 / +0x14 = record +0x14 / +0x1C (FUN_0207D440).
  - Hit pass (task 0x9E000, FUN_0207F480): record +0x20 / +0x22 cleared each frame (+0x24 kept), the contacts of
    each object go to `Dispatch` (FUN_0207FBD0, which only classifies contacts without bit 1, so a hit lands
    when contact begins), the hit point uses the pair's rects (FUN_02080D28).
  - FUN_0207CE7C / FUN_0207CEC8 (`Fighter.Col3C`) update the hurt records' +0x1C and their nodes' +0x14, so a
    KO'd character's hurt boxes are skipped by the engine's mask test.
  - The body box (+0x70 / +0x74) is the body node's box (FUN_0207D440 / FUN_0207B414).
  - Frame order (2026-11-17, corrected 2026-12-30): the world's list 0x020A0F64 + 4 is sorted ascending by priority
    (FUN_0201CCA0, a new task in front of equal ones) and 0x020345D4 runs it in list order, so lower priorities run
    first and the newest of equal ones first. The motions are not in this list. They and the property controllers are
    in 0x020A1094, and the task 0x02012AB8 (0xA0000) runs that list's part from 0x80000 on, so after 0x9F000 and before
    the move step 0xA1000 (`StepMotions`; until 2026-12-30 the port ran them last). Order checked in melonDS
    (2026-12-30): icons → deck → marker → characters → note tracks → deck display → 0x9D000 → 0x9E000 → motions → move step
    → joints → stage contact → position copy, and a walk stopped by an attack gives the same positions frame by frame.
    `EarlyTasks` (before the pause task): status icons, pursuer FUN_021618E4 and character widget 0x80000 (default of
    0x0202F378), deck manager FUN_02076510 0x81000 (reads the touch and the lock that the characters wrote the frame before).
    `StepWorld`: characters 0x85000 → note tracks
    0x86000 → … → effect flip 0x8C000 → CPU → battle display 0x97000 → deck display 0x98000 → camera 0x99000 → main task 0x9A000 / KO demo 0x9B000 → collision engine 0x9D000 → hit pass 0x9E000
    → motions (FUN_0201C118: evaluate, then advance; the motion base ctor 0x0201B988 sets 0xC0000 in their own list; the
    effects first, since a new motion goes in front) → move step 0xA1000 → joints 0xA2000 → moving floors 0xA4000 → stage
    contact 0xA5000 → display-position copy FUN_0208317C 0xA6000 (`BattleMoveObject.ShownX/ShownY`: what is drawn, and what
    icons, pursuer and effects read, so they are a frame behind the move) → segment shots 0xA7000. The
    pause task (0x82000) runs before the world. Then not in the port, all added since (checked 2026-12-16): tutorial 0x83000, deck HUD 0x98000, object manager 0x9C000 / 0x9F000 / 0xA3000, joints 0xA2000, collision cleanup 0xA5000; the start/end
    demo widgets keep their place after the main task (their node priority is not read). Also not translated then (all translated since, checked 2026-12-16): node deletion (FUN_0207B1C0, not requested by the prop path), work-table
    eviction, the stage-object lists and passes of FUN_0207F480 (FUN_020805E8 list +0xD0, FUN_020802D0 list +0x80),
    help type 3.
  - Body contact (2026-11-17): two boxes with +0x14 bit 0x20000000 go (pair bit 4 clear, B +0x1C bit 0x20000000
    clear) to list +0x50 when both low bytes are set and A's owner has +0x78 bit 0x20, and to list +0xA8 when both
    have +0x14 & 0x500, neither has +0x1C bit 0x10000000 and neither owner has +0x38 bit 0x800 (FUN_0207FBD0
    0x0207FFxx). FUN_020801FC (+0x50) slows A moving into B; FUN_02080510 (+0xA8) pushes the two apart
    (`BattleHitResolver.BodySlow` / `BodyPush`). A standing character's body record is 0x20000000 | player bit
    (no 0x100 / 0x400, owner +0x78 = 0x102), so two characters overlap without pushing, as the code says. Which
    records carry 0x100 / 0x400 (record bits through 0x0209FD44, or object +0x34) was not surveyed. Object +0x38 is
    `Fighter.Col38`, mirrored onto the hit object each frame.
  - FUN_020821C4's random down bit: with no bit set the value is the stack slot's stale first byte (local_18 = the
    r3 pushed at entry), kept across the objects of one pass; its first value (FUN_02081DDC's r3) is not traced (0).

- Bottom koma screen (2026-11-17, two subagents): `ComicDeckDisp.cs` = ComicDeck_DispCreate main 0x02078CD4 (bottom BG0,
  offset (8, 0); panels from `koma/koma.aar`: `koma/<series>_<NN>.dtx` blocks per covered cell via FUN_020790F0 / jus_TagSPDB
  0x02040250, empty cells `koma/dt_20.dtx`, palette fix-up, CommonHSV 0x0206D054 / FUN_0206D4A0 tint, colour 1 from
  BattleComicDeck). `BattleDeckUiDisplay.cs`: the black backdrop, the choice-mode BG (`battle/deck00.dig` + map
  0x02171CF4[local], palette flash), layer order backdrop → panels (BG0 prio 2) → gauges/hand (OBJ prio 1) → choice BG
  (BG3 prio 0). The BG writer's row step: FUN_02040E94 (text layers, +0x8E4 = 1) steps a row by +0x4E >> 1 = block
  width · +0x940 / 2, and +0x940 = 2 for text layers (FUN_0203D0B4), so it is the block width, as `DstxBgBlock` has it
  (checked 2026-12-16). The cdeck_obj OBJs are never visible in battle (deck +0x5D6 has no writer): original behaviour.
- Layer animation drawing: wired (`BattleStageLayerView.cs`, shared with the StageView preview; 2026-12-29). An animated
  cell's palettes start at the bank's first used one (jus_TagSPDB::vfunc_07 0x02040250, +0x60); without it the cells were
  black boxes on bg_kk, bg_ss and bg_cm. The backdrop behind the stage is black (`TileBackground.Backdrop`).
- Effects outside a battle (scenes 13 and 19): `CharaDisplay.cs` over `BattleEffects.RegisterTemplate` (2026-12-29).
- J Galaxy missions (2026-11-17, `BattleMission.cs`, by a subagent; wired by the lead): scene 17's confirm runs
  FUN_0207538C (`BattleMission.Apply`: stage, rules, time, flags, story deck folder 3, CPUs with level 3 / folder-4
  decks / AI mode 0x020AFECC / team / player record +0x34) and the 0x0214D3D4 stage tail; the battle's
  `IBattleRuleWorld.MissionClearCheck` runs FUN_02160A48 (bin/clear.bin, 32 handlers 0x02172290) on chara 0 and
  player 0's deck, writing stage +0x4C for JGalaxyResult; scene 12's exit calls FUN_020727C8 (battle count) and
  FUN_02071818 (mission-data cleared bits). Player records 0x020B0004 + p·0x4C are `GameGlobals.PlayerRecords`
  (filled by FUN_020708E4). BattleCharaInfo (chara +0x1A4, local player, `BattleCharaInfo.cs`) keeps the
  +0x6E counters for condition kinds 1–3 (0x18 by the support object since 2026-11-25). Since 2026-11-26
  all its fields are kept (the writers FUN_02156DDC, FUN_0215D3B4, FUN_0215D91C, FUN_0215E118, FUN_0215EAEC, 0x02159EF8,
  FUN_02158ED0 / FUN_02158B20, FUN_021574CC, 0x0215B910 / 0x0215BC44 / 0x0215BC8C, FUN_021607C0, the 32-frame pass
  FUN_021607FC, `BattleScene.CharaInfo.cs`) and Battle_CharaInfoPopularSet 0x0216002C runs from the cleanup 0x0214DFFC
  (exit code 0 / 4): the play-style profile in the save image 0x020B7660…0x020B76AE (in memory; no dirty range, as
  in the original) and the 0x30-byte record rated by ov11 0x02172FEC → 0x021793A8 → save +0xAEC (FUN_0207263C(.., 0)).
  Collision-manager per-pair statistics (manager +0x154, `BattleHitStats.cs`): written by FUN_02080F14, summed by
  FUN_020821C4, row 0 cleared each pass by FUN_0207F480; read by note query 0x47 and the training rule FUN_02150E74.
  2026-11-30: indices past the 4×4 matrix (FUN_02081A58's 0x11 / −1 / the words after 0x0209FF34) are written where they
  land inside the matrix and counted otherwise (the landing fields are listed in the file); no ROM box produces them.
  Gimmicks: 2026-11-18 / 11-25 (`BattleMapGimmick.cs`), items 2026-11-25.
- Battle tutorial (2026-11-17, `BattleTutorial.cs` + `CommonTutorial.cs`, wired by the lead in
  `BattleScene.Tutorial.cs`): rule 0xC (setup +0x10 = 3) creates it with setup +0x18; the script task runs before
  the pause, the 0x83000 task with the world tasks, its pads/pointer override the controllers, its stages draw on
  both screens, `TutorialFinished` and cleanup are wired; rule 0xC init calls ov11 SetMode(p1, 1) / SetDisabled(p1,
  −1, 1). Not ported: the display blend FUN_0206E468 (logged). `HasSupportObject` reads chara +0x1AC (2026-11-25).
- Special (koma) gauge (2026-11-18): deck +0x5C8 (0x6400 per level), levels +0x5CD, limit +0x5CC. It was never
  filling because the limit was never set: FUN_020781E4 zeroes the gauge whenever limit ≤ level, and FUN_02077610
  (the deck count run by the deck build FUN_020769CC) was not translated — now `BattleDeck.CountKoma` (+1 per koma
  with size nibble ≠ 3 that is not a help koma, +1 more for battle koma, cap 0x10; plus the +0x5DD…+0x5E2 counts).
  Also fixed: the deck callback FUN_021574CC returns 1 by default (only codes 2 / 8 / 0xB / 0xC can return 0; code 0xC
  gates FUN_02077D40's in-play HP / gauge regain and returned 0 before), note commands 0x17 / 0x18 (heal / gauge,
  FUN_02157A44), the attacker's +0x140 / +0x144 gains (0x0215A300), the level-up effect 0x220008 + SE 0x7A/10 and the
  buzzer cooldown +0xE0 of FUN_02158B20. Gauge sources in the original: the type-1 ability object at chara +0x130
  (ported 2026-11-18, agent E: `BattleAbilityObject.cs`, see below), note commands
  0x11 (others' gauge, FUN_02158668) / 0x18, abilities' in-play gain, the attack data +5 (drains the victim: 180 of
  2,837 records, mostly positive), guard costs.
- Ability object / gauge gains (2026-11-18, agent E): `BattleAbilityObject.cs` = chara +0x130 (FUN_0215FB7C;
  FUN_0215FAC4 on create / koma switch via `BattleCharacter.ApplyParams`: reset FUN_0215FB88 from bin/exadd.bin
  (16 × {s16 A, s16 B}, Battle_CharaParamCreate 0x021614B0), type-1 abilities → FUN_0215FC20, event 5; dispatcher
  FUN_0215FC78 / table 0x0217221C). This is where most gauge comes from: every hit of an attack pays +0x66 (= exadd[0].A
  << 8 at the attack start, FUN_0215FCB8) then halves it (FUN_0215FFA0, FUN_0215FD48 at 0x0215A3BC); blocked hits +0x68
  (exadd[3], FUN_0215FD58 at 0x0215A350); damage taken +0x6A (exadd[1], FUN_0215FCCC / FED8 in FUN_0215A978); hits
  blocked by the own guard +0x6C (exadd[2], FUN_0215FCD8 / FF3C in 0x0215EAEC). Call sites wired: attack state
  0x02159EF8 (events 15 (help rows), 6, 10, 4 (+0xD2), FCB8, FCE4(0xE); 0xE on effective hits), FUN_0215A978 (event 8),
  stand FUN_0215D3B4 (event 7), FUN_0215D53C (FCA0), FUN_02158B20 (event 9 on collision +0x158/+0x160 bit 0x200, event
  0xB, +0x142 tick; `BattleFighterLink.Ability.cs`), deck callback codes 1 / 7 / 9 (FCAC), KO FUN_0215CE28 (event 0xC on
  the attackers). Also from FUN_02158B20: collision +0x184 = chara +0xBC (0x100; the status 0x140 of FUN_021593E8 is not
  ported) + +0xBE (help attack with +0xD3 ≥ 3 / 4: 0x33 / 0x80, 0x02159EF8; 0 on exit) with ability bit 0x4000 ×120/100
  at HP ≤ 25 % (FUN_020784E4, effect 0x230017 once), +0x186 = 0x100. Event 0xD / FCE4(0xD) and the help-koma
  abilities (FUN_020779CC) are wired since 2026-11-25 (support objects, below). Tests:
  BattleAbilityTests.
- Status slots (2026-11-25, agent 2): `BattleStatus.cs` / `BattleFighterLink.Status.cs` — chara +0x7C / +0x94, FUN_02158ED0
  (collision +0x173 / +0x172, note command 10), the FUN_02158B20 slot loop, the 29 handlers of row table 0x02171168,
  FUN_0215911C / FUN_021590FC / FUN_0215986C; KO credit +0x108 now set by doom (0x17). Display parts open (see TODO).
- Note actions (2026-11-17, `BattleNoteActions.cs`; handler tables 0x0217200C → 0x02172000 / 0x02171FF4): type 4 =
  sounds (sub 0 SE 0x7A/n; subs 1/2 use track +0xA4 / +0xA6 = deck entry +0x2E / +0x30 via FUN_02157114 and
  FUN_0215F3E0, i.e. chr_b +0x30 / +0x32 + 2·type); type 3 sub 2 toggles collision +0x3C bit 0x20000000 (+0x90 |= 0x400000 when on). Not
  translated: type 0 (30 subtypes, 0x02172084: motion branches). Type 2 (quake / show-hide), type 3 sub 1 (motion pause)
  and the FUN_021554E0 undo were added 2026-11-18 (agent C).
- Effects / display / colour (2026-11-18, agent C): `BattleEffects.cs` (CommonEffect_Init 0x0206C244, FUN_0206C7FC,
  FUN_0215F6E4), `BattleDisplay.cs` (FUN_0206E468, FUN_0214DA28, FUN_0214E374), `BattleCharaColour.cs` (FUN_0215D6A0,
  FUN_0215F0FC, CommonHSV modes 0x0209E290). Then not translated: the GN generator nodes (FUN_0206CA8C) and type 0 notes (translated since, next entry).
- Note type 0 and GN generators (2026-11-18, agent D): `BattleNoteBranch.cs` (FUN_02156188 → 30 subtypes 0x02172084,
  slots FUN_021565A4 / 0x021710A8, 17 conditions 0x02172040, counter FUN_021561A8, +0xA1 / +0xA3; tables exported as range
  02171098) inside `BattleNoteTrack.Update` (slot pass before the notes, as FUN_02155688). The jump is the motion controller's
  vfunc 0xEC = 0x0201BFA0 → 0x0201F93C: the time moves to the key of the keyed "Marker" track whose value is the target
  (vfunc 0xB8: current = previous, so only the notes at that key are read); without a keyed Marker only target 0 moves
  the current time to 0 (FUN_0201BFC0, notes in [0, previous) newest first). The port's note track was already frame
  based and equivalent for whole-frame steps (rate 60 → +0x1000 per frame); only the jump paths were added.
  `BattleScene.NoteBranch.cs`: the character world and FUN_02157A44 query codes 0x41 (flip), 0x42 (deck +0x5DF), 0x43
  (track shots +0x26 bit 0x80), 0x45 (chara +0x88 vs 0x021710E0); 0x40/0x44/0x46/0x49 answer 0. Condition 3
  (FUN_020838C4) reads collision +0x88 / +0x8C from the edge pass 0x0207F050 (2026-11-25). Code 0x47 reads the per-pair statistics
  (`BattleHitStats.cs`, 2026-11-26). Collision +0x28 joints (condition 10 / code 0x48): BattleColJoint.cs since 2026-11-26. The input queries FUN_021613C4 / FUN_02161440
  in `BattleInputController` match the code. `BattleGenerators.cs` + `BattleScene.Generators.cs`: GN01–GN09 nodes from
  the ALOD tree bound to the motion targets by name (FUN_0201EB60), constant tracks at the motion start, keyed tracks
  (step FUN_0201E1E4) once per motion time in the 0xC0000 motion task, GenerateID FUN_02016220 → FUN_0206CA8C (2DPos,
  EffectFlags bits 1/2/8/0x10, ParentLink, DrawPrio), commands 4 / 5 (FUN_0206C650 / FUN_0206C760); the CharaData
  effect creators base + 0x38 and base + type·0x20 (FUN_02074728) are registered with `BattleEffects`. (GN Alpha, the draw order and the pit entry's FUN_0206C650:
  done 2026-11-26, see below.)
- Draw order and translucency (2026-11-26, agent 8; `BattleDrawOrder.cs`, `BattleScene.Draw.cs`): the top screen is
  composed per pixel as the main 2D engine does — stage BG1–3 (record +6 priority, BattleMapBG_Create), BG0 = the 3D
  layer (display 0x0203B404) at priority 1 (Battle_Add, FUN_0203E1F4), the characters as OBJ (CharaData SP01 DrawPrio
  0xA2000 / 0xA1000, FUN_0215F3E0 + FUN_0215F578 → OBJ priority 2 by 0x0203F5C8). The 3D layer holds the effects,
  the HUD window / markers, the tutorial's top stage, shots (0x8A000) and gimmick objects (0x89000) in draw-list
  order (higher DrawPrio further back, newest in front); polygon alpha a = alpha·31 >> 12 (ITCM 0x01FF804C, 0 = not
  drawn) blends within the layer and with the 2D pixel below (display mode 1, BG0 first target). Brightness masks
  apply per layer (status masks 0xE / 0x2E). Drawables start at DrawPrio 0xC4000 (DAT_02093BC6, never written):
  GN nodes (factory FUN_02024A30) and the character effect templates; clones copy the template (0x0201476C).
  FUN_02015008 moves a drawable in 0xC1000…0xC7000 forward by 0x8000 when it turns translucent (back in
  0xB9000…0xBF000). GN "Alpha" tracks run FUN_020239DC over the node's link list (node + live effects); FUN_0206CA8C
  passes the node alpha (FUN_0206CE84) to a new effect. FUN_0206C650 (argument **(chara +0x1A0) = the current
  koma's SP01 node) is wired at its ten call sites (attack 0x02159EF8, FUN_0215A978 ×2, FUN_0215BEA8, FUN_0215BF70,
  FUN_0215C278, pit FUN_0215C360, 0x0215C704, guard exit 0x0215EED8, koma switch FUN_0215F324). 0x020AFC41 is set
  only by TopMenu_CharaCreate (ov00 0x02155CB4) and cleared by its cleanup 0x0215608C. Ov06CharaSprite draws a
  cell's parts ascending (last part in front). Done since: items 0x4E000 / 0x4F000 / 0xA3000 and grips 0xA3000 (FUN_02085AAC's
  last argument), gimmicks 0x89000, supports 0xA1000 (2026-12-15 / 12-16); every drawn object node now has a traced DrawPrio.
  SP01 Alpha tracks: no effect, as in the original (0x0203F5C8 never builds a semi-transparent OBJ). The SP01 Alpha / DrawPrio tracks (2026-12-15: about 60 motions, mostly supports; the 2D sprite
  draw jus_TagSPD2::vfunc_07 0x0203F5C8 builds normal-mode OBJs and reads no colour alpha, so for OBJ characters the
  tracks only matter through the drawable's DrawPrio / FUN_02015008; supports draw as OBJ through their CharaData node at
  DrawPrio 0xA1000, FUN_021690CC / FUN_0215F578), the ParentLink node's task priority 0x8C000 (FUN_02012964; no visible
  effect); its vfunc 0x24 sets the task user value +0x10, which no effect function reads (2026-12-16). The layer priority bands
  (kind 4, FUN_02085314) are translated (BattleMapObjLayerAnim.cs, drawn by BattleDrawOrder); the conveyor pause
  FUN_02084CB8 / FUN_02084D0C is wired and, as in the original, only sleeps kinds 0–2 (2026-12-15).
  Support GN nodes (2026-12-15): the support node tree (FUN_02010BB4(0, base + 0x020924A4[type], 0), ALOD 'C') gives
  the GN nodes, evaluated in the motion task; note commands 4 / 5 act on them; FUN_02074CF4's templates base + 0x38
  (with chr/<name>.aar) and base + type·0x20 + 0x60 are registered at creation (BattleSupportTests +1).
  Props reset deletion (2026-12-15): FUN_0207B274 deletes a work node whose +0x10 meets the collision manager's +0x98
  (0x50000000, Battle_ColPrmManCreate 0x0207C4C0: types 1 / 2 / 12), through FUN_0207B1C0 and the record removal
  FUN_0207D858 (BattleColProps.Reset, BattleColManager.RemoveWork). Hit-stop sets map +0x3C bit 3 (FUN_02162D18 /
  D28), which stops the conveyors. Grips draw at 0xA3000 (BattleMapGripInit → FUN_02085AAC).
- Stage objects (2026-11-18, agent B): breakable walls (`BattleMapWall.cs`: BattleMapInitWall 0x021671E8, damage
  FUN_02166FD4 → FUN_02167740 → FUN_02167958, break FUN_02167A20 / FUN_02162BA4, the collision manager's +0xFC pass
  FUN_0207E664 on list +0x70) and the moving floors as collision objects (`BattleMapFloorCol.cs`: +0x34 = 0x800 objects,
  list +0x98, FUN_02080660 / FUN_020802D0 landing (+0x78 |= 0x202 on any landed object, items included — fixed 2026-12-16), kind-0 joints FUN_0207BEF4 / FUN_0207C190 carrying the rider,
  FUN_0207E148 / 0x0207E06C queries, FUN_02085D00 in the pit test). Frame order now: hit pass 0x9E000 (+ floor landing)
  → floor callbacks 0x9F000 (FUN_02083F94, list 0 of FUN_02083B74) → move step 0xA1000 → joints 0xA2000 → floor records
  0xA4000 → walls (+0xFC) and the stage contact (+0x104) — the manager task FUN_0207FB60 is at 0xA5000. Kind 6 in the
  stage contact is the conveyor (FUN_02162A1C, map +0x20), not the moving floors.
- Moving floor sprites (2026-12-23): `BattleMapFloorSprites.cs` (BattleMapMoveFloorInit 0x02085D74 → FUN_02085AAC: stage/<name>_floor.aar,
  motion 0x401100 + image, DrawPrio 0xA3000). Before, the floors carried characters but were not drawn, and the ones that vanish
  never switched. The J Galaxy stage preview uses them too.
- Object manager and shots (2026-11-18, agent A): `BattleObj.cs` (Battle_ObjManCreate 0x02083204: pool, categories
  FUN_02083CD8 / FUN_0208369C, update lists 0x9C000 / 0x9F000, cleanup 0xA3000, FUN_02083810), `BattleObjShot.cs`
  (Battle_ObjShotManCreate 0x0216A7BC, task 0x88000; object shot types 0/15/21/22), wired in `BattleScene.Objects.cs`
  (note commands 2/3, hit pass, stage contact for list +0x28 objects, motions, draw, CPU FieldObjects / Shot). Note:
  FUN_02083624 is not a pure veneer — its 4th argument becomes FUN_020834D4's p3C (+0x3C base) and +0x38 = 0. Grab / join
  joints: see "Grab joints" below; the object control manager: see "Support koma" below.
- More shot types (2026-11-25, agent 5): `BattleObjShotTypes.cs` — 7 (ground runner), 8 (patrol; gimmick record 3),
  9 (stuck to a player), 11 (at the nearest opponent, ≤ 128 px, optional wait), 13 (an object with its own note track
  at 0x86000, kept in note slot +0x84 until an end request; note commands 0x19 / 0x1A attach / detach), 24 (spray of
  short-lived objects from the 9-slot segment pool; gimmick record 1), 26. The slot clears FUN_021585B8 run on koma
  switch / attack exit / damage; attack 15 / 16 shot counters are chara +0xF3 / +0xF4. FUN_0216E730 reads collision
  +0x88 / +0x8C (2026-11-25).
- Remaining shot types (2026-11-26): `BattleObjShotSegments.cs` — the segment family (objects in a slot of the pool
  +0x1E7C, FUN_0216B514 / FUN_0216C5F0 / FUN_0216C958, fade FUN_0216CD9C, tasks at 0xA7000 carrying them with the shooter):
  1 / 3 / 4 (a segment every 0x18 px), 2 (record +0x1C + 1 segments), 5 (pad-steered snake following the head's path,
  FUN_0216C028), 14 (a crawling head with gravity and the edge stop), 23 (alternating motions, ov06 0x021716BC);
  `BattleObjShotHoming.cs` — 6 / 16 (homing on the nearest opponent), 10 (motion by direction, v-flip FUN_0216DE00), 18
  (homing, then back to the start), 12 / 20 (boomerangs: out, back to the shooter + offset, held), 17 / 19 (pad-steered;
  shot +0x14 = the character's pad device word, `BattleScene._padWords`). Segment DrawPrio = the slot's highest + 0x1000
  (from 0x8A000). The CPU's Shot reads FUN_0216A8F0 (`CpuObject`). Type 25 translated 2026-12-16
  (`StepTrailStill`; the walk at 0x199 halts as the original's data abort; see TODO.md).
- Shot nodes (2026-11-30, `BattleShotNodeLookup.cs`): FUN_02010BB4 needs a 'C' resource found by FUN_02010644(id |
  0x43000000) (the CharaData creators FUN_020107F4 clone templates of the same 'C' resources, FUN_02074C74 →
  FUN_02010ADC); the motion comes from the first 'A' resource FUN_02010644(id | 0x41000000) whose set holds it
  (FUN_0201C170). Ranged search: a version-2 archive serves ids in header +8…+0xC, an entry serves word ≤ request <
  word + (entry +0xC & 0xFFFFFF) (jus_Class_02095EA0 vfuncs 0x14 / 0x3C / 0x40 / 0x44; `ResourceManager.FindRanged`).
  The SP01 bank is the motion's TextureID track (constant, or keyed with step FUN_0201E1E4; `Ov06CharaSprite.BankResolver`).
  762 of 766 real shot records of the jadv decks' characters now make their node (was: many missing, e.g. hs_b_01
  0x7C143 in set 0x7C138). Left: gt_b_02 0x182A1 ('C' 0x182A0 serves it but set 0x182A0 has no such motion: the
  original makes an object without a motion: since 2026-11-30 the port too, `BattleShotBareNode`, no records, not
  drawn), type 9 with player −1 (halts: `Abort`, a data abort in the original), and the archive list's order (DAT_020A1E00:
newest mount first since 2026-12-16, `ResourceManager.Mount`). Type 25
  is translated since 2026-12-16 (pool slots tracked by owner, `BattleShotManager._poolSlots`).
  2026-12-01: the bare node draws nothing on both paths (material ctor 0x020194EC: texture slot = DAT_020A1054, which
  ITCM 0x01FF804C skips; only the binder vfunc 0xD4 applies TextureID; a CharaData template clone FUN_02074540 is bound with
  index −1, vfunc_44 0x0201EF6C, so it has the default texture too) and never ends (controller 0x0209CEF8 is built in loop
  mode by 0x0201B988; its step 0x0201BDEC ends only non-loop motions); gt_b_02 record 1 is fired by nothing. Type 9's player
  byte: character notes, follow-ups FUN_0216EE44 and type 15 pass −1, type 22's per-hit records (FUN_0216F8D8) the hit player,
  support notes chara +0x1E5; hk_b_01's records 1 / 4 / 7 come only from its type-22 records 0 / 3 / 6 (they work). With −1 the
  original reads battle +0xD8 (Wi-Fi pause object, null offline) +0x1A8 = address 0x1A8: no MPU region → data abort →
  OSi_ExceptionHandler 0x02054908 → endless loop 0x0205495C (freeze); the only such ROM path (bb_s_24 record 6 → 0) is
  unreachable; the port reproduces the freeze anyway (owner, 2026-12-01): `IBattleShotHost.Abort` → `JusGame.Halt`, after
  which `Frame()` does nothing (BattleShotPlayerTests).
- Support / help koma (2026-11-25, agent 1): `BattleSupport.cs` (Battle_ObjCtrlManCreate 0x02168B88: pool of 10, task
  FUN_021691CC at 0x87000, asleep in the hit-stop via FUN_02168CCC / FUN_02168CE0; FUN_02168CF4 create with the placement
  test FUN_020836B4 and FUN_0216E6D4; kind setters 0x021726F8, states 0x02172720 = 0x0216967C / 0x021696D4 / 0x02169718 /
  0x02169A58 (+ FUN_02169C48 / FUN_02169CB0) / 0x02169E84 (+ FUN_02169FA0) / 0x0216A084 (+ FUN_0216A568 / 0x0216A5D0 /
  0x0216A604), end states 0x021726E8 = 0x0216943C (effect 0x220007) / 0x021694A4 (node scale x 1.0 → 0.1, y → 1.25 over
  8 frames) / 0x02169630, release FUN_02168F88; the support CharaData FUN_02074CF4 (types 1 / 2: name table 0x02092700 =
  JusTables "help" names, "chr/<name>.aar" only if present, "chr/<name>_<type+1>.aar", motion set base + 0x020924A4[type],
  motion base + 0x021710E8[type]); bin/chr_s.bin = FUN_02077CB8). `BattleFighterLink.Support.cs`: deck callback codes 7
  (the object, its life +0x20 = data +6, FUN_0207CF18 / CF78, +0x175, FCE4(0xD), +0x14 = FUN_021579E0), 8 (data +0x1B /
  +0x1AC; +0x1B0 is never written), 10; FUN_02157958 (gauge +0x144, event 0xD, BattleCharaInfo 0x18) and FUN_021579E0.
  `BattleScene.Support.cs`: the support note track (FUN_02158034 → FUN_0215807C commands 2/3/6/0xA/0xB/0xC/0xF/0x10/0x13/
  0x14/0x17/0x18/0x1B/0x1C/0x1E/0x1F and queries 0x40/0x41/0x43/0x44/0x46/0x49, note types 2/3/4), drawing through the
  object manager, the help koma's abilities (`BattleHelpKoma.cs`, FUN_020779CC + FUN_02077768's help loop → the target's
  ability list / HP). CPU: `SupportOffset` reads chr_s as FUN_021751CC does (size · 8, not (size − 1) · 8); support nodes
  no longer feed chr_b params. Tests: BattleSupportTests. Kind 4's targeting (2026-11-30, `Place4`, 0x02169718 with the
  FUN_0216220C sweep) gets +0x33 from deck code 10, which the deck choice mode sends (note command 0 → FUN_02078A04,
  FUN_02076510's choice branch in `BattleDeck.ChoiceStep`; the deck's touch comes from the chara task FUN_02156DDC);
  BattleChoiceModeTests. The other EndChoice callers (2026-12-01, `BattleScene.SuddenDeath.cs`, `BattleFighterLink.SuddenDeath.cs`):
  Battle_Add's sudden-death start 0x0214D858 (FUN_02150318: rules 3 / 7): rank 0 → FUN_02156FA4 (veneer to FUN_02078A30) +
  FUN_0207871C(deck, 1); else FUN_02156FB4 (note task asleep FUN_02155674, EndChoice, hidden, col +0x3C 0x30000000,
  FUN_0215CD2C → 0x1B; the pursuer FUN_02161800 hides it unless its +0x18 is −1) + marker hide FUN_02168660 + FUN_0215200C + FUN_0207871C(deck, 0);
  camera FUN_02152028 / FUN_02152078 (BattleSuddenDeathTests). Since done: the support's GN commands 4 / 5 and effect
  templates (2026-12-15), BattleCharaInfo +0x46 (2026-11-26); FUN_02169344 needs nothing (+0x3A bit 4 is never set). Done 2026-12-16: the note task's group mask
  (FUN_02155658, 0x10 << p) and the deck's ability entries (FUN_020769CC / FUN_02077768 / FUN_02077C0C, `InitAbilityEntries`).
- Items (2026-11-25, agent 3): `BattleMapItem.cs` (BattleMapLoadItem 0x021644C4, task FUN_021650D0 at 0x8A000, items /
  boxes / coins / bomb / strike and their callbacks up to FUN_02166B14), `BattleScene.Items.cs` (load, task, KO / wait / note
  0xB drops FUN_0215D258 / FUN_021585D4), `BattleDirectContact.cs` (FUN_02081DDC on list +0x48 after the guard passes:
  pick-ups → collision +0x40 bit 0x800, +0xE8 / +0x130, +0x172 / +0x173), `BattleFighterLink.ItemPickup` (FUN_02158B20 at
  0x02158B94: heal / gauge, widgets 0x220001 / 0x220003 / 0x220005). Open items are listed in TODO.md.
- Stage gimmicks, grips and trampolines (2026-11-25, agent 4; BattleMapGimmick.cs, BattleMapGrip.cs, BattleFighterLink.Grip.cs,
  BattleScene.Gimmicks.cs): BattleMapGimmick_Create 0x02163188 (12 kinds, task 0x89000), grips (category 8, behind the walls
  until FUN_02166D04 turns them on), list +0xA0 → FUN_020826A0 → kind-2 joint → state 0x10 (hang / climb / hop), trampolines
  (FUN_020805E8 → state 0xF), the quake bit (map +0x3C bit 2 → grounded +0x78 bit 0x10000000 → state 0x15).
- Wall sprites (2026-11-26, `BattleMapWallSprites.cs`, `BattleScene.WallSprites.cs`): FUN_02167E10 makes 2D-layer
  drawables (jus_TagSPDB) under BG1's root, parented to the BG1 map node (BG work +0xC), using the BG1 texture (DSTX
  0x400100, type 6). jus_TagSPDB::vfunc_07 0x02040250 registers a region in the layer list +0x4AC ordered by DrawPrio
  (wall 0x32000, pieces 0x2D000, the map 0xC4000) whose writer FUN_02040B3C writes map entries = block first u16 +
  per-cell u16 data (FUN_02045220) at the node's tile position; the compositor FUN_0203C5AC lets front regions win, so a
  shown wall/piece replaces the stage map's entries (colour 0 included: a broken wall becomes a hole). Hidden = no
  region (vfunc_05 → FUN_0203D764). The port rewrites the BG1 map entries before each draw; every ROM wall is on its
  map's 8-px grid and every wall stage has BG1 in mode 1. No motion or task is attached to the wall sprites.
- The CPU is ov11 (BattleAI.cpp), not ov10:
  Battle_Add loads it with `jus_Overlay_SelectSlot2(1)` when +0x16E is set. `Scenes/Ov11` (2026-11-17/18, three
  subagents + the lead) — the CPU plays: create / bind 0x02173024 / setters, virtual pad and pointer, personality
  (ai_param.bin, index from the player records 0x020B0004 +0x34), AI deck and koma task, root / per-player / state
  tasks, think, attack state 2 (12 steps, command and branch nodes), jump sub-states, probes (real objects in the
  battle's collision engine), navigation (BattleAI_Move.cpp, chr/ai/move files, modes 1–8) and action states 5,
  7–11, the result rating. Wired in `BattleScene` / `BattleAiWorld.cs` (+0x16E, CPU flags 0x020AFEC2, levels
  0x020AFEC4, disable bits 0x020AFECC, devices latched at the frame start, AI tasks after the note tracks).
  Corrections found while wiring (2026-11-18): FUN_02173144 only sets deck +0x24 bit 0 and wakes/sleeps the current
  record's koma task — the deck task 0x91000 always runs (it had been gated, so a human player's position was never
  tracked); the stage contact 0x0207E864 (not an exported function) keeps the floor records collision +0x90 / +0x98
  / +0x9C (cleared per frame by FUN_0207F480) — now translated, the navigation reads them; BattleMapInit clears
  record +0x15 bit 8 when gimmicks are off (0x020AFEBC), so soft friction no longer applies then.
  2026-11-18: task 0x96000 (FUN_0217EE38 + handlers 0x02181A30, `BattleAiReact.cs`: field-object touch, incoming
  attack reading, guard, counter, support wait, Down + A; the AB4C distance argument the decompiler drops was read
  from the assembly; +0x7E latches at 0x1E as in the original). State 7 sub 3 (0x02180D9C) translated from the
  assembly; its choice between three candidates reads stack slots it never wrote and the caller chain's r8; the port
  emulates the original's stack (owner's decision 2026-12-16): logged in melonDS through its GDB stub (breakpoint 0x02180F18, before the adds; JUS.nds and the out.nds savestate, 14 hits in 2 battles: 13 in one JUS.nds battle, 1 in the slot-1 savestate battle), the unset slots always hold the per-player task 0x02173C54's saved r4 (sp+0xC / +0xE = low / high half of the object [[[work +0x20] +0x1A8] +0x10] +0x5C: 0x0220C3E8 / 0x0220C288) and r5 = the AI work (sp+0x10 = its low half; works at 0x02181B08 + 0x10C·p in ov11 .bss, BattleAI_Create 0x02172A60), r6 on entry is the task's non-null r6 and r8 = 0. With those values score 2 (0x1B08..0x1E2C + table 0x0218161C) always beats score 1 (0x0220 + at most 0x60) and score 0 (a negative halfword + at most 0x80), so the pick is candidate 2; Sub7Switch computes the scores from that emulated stack; the pick is the same for both logged addresses and every input (BattleAiSub7Tests, 4 tests). A support record whose attack record is missing makes the original read address 0xC (r0 = 0 at 0x02180E20 / 0x02180E34; no MPU region covers it), a data abort: the port halts there (IBattleAiWorld.Abort → JusGame.Halt). Widened 2026-12-16 from the out.nds slot-2 savestate (breakpoint after 0x02173C84, the task's r4 load, once per battle and player): 5 consecutive J Arena battles gave the same objects every time, player 0 = 0x0220C248 and player 1 = 0x0220C288, so the address is the same for a repeated battle setup; all observed low halves are 0xC248..0xC3E8 (negative halfwords). Only two battle setups have been sampled (the JUS.nds J Galaxy mission and the out.nds J Arena battle); other setups are not covered. Left open (owner, 2026-12-17): other battle setups are not sampled, so the logged addresses stay the only evidence for this sub-state. The support display node's
  offset (`SupportOffset`) is read from chr_s since 2026-11-25; world reads still not modelled are documented in BattleAiWorld (object manager / field
  objects, moving floors, walls, status data, shots, chara +0xC4 / +0x115 / +0x11D, collision +0x88 / +0x8C).
  Test: a CPU player presses buttons and acts within 600 frames (fixed seed, FUN_02030F24).
- Per-area notes from the subagents (attacks, HUD, rules, camera/stage objects, input/params/states) are in their
  files' doc comments. Key corrections: input bit 4 = Left and 8 = Right; state 2 = dash and state 4 = jump;
  the main loop only switches modes on hit-stop.

Scenes 11, 12 and 44 all create `Battle::Battle_Add` (ov06 0x0214CD20). The battle core (collision,
movement, objects, map BG, props, deck) is in arm9_main; ov06 holds the scene layer. ov12 (AL engine) is
swapped out in most battles (`jus_Overlay_SelectEngine` loads the stub ov13 when 0x020AFEA0 ≠ 3);
ov10 (WiFiGame) is resident outside battles with CPUs; when +0x16E is set Battle_Add swaps slot 2 to ov11 (BattleAI) and
the CPU controllers / AI objects (0x02172A60, 0x02173004/14/24, 0x0217319C/F0, 0x0217329C) are ov11 code.

Addresses are ov06 unless marked "main". "(Thumb)" functions are not decoded by the Ghidra export
(their bodies are split into bogus ARM functions); they were read with capstone from the overlay file.

## Entry and create wrappers (main)

| Scene | Create | Battle_Add argument (work +0x154 "kind") | Exit |
|---|---|---|---|
| 11 | 0x0206ECA8 | 5 | 0x0206ECB8: code 3 → scene 0xB, else director +0x17 = 1, scene 9 |
| 12 | 0x0206ECE0 | director +0x80; after exit code 4 (+0x16 set): 9 (kind 1), 7 (kind 6), 8 (others) | 0x0206ED80 (`SceneExits.Exit_0206ed80`) |
| 44 | 0x02070340 | 6 (after FUN_02070878) | 0x02070354: scene 0x2D |

Scene 12's create also fills the battle decks first: FUN_0207069C (kinds 0/2/3), FUN_02070714 (6),
FUN_02070758 (4/5/others). FUN_02070758: count = (+0x83 or 1) + 1; player 0 from (+0x70 source, +0x74
index), players 1.. from (+0x20+i, +0x24+i) of a second block; each through FUN_020708E4.

## Battle_Add 0x0214CD20 (work 0x170 bytes, global 0x02172960)

1. Sound/comm prep: FUN_0207367C(0) if 0x020AFEB9, FUN_0207379C, FUN_02073778, `CommWrap_Loading_Create`,
   FUN_02087F58/48/20; 0x020A0C4D = 1.
2. Work: +0x154 kind, +0x164 exit code = 0, +0x144 main task (FUN_02026F94, priority 0x9A000).
3. +0x16E "uses the ov11 CPU controllers": 0 when wireless (thunk_FUN_0208C51C), kinds 6/7 → 0x020AFEC3 > 0, else 1.
4. +0x158 player count = 0x020AFE90, +0x15C local player = 0x020AFE98.
5. Rule/mode switch on the kind → r6 (rule index into the table at 0x02170EAC, 12-byte rows
   {init, check, result}) and uVar12 (row of the 2-byte table 0x02170D88: pause kind, window kind).
   Default: 0x02170D9C[0x020AFEA0 * 2] = {rule, row}. Kind 1 → row 3; 3 → row 4, rule +4 if 0x020AFEBD;
   4 → rule 8, row 5/6 by player count, 0x020AFEBA = 1; 5 → count 2, local 0, rule 8, row 7; 6 → row 8
   (9 if FUN_02087724() == 2), rule +4 if 0x020AFEBD; 7 → rule 3 (7 if 0x020AFEBD), row 8. Kind 2 forces
   pause kind 3.
6. Main task update: FUN_0214DAA4 (Thumb; kind 5: 0x0214DB94, kind 7: 0x0214DAC0); +0x160 stage id =
   0x020AFE9C (kind 5: 0xD); decks: FUN_02070CA4(i) = 0x020B0134 + i*0x5C (kind 5: FUN_02070D14 =
   0x020AFF4C + i*0x5C; rule 0x16 uses deck 0 for everybody).
   Kind 5 = the deck editor's test battle (0x0214CF96): the opponent is `deck/test/NNN.bin` (FUN_020708E4 source 6 →
   0x020AFFA8, the second temporary deck; index 0x020AFF4A), no teams, items on until the end (0x0214E12A puts
   0x020AFEBB back). Port: `BattleSetup.FromGlobals` (2026-12-29).
7. BG layer setup of both engines (FUN_0203B414 = main layers, FUN_0203B424 = sub layers; FUN_0203D0B4
   mode, FUN_0203D478 depth, FUN_0203CFBC size in tiles, vfunc 0x90 VRAM, vfunc 0x10 priority).
8. Music: FUN_020734E0(0x26 if 0x020AFEB9, 0x25 if 0x020AFF25, else stage table +4); SE archive 0x7A.
9. `ComicDeckCreate(0, count)` (main 0x02075FBC, +0x114) and one deck object per player
   (FUN_02076908 → +0x118+4i, FUN_020769CC(deck, deckData) builds it).
10. `Battle_CharaParamCreate` 0x021614B0, `Battle_CameraCreate` 0x02151BE8, `CommonEffect_Init`,
    FUN_02153BC8, `Battle_MarkerCreate` 0x02167F20 (+0xF0), `Battle_ComicDeckCreate` 0x02152110 (+0xF4,
    the local player's deck on the touch screen; not for FUN_02087724() == 2).
11. Mount chr/ChrBin.aar; `Battle_ObjManCreate` (main 0x02083204, +0x108); `BattleMapInit` 0x02161CB4
    (+0x104); FUN_02161BBC; when +0x16E: `jus_Overlay_SelectSlot2(1)` and ov11 BattleAI_Create 0x02172A60 (+0x128).
12. Per player: start position/facing FUN_02162B60 (map info), controller pair (FUN_02028920/FUN_020208EC
    pad, FUN_020875B0/D8 wireless, or ov11 0x02173004/14 CPU), `Battle_CharaCreate` 0x02156A38
    (+0xDC+4i), marker link, camera target FUN_02151FF4(i, &phys.pos), ov11 AI object 0x02173024
    (+0x12C+4i; level 0x020AFEC4+i, 0x020AFEC8+i, 0x020AFECC+4i).
13. `Battle_PauseWiFiCreate` (+0xD8; the port's rollback session replaces it, `Net/NetBattle.cs`), `Battle_PauseCreate(pause kind)` (+0xD4), `Battle_DemoKoCreate`
    (+0xD0), `Battle_WindowCreate(window kind, local, count, deck)` (+0xEC), `Battle_ObjCtrlManCreate`
    (+0x10C), `Battle_ObjShotManCreate` (+0x110), rule setup FUN_0214F804(work, rule, count), camera on the
    local player FUN_02152078, `Battle_TutorialCreate` for rule 0xC, fade in FUN_02073EBC(2, 1).

## Main loop (task callbacks, set with FUN_02028384)

| State | Address | What it does |
|---|---|---|
| fade-in | 0x0214DAA4 / 0x0214DAC0 / 0x0214DB94 → 0x0214DADC | waits for the fade; FUN_0214D9C8 (top display blend + stage music, table +6), marker, start demo FUN_02153108, FUN_0215FAA8(0) |
| start demo | 0x0214DB20 | waits 0x0217296D, then FUN_0214DA44 (enable HUD/markers/players +0xF5; +0xF5 only gates attacks, FUN_02159D7C, so walking and jumping work before the start) |
| pause wait | 0x0214DB60 | waits 0x0217296C, then the main state |
| main | 0x0214DBCC (Thumb) | frame counter 0x020A0F10; hit-stop counter work +0x168 (FUN_02083810(1), FUN_02162D18, FUN_0216AC78, FUN_02168CCC, per-player FUN_02156F6C) or the normal frame (FUN_02083810(0), map FUN_02162D28, shots FUN_0216ACA0, obj ctrl FUN_02168CE0, players FUN_02156F6C(.., 0)); rule check `work[0]()` (FUN_0214F948); on end: FUN_0214F938, pause off, KO state 0x0214DDBC; comm error FUN_0214DEEC |
| KO / end | 0x0214DDBC … → FUN_0214DF14 | stop the main task, sleep the world task |
| end wait | 0x0214DF64 | FUN_02026FD0(task, 0x14) (wait, inferred) |
| fade out | 0x0214DF88 | FUN_02073EBC(3, 1) |
| fade wait | 0x0214DFB0 | code 0 and rule result (FUN_0214F950) 0 → code 4 |
| cleanup | 0x0214DFFC | destroys everything in reverse |
| leave | 0x0214E11C | director +8 = work +0x164; music fade FUN_0207367C(0), FUN_020735E4 |

Compared with the original in melonDS (2026-12-29):
- The world (battle +0x140) sleeps for good from the KO frame (0x0214DE1C) or FUN_0214DF14 on: characters, camera, items, shots, markers, deck and HUD window stop, and the window never slides out. Port: `BattleFlow.WorldAsleep`.
- The start and end strips (0x02153570 / 0x021536D8) run along the screen until counter 0x6B, then leave up and down (FUN_02153684).
- Marker task FUN_021686D8 (0x84000) runs before the characters, so it shows their last positions with the last camera. The local player's marker pulses from the start demo on (FUN_021683B8 at 0x0214DAFE) until the battle begins (FUN_021683E4 at 0x0214DB3C). Rules of FUN_02150F68 show symbol counts instead of ranks.
- The HUD bars use the texture's palette 1 (part list +0x28, 0x0215537C); their quads are placed by `Engine/FlatPolygon.cs`.

Exit codes (work +0x164): 0 battle over (result ≠ 0); 1 quit (pause case 5, comm error FUN_0214DEEC);
2 deck select (pause cases 6/7); 3 retry (pause case 8; also FUN_0214EA40 when 0x020AFF4A changes);
4 battle over with result 0 (scene 12 again via director +0x16).

FUN_0214F950 (result): `0x02170EB4[rule * 0xC]()` and, per player, FUN_020789C0(deck) → 0x020AFEEE + i
(stage work +0x12 + i), which the result scenes read.

## Subsystems

| Area | Functions |
|---|---|
| Rules | table 0x02170EAC (init/check/result per rule), FUN_0214F804 setup (time limit 0x020AFEAC or 0x116F for rules 3/7), FUN_02150F64 default check |
| Camera | Battle_CameraCreate 0x02151BE8 (two nodes), FUN_02152078 (target = player), update FUN_02151E2C (quarter-step ease, node A = (0x80 − x, 0x78 − y), quake +0x2A with MT19937 FUN_02031070) |
| Character | Battle_CharaCreate 0x02156A38 (work 0x1F0): task FUN_02156DDC, deck hook FUN_021574CC, object FUN_02083624 → callback FUN_021570EC, position FUN_02157024 (pos &lt;&lt; 4 into the node or the physics object), pursuer FUN_02161608, note track FUN_021553E0, state setup FUN_02157114 / 02159C90 / 0215D2E4 / 0215DA64 / 0215DDEC / 021586D0, input FUN_021610D4 |
| Character data | Battle_CharaDataInit 0x0215F050, FUN_0215F3E0 (battle koma 0xA2, support 0xA1), FUN_0215F540, FUN_0215F578 (CharaData_Create main 0x02074580 → FUN_02074728 battle / FUN_02074CF4 support (types 1–2; type 0 help: none), Battle_PrmDataInit 0x021702BC from 0x021714A4[type]) |
| Physics / collision | main: Battle_MoveManCreate 0x02082A38, Battle_ColManCreate 0x0207AD3C, Battle_ColObjCreate 0x0207AEDC, Battle_ColJointManCreate 0x0207BD40, Battle_ColPrmManCreate 0x0207C4C0, Battle_ObjManCreate 0x02083204 |
| Hit / damage / shots | Battle_ObjShotManCreate 0x0216A7BC, Battle_ObjCtrlManCreate 0x02168B88, Battle_CharaPropInit main 0x0207AA7C |
| Map | BattleMapInit 0x02161CB4, BattleMapBG_Create main 0x02083FCC, BattleMapMoveFloorCreate main 0x02085704, BattleMapLoadItem 0x021644C4, BattleMapGripLoad 0x02166B48, BattleMapInitWall 0x021671E8, BattleMapGimmick_Create 0x02163188 |
| HUD | Battle_WindowCreate 0x02153F68, Battle_MarkerCreate 0x02167F20, Battle_ComicDeckCreate 0x02152110, Battle_CharaInfoCreate 0x0215FFE0, Battle_DemoKoCreate 0x021537E0, Battle_PauseCreate 0x0214E388 (menu FUN_0214EC78), Battle_PauseWiFiCreate 0x0214F524 (replaced by the rollback session), Battle_TutorialCreate 0x02150FA0 |

## Battle logic (in progress, 2026-11-10)

Character task FUN_02156DDC (chara work 0x1F0; per player, set by FUN_02156F6C: hit-stop frames use
FUN_02156F48 instead):

1. Input FUN_02161134 → the controller callback at chara +0x1C+8. It fills +0x6C (pad bits; 0xC =
   left/right, 8 = left), +0x88 / +0xA0 (status ids checked by FUN_02159930/10/D0: 0x22, 0x15, 0x1E).
2. Unless state 0x1B: deck bytes (+0x74..+0x76 → deck +0x5F3..), FUN_02077BB4 by +0x6C bits 0x4000/0x8000,
   FUN_02158B20, FUN_0215C278, FUN_0215C360, FUN_0215A978 (damage/invincibility), FUN_0215EF24 (counter +0x102).
3. **State machine** FUN_02159CC4 (`BattleStateSlot`): +4 current, +8 exit, +0xC/+0x10 requested state/exit,
   +0x14 flags (bit 0 = entered), +0x18/+0x19/+0x1A ids. Requests: FUN_02157494(chara, id, state, exit,
   flags) = FUN_02159D34 + deck object +0x56C +0x3C bit 2 from flags bit 0x10.
4. Position out: deck +0x56C (+0x16, +0x18) → FUN_0215F0FC (CharaData), stats +0x176..+0x17C.

States (id → state function, exit). These come from the 28 FUN_02157494 call sites, read from the assembly:
0 stand 0x0215D3B4 / 0x0215D530 · 1 walk 0x0215D760 · 2 jump 0x0215D91C / 0x0215DA48 · 3 0x0215EAEC / 0x0215EED8
· 4 0x0215DBA4 · 5 0x0215E2DC · 6 fall 0x0215DF18 / 0x0215E0C8 · 7 0x0215E118 / 0x0215E1CC · 8 0x0215AF34
· 0xD 0x0215D564 / 0x0215D6D4 · 0xE 0x0215DD48 · 0xF 0x0215E4AC · 0x10 0x0215E5C0 / 0x0215E724 / 0x0215E854 /
0x0215E94C · 0x11 0x0215BDF0 · 0x12 0x0215BE34 · 0x13 0x0215BF34 · 0x14 0x0215C090 · 0x15 0x0215C2F8 · 0x16
0x0215BFF0 · 0x17 0x0215C488 · 0x18 0x0215CA44 / 0x0215C704 · 0x19 0x0215CC54 · 0x1B 0x0215CD84 (+ 0x02159EF8,
0x0215C5D4 with no id).
- Stand (0): on entry FUN_0215D53C resets the air counters; it then tries, in order: fall (FUN_0215DEC8: not
  grounded → state 6), attacks FUN_02159D7C(2) and (0), FUN_0215DCAC, FUN_0215E9A0, FUN_0215DB50,
  jump FUN_0215D860 (+0x1D4 jump-input check; air jumps +0xD8 max / +0xD9 count), walk FUN_0215D6F8 (left/
  right or status 0x15/0x1E → state 1); motion set FUN_02157450(chara, n) (0 stand, 1 walk, 2 jump, 7/8).
  FUN_02157450 first resets the props (FUN_0207A878: every work's count 0), then FUN_0215F278 → FUN_02023894 →
  FUN_0201C170 → controller vfunc 0xD4 = the binder 0x0201F11C, which applies the new motion's constant tracks at once
  and ends with vfunc 0xCC = 0x0201F734 (keyed tracks at time 0). So the collision rects are back before the engine
  pass of that frame (`Fighter.PlayMotion` → `ColProps.Apply(…, 0)`, 2026-11-25); without it a rider on a moving floor
  lost the floor contact every time its landing motion restarted.
- Walk (1): the same checks, then FUN_0215EF58 → FUN_0215EFC0(chara, speed, 1). The speed comes from
  FUN_02158A68: +0xB8, ±25 % for +0x88 = 8 / 0x24, −70 % for +0xA0 = 0x16. It goes into the move object's input
  vx (sign by direction, the facing via FUN_02083950). Without input it returns to stand (FUN_0215D2E4).
- Grounded = collision object +0x78 bit 2 (FUN_0215D904). Motion end = +0x90 bit 0x10000000 (FUN_02155620).

**Move objects** (BattleMove.cpp, translated in `BattleMove.cs`): see `BattleMoveObject.Step` =
FUN_02082E10, read from the assembly because the decompiler drops its stores. Gravity is the manager's
+0x2C; **the code that sets it is not found yet**. Jump states write an input vy (+0x2E, e.g. 0xFB43); the
collision-parameter callback 0x0207D9AC zeroes vy on contact.

**Stage collision** (translated in `BattleStageCollision.cs`, tested on bg_op):
- The collision-parameter update FUN_0207F480 sorts objects into category lists, then runs the passes
  FUN_0207FBD0 / 02080C70 / 02080E5C / 020801FC / 02080510 / 020805E8 / 020802D0 / 02080C28. Callbacks sit at
  +0xFC…+0x148.
- In battle, FUN_02161BBC replaces those callbacks with the battle versions (pointers at ov06 0x02161C68):
  +0xFC 0x0207E664, +0x100 0x0207F050, **+0x104 0x0207E864 = stage contact**, +0x108 0x0207F2CC, +0x10C 0x0207E018,
  +0x110 0x0207E06C, +0x114 0x0207E280, +0x118 0x0207E2B0, +0x11C 0x0207E2C0, +0x120 0x0207E318, +0x124 0x0207E338,
  +0x128 0x0207E4C8, +0x12C 0x0207E4D8, +0x134 0x0207E5FC, +0x138 0x0207E2E0, +0x13C 0x0207E5B8, +0x140 0x0207E4FC,
  +0x144 0x0207E148, +0x148 0x0207E634. The generic +0x104 0x0207D9AC is only the world clamp (y 0…512 px, x 64…960 px).
  Only +0xFC / +0x100 / +0x104 are passes (FUN_0207FB60); the rest are queries made through the wrappers
  0x0207D1A8… on demand. Status 2026-11-25: +0xFC walls, +0x100 edges (`BattleStageEdge.cs`), +0x104 contact,
  +0x10C / +0x110 / +0x124 / +0x144 (AI world, floors), +0x114 (shots' FloorY), +0x134 (shots' conveyor) are ported
  where their callers are. +0x108 0x0207F2CC (a sweep of list +0xB0's records that sets +0x78 bits 0x1000000 /
  0x2000000 on a wall facing the motion) has **no caller** in any export or in the ARM9 / ov06 / ov10 / ov11 / ov12
  code (byte scan for `ldr rX,[rY,#0x108]` + `blx/bx rX`: only unrelated vtable calls), so it is not translated;
  +0x120 / +0x128 / +0x12C / +0x138 / +0x13C / +0x140 / +0x148 are translated only where a ported caller needs them.
- The edge pass 0x0207F050 (`BattleStageEdge.cs`, 2026-11-25): list +0x90 = objects grounded the frame before (+0x78
  bit 0x20 after FUN_0207F480's rebuild & 0xECBFC800 | (& 0x30F) << 4, which the fighters now get too —
  `BuildEdgeListAndRebuild78`); +0x88 / +0x8C = distance to the floor record's left / right end (through linked
  neighbours 0x02162DC4 / 0x02162E0C), +0x78 |= 0x8000000 within 4 px (never cleared), and with +0x78 bit 0x4000000
  objects moving outwards are held on the record (x clamped, move +0x34 0x40 / 0x80). Read by FUN_020838C4 (note
  condition 3, note type 1 sub 7), the CPU's sub-state 2 and FUN_0216E730.
- Grid: stage .bin map info (u32 +4) +0x34. Cells are 8 bytes, 16×16 px, 0x40 per row:
  {s16 record, u8 kind, u8 flag (0 = collides), u16 left, u16 top}. FUN_02161BAC gives the index;
  FUN_0207E050 gives the kind at a point.
- FUN_0216220C: the swept three-corner DDA, with push-back and slide.
  - Kind tables (ov06): pass-through 0x02171558 (kinds 4, 5, 6, 12 = one-way platforms), block-from-below
    0x02171528, floor-contact 0x02171548, solo floor 0x02171568, wall flag 0x02171578.
  - Corner order 0x021714E8, masks 0x02171524. All are exported in the JUS tables (`battleCollision`).
- 0x0207E864: the body box = collision object +0x70/+0x74 (current/previous: the first collision box from
  the motion, else the default 0x02092E50 = {0, −8, 4, 8}), x ±4 px. It sets +0x78 bits: 1 ceiling,
  2 grounded, 4/8 walls, 0x100 solo floor, 0x400 wall flag, 0x400000 kind-7 pit; stops velocity into the
  surface; floor record +0x15 bit 8 → soft friction; floor records +0x90 / +0x98 / +0x9C; the conveyor push (kind 6,
  FUN_02162A1C: move +0x38 = ±0x0209FED8[conveyor +2] by conveyor +3, not with +0x78 bit 0x200000; 2026-11-25); the
  sweep result dropped for objects with +0x34 bits 0x1000 | 0x200 and a record with +0x18 bit 2. The attached objects
  of collision +0x28 (0x0207EB90…0x0207EC40) are `BattleColJoints.ContactBits` (2026-11-26).
- Move object allocation FUN_02082C34 (from the assembly): position, friction x 0x20 / y 8, max speed 0x20,
  flags 1 | 8 (| 0x200 when the manager is frozen).

**Gravity** = move manager +0x2C = **0x29**, stored by Battle_MoveManCreate at 0x02082B68 (+0x2E = 0x20
at 0x02082B70). The decompiler drops these stores; they were found with an assembly scan. Note type 6
toggles an object's no-gravity flag 2.

**Note track** (BattleNoteTrack.cpp, Battle_NoteTrackCreate 0x021553E0, update FUN_02155688): each motion
frame dispatches the motion's note events through the handler table 0x0217200C by **type**
(record byte 1, types 0–4), then each type's sub-table by **subtype** (byte 0); there are also 7
conditional slots at 0x02172040. Records are {u8 subtype, u8 type, args…}. Notes are the ALMT keyed track
named "NoteTrack"; property names are in the motion set at u16[0xC + 4·targets + 4·motions + 2·i]. The
engine finds "NoteTrack" and "Marker" by name (FUN_0201EB60). A key is {u16 frame, u16 offset to a group
{u16 count, u16 offsets}}, all in halfwords from the key (FUN_02020064 / 02020258), and the notes passed
between the previous and current time are dispatched.
- Type 0 (0x02172084, 30 subtypes), type 2 (0x02171FEC), type 3 (0x02172000) and type 4 (0x02171FF4) are
  actions: effects, sounds, attacks (not read yet).
- **Type 1 = movement** (0x02172020): sub 0 stop (held velocity off, vx = vy = 0, move flag 0x1000);
  sub 1 gravity off/on (move flag 2); sub 2 FUN_02155604 toggle; sub 3 velocity now (vx = s8·0x20,
  mirrored by facing; vy = s8·−0x7E); sub 4 hold a velocity for N frames (+0x9C/+0x9E/+0xA0 → move
  +0x2C/+0x2E each frame); sub 5 / sub 7 watches (+0x90 bits 0x10000 / 0x40000): FUN_02155688 tests +0x78 bits 4 / 8 (walls) and
  FUN_020838C4(obj, 0x400) (within 4 px of the floor edge) after the notes and fires FUN_021567E8 once (vx = vy = 0,
  held vx negated, facing turned round; latches 0x20000 / 0x80000) — ported 2026-11-25 (`BattleNoteTrack.Watch`);
  sub 6 FUN_0207D11C toggle.
- Use across all 474 battle motion sets with notes: type 1 subs 0–4 = 1837 / 660 / 1238 / 1567 / 426;
  type 3 sub 0 = 3909; type 4 sub 0 = 3228.

Translated in `BattleNoteTrack.cs` (2026-11-11), tested on bb_b_01:
- reading the notes;
- type 1 (movement), including the held velocity; types 0/2/3/4 are raised as events;
- the body box from CollisionRect0 (target 0) as {x, y, half-w, half-h} (rect → box conversion inferred).

`AlmtMotionSet` gained `PropertyNames`, `PropertyIndex` and `MotionTracks` (all targets, cumulative blocks
from version 2).

Battle motion sets (targets SP01, GN01–03) also have the properties CollisionType0/1, CollisionEnable0/1,
CollisionRect0/1, 2DPos, Marker, EffectFlags, ParentLink, DrawPrio, GenerateID and TextureID.

The motion also supplies the body box (+0x70/+0x74). The jump launch (state 4, frame 4) sets vy 0xFB43, or
+0xBA with bit 0x20; fall (state 6) uses +0xB8 for air control and goes back to stand when grounded.

Next:
- the note types 0/2/3/4 (effects, sounds, attacks) and the 7 conditional slots 0x02172040;
- the controller → +0x6C mapping (FUN_02028920);
- the character parameters (+0xB8 walk speed …, Battle_PrmDataInit 0x021702BC);
- then the stand/walk/jump/fall states, with the motions.

## Data path: selection → participants

1. Deck select / story setup fills 0x020B0134 + i*0x5C (FUN_020708E4: save decks 0x020B0DBC, or
   deck/Deck.aar "deck/&lt;group&gt;/NNN.bin").
2. FUN_020769CC orders the deck's koma into the deck object's list (+0x558): flagged battle koma first,
   then kind/row/column order (`Ov06Deck.BuildOrder`).
3. FUN_0215F3E0 registers the list's battle koma (deck entry +0x40 = koma +6 == 0) and support koma;
   FUN_0215F578 creates each CharaData (type = koma +8, character = koma +7) and makes the first current.
4. CharaData FUN_02074728: base = arm9 0x020924B4[character] &amp; 0xFFFF00 — derived from koma.bin in
   `Ov06KomaTable.BattleCharacterBase` (series &lt;&lt; 14 | rank &lt;&lt; 8; verified for all 74). Archives
   "chr/" + name (ChrArc.aar) and + "c.aar"; type variant "_" + (type + 1) (0x0209F198); sprites base
   (2D OBJ, DSTX 0x83 with the FFL4 texture of the same id), base + 0x40 (3D display), base + 0x41..0x50,
   base + type*0x20 .. +7 (variant), base + off(type) (variant main sprite, off = 0x0209249C[type]),
   motion set base (ALMT, 4 targets SP01/GN01–03, ALOD node tree), SP01 node with bank base.
5. Stage: stage id → name/music table arm9 0x02092D08 (not derivable from NitroFS; `IOv06StageTable`).

## Formats

- stage/&lt;name&gt;.bin: u32 offsets {+0 BG layer records, +4 map info, +8 0x18-byte records (count map
  info +0x2E), +0xC walls}. Layer record {s16 x, s16 y, u16 size, u8 priority, mode, depth, VRAM, anim
  count, anims}; anim kinds 0/1 palette (CommonPaletteAnime), 2/3 sprite strips, 4 priority swap, 5 object.
  Map info: +8 x[4], +0x18 y[4] (24.8 px), +0x28 facing[4], +0x2C wall flag, +0x2E record count.
- stage/&lt;name&gt;.aar: maps 0x400000–0x400003 (ALTM format 7, `Ov06PackedMap`), images 0x400100 (DSTX
  with an embedded DSIG), 0x400101 (4bpp), 0x400102 (8bpp).
- stage/&lt;name&gt;.mob: u32 offsets to moving floors, items, grips. .cam: camera data (not read).
- ALTM format 7: row offset table + pattern runs (see `Ov06PackedMap`).

## Open questions

- Stage → name table (0x02092D08) and its music: answered 2026-11-10 (JUS tables, `arm9tables.json`).
- Character table bit 0 (CharaData +0x8E): answered 2026-12-16. FUN_0207506C (from the object facing FUN_02083950, the
  create callback FUN_021570EC → FUN_02157024, and the support create 0x02168CF4; FUN_021690CC makes the support object's
  +0x20 its CharaData) sets drawable +0x4C = 0, or half the bank's cell count when flipped (FUN_02032748 → bank +0x1C +4,
  FUN_02043678); the OBJ writer 0x0203F5C8 draws cell +0x4A + +0x4C. Battle characters 14 / 23 / 36 / 45 and help 11 / 20 /
  21 / 44 / 51 / 64 / 67 / 119 / 123 (`Ov06CharaSprite.SetFacing(left, swap)`, BattleFacingSwapTests).
- The battle's initial character state/motion: answered (Battle_CharaCreate's FUN_0215D2E4: stand, motion 0).
- BG layer modes 1/3: answered 2026-12-16. The stage records use mode 1 (text) for layers 1–2 and mode 3 (extended affine)
  for layer 3 of most stages; FUN_0203DB44 picks GX mode 3. The streamer jus_Class_0209b79c::vfunc_07 0x0204781C builds
  the affine matrix from FX_Inv of the layer node's matrix diagonal, and no battle code scales or rotates the stage
  layers or the camera (the only ov06 scale callers are the hit report 0x02153CE8 and 0x02168488), so the matrix is
  identity. All three layers get overflow = 1 (vfunc 0x94(1) in BattleMapBG_Create) and 64 × 64 tiles. Inside the map a
  text drawing gives the same pixels. Past a streamed map's edge (most maps are 176 × 128 tiles, streamed into the 64 ×
  64 ring by FUN_0203C5AC, which clips the written area to the map rectangle) the ring keeps older tiles; translated
  2026-12-16 (`BattleStageRing`: window [a, a + 48) with a = (HOFS / 128)·16, cell = tile & 63, cleared to entry 0).
- Draw order between the stage layers and the OBJ characters: answered 2026-11-26 (`BattleDrawOrder.cs`): the
  characters are OBJ priority 2 (DrawPrio 0xA2000), the stage layers priority 2 or 3, so the characters are in front of
  every stage layer, and the 3D layer (BG0, priority 1: effects, HUD, shots, gimmicks) is in front of both.
- The pause menu item → exit code mapping, and the rule result functions: answered (`BattlePause.cs`, `BattleRules`).
- Grab joints (2026-11-26, agent 6, `BattleColJoint.cs`, `BattleScene.Joints.cs`, `BattleFighterLink.Joints.cs`): joint
  kind 1 of BattleColJoint.cpp (kind 0 = moving floors in BattleMapFloorCol.cs, kind 2 = grips in BattleMapGrip.cs).
  Attack record bit 12 → +0x14 0x1000000 (grab), bit 14 → 0x2000000 (join) (table 0x0209FD44); record +0x18 0x2000 /
  0x10000 (bits 19 / 20) set the victim's +0x40 0x80 / +0x44 2. FUN_02080F14 / FUN_02081DDC → FUN_02081AB0 (lists +0xB8 /
  +0xC0), FUN_02082780 (thinning, RNG bit 3) / FUN_02082984 after FUN_020826A0 → FUN_0207BF50 (victim frozen: move +0x34
  0x400), FUN_0207C190's kind-1 loop (0xA2000, after kinds 2 and 0; a release ends the loop — also fixed in the grip
  loop), FUN_0207C070 / FUN_0207D418, FUN_02080F14's filters (+0x64 immune to 0x1000000; already joined → not applied;
  a landing hit releases +0x40&6 / +0x64 / +0x28 unless +0x44 bit 2), FUN_0207FBD0's joint check (+0x44 bit 2: only the
  holder hits), the stage contact's attached-object pass, FUN_0207FB60's FUN_0207CCD4 for released objects. Character:
  damage state 0x0215AF34 → 0x0215B568 with v = 0 while held, 0x0215B648 waits while +0x28 ≠ 0; pit FUN_0215C360 /
  0x0215C488 / 0x0215C5D4 and state 0x15 release; note condition 10 / code 0x48; shot record flag 0x400000. Test:
  BattleColJointTests (a real grab: op_b_04 motion 0x2B holds the opponent about 100 frames). The shared 0x80-joint pool
  (0x0207BD40, recycled by FUN_0207C3A8) is `BattleJointPool` (2026-12-16); FUN_0207D858 (record removal) done 2026-12-15.
  A join on an empty pool links a null joint into both +0x28 lists (FUN_02082780 / FUN_02082984); the stage contact
  0x0207EBA8, FUN_0207FBD0 and FUN_02080F14 then read address 8 / 0x10 (no MPU region below 0x01000000: data abort) and
  FUN_0207D418 loops on it (FUN_0207C070(0) returns), so `BattleColJoint.IsNull` halts the game (`JusGame.Halt`, 2026-12-16).
- Note command 0x21 (0x02157E14, 2026-12-16): the slot-+0x84 shot (record type 0xD = type 13, the only shot with its own
  note track at object +0x18) jumps to a Marker key through its controller's vfunc 0xEC (`BattleShotNode.JumpToMarker`).
- Pursuer snap FUN_02161888 (2026-12-16): after FUN_02157024 in the KO states 0x0215C488 / 0x0215C5D4 / 0x0215C824 the pursuer
  snaps to the character at its next step (+0x28 = 1) and takes its flip (`IBattleKoWorld.SnapPursuer`).
- Shot node rotations (2026-12-16, `BattleShotRotation.cs`): FUN_0216DE40 (types 16 / 18), 0x0216F7AC (type 21),
  FUN_0216C028 (segment head + path angles) and 0x0216CB04 (record +0x34) call FUN_02023738, which gives the node the
  rotating transform (0x0202A6B8; vfunc 0x5C 0x0204B8DC, matrix vfunc 0x4C 0x0202A7C0 → FUN_02019F00 cos/sin). The 3D
  writer 0x01FF804C then rotates each part's corners and, with 0x020A0C4D (Battle_Add), insets the texture coordinates
  (`Ov06CharaSprite.DrawRotated`). A type-16/18 create whose object failed reads [0 + 8] in FUN_0216DE40: halts.
- Shot shadow (2026-12-16, record flag 2): FUN_0216ECE4 = FUN_0206C7FC(args +0x18 = record +0x10, 0, 0, 0) re-parented
  to the shot node (FUN_021544C8 → vfunc 0xD4), drawable flip = args +0x1C. Type 7 (0x0216DF50 → +0x34; 0x0216E1C0
  shows it while +0x78 bit 2); the FUN_0216F100 types (+0x48, range +0x4C = record +0x1D): FUN_0216F398 hides it on a
  wall contact (+0x78 bits 4 / 8), else dy = (FUN_02083788 − y) >> 8 must be 1…range and sets its transform +0x10 =
  dy << 12. FUN_0216EA84 flips it on a bounce; 0x0216E39C / 0x0216F99C delete it. Only bl_s_04 record 13 (type 7,
  0x17843F, a looping motion) has the flag. Looping effects (+0x32 bit 1) take FUN_0201BDEC's wrap branch and are not
  destroyed at the motion end (`BattleEffect.Loops`).
- Hit-stop task groups (2026-12-16): FUN_0214DBCC sets the world mask 0x0FFDF900 | 1 << mover (FUN_020316E4); objects
  run while mask & (group | 0x80000000) ≠ 0 (FUN_02027EDC / FUN_02027E7C). Groups: fighters / KO popups / status icons
  1 << p, support notes 0x10 << p, gimmick nodes 0x400, map/item and gimmick tasks 0x20000 (`BattleHitStop.Runs`).
- Shot fade squash and node groups (2026-12-16): FUN_0216AF04 (record flag 0x2000) steps +0x2C and sets the node scale
  x / y from the .bss tables 0x021729F8 / 0x02172A20 (filled by immediates in that function); at step 8 x = 0, the node
  is hidden and the shot ends. The segment fade FUN_0216CD9C uses scale y 0x02172A48 (FUN_02171A04). Drawn through the
  3D writer's unrotated scaled path (MTX_SCALE 0x01FF82F0). Shot / segment / spray nodes copy the shooter node's group
  & 0x7FFFFFFF (FUN_0216ACC8 / FUN_0216C5F0 / FUN_02170B84); type 13's note track has 0x1000 << p (FUN_02155634).
- Element pre-handlers (2026-12-16): the damage state 0x0215AF34 plays SE 0x7A / 0x021713D8[element] on its first frame
  and runs 0x02172190[element] every frame (`BattleHitReaction.ElementFrame`).
- Status 0x1C picture (2026-12-16): chara +0xB0 (FUN_021586D0, screen (128, 96)) plays the attacker's +0xB4 motion
  (0x021596E0; `BattleFighterLink.StatusPictureFrame`), hidden at the slot-1 end (FUN_0215911C).
- Draw groups (2026-12-16): a widget's drawable +0x38 is the widget (0x02021848 → FUN_02021FF4 → 0x02014604), so the
  draw walk 0x02031EAC filters by the widget's update group against display +0x4C = (battle +0x14C & +0x150) | 0x800
  (FUN_0214E284). A new widget takes world +0x254 = 0x80000000 (ctor 0x02027034), a clone its template's (0x0202716C),
  and the node-tree vfunc 0x94 FUN_020249D0 sets every child. Applied (`BattleScene.DrawGroupVisible`) to fighters /
  pursuers / status icons 1 << p, supports 0x10 << p, gimmicks 0x400, effects 0x100, the +0xB0 picture 0x800 and shots
  (the shooter's); untraced drawables are always drawn.

### CPU and item parity follow-up (2026-12-04)

- FUN_02177C60 / FUN_02178250: retain native route search and moving-floor link rebuild; safely stop or replan when a floor contact or link disappears instead of following an invalid/stale route. Bound scratch rows to 0x18 entries.
- FUN_0217F9A8: use the original grounded/pit-contact gate for item approach. Stable field-object identity follows the object lifetime.
- FUN_0207B414: latch support-probe pixel coordinates in the collision task; AI reads the previous collision pass. Supply fighter +0xC4, +0x115 and +0x11D from live combat state instead of placeholders.
- FUN_0201F7EC / FUN_0201F11C: restore FF8n -> FF0n marker loops, one-shot bypass bit and immediate motion collision binding. Re-evaluate collision/generator tracks on automatic marker jump.
- BattleMapLoadItem: create initial boxes before fighters, matching native initialization sequence.
- Verified: 108 authored movement profiles over 36 stages; 36-stage CPU movement smoke; moving-floor graph rebuild using authored type limits; 34 collectible variants through live contact/removal; J Power and symbol score exactly once; bomb expiry/explosion/removal; marker loop/release.
- 0x02180D9C's unset stack is emulated from melonDS logs (2026-12-16; see the CPU notes above). No frame-by-frame DS reference comparison; full cross-platform route completion and every pickup effect not independently established.

### Gaps closed (2026-12-29)

- Motion time: `Engine/SpriteActor.cs` `SpriteMotionTime`. Flag +0x28 (vfunc 0x68 / 0x70 / 0x6C) is "asleep": FUN_020123D8 takes the motion off the run list, so time stands still. The end of a motion sets it, and 0x0215B0EC for the frozen state 0x12.
- One-hit boxes: box +0x18 bit 0 (data flag 0x20) switches its node off when it hits, clashes or is guarded (FUN_020809C8 / FUN_02081DDC); FUN_0207F480 then sets +0x40 bit 0x200, which ends a shot (FUN_02083D70).
- The special 0xC: touching the battle koma in play → deck callback code 4 → +0xD1 → FUN_0215A720. Koma touched after that are lined up (FUN_02077E70), the cancel window switches to them (FUN_02076510, koma flags 0x10 / 0x20); the first koma again ends it in 0xD / 0xE for a gauge level. FUN_02078A70 at the exit 0x0215A6AC.
- FUN_02157494 flag 0x10 locks the koma in play (+0x3C bit 2): a touch during an attack or damage is queued (FUN_02076510). The hook was empty before, so koma could be switched in the middle of a hit.
- Note commands of FUN_02157A44 in `BattleScene.CharacterNotes.cs`: 6 turn, 9 arm (0x0215C034; the next hit starts state 0x14 and the character's own effect), 0x11 gauge for the others (+0xE2, FUN_02158668), 0x12 next battle koma, 0x13 benched koma get up, 0x14 items strike, 0x16 walk, 0x1D forget the buffered attack, 0x20 benched koma's HP.
- Collision notes 1/2 (stop at the floor's edge, +0x78 bit 0x4000000) and 1/6 (pass floors, FUN_0207D11C); camera quake (8, 4, 8) when a knocked-down character lands.
- Known leftovers: shot type 25 past the last pool slot, a floor neighbour −1 in `BattleStageEdge.cs`, CPU sub-state 0x02180D9C (owner).

### Stand-ins replaced (2026-12-30)

- Hit report 0x02153CE8 (`BattleHitReport.cs`; callers FUN_02080F14 and FUN_02081DDC): the sound and the two effects of a landed hit, from the attack record's +0xE (burst: sound 0x02171E2C, effect 0x02171E6C by kind) and +0xF (mark 0x240000 | n, 0x20 px higher, colour 0x02171E0C by +0x11, scale 0x02171E1C by +0x10). From 0x40 on both name a record of the attacker's chr/effect file (PrmData +0x14), with its sound in the archive slots PrmData +0x18 = {−1, 0x7A, koma +0x1E, koma +0x20} (Battle_PrmDataInit 0x021702BC, FUN_02157314). The collision object keeps the PrmData at +0x6C (`BattleHitObject.Works`). The colours and scales are filled at run time by the static initializer 0x021716C0.
- Training (rule 8): Battle_Add ends with FUN_0214F07C (0x0214D904), so the CPUs start with the mode of option 0, which does nothing (`BattlePause.ApplyCpuLevel`).
- HUD window: it reads the battle work itself (+4): kind 1 FUN_0215465C +0xB8 / +0xBC / +0xC4 / +0xC5, kind 2 FUN_02154788 +0x1C / +0x20; the sprite 0x5F0036 shows while the local character is armed (+0x11D bit 1, FUN_021548BC).
- Pause menu: FUN_0214F038 = trigger | the pad's repeat bits (+0x28), counted every frame (`PadRepeat`).
- Compared in melonDS (2026-12-30): a three-punch combo in training gives the same fighter states in 51 of 52 frames (the port starts one frame earlier). With both random numbers seeded alike the hit point is the same (FUN_02080D28 picks it at random) and the effects lie on the same pixels, except a few edge pixels of the mark at scale 0.8. The HUD with set scores and the armed bit is equal pixel by pixel; Down held for 40 frames moves the cursor 8 times in both; the training CPU keeps its place in both.

### Compared frame by frame in the tutorial levels (2026-12-30)

Every character's ground and air attacks, held keys, all 372 support koma and koma switching, with the same random numbers in both programs (`harness/melonds/fight.py`: position, speed, motion time and every collision box of each frame). Found and corrected:

- **Motion time.** Starting a motion (FUN_02023894 → 0x0201F11C) applies its constant tracks at once and evaluates the keyed ones at time 0. The motion task (0xA0000) evaluates at the current time and advances afterwards. Setting the time (0x0201F9B8 vfunc 0xB8, 0x0201BFF0 vfunc 0xBC, the marker jump 0x0201F93C) evaluates at once, but does nothing when the time is already the wanted one.
- **Position.** The collision objects read the display node (FUN_0207AFDC in FUN_0207B414, 0x9D000), which gets the move position only at 0xA6000 (FUN_0208317C); +0x34 / +0x36 are latched only while the object has works. The hit point FUN_02080D28 uses these latched positions, and draws no random number for an axis whose overlap has no width. A "2DPos" track moves the node until 0xA6000.
- **Body box** +0x70 / +0x74: the first box, or any hurt box (FUN_0207D440). When its node goes, it points at the empty box 0x02092E50 (FUN_0207D858), so only a hurt box takes its place.
- **Koma.** One display node per battle koma of the deck (FUN_0215F138, FUN_0215F578): the CPU's probes stay on the node they were made for. Characters with a tree of their own have two nodes (CharaData +0xC, +8; FUN_0215F364). The type is the koma's own (FUN_02076E38 / FUN_02077C0C / FUN_02077CB8); +0x44 and the type rates +0x184 / +0x186 follow it (FUN_02157114).
- **Hit.** 0x0215A978: +0x40 bit 0x40 (attack record +0x18 bit 0x400) brings in the next koma (FUN_02078660(deck, 1, 1)) before the damage. The node's +0x49 (upside down, reactions 0xE / 0xF) turns the holding joint's y offset round (0x02082780). A character lying or getting up has no hurt bits.
- **States.** An air attack (9, 10) sets +0x1E6 = 1 (0x02159F84), so it lands with motion 7. The attack walk is 0x0215A2D0. Down + A drops through a platform (FUN_0215DCAC). The creation 0x021586D0 copies the deck's gauge level into +0xDF, so a battle starts without the gauge-up flash.
- **Shots.** Tracks with branches (0x0216FB10) and the facing after a turn note (FUN_02155C80, live). A shot hits in the frame that creates it.
- **Shared bytes.** Character +0x1E7, +0x1E8, +0x1E9 and +0x1EC are one set for all states; the CPU reads them.
- **CPU.** FUN_0217335C returns 1 when the state is not in the list 0x021810EC, 0 on a match (action 9, 0x02180690: charge). FUN_0217EE38 sees shots until they are freed at 0xA3000. A support koma's probes share one node per attack (FUN_021751CC, record +0x34): a new probe moves the older ones.
- **Drawing.** Display groups (0x02153F68, 0x02167F20, 0x02153354): a blinded player sees only their own marker and gauges. The deck screen's first frame (FUN_021527EC) only makes the entries; the blink counter +0x280 goes up after the colours (0x02152D14). The marker, crown and ring of a player on the screen hang on the camera's world node (FUN_021686D8), so they move with the camera in the same frame.

### Compared: stages, statuses, pause and demos (2026-12-31)

All 34 stages, all 41 statuses, the 18 start and end demos and the pause menu, with pictures of consecutive frames. Found and corrected:

- **Stages.** A vanishing floor (stage 0xE) loses its collision box while it is away (jus_ColProps_Reset 0x0207A878 on the floor object +0x14). An air attack also uses up the air jump (0x02159EF8, read by 0x0215E1D0). The CPU's obstacle list takes a gimmick of kind 0, 4, 10 or unknown as an empty box (0x02173B08), so it does not walk round a trap that is off.
- **Status signs.** One loop from the last slot to the first (`BattleScene.CharacterOverlays.cs`); a sign that goes on keeps its place in the draw list, one that is shown again goes to the end.
- **Effects of a generator node** (FUN_0206CA8C): motion priority 0xC1000 and the owner's group, so they start in the frame they are made and stand still with their owner. They ran one frame late before.
- **Start demo.** FUN_02153108 makes the sign first and the 12 strips after it, all 0x42000: the strips lie in front. Their tasks (0x02153570 / 0x021536D8) run before the sign's and see its counter 0x02172970 of the frame before.
- **Pause.** "Back to the map" and Disable (0x0214E9E4) only set the task to 0x0214F0D8, which does nothing: the menu stays on the screen (`BattlePause.State.Quit`).

Left, each for one to three frames: the order of two overlapping crescents when status 9 follows 8 directly (40 pixels), and one line of the clock at the top edge (25 pixels, see `docs/reference/engine.md`, 3D pictures).
