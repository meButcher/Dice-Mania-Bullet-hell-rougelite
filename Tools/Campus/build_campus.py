#!/usr/bin/env python3
"""Turns the OpenStreetMap extract of the Rajshahi University campus (osm.json, made by fetch_campus.py) into the game's
arena: Assets/_Game/Resources/Campus/Campus.json, read by CampusView (drawing) and the obstacle map (collision).

  python build_campus.py [osm.json] [out.json] [preview.png]

Needs shapely 2.x (and Pillow for the optional preview). Map data (c) OpenStreetMap contributors, ODbL.
Units: 1 game unit = METERS_PER_UNIT metres; +x = east, +z = north; the arena is the square |x|,|z| <= ARENA_HALF.
"""
import base64, hashlib, json, math, os, sys
import numpy as np
import shapely
from shapely.geometry import LineString, Point, Polygon, MultiPolygon, box
from shapely.ops import unary_union

HERE = os.path.dirname(os.path.abspath(__file__))
OSM = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, 'osm.json')
OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, '..', '..', 'Assets', '_Game', 'Resources', 'Campus', 'Campus.json')
PREVIEW = sys.argv[3] if len(sys.argv) > 3 else None

# ---------------------------------------------------------------- the plot
CENTER = (88.63860, 24.36894)      # lon, lat: central campus (Library, Senate, Shabash Bangladesh, Shaheed Minar, stadium)
SIZE_M = 760.0                     # side of the arena square in metres
ARENA_HALF = 55.0                  # must match Config ArenaHalfSize
METERS_PER_UNIT = SIZE_M / (2 * ARENA_HALF)
RENDER_HALF = 80.0                 # scenery drawn beyond the arena wall
SDF_RES, SDF_HALF = 0.5, 56.0      # collision grid: 0.5 units per cell over the arena
CLEAR_RADIUS = 7.0                 # the hero spawns at the origin: keep it open

INK = [0.17, 0.13, 0.11]
PAL = {
    'grass':  [0.69, 0.79, 0.50],   # the base ground (drawn by the ground shader, here for the preview)
    'lawn':   [0.60, 0.76, 0.42],
    'pitch':  [0.55, 0.74, 0.40],
    'woods':  [0.50, 0.68, 0.38],
    'water':  [0.44, 0.67, 0.68],
    'road':   [0.62, 0.59, 0.55],
    'path':   [0.86, 0.79, 0.62],
    'plaza':  [0.80, 0.58, 0.46],
}
WALLS = [[0.93, 0.86, 0.70], [0.95, 0.90, 0.78], [0.88, 0.74, 0.58], [0.80, 0.47, 0.36], [0.92, 0.82, 0.62]]
ROOFS = [[0.74, 0.71, 0.66], [0.70, 0.66, 0.60], [0.78, 0.74, 0.68]]
ROAD_W = {  # metres
    'trunk': 15, 'primary': 13, 'secondary': 11, 'tertiary': 9, 'unclassified': 7, 'residential': 7, 'service': 5,
    'living_street': 6, 'road': 6, 'trunk_link': 8, 'primary_link': 8, 'secondary_link': 7, 'tertiary_link': 6,
}
PATH_W = {'footway': 2.5, 'path': 2.2, 'pedestrian': 4, 'cycleway': 2.5, 'track': 3, 'steps': 2.5}

lon0, lat0 = CENTER
MX = 111320.0 * math.cos(math.radians(lat0))
MY = 110540.0


def to_m(lon, lat): return ((lon - lon0) * MX, (lat - lat0) * MY)


def h(s): return int(hashlib.md5(str(s).encode()).hexdigest()[:8], 16)


data = json.load(open(OSM, encoding='utf-8'))
els = data['elements']

# ---------------------------------------------------------------- read the map (in metres around CENTER)
buildings, water, lawns, pitches, woods, plazas, roads, paths, tree_rows, trees, landmarks = [], [], [], [], [], [], [], [], [], [], []


def ring(geom): return [to_m(g['lon'], g['lat']) for g in geom if g]


