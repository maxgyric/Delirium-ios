# Bullet marks: 4x4 cells of 256 (rows: stone, metal, wood, earth; four of each) -> Resources/Fx/Marks.png
# R, G: the surface's slope (0.5 flat), B: how light (0.5: as the wall is... 0 the hole's dark, 1 fresh broken stuff), A
import numpy as np, cv2, sys
S = 512; rng = np.random.default_rng(4)
yy, xx = np.mgrid[0:S, 0:S].astype('f4'); X = (xx + .5) / S * 2 - 1; Y = (yy + .5) / S * 2 - 1
def noise(cells, oct=4, sx=1., sy=1.):
    o = np.zeros((S, S), 'f4'); a = 1.; t = 0
    for k in range(oct):
        n = max(2, int(cells * 2 ** k)); g = rng.random((int(n * sy) + 3, int(n * sx) + 3)).astype('f4'); o += a * cv2.resize(g, (S, S), interpolation=cv2.INTER_CUBIC); t += a; a *= .5
    return o / t
ss = lambda a, b, v: (lambda t: t * t * (3 - 2 * t))(np.clip((v - a) / (b - a), 0, 1))
def polar(cx=0, cy=0): return np.hypot(X - cx, Y - cy), np.arctan2(Y - cy, X - cx)
def ring(th, n, amp):   # an uneven edge: a radius by angle, in facets
    k = (np.arange(n) + rng.random(n) * .7) / n * 2 * np.pi - np.pi; v = 1 + (rng.random(n) - .5) * 2 * amp
    return np.interp(th, np.r_[k[-1] - 2 * np.pi, k, k[0] + 2 * np.pi], np.r_[v[-1], v, v[0]]).astype('f4')
def slope(h, s): gx = cv2.Sobel(h, cv2.CV_32F, 1, 0, ksize=3) / 8 * S / 2; gy = -cv2.Sobel(h, cv2.CV_32F, 0, 1, ksize=3) / 8 * S / 2; return np.clip(-gx * s * .5 + .5, 0, 1), np.clip(-gy * s * .5 + .5, 0, 1)
def stone():
    r, th = polar(); n = noise(9, 5); n2 = noise(4, 3)
    out = .60 * ring(th, 9, .30) * (.86 + .28 * n2); inn = .30 * ring(th, 7, .22)
    chip = 1 - ss(out - .035, out + .012, r)                      # the flaked layer: a sharp edge
    bowl = 1 - ss(.05, 1, r / inn)
    h = -.10 * chip - .30 * bowl + .055 * n * chip + .03 * np.abs(noise(6, 3) - .5) * chip
    crack = np.zeros_like(r)
    for _ in range(rng.integers(3, 6)):
        a0 = rng.uniform(-np.pi, np.pi); L = rng.uniform(.62, .92); wob = (noise(5, 3) - .5) * .5; d = np.angle(np.exp(1j * (th - a0 - wob * r))) * r
        crack = np.maximum(crack, np.exp(-(d / (.011 * (1.15 - r / L).clip(.05, 1))) ** 2) * (r < L) * (r > .2))
    b = .5 + .30 * chip * (.55 + .6 * n) - .10 * (n - .5) * chip; b = b * (1 - bowl * .62); hole = 1 - ss(.075, .135, r * ring(th, 8, .12)); b = b * (1 - .93 * hole) ; b = b * (1 - .75 * crack)
    soot = .30 * np.exp(-(r / .42) ** 2); dust = .34 * ss(.95, .45, r) * n2
    al = np.maximum.reduce([chip * .97, crack * .8, hole]); b = np.where(chip > .5, b, .66 * (1 - crack) + .1 * crack); al = np.maximum(al, dust * (1 - chip))
    return h, b, al, 1.5
def metal():
    r, th = polar(rng.uniform(-.03, .03), 0); n = noise(12, 4)
    dent = np.exp(-(r / .34) ** 2); rim = np.exp(-((r - .215 * ring(th, 9, .10)) / .035) ** 2); hole = 1 - ss(.135, .165, r * ring(th, 10, .07))
    pet = .5 + .5 * np.cos(th * rng.integers(5, 8) + rng.random() * 6 + (n - .5) * 2)
    h = -.30 * dent + .13 * rim * (.55 + .6 * pet)
    w = ring(th, 14, .28); scr = ss(.46 * w + .03, .34 * w, r)   # the paint gone round it
    b = .5 + .36 * scr * (.75 + .4 * n); b = b * (1 - hole * .97); b = b * (1 - .35 * np.exp(-((r - .5) / .10) ** 2) * n)
    al = np.maximum.reduce([hole, scr * .93, dent * .55 * (r < .8), .28 * ss(.72, .3, r)])
    return h, np.where(scr > .2, b, .36), al, 1.6
def wood():
    r, th = polar(); g = noise(3, 4, sx=9, sy=1.); n = noise(8, 4)
    e = np.sqrt((X * 1.75) ** 2 + (Y * .62) ** 2)            # torn along the grain
    edge = .30 * (.55 + 1.0 * g); torn = 1 - ss(edge - .02, edge + .02, e); hole = 1 - ss(.10, .15, r * ring(th, 8, .16)); lip = np.exp(-((e - edge) / .03) ** 2)
    h = -.12 * torn - .35 * (1 - ss(.02, .26, r)) + .10 * g * torn + .05 * lip
    b = .5 + .30 * torn * (.5 + .9 * (g - .2)); b *= 1 - .95 * hole; b *= 1 - .45 * np.exp(-(r / .2) ** 2) * (1 - hole)
    return h, b, np.maximum(torn * .97, hole), 1.4
def earth():
    r, th = polar(); n = noise(7, 5); m = noise(16, 3); R = .52 * ring(th, 11, .18)
    bowl = 1 - ss(0, 1, r / R); ridge = np.exp(-((r - R) / .13) ** 2)
    h = -.38 * bowl + .13 * ridge * (.4 + n) + .07 * m; crumbs = ss(.60, .68, m + .10 * (1 - r)) * ss(1., .5, r)
    b = .40 - .22 * bowl + .10 * (n - .5) + .06 * ridge
    return h, b, np.clip(ss(.80, .40, r * (.8 + .4 * n)) * .92 + crumbs * .7, 0, .95) * ss(.99, .86, r), 1.3
A = np.zeros((1024, 1024, 4), 'u1')
for row, f in enumerate((stone, metal, wood, earth)):
    for c in range(4):
        h, b, a, s = f(); h = cv2.GaussianBlur(h.astype('f4'), (0, 0), .8); nx, ny = slope(h, s); a = a * ss(1., .93, np.maximum(abs(X), abs(Y)))
        im = np.dstack([nx, ny, b, a]).astype('f4'); im = cv2.resize(im, (256, 256), interpolation=cv2.INTER_AREA)
        A[row * 256:row * 256 + 256, c * 256:c * 256 + 256] = (np.clip(im, 0, 1) * 255 + .5).astype('u1')
cv2.imwrite(sys.argv[1], A[..., [2, 1, 0, 3]])
