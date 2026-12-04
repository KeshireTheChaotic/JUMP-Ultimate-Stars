# MDF operand and preview follow-up

Source evidence: overlay 02 02159358/021594C4 (effect callback), 02159B44 (three BG configuration records; direct verified binary disassembly), 0215818C (texture index and object resource loads), 02158BC4/02158D38 (blocking position), 021591B8 (parameter callback), 021595B0/021595E0 (wait), 02159854/021598E0 (animation completion callback).

All 50 files and 14,636 commands parse and rebuild byte-exactly. All commands have identified operand fields, but not every field meaning is known. All 1,433 tilemap texture indices are valid; all named resources resolve in demo/demo.aar. 910 unique linked ALTM/DSIG pairs render; seven report extended palette bank warnings: cb_title, hk_title, hs_title, is_title, kn_title, yh_title, yo_title. Do not silently substitute palettes. Preview is individual resource inspection, not full dual-screen playback. Wait cursor only sums explicit wait operands; callback-dependent scheduling and native interpolation are not yet modeled.

Editor View > MDF demonstration inspector: read-only command table, decoded and raw operands, resource links, callback indicator, tilemap preview. GUI smoke selected a real bb.mdf load instruction and produced an image. 13 synthetic tests passed.

Run:
py -3 -m unittest tests.test_mdfinspect tests.test_mdf tests.test_miscwire -v
py -3 tools/audit_mdf.py D:\Library\Development\JUS\data
py -3 tools/build_structural_package.py D:\Library\Development\JUS\.tmp\jus-structural-python.zip

Standalone package now contains 34 modules; isolated -I -S MDF inspection smoke passed. No ROM or extracted asset files are included. No licensing certification.