def polys_of(e):
    """Closed rings of a way, or the outer rings of a multipolygon relation."""
    if e['type'] == 'way':
        pts = ring(e.get('geometry', []))
        if len(pts) >= 4 and pts[0] == pts[-1]:
            p = Polygon(pts)
            return [p if p.is_valid else p.buffer(0)]
        return []
    out = []
    for m in e.get('members', []):
        if m.get('role') == 'outer' and m.get('geometry'):
            pts = ring(m['geometry'])
            if len(pts) >= 4 and pts[0] == pts[-1]:
                p = Polygon(pts)
                out.append(p if p.is_valid else p.buffer(0))
    return out


for e in els:
    t = e.get('tags', {})
    if e['type'] == 'node':
        x, y = to_m(e['lon'], e['lat'])
        if t.get('natural') == 'tree': trees.append((x, y, 'osm'))
        name = (t.get('name:en') or t.get('name') or '')
        lname = name.lower()
        kind = ('shabash' if 'shabash' in lname else 'minar' if ('central shahid minar' in lname or 'central shaheed minar' in lname)
                else 'memorial' if 'martyred intellectual' in lname else None)
        if kind:
            landmarks[:] = [l for l in landmarks if l[0] != kind]   # a mapped node beats a polygon centroid
            landmarks.append((kind, x, y, name))
        continue
    lname = (t.get('name:en') or t.get('name') or '').lower()
    kind = ('shabash' if 'shabash' in lname else 'minar' if ('central shahid minar' in lname or 'central shaheed minar' in lname)
            else 'memorial' if 'martyred intellectual' in lname else None)
    if kind and t.get('historic') == 'monument' and not any(k == kind for k, *_ in landmarks):
        ps = polys_of(e)
        if ps:
            c = ps[0].centroid
            landmarks.append((kind, c.x, c.y, t.get('name:en') or t.get('name')))
    if 'building' in t:
        for p in polys_of(e): buildings.append((p, t, e['id']))
        continue
    hw = t.get('highway')
    if hw and e['type'] == 'way':
        pts = ring(e.get('geometry', []))
        if len(pts) < 2: continue
        if t.get('area') == 'yes' and hw == 'pedestrian':
            plazas += polys_of(e)
        elif hw in ROAD_W:
            roads.append(LineString(pts).buffer(ROAD_W[hw] / 2, quad_segs=3, cap_style='round'))
        elif hw in PATH_W:
            paths.append(LineString(pts).buffer(PATH_W[hw] / 2, quad_segs=2))
        continue
    nat, lei, lu = t.get('natural'), t.get('leisure'), t.get('landuse')
    if nat == 'water' or 'water' in t or lu in ('reservoir', 'basin') or lei == 'swimming_pool':
        water += polys_of(e)
    elif nat == 'tree_row' and e['type'] == 'way':
        tree_rows.append(LineString(ring(e.get('geometry', []))))
    elif nat in ('wood', 'scrub') or lu == 'forest':
        woods += polys_of(e)
    elif lei in ('pitch', 'stadium', 'track'):
        pitches += polys_of(e)
    elif lei in ('park', 'garden', 'playground', 'recreation_ground') or lu in ('grass', 'meadow', 'recreation_ground', 'village_green'):
        lawns += polys_of(e)

U = 1.0 / METERS_PER_UNIT
render_box_m = box(-RENDER_HALF / U, -RENDER_HALF / U, RENDER_HALF / U, RENDER_HALF / U)


def to_units(g): return shapely.transform(g, lambda c: c * U)


def clip(g): return g.intersection(render_box_m)


def U2(g): return to_units(clip(g)) if not g.is_empty else g

# ---------------------------------------------------------------- landmarks replace their small footprints
stadium = None
kept = []
for p, t, oid in buildings:
    name = (t.get('name:en') or t.get('name') or '')
    if 'stadium' in name.lower() and p.area > 5000 and stadium is None:
        stadium = p
        continue
    if p.area < 600 and any(p.buffer(6).contains(Point(x, y)) for _, x, y, _ in landmarks):
        continue  # the hand-built landmark stands here
    kept.append((p, t, oid))
buildings = kept

# ---------------------------------------------------------------- solids (metres) for the clear spawn spot
def levels(t, area):
    for k in ('building:levels', 'levels'):
        try: return max(1.0, float(t[k].split(';')[0]))
        except (KeyError, ValueError): pass
    try: return max(1.0, float(t['height'].replace('m', '')) / 3.2)
    except (KeyError, ValueError): pass
    b = t.get('building', 'yes')
    if b in ('house', 'hut', 'shed', 'kiosk', 'roof', 'garage'): return 1.0
    if b in ('university', 'college', 'school', 'dormitory', 'residential', 'apartments', 'hospital', 'office'): return 4.0
    if area > 1500: return 4.0
    if area > 300: return 2.0
    return 1.0


