# The marks blood leaves (Assets/Resources/Blood/BloodMarks.png, 4 x 4) and the noise its shaders use (BloodNoise.png).
#   python3 Tools/blood_marks.py
# A mark: many drops' discs and streaks as one distance field, smoothly joined, then its thickness over it (a flat drop,
# thicker at its rim: it dries that way). RG: its normal, B: thickness, A: the distance to its edge (0.5 at the edge).
# Rows, from the top: a drop straight down (4); a drop at a slant, its tail the way it went, up (4); a bullet's spatter
# (2 straight on, 2 at a slant, up); a spurt's line, a cast-off line, a smear, a big splat.
import numpy as np, cv2, math
N = 512; SS = 768
OUT = 'Assets/Resources/Blood/'
gx, gy = np.meshgrid((np.arange(SS) + .5) / SS * 2 - 1, 1 - (np.arange(SS) + .5) / SS * 2)


class Field:
    def __init__(s): s.d = np.full((SS, SS), -9., np.float32)   # inside > 0

    def add(s, f, x0, x1, y0, y1, k=.012):
        pad = .12
        i0, i1 = np.clip([int((x0 - pad + 1) / 2 * SS), int((x1 + pad + 1) / 2 * SS) + 1], 0, SS)
        j0, j1 = np.clip([int((1 - y1 - pad) / 2 * SS), int((1 - y0 + pad) / 2 * SS) + 1], 0, SS)
        if i1 <= i0 or j1 <= j0: return
        X, Y = gx[j0:j1, i0:i1], gy[j0:j1, i0:i1]
        b = f(X, Y); a = s.d[j0:j1, i0:i1]
        h = np.clip(.5 + .5 * (b - a) / k, 0, 1)
        s.d[j0:j1, i0:i1] = a * (1 - h) + b * h + k * h * (1 - h)

    def disc(s, x, y, r, k=.012, wob=0., seed=0):
        def f(X, Y):
            q = np.hypot(X - x, Y - y)
            if wob:
                a = np.arctan2(Y - y, X - x)
                return r * (1 + wob * (np.sin(a * 3 + seed) * .5 + np.sin(a * 5 + seed * 2.1) * .3 + np.sin(a * 11 + seed * 3.7) * .2)) - q
            return r - q
        s.add(f, x - r, x + r, y - r, y + r, k)

    def streak(s, x, y, a, L, r0, r1, k=.012, bend=0.):
        """from x, y, L long the way a; r0 thick at its start, r1 at its end"""
        c, n = math.cos(a), math.sin(a)
        def f(X, Y):
            u = (X - x) * c + (Y - y) * n; v = -(X - x) * n + (Y - y) * c
            t = np.clip(u / max(L, 1e-5), 0, 1)
            v = v - bend * t * t * L
            return (r0 + (r1 - r0) * t) - np.hypot(u - t * L, v)
        R = max(r0, r1) + abs(bend) * L
        xs = [x, x + c * L]; ys = [y, y + n * L]
        s.add(f, min(xs) - R, max(xs) + R, min(ys) - R, max(ys) + R, k)


def drip(seed):
    R = np.random.default_rng(seed); F = Field(); r = R.uniform(.4, .48)
    F.disc(0, 0, r, wob=.05, seed=seed)
    n = int(R.integers(18, 34)) if seed % 4 else 10
    for i in range(n):                                   # the scallops and spines of its rim
        a = (i + R.uniform(-.35, .35)) / n * 2 * math.pi; L = R.uniform(.02, .13) * (2.0 if R.uniform() < .18 else 1)
        F.streak(math.cos(a) * r * .93, math.sin(a) * r * .93, a, L + .03, R.uniform(.03, .05), R.uniform(.006, .014), .03)
        if R.uniform() < .35:
            q = r + L + R.uniform(.05, .3)
            if q < .93: F.streak(math.cos(a) * q, math.sin(a) * q, a, R.uniform(.0, .05), R.uniform(.006, .017), .006, .006)
    return F.d


