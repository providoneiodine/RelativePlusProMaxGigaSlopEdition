"""Regenerates assets/RelativePlus.ico - a green plus.

No external dependencies, so the icon can be rebuilt anywhere Python runs:

    python tools/makeicon.py assets/RelativePlus.ico

Each frame is a 32-bit BGRA bitmap. The bar thickness is proportional, so the
plus reads the same at every size rather than going spindly when small.
"""
import struct, sys

# Enough for tray, taskbar and Explorer. A 256px frame is uncompressed
# BGRA here and would be most of the file for a shape this simple.
SIZES = [16, 20, 24, 32, 48, 64]

# Green, slightly brighter than pure so it stays visible on dark tray shelves.
FG = (60, 200, 80)          # r, g, b
EDGE = (28, 120, 44)        # darker rim for definition on light backgrounds


def draw(size):
    """Returns BGRA rows (top-down) for one frame."""
    px = [[(0, 0, 0, 0)] * size for _ in range(size)]

    # Bar thickness ~30% of the icon, arms leaving ~12% margin.
    half = size / 2.0
    t = max(1.0, size * 0.30) / 2.0          # half thickness
    m = size * 0.12                           # margin from edge
    lo, hi = m, size - m

    for y in range(size):
        for x in range(size):
            cx, cy = x + 0.5, y + 0.5
            in_v = abs(cx - half) <= t and lo <= cy <= hi
            in_h = abs(cy - half) <= t and lo <= cx <= hi
            if not (in_v or in_h):
                continue

            # Rim: within a pixel of the shape edge gets the darker colour.
            edge_v = abs(cx - half) > t - 1.2 or cy < lo + 1.2 or cy > hi - 1.2
            edge_h = abs(cy - half) > t - 1.2 or cx < lo + 1.2 or cx > hi - 1.2
            on_edge = (in_v and edge_v and not in_h) or (in_h and edge_h and not in_v)
            if in_v and in_h:
                on_edge = False

            r, g, b = EDGE if (on_edge and size >= 24) else FG
            px[y][x] = (b, g, r, 255)
    return px


def frame_png_free(size):
    """A BMP-style icon frame: DIB header, then BGRA rows bottom-up, then mask."""
    px = draw(size)
    # BITMAPINFOHEADER: height is doubled to account for the (empty) AND mask.
    hdr = struct.pack('<IiiHHIIiiII', 40, size, size * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    body = bytearray()
    for y in range(size - 1, -1, -1):          # bottom-up
        for (b, g, r, a) in px[y]:
            body += bytes((b, g, r, a))
    # AND mask: one bit per pixel, rows padded to 4 bytes. Zeroed - alpha rules.
    stride = ((size + 31) // 32) * 4
    body += bytes(stride * size)
    return hdr + bytes(body)


def main(path):
    frames = [(s, frame_png_free(s)) for s in SIZES]
    out = bytearray()
    out += struct.pack('<HHH', 0, 1, len(frames))       # reserved, type=icon, count
    offset = 6 + 16 * len(frames)
    for size, data in frames:
        w = 0 if size >= 256 else size
        h = 0 if size >= 256 else size
        out += struct.pack('<BBBBHHII', w, h, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    for _, data in frames:
        out += data
    with open(path, 'wb') as f:
        f.write(bytes(out))
    print('wrote %s (%d frames, %d bytes)' % (path, len(frames), len(out)))


if __name__ == '__main__':
    main(sys.argv[1])
