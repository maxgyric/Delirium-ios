# Blood bursts for Delirium (Assets/Scripts/FxBlood.cs), made in Blender 5.x: run it in Blender (Text editor, or
# through Blender's MCP), then make_all(OUT). Each burst is a liquid in the air, worked out as a function of time:
# fingers of it fly out of one place with a film between them; the film tears; each finger stretches into a thread,
# pinches (the thread's waves grow) and gathers into drops. Every frame's points become one smooth surface
# (Geometry Nodes: points -> SDF grid -> fillet -> mesh). Metres, Z the way it flies; no gravity in the flying ones
# (all of it leaves at once, so gravity moves the whole burst: the game does that), the crowns on a floor have it.
# Out: blood_bursts.bytes (see write()), a scene BLOOD_<name> per burst to look at.
import bpy, math, struct, os
import numpy as np

FPS = 30
G = 9.81


def rng(seed):
    return np.random.default_rng(seed)


def ease(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


def frame_of(d):
    d = d / np.linalg.norm(d)
    a = np.array([1., 0, 0]) if abs(d[0]) < .8 else np.array([0, 1., 0])
    u = np.cross(d, a); u /= np.linalg.norm(u)
    return u, np.cross(d, u)


def noise(x, seed):
    """smooth noise 0..1 of points (n, 3)"""
    def h(i):
        q = np.sin(i @ np.array([127.1, 311.7, 74.7]) + seed * 17.3) * 43758.5453
        return q - np.floor(q)
    i = np.floor(x); f = x - i; f = f * f * (3 - 2 * f); o = 0
    for a in (0, 1):
        for b in (0, 1):
            for c in (0, 1):
                w = np.where(a, f[:, 0], 1 - f[:, 0]) * np.where(b, f[:, 1], 1 - f[:, 1]) * np.where(c, f[:, 2], 1 - f[:, 2])
                o = o + w * h(i + np.array([a, b, c]))
    return o


class Burst:
    """Fingers of liquid, the film between them, a root. pos(t): where every point is; rad(t): how thick (0: gone)."""

    def __init__(s, name, dur, seed, fingers, cone, hollow, speed, r, film=.8, film_life=(.05, .16), drag=3., pinch=(.08, .2),
                 beads=(2, 5), whip=.25, floor=False, core=.02, arc=(0, 2 * math.pi), n=220, tris=2000, dense=1.):
        R = rng(seed)
        s.dur, s.drag, s.floor, s.core, s.tris = dur, drag, floor, core, tris
        C = {k: [] for k in 'x xc hw edge top th rc tp ph wf wa d u v born'.split()}
        dirs, tops, angs = [], [], []
        for i in range(fingers):
            a = arc[0] + (arc[1] - arc[0]) * (i + R.uniform(-.35, .35)) / fingers
            q = cone * (hollow + (1 - hollow) * math.sqrt(R.uniform())) * R.uniform(.8, 1.15)
            d = np.array([math.sin(q) * math.cos(a), math.sin(q) * math.sin(a), math.cos(q)])
            top = speed * (.45 + .75 * R.uniform() ** 1.4)
            dirs.append(d); tops.append(top); angs.append(a)
            thick = r * R.uniform(.6, 1.3) * (1.2 - .4 * top / speed)
            x = np.linspace(0, 1, n)
            k = int(R.integers(beads[0], beads[1] + 1))
            cut = np.concatenate([[0], np.sort(R.uniform(.15, .9, k - 1)), [1.0001]])
            c = np.clip(np.searchsorted(cut, x, side='right') - 1, 0, k - 1)
            lo, hi = cut[c], cut[c + 1]
            th = thick * (1. - .55 * x + .5 * np.exp(-((x - 1) / .05) ** 2))
            tp = R.uniform(*pinch)
            # a drop holds what its piece of the thread did
            mean = np.array([th[c == j].mean() if (c == j).any() else 0 for j in range(k)])[c]
            rc = (.75 * (mean * .62) ** 2 * (hi - lo) * top * (1 - math.exp(-drag * tp)) / drag) ** (1 / 3)
            rc = np.minimum(rc, r * 1.05)
            u, v = frame_of(d)
            O = np.ones(n)
            for key, val in dict(x=x, xc=lo + (hi - lo) * R.uniform(.45, .62), hw=(hi - lo) / 2, edge=np.minimum(x - lo, hi - x) / (hi - lo) * 2,
                                 top=O * top, th=th, rc=rc, tp=O * tp + (1 - (lo + hi) / 2) * .06, ph=O * R.uniform(0, 6.28), wf=O * R.uniform(2, 5),
                                 wa=O * whip * R.uniform(.25, 1) * top * .1, born=O * R.uniform(0, .01)).items():
                C[key].append(val)
            C['d'].append(np.tile(d, (n, 1))); C['u'].append(np.tile(u, (n, 1))); C['v'].append(np.tile(v, (n, 1)))
        s.c = {k: np.concatenate(v) for k, v in C.items()}
        s.c['inner'] = np.where((s.c['x'] < 1e-3) | (s.c['x'] > .999), 1, s.c['edge'])  # (the thread's own ends don't neck)
        # the film: thin, dense, from the root out to a rim that sags between the fingers; holes open in it and spread
        F = []
        if film > 0:
            order = np.argsort(angs)
            for a_, b_ in zip(order, np.roll(order, -1)):
                gap = (angs[b_] - angs[a_]) % (2 * math.pi)
                if gap > 1.5 or (fingers > 2 and arc[1] - arc[0] < 6 and gap > 1.):
                    continue
                m = max(8, int(math.acos(np.clip(dirs[a_] @ dirs[b_], -1, 1)) * 60 * dense), int(abs(tops[a_] - tops[b_]) * film * 26))
                for w in np.linspace(0, 1, m, endpoint=False):
                    d = dirs[a_] * (1 - w) + dirs[b_] * w; d = d / np.linalg.norm(d)
                    rim = min(tops[a_], tops[b_]) + abs(tops[a_] - tops[b_]) * ((1 - w) if tops[a_] > tops[b_] else w) ** 2.5
                    rim *= film * (1 - .5 * math.sin(w * math.pi))
                    for x in np.linspace(.04, 1, int(60 * dense)):
                        F.append((*d, rim * x, r * (.33 + .3 * math.exp(-((x - 1) / .05) ** 2)), x))
        s.F = np.array(F) if F else np.zeros((0, 6))
        if len(F):
            q = s.F[:, :3] * (s.F[:, 3] / speed)[:, None]
            hole = noise(q * 7 + seed, seed) * .65 + noise(q * 17 + seed, seed + 1) * .35
            hole = np.clip((hole - .25) / .5, 0, 1)
            s.life = film_life[0] + (film_life[1] - film_life[0]) * hole - .02 * s.F[:, 5]

    def reach(s, T):
        return (1 - np.exp(-s.drag * T)) / s.drag

    def pos(s, t):
        c = s.c
        T = np.maximum(t - c['born'], 0)
        k = ease((t - c['tp'] - .03) / .13)
        x = c['x'] + (c['xc'] - c['x']) * k * .97
        P = c['d'] * (c['top'] * (.06 + .94 * x) * s.reach(T))[:, None]
        w = c['wa'] * x * (T / .25) ** 1.3
        P = P + c['u'] * (np.sin(c['ph'] + x * c['wf']) * w)[:, None] + c['v'] * (np.cos(c['ph'] * .7 + x * c['wf'] * 1.3) * w)[:, None]
        L = [P, np.zeros((1, 3))]
        if len(s.F):
            L.append(s.F[:, :3] * (s.F[:, 3] * s.reach(t))[:, None])
        P = np.concatenate(L)
        if s.floor:
            P[:, 2] -= .5 * G * t * t
        return P

    def rad(s, t, P):
        c = s.c
        T = np.maximum(t - c['born'], 0)
        k = ease((t - c['tp'] - .03) / .13)
        neck = ease((t - c['tp'] + .02) / .07)
        thread = c['th'] / np.sqrt(1 + 7 * T) * (1 - neck * (1 - ease(c['inner'] * 2.2)))
        # waves on the thread before it breaks
        q = c['x'] * 17 + c['ph'] * 5
        thread *= 1 + .16 * np.minimum(T / .08, 1) * (np.sin(q) + np.sin(q * 2.3 + c['ph']) * .8)
        drop = c['rc'] * np.sqrt(np.clip(1 - ((c['x'] - c['xc']) / (c['hw'] * 1.3)) ** 2, 0, 1))
        r = (thread * (1 - k) + drop * k) * np.clip(T / .01, 0, 1)
        L = [r, np.array([s.core * (1 - ease(t / .16))])]
        if len(s.F):
            L.append(s.F[:, 4] / math.sqrt(1 + 9 * t) * (1 - ease((t - s.life) / .025)))
        r = np.concatenate(L)
        if s.floor:
            r = r * np.clip(1 + P[:, 2] / np.maximum(r, 1e-4), 0, 1)
        left = 1 - ease((t - s.dur * .7) / (s.dur * .3))  # the small ones go first
        return np.where(r < .006 * (1 - left), 0, r * (.3 + .7 * left))


T2 = 2 * math.pi
BURSTS = [
    # out of the hole a bullet went in by: a short hollow crown back toward the gun
    dict(name='Entry', dur=.36, seed=11, fingers=12, cone=.85, hollow=.65, speed=2.0, r=.0062, film_life=(.06, .2), drag=4.5, beads=(1, 4), core=.016, tris=1500),
    dict(name='EntryB', dur=.36, seed=23, fingers=9, cone=.6, hollow=.3, speed=2.5, r=.006, film=.65, drag=4.5, beads=(1, 4), core=.014, whip=.5, tris=1500),
    # out of the far side: a long torn jet
    dict(name='Exit', dur=.5, seed=37, fingers=16, cone=.5, hollow=.25, speed=4.8, r=.0115, film=.8, film_life=(.06, .22), drag=4.2, beads=(2, 6), core=.034, pinch=(.07, .2), tris=3400, dense=1.4),
    dict(name='ExitB', dur=.5, seed=58, fingers=13, cone=.72, hollow=.5, speed=4.2, r=.012, film=.95, film_life=(.08, .28), drag=4.2, beads=(2, 5), core=.036, whip=.45, tris=4200, dense=1.8),
    dict(name='ExitC', dur=.5, seed=71, fingers=11, cone=.34, hollow=.1, speed=5.8, r=.0125, film=.6, drag=4.4, beads=(3, 7), core=.03, whip=.6, tris=3000, dense=1.4),
    # a blow: a fan of it to one side
    dict(name='Punch', dur=.44, seed=83, fingers=9, cone=.95, hollow=.6, speed=2.9, r=.008, film=.9, film_life=(.08, .26), drag=3.6, beads=(2, 4), core=.014, arc=(-1.2, 1.2), whip=.5, tris=2600, dense=1.4),
    # onto a floor: a crown up and out of it (a body landing; a big drop, small)
    dict(name='Crown', dur=.5, seed=97, fingers=18, cone=.62, hollow=.8, speed=4.2, r=.0145, film=.98, film_life=(.12, .34), drag=1.2, beads=(1, 3), core=0., floor=True, pinch=(.13, .26), tris=4200, dense=1.9),
    dict(name='CrownB', dur=.46, seed=101, fingers=13, cone=.75, hollow=.6, speed=4.2, r=.0135, film=.9, film_life=(.08, .28), drag=1.2, beads=(1, 4), core=0., floor=True, pinch=(.09, .2), whip=.5, tris=3600, dense=1.7),
]


# ---------------------------------------------------------------- points -> surface
def node_tree(voxel, fillet):
    ng = bpy.data.node_groups.get('BloodSurface') or bpy.data.node_groups.new('BloodSurface', 'GeometryNodeTree')
    ng.nodes.clear()
    ng.interface.clear()
    ng.interface.new_socket('Geometry', in_out='INPUT', socket_type='NodeSocketGeometry')
    ng.interface.new_socket('Geometry', in_out='OUTPUT', socket_type='NodeSocketGeometry')
    N, L = ng.nodes, ng.links
    i, o = N.new('NodeGroupInput'), N.new('NodeGroupOutput')
    m2p = N.new('GeometryNodeMeshToPoints')
    att = N.new('GeometryNodeInputNamedAttribute'); att.data_type = 'FLOAT'; att.inputs['Name'].default_value = 'rad'
    L.new(i.outputs[0], m2p.inputs['Mesh'])
    L.new(att.outputs['Attribute'], m2p.inputs['Radius'])
    p2s = N.new('GeometryNodePointsToSDFGrid')
    p2s.inputs['Voxel Size'].default_value = voxel
    L.new(m2p.outputs[0], p2s.inputs['Points'])
    L.new(att.outputs['Attribute'], p2s.inputs['Radius'])
    last = p2s.outputs[0]
    for _ in range(fillet):
        f = N.new('GeometryNodeSDFGridFillet')
        f.inputs['Iterations'].default_value = 2
        L.new(last, f.inputs[0]); last = f.outputs[0]
    lap = N.new('GeometryNodeSDFGridLaplacian')
    L.new(last, lap.inputs[0]); last = lap.outputs[0]
    g2m = N.new('GeometryNodeGridToMesh')
    g2m.inputs['Threshold'].default_value = 0.
    if 'Adaptivity' in g2m.inputs:
        g2m.inputs['Adaptivity'].default_value = .02
    L.new(last, g2m.inputs[0])
    L.new(g2m.outputs[0], o.inputs[0])
    return ng


def surface(P, r, voxel, tris):
    me = bpy.data.meshes.new('blood_pts')
    me.from_pydata([tuple(p) for p in P], [], [])
    a = me.attributes.new('rad', 'FLOAT', 'POINT'); a.data.foreach_set('value', r.astype(np.float32))
    ob = bpy.data.objects.new('blood_pts', me)
    sc = bpy.context.scene
    sc.collection.objects.link(ob)
    md = ob.modifiers.new('s', 'NODES'); md.node_group = node_tree(voxel, 2)
    tri = ob.modifiers.new('t', 'TRIANGULATE')
    dg = bpy.context.evaluated_depsgraph_get()
    n = len(ob.evaluated_get(dg).data.polygons)
    if n > tris:
        d = ob.modifiers.new('d', 'DECIMATE'); d.ratio = tris / n
        ob.modifiers.new('t2', 'TRIANGULATE')
        dg = bpy.context.evaluated_depsgraph_get()
    em = ob.evaluated_get(dg).data
    V = np.empty(len(em.vertices) * 3, np.float32); em.vertices.foreach_get('co', V)
    F = np.empty(len(em.polygons) * 3, np.int32); em.polygons.foreach_get('vertices', F)
    Nn = np.empty(len(em.vertices) * 3, np.float32); em.vertices.foreach_get('normal', Nn)
    bpy.data.objects.remove(ob); bpy.data.meshes.remove(me)
    return V.reshape(-1, 3), F.reshape(-1, 3), Nn.reshape(-1, 3)


def make(b):
    B = Burst(**b)
    frames = []
    for i in range(int(round(B.dur * FPS))):
        t = max((i + .4) / FPS, .01)
        P = B.pos(t); r = B.rad(t, P)
        vel = (B.pos(t + 1e-3) - B.pos(t - 1e-3)) / 2e-3
        keep = r > .0009
        P, r, vel = P[keep], r[keep], vel[keep]
        if len(P) < 4:
            break
        big = max(np.ptp(P, axis=0).max(), .05)
        V, F, N = surface(P, r, float(np.clip(big / 300, .0010, .0022)), B.tris)
        if len(F) < 4:
            break
        # each vertex: the speed and the thickness of the liquid nearest it
        near = np.concatenate([np.argmin(((V[k:k + 60, None] - P[None]) ** 2).sum(2) / (r[None] + .001) ** 2, 1) for k in range(0, len(V), 60)])
        frames.append(dict(V=V, F=F, N=N, vel=vel[near], thick=np.clip(r[near] / .02, 0, 1)))
    return dict(name=b['name'], frames=frames, dur=B.dur, floor=B.floor)


# ---------------------------------------------------------------- out
def write(path, made):
    """'BLD1', count; each: name (len, ascii), fps f32, floor u8, lo 3f, size f32 (of a cube), vmax f32, frames u16;
    each frame: verts u16, indices u32; positions 3 u16 (0..1 of the cube), normals 3 s8, speeds 3 s8 (x vmax),
    thickness u8, a u8 spare; indices u16. Unity's axes: (x, z, y) of Blender's, so +Y is the way it flies."""
    with open(path, 'wb') as f:
        f.write(b'BLD1' + struct.pack('<i', len(made)))
        for m in made:
            V = np.concatenate([q['V'] for q in m['frames']])[:, [0, 2, 1]]
            lo, size = V.min(0), float(np.ptp(V, axis=0).max())
            vm = float(max(np.abs(q['vel']).max() for q in m['frames']))
            nm = m['name'].encode()
            f.write(struct.pack('<B', len(nm)) + nm + struct.pack('<fB3fffH', FPS, int(m['floor']), *map(float, lo), size, vm, len(m['frames'])))
            for q in m['frames']:
                v = np.round((q['V'][:, [0, 2, 1]] - lo) / size * 65535).astype('<u2')
                n8 = np.round(np.clip(q['N'][:, [0, 2, 1]], -1, 1) * 127).astype('i1')
                s8 = np.round(q['vel'][:, [0, 2, 1]] / vm * 127).astype('i1')
                t8 = np.round(q['thick'] * 255).astype('u1')[:, None]
                rec = np.concatenate([np.ascontiguousarray(v).view('u1').reshape(len(v), 6), n8.view('u1'), s8.view('u1'), t8, np.zeros_like(t8)], 1)
                f.write(struct.pack('<Hi', len(v), q['F'].size) + rec.tobytes())
                f.write(q['F'][:, [0, 2, 1]].astype('<u2').tobytes())  # (y and z swapped mirrors it: turned back to face out)