def slant(seed):
    R = np.random.default_rng(seed); F = Field(); w = R.uniform(.2, .27)
    # an ellipse, then the tail
    for t in np.linspace(0, 1, 26):
        F.disc(0, -.62 + t * .62, w * math.sin(math.pi * (.18 + .62 * t) / 1.0) ** .8, .03)
    b = R.uniform(-.25, .25)
    F.streak(0, -.02, math.pi / 2, R.uniform(.5, .72), w * .8, .012, .04, b)
    for i in range(int(R.integers(2, 6))):
        a = math.pi / 2 + R.uniform(-.35, .35)
        F.streak(R.uniform(-.1, .1), R.uniform(.05, .2), a, R.uniform(.25, .55), w * .3, .008, .02, R.uniform(-.2, .2))
    for i in range(int(R.integers(3, 9))):
        y = R.uniform(.55, .93); F.streak(R.uniform(-.2, .2) * y, y, math.pi / 2, R.uniform(.02, .07), R.uniform(.008, .02), .005, .006)
    for i in range(7):                                  # (a ragged side)
        y = R.uniform(-.5, 0); sd = R.choice([-1, 1]); F.streak(sd * w * .85, y, math.pi / 2 - sd * R.uniform(.5, 1), R.uniform(.05, .1), .02, .007, .02)
    return F.d


def spatter(seed, lean):
    R = np.random.default_rng(seed); F = Field()
    c = np.array([0, -.55 if lean else 0.])
    for i in range(9):                                  # where most of it hit
        a, q = R.uniform(0, 6.28), R.uniform(0, .16); F.disc(c[0] + math.cos(a) * q * .8, c[1] + math.sin(a) * q, R.uniform(.05, .13), .035, .12, i)
    for i in range(26 if not lean else 20):             # fingers
        a = R.normal(math.pi / 2, .42) if lean else R.uniform(0, 6.28); L = R.uniform(.1, .42) * (1.6 if lean else 1)
        F.streak(c[0] + math.cos(a) * .1, c[1] + math.sin(a) * .1, a, L, R.uniform(.02, .055), R.uniform(.005, .016), .02, R.uniform(-.2, .2))
    for i in range(420):                                # the spray: smaller and rounder further out... longer the more it slants
        a = R.normal(math.pi / 2, .5) if lean else R.uniform(0, 6.28); q = abs(R.normal(0, .5 if lean else .36)) * (1.5 if lean else 1) + .12
        x, y = c[0] + math.cos(a) * q, c[1] + math.sin(a) * q
        r = min(.034, .0045 * (1 + R.pareto(1.7))) * (1.2 - .5 * min(q, 1))
        if max(abs(x), abs(y)) > .95 or r < .0035: continue
        L = r * R.uniform(0, 3.2) * (1 + 2.2 * lean)
        if max(abs(x + L * math.cos(a)), abs(y + L * math.sin(a))) > .95: continue
        F.streak(x, y, a, L, r, r * .45, .008)
    return F.d


def line(seed, arc):
    """a spurt's (or a swing's) line of drops, up"""
    R = np.random.default_rng(seed); F = Field()
    y = -.88; ph = R.uniform(0, 6)
    while y < .86:
        x = arc * math.sin(y * 2.3 + ph) * .25 + R.normal(0, .025)
        r = R.uniform(.022, .075) * (1.1 - .45 * (y + .9) / 1.8)
        F.streak(x, y, math.pi / 2 + R.normal(0, .12), r * R.uniform(1, 3.4), r, r * .3, .02)
        for _ in range(3):
            F.disc(x + R.normal(0, .09), y + R.normal(0, .06), R.uniform(.004, .013), .006)
        y += r * R.uniform(1.5, 3.6)
    return F.d


def smear(seed):
    R = np.random.default_rng(seed); F = Field()
    for i in range(26):
        x = R.uniform(-.36, .36); L = R.uniform(.5, 1.45) * (1 - abs(x))
        F.streak(x, -.8 + abs(x) * .5 + R.uniform(0, .12), math.pi / 2, L, R.uniform(.02, .06), R.uniform(.003, .012), .02, .12)
    F.disc(0, -.62, .22, .05, .2, 3)
    return F.d


def splat(seed):
    R = np.random.default_rng(seed); F = Field()
    F.disc(0, 0, .3, .05, .16, seed)
    for i in range(8):
        a = R.uniform(0, 6.28); F.disc(math.cos(a) * .22, math.sin(a) * .22, R.uniform(.09, .17), .06, .1, i)
    for i in range(17):
        a = (i + R.uniform(-.4, .4)) / 17 * 6.283; L = R.uniform(.12, .48)
        F.streak(math.cos(a) * .25, math.sin(a) * .25, a, L, R.uniform(.03, .07), R.uniform(.006, .012), .04, R.uniform(-.3, .3))
        F.disc(math.cos(a) * (.25 + L), math.sin(a) * (.25 + L), R.uniform(.012, .034), .02)
        if R.uniform() < .7:
            q = .3 + L + R.uniform(.04, .16)
            if q < .94: F.streak(math.cos(a) * q, math.sin(a) * q, a, .03, R.uniform(.008, .02), .006, .006)
    return F.d