stand_ring = None
if stadium is not None:
    inner = stadium.buffer(-26)
    stand_ring = stadium.difference(inner)
    c = stadium.centroid
    for ang in (0, 90, 180, 270):  # four entrances
        a = math.radians(ang)
        gate = LineString([(c.x, c.y), (c.x + math.cos(a) * 400, c.y + math.sin(a) * 400)]).buffer(9)
        stand_ring = stand_ring.difference(gate)
    pitches.append(inner.buffer(-2))

solid_m = unary_union([p for p, _, _ in buildings] + ([stand_ring] if stand_ring is not None else []))
water_m = unary_union(water) if water else Polygon()
blocked_m = unary_union([solid_m, water_m])

# Slide the origin to the nearest spot with a clear circle around it (the hero spawns there).
best, bestd = (0.0, 0.0), -1.0
for dx in np.arange(-80, 81, 8):
    for dy in np.arange(-80, 81, 8):
        d = blocked_m.distance(Point(dx, dy))
        score = min(d, CLEAR_RADIUS / U) - 0.02 * math.hypot(dx, dy)
        if score > bestd: best, bestd = (float(dx), float(dy)), score
ox, oy = best


def shift(g): return shapely.transform(g, lambda c: c - np.array([ox, oy]))


buildings = [(shift(p), t, oid) for p, t, oid in buildings]
water = [shift(p) for p in water]; lawns = [shift(p) for p in lawns]; pitches = [shift(p) for p in pitches]
woods = [shift(p) for p in woods]; plazas = [shift(p) for p in plazas]; roads = [shift(p) for p in roads]
paths = [shift(p) for p in paths]; tree_rows = [shift(p) for p in tree_rows]
trees = [(x - ox, y - oy, k) for x, y, k in trees]
landmarks = [(k, x - ox, y - oy, n) for k, x, y, n in landmarks]
stand_ring = shift(stand_ring) if stand_ring is not None else None
stadium = shift(stadium) if stadium is not None else None

# ---------------------------------------------------------------- layers (units)
def union_u(lst):
    if not lst: return Polygon()
    return to_units(clip(unary_union(lst).buffer(0)))


road_u = union_u(roads)
path_u = union_u(paths).difference(road_u)
plaza_u = union_u(plazas).difference(road_u)
water_u = union_u(water)
pitch_u = union_u(pitches).difference(water_u)
lawn_u = union_u(lawns).difference(pitch_u).difference(water_u)
woods_u = union_u(woods).difference(water_u)
build_u = [(to_units(clip(p)).simplify(0.05), t, oid) for p, t, oid in buildings]
build_u = [(p, t, oid) for p, t, oid in build_u if not p.is_empty and p.area > 0.06]
stand_u = to_units(clip(stand_ring)) if stand_ring is not None else None


def polys(g):
    if g is None or g.is_empty: return []
    if isinstance(g, Polygon): return [g]
    return [p for p in getattr(g, 'geoms', []) if isinstance(p, Polygon) and not p.is_empty]


def tris(g):
    """Constrained Delaunay triangulation -> flat vertex list and index list (2 decimals)."""
    verts, idx, vmap = [], [], {}
    for p in polys(g):
        p = p.simplify(0.04)
        if p.is_empty or p.area < 1e-3: continue
        for tri in polys(shapely.constrained_delaunay_triangles(p)):
            cs = list(tri.exterior.coords)[:3]
            # keep counter-clockwise seen from above (+y up, x east, z north)
            (ax, az), (bx, bz), (cx, cz) = cs
            if (bx - ax) * (cz - az) - (bz - az) * (cx - ax) < 0: cs = [cs[0], cs[2], cs[1]]
            for (x, z) in cs:
                key = (round(x, 2), round(z, 2))
                if key not in vmap:
                    vmap[key] = len(verts) // 2
                    verts += [key[0], key[1]]
                idx.append(vmap[key])
    return verts, idx


