# ALMT NoteTrack command enumeration — 2026-11-04

This is the **complete recognized battle-overlay NoteTrack opcode catalog** (46 opcode forms), not a claim that every game behavior is fully understood. The catalog is compiled from `jus_formats/notetrack.py`, validated against supplied game data.

The column *Editor name* is the name in the code. The window shows the plain names of `app/event_copy.py`, and never the numbers.

| Opcode | Category | Editor name | Argument layout | Supplied-corpus count | What the dispatcher does |
|---|---|---|---|---:|---|
| `0x0000` | Branch / conditional | `branch_on_input` | `bbBBB` | 89 | target, gate, input_mask_index, window, min_count: branch when the input (mask table 0x02171098) is seen min_count times within window |
| `0x0001` | Branch / conditional | `branch_input_charge` | `BBHHHHHHH` | 81 | multi-threshold input/charge branch (cond 1) |
| `0x0002` | Branch / conditional | `branch` | `bb` | 445 | target, gate: branch immediately (gate -1 = always; else every gate+1 calls) |
| `0x0003` | Branch / conditional | `branch_if_grounded` | `bb` | 336 | target (cond 2: state+0x78 bit 1) |
| `0x0004` | Branch / conditional | `branch_if_airborne` | `bb` | 36 | target (cond 4: state+0x78 bit 1 clear) |
| `0x0005` | Branch / conditional | `branch_if_hit_contact` | `bb` | 360 | target (cond 6: state+0x158 & 0xF) |
| `0x0006` | Branch / conditional | `branch_now` | `Bb` | 58 | target (unsigned): branch immediately |
| `0x0007` | Branch / conditional | `branch_if_flag` | `bB` | 58 | target, flag_index (cond 3: FUN_020838C4(obj, flag<<8)) |
| `0x0008` | Branch / conditional | `branch_cond8` | `bb` | 15 | target, param (cond 8: contact & state+0x15C/0x164 bit 5) |
| `0x0009` | Branch / conditional | `branch_cond9` | `bb` | 52 | target (cond 9: state+0x40 bit 17) |
| `0x000A` | Branch / conditional | `branch_if_wall` | `bb` | 54 | target (cond 5: state+0x78 bit 2 or 3) |
| `0x000B` | Branch / conditional | `branch_cond11` | `bbh` | 1 | target, param, value (cond 11: owner query 0x40) |
| `0x000C` | Branch / conditional | `branch_cond10` | `bb` | 50 | target (cond 10: state+0x28 != 0) |
| `0x000D` | Branch / conditional | `branch_if_query41` | `bb` | 17 | target: if owner query 0x41 |
| `0x000E` | Branch / conditional | `branch_query42` | `bBbB` | 5 | arg1, target1, arg2, target2: owner query 0x42(arg2) → branch target2, else query 0x42(arg1) → branch target1 |
| `0x000F` | Branch / conditional | `branch_if_query43` | `bb` | 7 | target: if owner query 0x43 |
| `0x0010` | Branch / conditional | `branch_if_global` | `bb` | 67 | target: if global battle flag (DAT_020A0DA8) bit 0 |
| `0x0011` | Branch / conditional | `branch_cond7` | `bb` | 0 | target (cond 7) |
| `0x0012` | Branch / conditional | `branch_on_input2` | `bbBBB` | 42 | unused, target, input_mask_index, window, min_count |
| `0x0013` | Branch / conditional | `set_pending_label` | `bb` | 18 | label stored for 0x0014 |
| `0x0014` | Branch / conditional | `branch_pending_label` | `bb` | 42 | branch to the label stored by 0x0013 |
| `0x0015` | Branch / conditional | `branch_cond12` | `bbh` | 10 | target, param, value (cond 12: owner query 0x44) |
| `0x0016` | Branch / conditional | `branch_if_button` | `bB` | 11 | target, input_mask_index (cond 13: held, or grounded) |
| `0x0017` | Branch / conditional | `branch_on_direction` | `bb8B` | 22 | unused, unused, target per stick direction (8, mirrored by facing) |
| `0x0018` | Branch / conditional | `branch_if_query45` | `Bb` | 13 | target, arg: owner query 0x45 |
| `0x0019` | Branch / conditional | `branch_cond14` | `bb` | 0 | target, param (cond 14: contact and owner query 0x46) |
| `0x001A` | Branch / conditional | `branch_cond15` | `bb` | 4 | target (cond 15: owner query 0x47) |
| `0x001B` | Branch / conditional | `branch_if_query48` | `bb` | 1 | target: if owner query 0x48 |
| `0x001C` | Branch / conditional | `branch_cond16` | `bb` | 7 | target (cond 16: state+0x78 bit 0) |
| `0x001D` | Branch / conditional | `branch_query49` | `bBbB` | 1 | like 0x000E with owner query 0x49 |
| `0x0100` | Physics / state | `stop_motion` | `h` | 1,895 | clear velocity (+0x24/+0x26), set physics flag 0x1000 |
| `0x0101` | Physics / state | `gravity_off` | `h` | 699 | nonzero: no gravity (physics +0x34 bit 1), 0 = gravity on; on again when the motion changes |
| `0x0102` | Physics / state | `stop_at_edge` | `h` | 1,274 | nonzero: stop at the edge of the floor (state+0x78 bit 26); ends when the motion changes |
| `0x0103` | Physics / state | `set_velocity` | `bb` | 1,611 | vx*32 (mirrored by facing), vy*-126 → physics +0x2C/+0x2E |
| `0x0104` | Physics / state | `set_velocity_for` | `bbBB` | 441 | vx, vy, frames, pad: velocity re-applied for N frames |
| `0x0105` | Physics / state | `watch_state_bits` | `h` | 21 | 0 = enable watch of state+0x78 bits 2/3 |
| `0x0106` | Physics / state | `pass_floors` | `h` | 46 | nonzero: pass through floors (state+0x78 bit 17; FUN_0207D11C); ends when the motion changes |
| `0x0107` | Physics / state | `watch_flag_0x400` | `h` | 1 | 0 = enable watch of FUN_020838C4(obj, 0x400) |
| `0x0200` | Presentation | `camera_quake` | `BBBB` | 100 | frames, strength x, strength y, unused (FUN_021520DC) |
| `0x0201` | Presentation | `show_sprite` | `h` | 137 | 0 = hide the sprite, nonzero = show it; shown again when the motion changes |
| `0x0300` | Character action | `chara_action` | `hhhhhhh` | 3,912 | sub_code, a1..a6 → battle character callback (FUN_02157A44 switch) |
| `0x0301` | Character action | `end_motion` | `h` | 735 | freeze the animation and stop note processing; the motion counts as finished |
| `0x0302` | Character action | `no_body_contact` | `h` | 430 | nonzero: no body contact with other characters (FUN_0207CE7C, 0x20000000), 0 = normal |
| `0x0400` | Audio | `play_se` | `h` | 3,283 | sound: SEQ_BATTLE (SSAR 0x7A) sequence index |
| `0x0401` | Audio | `play_chara_se` | `h` | 443 | ov06 0x021569E0 → FUN_0207342C(+0xA4, seq); +0xA4 = chr_b.bin record +0x30 = `SEQ_<CHAR>` (main 0x02077C0C) |
| `0x0402` | Audio | `play_special_se` | `h` | 861 | ov06 0x021569FC → FUN_0207342C(+0xA6, seq); +0xA6 = slot of the deployed koma size: chr_b +0x32+(size−4)·2 = `SEQ_<CHAR>_<size>` |

