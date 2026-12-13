"""Offline, read-only D route check. Run with Python 3, NumPy and Shapely 2.
All measurements are in Unity metres. No editor session or asset import.
"""
import json
import re
from pathlib import Path

import numpy as np
import shapely as s
from shapely.geometry import LineString, Point

D = Path(__file__).resolve().parent
ROOT = D.parents[1]
ASSETS = ROOT / "Assets"
GEO = ASSETS / "OutdoorCampus/Geometry"
SOURCE = ASSETS / "CampusFullBase/Source"
EYE = 1.63
radius = 5.0
report = json.loads((D / "baseline-2026-12-13/continuous-walk.json").read_text("utf-8-sig"))
targets = json.loads((D / "targets.json").read_text("utf-8-sig"))["targets"]
ids = [t["id"] for t in targets if t["film"]]
assert ids == ["n-corridor", "rocket", "courts-approach"]
trips = [next(w for w in report["trips"] if w["id"] == name) for name in ids]
assert all(a["reached"] == b["from"] for a, b in zip(trips, trips[1:]))
line = LineString([(p["x"], p["z"]) for w in trips for p in w["actual"]])
zone = line.buffer(radius, quad_segs=64)
xmin, zmin, xmax, zmax = zone.bounds
center = next(t["point"] for t in targets if t["id"] == "campus-center")
print("campus-center offset", line.distance(Point(center["x"], center["z"])))
print("actual polyline / walked", line.length, sum(t["traveledMeters"] for t in trips))


def mesh(path):
    text = path.read_text("utf-8")

    def field(key):
        return re.search(" " + key + ": (.*)", text)[1]

    indices = np.frombuffer(bytes.fromhex(field("m_IndexBuffer")),
                            dtype="<u4" if int(field("m_IndexFormat")) else "<u2")
    vertices = np.frombuffer(bytes.fromhex(field("_typelessdata")), dtype="<f4")
    vertices = vertices.reshape(int(field("m_VertexCount")), -1)[:, :3]
    return vertices[indices.reshape(-1, 3)].astype(float)


def nearby(lo, hi):
    return ((lo[:, 0] <= xmax) & (hi[:, 0] >= xmin) & (lo[:, 2] <= zmax) &
            (hi[:, 2] >= zmin) & (lo[:, 1] <= EYE))


def fbx_triangles(filename):
    """Read existing ASCII FBX without importing. Apply the prefab transforms."""
    def data(stream, dtype):
        parts = []
        for row in stream:
            if b"}" in row:
                break
            parts.append(row.strip())
        return np.fromstring(b"".join(parts).split(b":")[-1], dtype=dtype, sep=",")

    with (SOURCE / filename).open("rb") as stream:
        for row in stream:
            if row.startswith(b"\t\tVertices: *"):
                v = data(stream, "f").reshape(-1, 3)
                v[:, 2] *= -1
                v += np.array([1080, 0, -2240], dtype="f")
            if row.startswith(b"\t\tPolygonVertexIndex: *"):
                idx = data(stream, "i")
                ends = np.flatnonzero(idx < 0)
                idx[ends] = ~idx[ends]
                starts = np.r_[0, ends[:-1]+1]
                if filename == "Campus_Collider.fbx":
                    assert np.all(ends-starts == 2)
                # Larger display polygons are represented by Unity's extracted faces.
                starts = starts[ends-starts == 2]
                tri = v[idx[starts[:, None]+np.arange(3)]]
                yield tri[nearby(tri.min(1), tri.max(1))].astype(float)


def terrain(tri):
    poly = s.polygons(tri[:, :, [0, 2]])
    keep = (s.area(poly) > 1e-10) & s.intersects(poly, zone)
    return tri[keep], poly[keep]


class Down:
    """Intersect downward rays with triangles, taking the highest hit below eye."""
    def __init__(self, tri):
        self.tri, self.poly = terrain(tri)
        self.tree = s.STRtree(self.poly)
        a, b, c = self.tri.transpose(1, 0, 2)
        self.normal = np.cross(b-a, c-a)

    def __call__(self, xz):
        top = np.full(len(xz), -np.inf)
        for start in range(0, len(xz), 20000):
            coords = xz[start:start+20000]
            i, j = self.tree.query(s.points(coords), predicate="intersects")
            normal = self.normal[j]
            delta = self.tri[j, 0, :][:, [0, 2]] - coords[i]
            y = self.tri[j, 0, 1] + (normal[:, [0, 2]]*delta).sum(1)/normal[:, 1]
            valid = y <= EYE
            np.maximum.at(top, start+i[valid], y[valid])
        return top