def rings(g, simplify=0.03):
    out = []
    for p in polys(g):
        for r in [p.exterior] + list(p.interiors):
            r = r.simplify(simplify)
            cs = [round(v, 2) for c in r.coords for v in c]
            if len(cs) >= 6: out.append(cs)
    return out


ground = []
for name, g, pattern, y in (('woods', woods_u, 1, 0.002), ('lawn', lawn_u, 1, 0.004), ('pitch', pitch_u, 2, 0.006),
                            ('path', path_u, 0, 0.010), ('plaza', plaza_u, 4, 0.011), ('road', road_u, 0, 0.012),
                            ('water', water_u, 3, 0.014)):
    v, i = tris(g)
    if i: ground.append({'layer': name, 'color': PAL[name], 'pattern': pattern, 'y': y, 'verts': v, 'idx': i})

lines = []
for g, w in ((road_u, 0.07), (water_u, 0.08), (lawn_u, 0.045), (pitch_u, 0.05), (plaza_u, 0.05), (path_u, 0.035), (woods_u, 0.04)):
    for r in rings(g): lines.append({'w': w, 'p': r})
# road centre dashes on the wide roads
for r in roads:
    pass

# ---------------------------------------------------------------- buildings
out_build = []
for p, t, oid in build_u:
    area_m = p.area / (U * U)
    lv = levels(t, area_m)
    height = min(4.5, 0.18 + lv * 3.4 * U * 1.25)  # mild vertical exaggeration, capped for the camera
    name = t.get('name:en') or t.get('name') or ''
    k = h(oid)
    wall = WALLS[k % len(WALLS)]
    b = t.get('building', 'yes')
    if b == 'mosque' or 'mosque' in name.lower(): wall = [0.97, 0.95, 0.90]
    for poly in polys(p):
        v, i = tris(poly)
        if not i: continue
        out_build.append({'name': name, 'h': round(height, 2), 'levels': lv, 'wall': wall, 'roof': ROOFS[k % len(ROOFS)],
                          'rings': [{'p': r} for r in rings(poly, 0.02)], 'verts': v, 'idx': i})
if stand_u is not None:
    for poly in polys(stand_u):
        v, i = tris(poly)
        if i:
            out_build.append({'name': 'Rajshahi University Stadium (stands)', 'h': 0.9, 'levels': 0, 'wall': [0.86, 0.80, 0.70],
                              'roof': [0.80, 0.42, 0.34], 'rings': [{'p': r} for r in rings(poly, 0.02)], 'verts': v, 'idx': i, 'stands': 1})

# ---------------------------------------------------------------- trees (OSM trees, tree rows, woods + illustrative road / lawn trees)
rng = np.random.default_rng(7)
# A crown is up to ~0.8 units across its radius: keep the whole tree off buildings, ponds, roads and the arena wall.
TREE_R = 0.85
wall_band = box(-ARENA_HALF - 1.4, -ARENA_HALF - 1.4, ARENA_HALF + 1.4, ARENA_HALF + 1.4).difference(
    box(-ARENA_HALF + 1.4, -ARENA_HALF + 1.4, ARENA_HALF - 1.4, ARENA_HALF - 1.4))
keep_out = unary_union([to_units(p).buffer(TREE_R) for p, _, _ in buildings]
                       + [water_u.buffer(TREE_R + 0.1), road_u.buffer(0.35), plaza_u.buffer(0.2), wall_band])
if stand_u is not None: keep_out = keep_out.union(stand_u.buffer(TREE_R + 0.2))
tree_pts = []


mark_pts = [(x * U, y * U) for _, x, y, _ in landmarks]


def add_tree(x, z, s, src):
    if abs(x) > RENDER_HALF - 1 or abs(z) > RENDER_HALF - 1: return
    if any((x - mx) ** 2 + (z - mz) ** 2 < 3.2 ** 2 for mx, mz in mark_pts): return
    if math.hypot(x, z) < CLEAR_RADIUS: return
    if keep_out.contains(Point(x, z)): return
    for (tx, tz, _, _) in tree_pts[-40:]:
        if (tx - x) ** 2 + (tz - z) ** 2 < 0.9: return
    tree_pts.append((round(x, 2), round(z, 2), round(s, 2), src))


