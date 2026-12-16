"""Compare native DS LCD captures against JUS host snapshots.

Inputs are physical top/bottom LCDs at 256x192, not window screenshots.
A manifest explicitly pairs capture paths and VBlank/host frame indices.
"""
import argparse
import json
import struct
from pathlib import Path

W, H = 256, 192

def read_lcd(path):
    path = Path(path)
    if path.suffix.lower() != ".bmp":
        try:
            from PIL import Image
        except ImportError as exc:
            raise ValueError("PNG input requires Pillow (python -m pip install Pillow); BMP needs no dependency") from exc
        with Image.open(path) as img:
            if img.size != (W, H):
                raise ValueError(f"{path}: expected {W}x{H}, got {img.size}")
            return img.convert("RGB").tobytes()
    data = path.read_bytes()
    if len(data) < 54 or data[:2] != b"BM":
        raise ValueError(f"{path}: invalid BMP")
    off = struct.unpack_from("<I", data, 10)[0]
    header, w, h, planes, bits, compression = struct.unpack_from("<IiiHHI", data, 14)
    if header < 40 or w != W or abs(h) != H or planes != 1 or bits not in (24, 32) or compression != 0:
        raise ValueError(f"{path}: expected uncompressed 256x192 24/32-bit BMP")
    stride = ((w * bits + 31) // 32) * 4
    if off < 14 + header or off + stride * H > len(data):
        raise ValueError(f"{path}: truncated/invalid BMP")
    out = bytearray()
    for y in range(H):
        row = off + (y if h < 0 else H - 1 - y) * stride
        for x in range(W):
            p = row + x * (bits // 8)
            out.extend((data[p+2], data[p+1], data[p]))
    return bytes(out)

def compare(a, b, shift=0):
    if len(a) != W*H*3 or len(b) != W*H*3:
        raise ValueError("Invalid LCD buffer size")
    changed = total = largest = 0
    min_x, min_y, max_x, max_y = W, H, -1, -1
    for p in range(W*H):
        i = 3*p
        d = [abs((a[i+j] >> shift) - (b[i+j] >> shift)) for j in range(3)]
        total += sum(d)
        largest = max(largest, *d)
        if any(d):
            changed += 1
            x, y = p % W, p // W
            min_x, min_y = min(min_x,x), min(min_y,y)
            max_x, max_y = max(max_x,x), max(max_y,y)
    return {"changed_pixels": changed, "pixel_count": W*H,
            "mean_absolute_channel_error": total/(W*H*3), "max_channel_error": largest,
            "bounds": [min_x,min_y,max_x,max_y] if changed else None}

def audit(manifest, offset):
    root = manifest.parent
    pairs = json.loads(manifest.read_text(encoding="utf-8-sig"))
    if not isinstance(pairs,list) or not pairs:
        raise ValueError("Manifest must be a nonempty list of capture pairs")
    seen = set()
    last_n = last_p = -1
    rows = []
    for pair in pairs:
        n, p = pair["native_frame"], pair["port_frame"]
        if type(n) is not int or type(p) is not int or n < 0 or p < 0 or n <= last_n or p <= last_p:
            raise ValueError("Frames must be nonnegative, unique and strictly increasing in both runs")
        last_n, last_p = n, p
        label = pair["label"]
        if not isinstance(label,str) or not label or label in seen:
            raise ValueError("Each pair requires a unique nonempty event label")
        seen.add(label)
        row = {"label": label, "native_frame": n, "port_frame": p, "timing_delta": p-n-offset}
        for lcd in ("top","bottom"):
            a = read_lcd(root / pair["native"][lcd])
            b = read_lcd(root / pair["port"][lcd])
            row[lcd] = {"rgb8": compare(a,b), "bgr555": compare(a,b,3)}
        rows.append(row)
    passed = all(r["timing_delta"] == 0 and all(r[lcd]["bgr555"]["changed_pixels"] == 0 for lcd in ("top","bottom")) for r in rows)
    return {"passed": passed, "expected_frame_offset": offset, "pairs": rows,
            "criterion": "zero BGR555 pixel differences on both LCDs and zero timing delta at every declared checkpoint"}

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path)
    parser.add_argument("--offset", type=int, required=True, help="predeclared port minus native frame origin; do not fit per checkpoint")
    parser.add_argument("--report", type=Path, required=True)
    args = parser.parse_args()
    try:
        report = audit(args.manifest, args.offset)
    except (OSError, ValueError, KeyError, TypeError) as exc:
        parser.exit(2, f"Capture audit error: {exc}\n")
    args.report.write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
    print(f"{len(report['pairs'])} checkpoints: {'PASS' if report['passed'] else 'FAIL'}")
    return 0 if report["passed"] else 1

if __name__ == "__main__":
    raise SystemExit(main())

