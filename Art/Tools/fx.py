import os, sys, math
import numpy as np
from PIL import Image

out = sys.argv[1]
os.makedirs(out, exist_ok=True)
rng = np.random.default_rng(7)
N = 256


def grid(n=N):
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    return (x + 0.5) / n * 2 - 1, (y + 0.5) / n * 2 - 1


def save(name, rgba):
    rgba = np.clip(rgba, 0, 1)
    Image.fromarray((rgba * 255).astype(np.uint8), "RGBA").save(os.path.join(out, name + ".png"))


def white(alpha):
    return np.dstack([np.ones_like(alpha)] * 3 + [alpha])


def value_noise(n, cells, seed):
    r = np.random.default_rng(seed).random((cells + 1, cells + 1))
    r[-1, :] = r[0, :]
    r[:, -1] = r[:, 0]
    y, x = np.mgrid[0:n, 0:n] / n * cells
    x0, y0 = x.astype(int), y.astype(int)
    fx, fy = x - x0, y - y0
    fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    a = r[y0, x0] * (1 - fx) + r[y0, x0 + 1] * fx
    b = r[y0 + 1, x0] * (1 - fx) + r[y0 + 1, x0 + 1] * fx
    return a * (1 - fy) + b * fy


def fbm(n, seed, octaves=5):
    total = np.zeros((n, n))
    amp, norm = 1.0, 0.0
    for o in range(octaves):
        total += value_noise(n, 4 * 2 ** o, seed + o) * amp
        norm += amp
        amp *= 0.5
    return total / norm


x, y = grid()
r = np.sqrt(x * x + y * y)
save("dot", white(np.clip(1 - r, 0, 1) ** 2.2))
save("core", white(np.exp(-(r / 0.22) ** 2) + 0.35 * np.clip(1 - r, 0, 1) ** 3))
save("spark", white(np.clip(1 - np.abs(x) * 1.0, 0, 1) ** 3 * np.clip(1 - np.abs(y) * 7, 0, 1) ** 1.5))
smoke = fbm(N, 3) * np.clip(1 - r, 0, 1) ** 1.6
save("smoke", white(np.clip((smoke - 0.12) * 1.8, 0, 1)))
ring = np.exp(-((r - 0.78) / 0.07) ** 2) + 0.35 * np.exp(-((r - 0.6) / 0.18) ** 2) * (r < 0.8)
noise = fbm(N, 11)
save("ring", white(np.clip(ring * (0.7 + 0.6 * noise), 0, 1)))
frost = fbm(N, 21, 6)
cracks = np.zeros((N, N))
for k in range(14):
    ang = rng.random() * math.tau
    px, py = 0.0, 0.0
    for s in range(60):
        ang += rng.normal(0, 0.35)
        nx, ny = px + math.cos(ang) * 0.02, py + math.sin(ang) * 0.02
        for t in np.linspace(0, 1, 4):
            cx, cy = px + (nx - px) * t, py + (ny - py) * t
            ix, iy = int((cx + 1) / 2 * N), int((cy + 1) / 2 * N)
            if 0 <= ix < N and 0 <= iy < N:
                cracks[max(0, iy - 1):iy + 2, max(0, ix - 1):ix + 2] = np.maximum(cracks[max(0, iy - 1):iy + 2, max(0, ix - 1):ix + 2], 1 - s / 60)
        px, py = nx, ny
fade = np.clip(1 - r, 0, 1) ** 0.8
save("frost", white(np.clip((cracks * 0.9 + frost * 0.35) * fade, 0, 1)))

W, H = 256, 64
bolts = np.zeros((H * 4, W))
for b in range(4):
    for strand in range(3):
        yy = H * 0.5
        pts = []
        for i in range(W):
            yy += rng.normal(0, 2.2 if strand == 0 else 1.4)
            yy = yy * 0.92 + H * 0.5 * 0.08
            pts.append(yy)
        width = 1.6 if strand == 0 else 0.9
        for i, py in enumerate(pts):
            col = np.arange(H)
            v = np.exp(-((col - py) / width) ** 2) + 0.25 * np.exp(-((col - py) / (width * 4)) ** 2)
            edge = min(1.0, i / 12, (W - 1 - i) / 12)
            bolts[b * H:(b + 1) * H, i] = np.maximum(bolts[b * H:(b + 1) * H, i], v * edge * (1 if strand == 0 else 0.6))
img = np.zeros((H * 4, W, 4))
img[..., :3] = 1
img[..., 3] = np.clip(bolts, 0, 1)
Image.fromarray((img * 255).astype(np.uint8), "RGBA").save(os.path.join(out, "bolt.png"))

n = fbm(N, 31, 5)
Image.fromarray((np.dstack([n, n, n, np.ones_like(n)]) * 255).astype(np.uint8), "RGBA").save(os.path.join(out, "noise.png"))
print("fx ok")