def bake(d):
    # roughened a little (what it lies on), then its thickness: up over 4% at its edge, a fuller rim, small drops lower
    d = np.maximum(d, -.25)
    n = cv2.GaussianBlur(np.random.default_rng(5).normal(0, 1, d.shape).astype(np.float32), (0, 0), 5); d = d + n / n.std() * .0022
    inside = (d > 0).astype(np.uint8)
    e = cv2.distanceTransform(inside, cv2.DIST_L2, 5) / SS * 2
    e2 = cv2.distanceTransform(1 - inside, cv2.DIST_L2, 5) / SS * 2
    sd = np.where(inside > 0, e, -e2)
    big = cv2.GaussianBlur(e, (0, 0), 14)
    h = np.sqrt(np.clip(e / .035, 0, 1)) * (.35 + .65 * np.clip(big / .06, 0, 1))
    h *= 1 + .25 * np.exp(-((e - .03) / .018) ** 2)
    h = cv2.GaussianBlur(h.astype(np.float32), (0, 0), 1.6)
    gy_, gx_ = np.gradient(h); s = SS / 512 * 5.5
    nx, ny = -gx_ * s, gy_ * s
    l = np.sqrt(nx * nx + ny * ny + 1)
    im = np.stack([nx / l * .5 + .5, ny / l * .5 + .5, np.clip(h / 1.25, 0, 1), np.clip(.5 + sd / .08 * .5, 0, 1)], 2).astype(np.float32)
    return cv2.resize(im, (N, N), interpolation=cv2.INTER_AREA)


cells = [drip(1), drip(2), drip(3), drip(4), slant(11), slant(12), slant(13), slant(14),
         spatter(21, 0), spatter(22, 0), spatter(23, 1), spatter(24, 1), line(31, 1), line(32, .3), smear(33), splat(34)]
im = np.vstack([np.hstack([bake(c) for c in cells[r * 4:r * 4 + 4]]) for r in range(4)])
cv2.imwrite(OUT + 'BloodMarks.png', cv2.cvtColor((im * 255 + .5).astype(np.uint8), cv2.COLOR_RGBA2BGRA))


# ---- noise, tiling: R slow and smooth, G ragged, B cells' edges
def tile(n, f, seed):
    R = np.random.default_rng(seed); g = R.uniform(0, 1, (f, f)); x = np.arange(n) / n * f
    i = x.astype(int); t = x - i; t = t * t * t * (t * (t * 6 - 15) + 10); j = (i + 1) % f; i %= f
    a = g[np.ix_(i, i)]; b = g[np.ix_(i, j)]; c = g[np.ix_(j, i)]; d = g[np.ix_(j, j)]
    T, S = t[None, :], t[:, None]
    return (a * (1 - T) + b * T) * (1 - S) + (c * (1 - T) + d * T) * S
def fbm(n, f, o, seed):
    s = sum(tile(n, f * 2 ** k, seed + k) * .5 ** k for k in range(o)); return (s - s.min()) / np.ptp(s)
M = 256; R = np.random.default_rng(9); p = R.uniform(0, 1, (40, 2)); yy, xx = np.mgrid[0:M, 0:M] / M
ds = np.sort(np.stack([np.hypot((xx - a + .5) % 1 - .5, (yy - b + .5) % 1 - .5) for a, b in p]), 0)
w = np.clip((ds[1] - ds[0]) * 9, 0, 1)
nz = np.stack([w, fbm(M, 16, 3, 40), fbm(M, 4, 2, 3)], 2)
cv2.imwrite(OUT + 'BloodNoise.png', (nz * 255 + .5).astype(np.uint8))
a = im[..., 3]; v = np.clip((a - .5) * 14 + .5, 0, 1)[..., None]; L = np.clip(im[..., :2] @ np.array([-.7, .7]) + .5, 0, 1)[..., None]
cv2.imwrite('/tmp/marks.jpg', (((1 - v) * .8 + v * np.stack([.03 + 0 * L[..., 0], .03 + 0 * L[..., 0], .25 + .5 * (L[..., 0] - .5) + .1 * (1 - im[..., 2])], 2)) * 255).clip(0, 255).astype(np.uint8)[::2, ::2])
