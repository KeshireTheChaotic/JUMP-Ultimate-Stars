# Structural library and MDF follow-up — 2026-12-01

## Evidence and limits
MDF: ov02 02157220 (loader), 02157988 (dispatch), 02159F24 (texture names), 021595B0 (wait), 0215898C and 02158BC4 (position). Command.operands() now exposes supported fields without executing scripts. Opcode 5 and 15 payloads remain opaque, along with partial fields on other opcodes; reference trailer fields, exact synchronization and safe resource relocation require further traces. 50 files / 14,636 commands round-trip per corpus. 11,786 commands have at least one identified operand, not full semantic coverage.

PassMark: ov00 021518C4 reads a u32 count followed by pairs of u32 values; second word matches a pattern identifier, first is returned to the caller. Pattern: ov00 02151570 establishes 20-byte header, 4-byte point rows, 24-byte prototypes, and identifier table. Ov12 021C1F38 consumes prototype flags and two u16 counts. The +0x0C header identifier count is corpus-supported; header +4/+16 and other prototype fields remain raw. Point separators are retained as (-1,-1). SuddenDeath.bin is a counted palette-animation script loaded by 02084D60 through 0206AFD0, not a battle-rule table.

DWC: 342 nested files, all parsed structurally. NSC/NCL are u16 arrays; NCG uses 32-byte units without guessing pixel depth; NCE uses 8-byte cell headers and 6-byte entries (12 files corpus-confirmed), optional trailing padding. BMG/NFTR chunk framing is decoded; inner text/glyph semantics remain incomplete. Child ROM parsed only as a container, not executable code.

## Reproduction
From Editor:
- py -3 -m unittest tests.test_mdf tests.test_miscwire -v
- py -3 tools/audit_portable_formats.py D:\Library\Development\JUS\data --csv docs/PORTABLE_ASSET_COVERAGE_20261201.csv --dwc-csv docs/DWC_ASSET_COVERAGE_20261201.csv --strict
- py -3 tools/build_structural_package.py D:\Library\Development\JUS\.tmp\jus-structural-python.zip

Primary audit passed: 11,599 leaves, 10,746 byte-exact (eight DSCP inner payloads), 851 readable, two empty; 1,554 archives and 3,623 embedded DSIG images. Structural coverage does not imply all fields or runtime behavior are decoded. Source-only package excludes runtime collision helpers, hardcoded roster module, executable, assembly, assets, GUI and port. Optional Pillow and ndspy remain; source/licensing provenance of legacy modules requires review before redistribution. No game data modified. Package smoke test with Python -I -S passed for selected modules; not a full isolated corpus test.
