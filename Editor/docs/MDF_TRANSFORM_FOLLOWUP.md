# MDF transform follow-up

Source:
- ov02 02158E64 ARM instructions: signed 20.12 position delta, remaining count division, remainder comparison against arithmetic half-count, pixel-aligned rounding only if strict comparison succeeds. 02158D38 updates stored endpoint after final step.
- 02158BC4 copies canonical XY into separate async position record for nonblocking commands; 02157988 updates async records after dispatch, copies final target into canonical XY, and stops processing completed tracks.
- 02159DB4: u16 scale percent with signed 16-bit delta, remainder rounding, and decrement. 021591B8 applies one update before copying an async scale record; 02157988 does not write completed async scale percentage back to canonical percentage.
- main 0200D12C: signed divide with remainder; denominator zero branches directly to sign restoration, yielding original dividend and zero remainder. Handles 41 zero-duration blocking scale commands.
- 0215898C resets BG scale to 100 percent and pre-applies the next opcode-4 target before command dispatch.

mdftransform provides independent numeric sampling; mdfplacement exposes post-update position_fixed and scale_percent/stored when state is established. Does not attempt native hardware coordinate conversion, clipping, blending or composition. Object visibility and physical LCD routing are not claimed. Position flag bit 0 doubling is implemented as a step kernel but not supported as a full trajectory due to final emitted versus stored endpoint distinction; no original position commands use it.

Verification: 28 synthetic tests, both corpus asset/placement audits, real Tk timeline scrubber smoke, 37-module source package built. Active corpus end-of-dispatch-tick sample: 6012 position commands, 6002 with numeric end-of-tick slot values; 10 unresolved, all track 1 slot 2 in opening.mdf starting with simultaneous async and blocking position at tick 2904 (commands 135/136), followed by dependent transitions. 205/205 scale commands have numeric end-of-tick values, including 41 zero-duration. These are model coverage counts, not emulator frame parity. Immediate same-tick commands can supersede earlier writes. No actual framebuffer comparison yet. Four blocking animation callback barriers remain.

Run from Editor:
py -3 -m unittest tests.test_mdftransform tests.test_mdfplacement tests.test_mdfclock tests.test_partial_palette tests.test_mdfinspect tests.test_mdf tests.test_miscwire -v
py -3 tools/audit_mdf_transforms.py D:\Library\Development\JUS\data
py -3 tools/audit_mdf_animation.py D:\Library\Development\JUS\data
py -3 tools/build_structural_package.py D:\Library\Development\JUS\.tmp\jus-structural-python.zip

No original assets modified. Source licensing provenance review still open.
