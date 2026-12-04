# MDF authored animation and placement follow-up

## Source evidence
- ov02 0215818C: object archive load selects animation base ID (+0x10) plus offset (+0x0C); background load uses extent words +6/+8, priority +0x0B (0215793C -> HW layer vfunc 04, main 0203E164/0203ED10), origin argument (width >> 1, (height >> 1) + byte +0x0D), layer +0x0E, texture table index +0x0F.
- 02159854 selects base ID + variant and calls motion virtual +0x6C; 021598E0 waits until virtual +0x68 returns nonzero. Main 020127B0 is a Sleep-property getter (controller byte +0x28), and 02012354/02012340 clear/set it; 020123D8 controls active motion registration. Exact ALMT concrete controller completion and update-order parity not established. Do not assume duration == callback gap.
- 0215898C writes authored coordinates, 02158BC4/02158D38 target and counter, 02158E64 fixed-point updates, 0215906C removes resource, 02159DB4 maps percentage value to fixed-point scale. Placement projection reports origin arguments, explicit positions and settled targets conservatively; overlapping/in-progress transforms are not substituted with guessed intermediate positions. No final hardware framebuffer equivalence is claimed.

## Implementation
mdfinspect.animation_events resolves load/variant instructions to actual ALMT records and BoundsIndex keys. mdfvisual.AnimationPreview renders the source DSTX/DSIG frame using the existing renderer. The Inspector has an authored tick slider on animated load and selection commands. mdfplacement exposes source placement metadata and diagnostic track-local placement snapshots. Dual-track timeline lists these fields. Neither standalone codec nor inspection requires original game executable or assets other than input supplied by caller.

## Verification
Both original and active data trees: 50 MDF files, 130 animation commands (93 loads, 37 selections), 54 unique referenced moves, 150 distinct authored move/key poses, 10 nested object archives, 4 animation blockers. All 150 placement snapshots (three sampled ticks per script, both tracks) and all authored key renders passed per tree. All 22 synthetic tests passed; Tk inspector scrubber and timeline smoke passed with blackhole_01.mdf. Isolated -I -S package smoke passed; source package now 36 modules.

Still open: exact concrete controller completion timing for four blockers, native intermediate fixed-point motion parity, hardware anchor/clip/scroll/blend and composited dual-screen playback, editor authoring, port player, licensing review. No assets modified. This is not an emulator or a full animation player.

Run from Editor:
py -3 tools/audit_mdf_animation.py D:\Library\Development\JUS\data
py -3 -m unittest tests.test_mdfplacement tests.test_mdfclock tests.test_partial_palette tests.test_mdfinspect tests.test_mdf tests.test_miscwire -v
py -3 tools/build_structural_package.py D:\Library\Development\JUS\.tmp\jus-structural-python.zip