def clear_view(eye, target, tri):
    # Two-sided Moller-Trumbore, extending the view ray beyond the opening.
    direction = target-eye
    a, b, c = tri.transpose(1, 0, 2)
    h = np.cross(direction, c-a)
    dot = lambda x, y: (x*y).sum(axis=1)
    det = dot(b-a, h)
    valid = abs(det) > 1e-10
    det[~valid] = 1
    q = np.cross(eye-a, b-a)
    u = dot(eye-a, h)/det
    v = dot(direction, q)/det
    t = dot(c-a, q)/det
    return not np.any(valid & (u >= 0) & (v >= 0) & (u+v <= 1) & (t > 0))


base = np.concatenate([mesh(f) for f in GEO.glob("Source faces *.asset")])
base = base[nearby(base.min(1), base.max(1))]
paving = np.concatenate([mesh(ASSETS / "CampusDec11" / f"{n}.asset")
                         for n in ["NConnectedPaving", "NCorridorPaving"]])
apron = mesh(GEO / "N surveyed apron.asset")
collision = Down(np.concatenate([base, paving, apron, *fbx_triangles("Campus_Collider.fbx")]))
# Display paving is shifted down 25 mm. Include small visible triangles omitted
# from collision extraction, plus crosswalk paint. No vegetation as ground.
small = np.concatenate(list(fbx_triangles("Campus_All.fbx")))
small = small[np.linalg.norm(np.cross(small[:, 1]-small[:, 0],
                                      small[:, 2]-small[:, 0]), axis=1) < .004]
display = np.concatenate([base, paving-[0, .025, 0], apron, small,
                          mesh(ASSETS / "CampusDec11/NConnectedCrosswalk.asset")])
visible = Down(display)
distance = np.r_[np.arange(0, line.length, .01), line.length]
xz = s.get_coordinates(s.line_interpolate_point(line, distance))
y = collision(xz)
print("1 cm center rays / misses", len(y), np.isneginf(y).sum())
for k in np.flatnonzero(abs(np.diff(y)) > .08):
    print("crossing", distance[k:k+2], xz[k:k+2], y[k:k+2])

# Sample only the buffered line. Resolve thin gaps exactly in XZ as well.
s.prepare(zone)
xx, zz = np.meshgrid(np.arange(xmin, xmax, .05), np.arange(zmin, zmax, .05))
inside = s.contains_xy(zone, xx, zz)
grid = np.c_[xx[inside], zz[inside]]
hits = collision(grid)
print("5 cm area rays / misses", len(hits), np.isneginf(hits).sum())
print("height bins", np.unique(hits.round(3), return_counts=True))
field = np.full(xx.shape, np.nan)
field[inside] = hits
field[~np.isfinite(field)] = np.nan
for axis in (0, 1):
    delta = np.abs(np.diff(field, axis=axis))
    print("5 cm adjacent changes > 8 cm", axis,
          np.unique(delta[delta > .08].round(3), return_counts=True))
surface = s.union_all(visible.poly)
gaps = [g for g in s.get_parts(zone.difference(s.union_all(collision.poly))) if g.area > 1e-7]
for g in sorted(gaps, key=lambda p: line.project(p.centroid)):
    pos = np.array(g.centroid.coords[0])
    points = np.array(g.exterior.coords)
    # Longest chord between vertices, restricted to the gap.
    lengths = np.linalg.norm(points[:, None]-points[None, :], axis=2)
    for idx in np.argsort(lengths.ravel())[::-1]:
        i, j = np.unravel_index(idx, lengths.shape)
        if g.buffer(1e-8).covers(LineString([points[i], points[j]])):
            break
    eye = line.interpolate(line.project(g.centroid))
    sight = np.isneginf(visible(pos[None])[0]) and clear_view(
        np.array([eye.x, EYE, eye.y]), np.array([pos[0], 0., pos[1]]), display)
    print("gap", pos, "chord", points[[i, j]], lengths[i, j], "offset", line.distance(g),
          "area", g.area, "visual opening", g.difference(surface).area,
          "collision/display Y", collision(pos[None]), visible(pos[None]),
          "eye", eye, "unoccluded", sight)
    assert np.isneginf(collision(pos[None])[0])

# Continuous high edges, excluding the artificial boundary of the survey strip.
for height in (.15, 1.20):
    mask = np.all(abs(collision.tri[:, :, 1] - height) < .001, axis=1)
    patch = s.union_all(collision.poly[mask])
    print("level", height, "centerline", patch.intersection(line))
    for edge in s.get_parts(patch.boundary.intersection(zone)):
        if edge.length > .05:
            print("edge", edge.coords[0], edge.coords[-1], edge.length, edge.distance(line))
