# Draws acrol.ico: a black disc with radio waves. Run it in this folder; needs only Python.
import math
import struct
import zlib

SIZES = [16, 24, 32, 48, 64, 256]
FINE = 4    # samples per pixel and direction


def ink(x, y):
    """Coverage and lightness at a point of the unit square."""
    dx, dy = x - .5, y - .5
    r, angle = math.hypot(dx, dy), abs(math.atan2(dy, dx))
    if r > .49:
        return 0, 0
    wave = any(abs(r - radius) < .032 for radius in (.2, .31, .42)) and (angle < .75 or angle > math.pi - .75)
    return 1, int(r < .085 or wave)


def png(n):
    rows = b''
    for j in range(n):
        rows += b'\0'
        for i in range(n):
            points = [ink((i + (u + .5) / FINE) / n, (j + (v + .5) / FINE) / n) for u in range(FINE) for v in range(FINE)]
            covered, light = sum(p[0] for p in points), sum(p[1] for p in points)
            grey = round(17 + 238 * light / covered) if covered else 0
            rows += bytes((grey, grey, grey, round(255 * covered / FINE ** 2)))
    chunk = lambda kind, data: struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))
    return b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', n, n, 8, 6, 0, 0, 0)) + chunk(b'IDAT', zlib.compress(rows, 9)) + chunk(b'IEND', b'')


images = [png(n) for n in SIZES]
header, offset = struct.pack('<HHH', 0, 1, len(SIZES)), 6 + 16 * len(SIZES)
for n, data in zip(SIZES, images):
    header += struct.pack('<BBBBHHII', n % 256, n % 256, 0, 0, 1, 32, len(data), offset)
    offset += len(data)
open('acrol.ico', 'wb').write(header + b''.join(images))