## Character action (`0x0300`) subcodes

The `0x0300` opcode has a signed 16-bit **secondary action subcode** plus six parameters. In the scanned data subcodes 0–33 are observed. Not all have a verified gameplay name. The editor intentionally preserves unlabeled numeric subcodes rather than fabricating names.

| Subcode | Events in sampled corpus | Verified semantic label |
|---:|---:|---|
| 0 (`0x00`) | 18 | Support only: choose a target player on the touch screen (a1 frames; FUN_02078A04) |
| 1 (`0x01`) | 686 | Arm grounded follow-up (actor +0xF3 = 1) |
| 2 (`0x02`) | 1268 | Spawn attack work object (attack slot a1, offset a2/a3; FUN_02158470) |
| 3 (`0x03`) | 185 | Request removal of active attack objects (+0x26 |= 1; FUN_0215857C) |
| 4 (`0x04`) | 206 | Tear down all live GN effects (FUN_0206C650) |
| 5 (`0x05`) | 955 | Tear down oldest live GN effect (FUN_0206C760) |
| 6 (`0x06`) | 33 | Turn around (set opposite facing) |
| 7 (`0x07`) | 2 | Invincible for a1 frames, blinking (actor +0xCE) |
| 8 (`0x08`) | 2 | Freeze the other players for a1 frames (FUN_0214E22C) |
| 9 (`0x09`) | 4 | Dodge the next hit: no damage, the character vanishes, effect row a1 (-1 = none; FUN_0215C034) |
| 10 (`0x0A`) | 81 | Status work: a1 → status id (table 0x0217215C) → handler (0x02171168) |
| 11 (`0x0B`) | 60 | Spawn battle item: a1 → item type (table 0x0217214C) → ALMT 0x300000+type |
| 12 (`0x0C`) | 2 | Add a1 to the score and KO points (FUN_02157FB0/FD8) |
| 13 (`0x0D`) | 54 | Select pursuer animations (effect slots A/B) |
| 14 (`0x0E`) | 54 | Set pursuer target (x, y, snap) |
| 15 (`0x0F`) | 3 | Support only: status work a1 when the player is in state 0x0A |
| 16 (`0x10`) | 2 | Support only: status picture from effect row a1 (player +0xB4; FUN_02159C7C) |
| 17 (`0x11`) | 3 | Gauge for every other player while attacking = a2 (only when a1 = 0; actor +0xE2) |
| 18 (`0x12`) | 1 | Switch to the next battle koma, invincible for a1 frames (FUN_02078660) |
| 19 (`0x13`) | 3 | Knocked-out koma on the bench get up (FUN_02078618) |
| 20 (`0x14`) | 3 | Items on the stage strike the other players (a1 → table 0x021710E4; FUN_0216650C) |
| 21 (`0x15`) | 151 | Arm airborne follow-up (actor +0xF4 = 1) |
| 22 (`0x16`) | 28 | Walk during the attack for a1 frames (a2 = 0 allows it, a3 = 0 needs input; FUN_0215A968) |
| 23 (`0x17`) | 31 | Change the HP of the koma in play by a1 (FUN_020783CC) |
| 24 (`0x18`) | 57 | Change the koma gauge by a1 (+0x5C8; FUN_020781E4) |
| 25 (`0x19`) | 1 | Attach the active shot above the character (FUN_0216FA9C) |
| 26 (`0x1A`) | 1 | Release the attached shot (FUN_0216FB04) |
| 27 (`0x1B`) | 4 | Support only: offset from its target (a1, a2) |
| 28 (`0x1C`) | 2 | Support only: pass through floors when placed at its target |
| 29 (`0x1D`) | 3 | Forget the attack pressed ahead (actor +0xC8 = 0) |
| 30 (`0x1E`) | 3 | Support only: HP of every battle koma = 1 (a1 = 0) or a2 percent (FUN_02078428) |
| 31 (`0x1F`) | 1 | Support only: gauge from the damage the player just took, while in state 0x08 |
| 32 (`0x20`) | 3 | Change the HP of the koma on the bench by a1 (FUN_020783DC) |
| 33 (`0x21`) | 2 | Jump the active shot's animation to Marker a1 (vtable +0xEC) |