for x, y, _ in trees: add_tree(x * U, y * U, rng.uniform(0.9, 1.25), 0)
for ln in tree_rows:
    lu = to_units(ln)
    for d in np.arange(0, lu.length, 1.3):
        q = lu.interpolate(d); add_tree(q.x, q.y, rng.uniform(0.85, 1.15), 0)
for wp in polys(woods_u):
    minx, minz, maxx, maxz = wp.bounds
    for x in np.arange(minx, maxx, 1.6):
        for z in np.arange(minz, maxz, 1.6):
            jx, jz = x + rng.uniform(-0.5, 0.5), z + rng.uniform(-0.5, 0.5)
            if wp.contains(Point(jx, jz)): add_tree(jx, jz, rng.uniform(0.8, 1.2), 0)
# Illustrative: rows of shade trees along the campus roads (RU's roads are lined with big trees) and some in the lawns.
for ln_geom in roads:
    for bd in polys(to_units(ln_geom)):
        ext = bd.exterior
        step = 2.1
        for d in np.arange(rng.uniform(0, step), ext.length, step):
            q = ext.interpolate(d)
            # push 0.7 units off the kerb, outwards
            n = ext.interpolate(d + 0.05)
            dx, dz = n.x - q.x, n.y - q.y
            l = math.hypot(dx, dz) or 1
            ox_, oz_ = dz / l * 0.7, -dx / l * 0.7
            cand = (q.x + ox_, q.y + oz_)
            if bd.contains(Point(cand)): cand = (q.x - ox_, q.y - oz_)
            if rng.random() < 0.55: add_tree(cand[0], cand[1], rng.uniform(0.9, 1.3), 1)
lawn_all = unary_union([lawn_u, Polygon()])
for x in np.arange(-RENDER_HALF, RENDER_HALF, 3.4):
    for z in np.arange(-RENDER_HALF, RENDER_HALF, 3.4):
        if rng.random() < 0.16:
            add_tree(x + rng.uniform(-1.2, 1.2), z + rng.uniform(-1.2, 1.2), rng.uniform(0.8, 1.2), 1)
tree_flat = [v for (x, z, s, src) in tree_pts for v in (x, z, s)]

# ---------------------------------------------------------------- landmarks (hand-built in CampusView)
out_marks = []
for k, x, y, n in landmarks:
    out_marks.append({'kind': k, 'name': n, 'x': round(x * U, 2), 'z': round(y * U, 2)})
if stadium is not None:
    c = to_units(stadium).centroid
    out_marks.append({'kind': 'stadium', 'name': 'Rajshahi University Stadium', 'x': round(c.x, 2), 'z': round(c.y, 2)})

# ---------------------------------------------------------------- the arena wall: the square edge, broken where it would
# cross a pond, a building or the stands (a wall standing in water or through a house looks wrong)
wall_gap = unary_union([water_u.buffer(0.6)] + [to_units(p).buffer(0.5) for p, _, _ in buildings]
                       + ([stand_u.buffer(0.5)] if stand_u is not None else []))
wall_segs = []
A = ARENA_HALF
for a, b in (((-A, A), (A, A)), ((A, A), (A, -A)), ((A, -A), (-A, -A)), ((-A, -A), (-A, A))):
    rest = LineString([a, b]).difference(wall_gap)
    for ln in getattr(rest, 'geoms', [rest]):
        if ln.is_empty or ln.length < 1.2: continue
        (x0, z0), (x1, z1) = ln.coords[0], ln.coords[-1]
        wall_segs += [round(x0, 2), round(z0, 2), round(x1, 2), round(z1, 2)]

# ---------------------------------------------------------------- collision: signed distance (units), two channels
landmark_solids = [Point(m['x'], m['z']).buffer({'shabash': 1.15, 'minar': 1.9, 'memorial': 1.0}.get(m['kind'], 0))
                   for m in out_marks if m['kind'] in ('shabash', 'minar', 'memorial')]
walls_u = unary_union([to_units(p) for p, _, _ in buildings] + ([stand_u] if stand_u is not None else []) + landmark_solids)
walk_u = unary_union([walls_u, water_u])
n = int(round(2 * SDF_HALF / SDF_RES))
cs = -SDF_HALF + (np.arange(n) + 0.5) * SDF_RES
X, Z = np.meshgrid(cs, cs)  # row = z, col = x


