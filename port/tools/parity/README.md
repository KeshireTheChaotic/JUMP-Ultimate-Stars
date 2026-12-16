# Native LCD and timing parity

Compare physical DS LCD framebuffers (256 x 192 each), not a scaled or filtered
window screenshot. Use an identical ROM/data revision, copied save, reset state,
RNG state and input sequence for both runs. Record native VBlank indices and port
frame indices at corresponding semantic checkpoints. The frame-origin offset must
be declared before comparison; do not fit it independently per checkpoint.

## Port capture

From port/, using a new private run directory (never the player's normal save):

    $run = Join-Path $env:TEMP ("jus-parity-" + [guid]::NewGuid())
    New-Item -ItemType Directory $run | Out-Null
    dotnet run --project src/Jus.Host -- --rom D:\path\JUS.nds --save "$run\port.sav" --save-seed D:\path\copied-reference.sav --renderer gdi --frames 120 --snapshot "$run" --snapshot-at 30,60,120

Add --press "A@30,Right@60" if those are the reference inputs. Scripted presses
are held four frames; align the native input accordingly. The port captures
after the frame update. Native acquisition is currently external/manual: export
unscaled, unfiltered physical top and bottom LCDs at the recorded VBlank.
BMP input requires no dependencies; PNG input requires Pillow.

## Manifest (paths relative to manifest)

    [
      {"label":"checkpoint-1","native_frame":29,"port_frame":30,
       "native":{"top":"native/top.bmp","bottom":"native/bottom.bmp"},
       "port":{"top":"f00030_top.bmp","bottom":"f00030_bottom.bmp"}}
    ]

Example frame numbers are illustrative, not verified native timing.

    python tools/parity/compare_lcd.py "$run/pairs.json" --offset 1 --report "$run/report.json"

Exit 0 = all declared checkpoints match at BGR555 precision on both LCDs and
have zero timing delta; exit 1 = comparison failure; exit 2 = malformed input.
RGB888 statistics additionally reveal low-bit differences. Bounds are inclusive
physical LCD coordinates. Exact matches use null bounds.

A sampled match is not proof of all-frame parity. Capture all transition frames
for frame-exact claims, and preserve input/save provenance with each fixture.
No native reference recordings are included or implied by synthetic unit tests.

    cd tools/parity
    python -m unittest test_compare_lcd.py