## Marker is a separate ALMT property, not a NoteTrack opcode

* Marker values label positions in the current animation; a NoteTrack conditional branch calls the seek dispatcher to jump to a marker value.
* `0xFF80`–`0xFF8F`: on change, automatically seek to matching `0xFF00`–`0xFF0F` Marker label.
* Jump lookup `FUN_0201F93C` searches the table `{u16 tick, u16 value}` and seeks to its key tick.
* Not every automatic branch executes in every state: `FUN_0201F7EC` checks a player suppression flag.

## Notes

Corpus scope: 1,210 relevant ALMT files reachable from the selected `data.zip` archives; 1,842 NoteTracks; 17,791 commands. 44 of 46 defined opcodes appear in this subset. No unknown opcodes were encountered. This is narrower than the full 1,547-file format round-trip corpus.
The GUI does not evaluate runtime conditions, pursuer movement, audio synthesis, or marker control-flow during scrubbing. It displays the key timeline and explicit jump arcs as metadata.
For audio: opcode `0x0400` indexes `SEQ_BATTLE`; `0x0401` plays from `SEQ_<CHAR>` and `0x0402` from the active form's `SEQ_<CHAR>_<k>` (see FORMATS.md *Sound cues*; base-archive `0x0402` cues with several fitting forms and support `0x0401` stay unresolved). `FUN_0207342C` ignores a repeated (ssar, seq) in the same frame. The editor auditions cues with an approximate SSEQ renderer (`jus_formats.audio`); it is not hardware-accurate.

## Important remaining unknowns

* Semantics of many `chara_action` subcodes; `0x0D`/`0x0E` (pursuer animation selection and target) are confirmed, not the entire action family.
* Several conditional-branch tests have only inferred labels. The ALMT editor cannot simulate input, hit-contact, wall, physics, and object state yet.
* EffectFlags property bit interpretations; `LifeType`, `PatternNo` and object-specific property consumers need battle-overlay validation.
* ALOD property descriptor semantics and ALTM move/property composition; these are not decoded enough for unconditional new-character authoring.
* Character identity registration and cross-file references (ChrBin tables, chr_b.bin, archive IDs, koma/ability metadata) are not supported as a complete create-new-character workflow.
* ALAR2 flag-bit-1 split lifecycle and attributes bits 24/25; DSIG v2 b7; alternate DSTX 0x04/0x06 panel layout.
* In-game rendering parity: blend/priority and one ChrWin off-texture piece; pursuer interpolation/facing; unusual effect dispatch paths.
* Full audible playback through SDAT SSAR/SSEQ/SWAR synthesizer and exact character metadata-based sound archive association.