def sdf(g):
    xs, zs = X.ravel(), Z.ravel()
    inside = shapely.contains_xy(g, xs, zs)
    pts = shapely.points(xs, zs)
    d = shapely.distance(g.boundary, pts)
    d = np.where(inside, -d, d)
    q = np.clip(np.round(d * 16), -127, 127).astype(np.int8)   # 1/16 unit steps, +-7.9 units
    return base64.b64encode(q.tobytes()).decode()


out = {
    'credit': 'Map data (c) OpenStreetMap contributors, ODbL. Rajshahi University campus, built by Tools/Campus/build_campus.py.',
    'plot': {'lon': lon0 + ox / MX, 'lat': lat0 + oy / MY, 'metersPerUnit': METERS_PER_UNIT, 'arenaHalf': ARENA_HALF,
             'renderHalf': RENDER_HALF},
    'ink': INK, 'grass': PAL['grass'],
    'ground': ground, 'lines': lines, 'buildings': out_build, 'trees': tree_flat, 'landmarks': out_marks, 'wall': wall_segs,
    'sdf': {'res': SDF_RES, 'half': SDF_HALF, 'n': n, 'scale': 1 / 16, 'walk': sdf(walk_u), 'shot': sdf(walls_u)},
}
os.makedirs(os.path.dirname(OUT), exist_ok=True)
with open(OUT, 'w', encoding='utf-8') as f: json.dump(out, f, separators=(',', ':'))
inner = box(-ARENA_HALF, -ARENA_HALF, ARENA_HALF, ARENA_HALF)
print(f'origin shifted by ({ox:.0f}, {oy:.0f}) m; clear radius at spawn {walk_u.distance(Point(0, 0)):.1f} units')
print(f'{len(out_build)} building parts ({sum(1 for b in build_u if b[0].intersects(inner))} in the arena), '
      f'{len(tree_pts)} trees ({sum(1 for t in tree_pts if t[3] == 0)} mapped), {len(out_marks)} landmarks: '
      f'{[m["kind"] for m in out_marks]}')
print(f'arena blocked: buildings {walls_u.intersection(inner).area / inner.area:.0%}, water {water_u.intersection(inner).area / inner.area:.0%}')
print(f'{os.path.getsize(OUT) / 1e6:.2f} MB -> {OUT}')

# ---------------------------------------------------------------- optional preview (top view, like the game draws it)
if PREVIEW:
    from PIL import Image, ImageDraw
    S = 8
    W = int(2 * RENDER_HALF * S)
    img = Image.new('RGB', (W, W), tuple(int(c * 255) for c in PAL['grass']))
    dr = ImageDraw.Draw(img)
    P = lambda x, z: ((x + RENDER_HALF) * S, (RENDER_HALF - z) * S)
    col = lambda c: tuple(int(v * 255) for v in c)
    for gl in ground:
        v, idx = gl['verts'], gl['idx']
        for a in range(0, len(idx), 3):
            dr.polygon([P(v[2 * idx[a + k]], v[2 * idx[a + k] + 1]) for k in range(3)], fill=col(gl['color']))
    for ln in lines:
        pts = [P(ln['p'][i], ln['p'][i + 1]) for i in range(0, len(ln['p']), 2)]
        dr.line(pts, fill=col(INK), width=max(1, int(ln['w'] * S * 1.5)))
    for b in out_build:
        for r in [rr['p'] for rr in b['rings'][:1]]:
            pts = [P(r[i], r[i + 1]) for i in range(0, len(r), 2)]
            dr.polygon(pts, fill=col(b['wall']), outline=col(INK))
    for i in range(0, len(tree_flat), 3):
        x, z = P(tree_flat[i], tree_flat[i + 1]); s = tree_flat[i + 2] * 0.62 * S
        dr.ellipse([x - s, z - s, x + s, z + s], fill=(96, 150, 70), outline=col(INK))
    for m in out_marks:
        x, z = P(m['x'], m['z']); dr.rectangle([x - 6, z - 6, x + 6, z + 6], fill=(200, 40, 40))
    for i in range(0, len(wall_segs), 4):
        dr.line([P(wall_segs[i], wall_segs[i + 1]), P(wall_segs[i + 2], wall_segs[i + 3])], fill=(150, 40, 40), width=5)
    dr.ellipse([P(-1, 1), P(1, -1)], fill=(255, 255, 255))
    img.save(PREVIEW)
