# dustsim's four runs -> Assets/Resources/Fx: DustA (lit from right, left, above; alpha), DustB (from below, the eye,
# behind), DustFlow (how far each pixel goes by the next frame), 2048 = 2x2 runs of 8x8 frames of 128
import numpy as np, cv2, sys
out = sys.argv[1]; runs = sys.argv[2:]
A = np.zeros((2048, 2048, 4), 'f4'); B = np.zeros((2048, 2048, 3), 'f4'); W = np.zeros((1024, 1024, 3), 'f4') + .5
FLOW = 6. / 128   # a full step in the texture: 6 pixels
for r, name in enumerate(runs):
    f = np.fromfile(name, 'f4').reshape(64, 128, 128, 9)[:, ::-1]  # top row first
    jet = 'j' in name.split('/')[-1]
    a = f[..., 6].max(0) > .02; ys, xs = np.where(a)
    if jet: h = max(128 - ys.min(), 2 * max(xs.max() - 64, 64 - xs.min())) + 5; box = (64 - h / 2, 128 - h, h)
    else: h = 2 * max(xs.max() - 64, 64 - xs.min(), ys.max() - 64, 64 - ys.min()) + 6; box = (64 - h / 2, 64 - h / 2, h)
    print(name, 'crop', box); k = 128 / box[2]
    M = np.float32([[k, 0, -box[0] * k], [0, k, -box[1] * k]])
    for i in range(64):
        g = f[i]; al = g[..., 6]
        # colour runs out past the edge (no dark fringe when it's filtered small)
        w = cv2.GaussianBlur(al, (0, 0), 3) + 1e-4; C = np.dstack([np.where(al > .02, g[..., c], cv2.GaussianBlur(g[..., c] * al, (0, 0), 3) / w) for c in (0, 1, 2, 3, 4, 5, 7, 8)])
        P = np.dstack([cv2.warpAffine(C[..., q], M, (128, 128), flags=cv2.INTER_CUBIC, borderMode=cv2.BORDER_REPLICATE) for q in range(8)]); al = cv2.warpAffine(al, M, (128, 128), flags=cv2.INTER_CUBIC, borderValue=0)
        m = np.ones(128, 'f4'); m[:4] = m[-4:] = (0, 0, .4, .8); m[-4:] = (.8, .4, 0, 0); al = al * (m[:, None] if not jet else np.where(np.arange(128) < 64, m, 1)[:, None]) * m[None]
        X = (r % 2) * 1024 + (i % 8) * 128; Y = (r // 2) * 1024 + (i // 8) * 128
        A[Y:Y + 128, X:X + 128] = np.dstack([P[..., 0], P[..., 1], P[..., 2], al]); B[Y:Y + 128, X:X + 128] = P[..., 3:6]
        fl = np.dstack([P[..., 6], P[..., 7]]) * k / 128 / FLOW * .5 + .5; fl = cv2.resize(cv2.GaussianBlur(fl, (0, 0), 1.5), (64, 64), interpolation=cv2.INTER_AREA)
        W[Y // 2:Y // 2 + 64, X // 2:X // 2 + 64, :2] = fl
q = lambda v: (np.clip(v, 0, 1) * 255 + .5).astype('u1')
cv2.imwrite(out + '/DustA.png', q(A)[..., [2, 1, 0, 3]]); cv2.imwrite(out + '/DustB.png', q(B)[..., ::-1]); cv2.imwrite(out + '/DustFlow.png', q(W)[..., ::-1])
