# What a blast leaves on the ground -> Resources/Fx/Scorch.png (as Marks.png: slopes in R, G, tone in B, shape in A;
# B above .52: the cracks that glow a while)
import numpy as np, cv2, sys
exec(open(__file__.replace('scorch.py', 'marks.py')).read().split('def stone')[0])
S = 512
r, th = polar(); n = noise(5, 5); f = noise(20, 4); rays = np.zeros_like(r)
for i in range(46):
    a0 = rng.uniform(-np.pi, np.pi); L = rng.uniform(.55, 1.0); w = rng.uniform(.03, .12); d = np.angle(np.exp(1j * (th - a0 - (n - .5) * .25 * r)))
    rays = np.maximum(rays, np.exp(-(d / w) ** 2) * ss(L, L * .45, r) * rng.uniform(.4, 1))
soot = np.clip(ss(.62, .12, r * (.75 + .5 * n)) * .95 + rays * .62 * (.55 + .8 * f) + .30 * ss(.95, .4, r) * n, 0, .95)
# broken ground in the middle: cells, their edges the cracks
pts = np.stack([rng.uniform(-.75, .75, 90), rng.uniform(-.75, .75, 90)], 1); wx = X + (noise(9, 3) - .5) * .12; wy = Y + (noise(9, 3) - .5) * .12
D = np.stack([np.hypot(wx - p[0], wy - p[1]) for p in pts]); o = np.sort(D, 0); edge = o[1] - o[0]; cell = np.argmin(D, 0)
lift = rng.random(90)[cell]; tx = (rng.random(90)[cell] - .5); ty = (rng.random(90)[cell] - .5); inn = ss(.52, .20, r * (.8 + .4 * n))
crack = (1 - ss(.006, .030, edge)) * inn
h = -.16 * ss(.5, 0, r) + inn * (.030 * lift + .22 * (tx * X + ty * Y) * .3 - .06 * crack) + .02 * f
nx, ny = slope(cv2.GaussianBlur(h.astype('f4'), (0, 0), 1), 1.3)
ash = .10 * inn * (f - .35).clip(0, 1); b = .5 - .22 * crack * 0 + 0 * ash
b = np.where(crack > .02, .52 + .48 * crack * (.35 + 1.0 * n).clip(0, 1) * ss(.42, .10, r), .5)
al = np.maximum(soot, crack * .9) * ss(1., .90, r)
im = np.dstack([nx, ny, b, al]); im = (np.clip(im, 0, 1) * 255 + .5).astype('u1')
cv2.imwrite(sys.argv[1], im[..., [2, 1, 0, 3]])
