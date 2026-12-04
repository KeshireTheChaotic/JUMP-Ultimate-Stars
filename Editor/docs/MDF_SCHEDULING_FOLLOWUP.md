# MDF scheduling and extended palettes — 2026-12-01

## Source evidence
- ov02 02157988, 02157A84, 02157A94: dispatch loop; immediate commands chain within a tick; completion callback clears pointer, advances command index, and next dispatch occurs on next interpreter update. Tracks are processed in index order independently.
- 021595B0/021595E0: explicit wait counter initialized to N-1. 02158BC4/02158D38/02158E64: blocking position callback starts with immediate decrement. 021591B8/021592EC/02159DB4: parameter callback only installed if positive duration remains.
- 02159358/021594C4, main 02073E90/0207387C: fade state initializes counter zero; subsequent calls add four, test counter >> speed against 16, mark done, and return done on the next callback. Native async updates follow dispatch/callback; shared fade and shake flags persist until completion. 021594C4 decrements shake timer. mdfclock records source-derived dispatch ticks, not emulator-confirmed wall time.
- 02159854/021598E0 and main 02023894: animation waits use a completion callback. All four blockers resolve to ALMT move records; three heiwa_obj move 0x880402 (35 frames at 60 FPS), one serifu1 0x880204 (52 frames at 60 FPS). Engine completion timing is still unresolved; no guessed duration substitution.

## Verification
50 MDF files / 14,636 instructions; 46 scripts have no unresolved dispatch barrier, 14,583 command starts have absolute interpreter ticks, 53 symbolic starts remain after animation blockers. Model-derived numbers require emulator trace parity before calling playback exact.

All 910 linked tilemap/texture pairs render without warnings after correcting extended palette validation in jus_package/tilemap.py. Partial 256-colour slots are legal when every actually sampled index is present. Seven formerly warned resources have zero out-of-bounds nontransparent pixels. Synthetic tests verify valid partial slot and genuine missing index. No game assets modified.

Editor View > MDF demonstration inspector now shows dispatch ticks and symbolic barrier labels. Dual-track timeline button opens a synchronized, read-only scrubber with loaded slots and recent commands. Loaded slots are NOT asserted visible; no full screen composition, animated object rendering, interpolation, or sound playback has been implemented.

20 synthetic tests passed, including clock, partial palette and cursor tests. Tk GUI smoke passed with the real blackhole_01.mdf. 35-module source-only package built; no original game code/data included. Licensing review remains open.

Run:
py -3 -m unittest tests.test_mdfclock tests.test_partial_palette tests.test_mdfinspect tests.test_mdf tests.test_miscwire -v
py -3 tools/audit_mdf.py D:\Library\Development\JUS\data
py -3 tools/build_structural_package.py D:\Library\Development\JUS\.tmp\jus-structural-python.zip
