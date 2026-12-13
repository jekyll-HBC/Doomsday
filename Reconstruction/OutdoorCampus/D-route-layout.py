"""Generate the additive route geometry from measured baseline edges (stdout only)."""
import io
import contextlib
import json
import runpy
from pathlib import Path

import numpy as np
import shapely as s
from shapely.geometry import LineString

with contextlib.redirect_stdout(io.StringIO()):
    data = runpy.run_path(str(Path(__file__).with_name("D-route-probe.py")))
zone, line = data["zone"], data["line"]
gaps = sorted([g for g in data["gaps"] if g.area > .1], key=lambda g: line.project(g.centroid))
assert len(gaps) == 4


def pack(label, triangles):
    return dict(label=label, vertices=[dict(x=round(float(x), 6), y=round(float(y), 7),
                                            z=round(float(z), 6)) for face in triangles for x,y,z in face])


def up(points):
    t = np.array(points)
    return t if np.cross(t[1]-t[0], t[2]-t[0])[1] > 0 else t[::-1]


# Median of the two bordering paving heights, minus 3 cm.
levels = [(0, -.065), (0, -.065), (0, -.025), (0, -.025)]
paving = []
for gap, name, levels_at_edge in zip(gaps, ["Spawn", "Corridor", "Crosswalk right", "Crosswalk left"], levels):
    y = float(np.median(levels_at_edge)) - .03
    # Limit even the overlap to the 5 m route buffer.
    patch = gap.buffer(.10, quad_segs=8).intersection(zone)
    faces = s.get_parts(s.constrained_delaunay_triangles(patch))
    tris = [up([(x, y, z) for x,z in list(f.exterior.coords)[:3]]) for f in faces if f.area > 1e-10]
    # Close the vertical reveal at the old pavement. At grazing angles, a 10 cm
    # horizontal overlap alone still leaves a view underneath the raised edge.
    # Do not add walls at the artificial 5 m cut or against crosswalk paint.
    ring = np.array(gap.exterior.coords)
    for a, b in zip(ring, ring[1:]):
        length = np.linalg.norm(b-a)
        if length < .0001:
            continue
        normal = np.array([b[1]-a[1],a[0]-b[0]])/length
        if not gap.exterior.is_ccw:
            normal *= -1
        outside = (a+b)*.5+normal*.0001
        if not s.contains_xy(zone, *outside):
            continue
        top = data["visible"](outside[None])[0]
        if top > .001:
            top = data["collision"](outside[None])[0]-.025
        if not np.isfinite(top) or abs(top-y)<.001:
            continue
        ax,az = a
        bx,bz = b
        lo,hi = sorted([y,top])
        ll,lr,ul,ur = (ax,lo,az),(bx,lo,bz),(ax,hi,az),(bx,hi,bz)
        tris.extend([[ll,lr,ul],[ul,lr,ur]])
    paving.append(pack(name, tris))

# Retain the raised surface. Add 90 cm perpendicular run at both crossed edges.
# Taper the ramp ends outside the walking line to avoid abrupt side edges.
ramps = []
for start, end, side, name in [
        ((-12.8699951171875,-16.31005859375), (35.989990234375,-43.39990234375), 1, "Rocket entry"),
        ((-12.5,-17.739990234375), (37.1700439453125,-44.820068359375), -1, "Rocket exit")]:
    edge = LineString([start,end])
    p = np.array(edge.intersection(line).coords[0])
    tangent = np.subtract(end,start)/edge.length
    normal = np.array([-tangent[1],tangent[0]])*side
    def point(t, run):
        x,z = p+t*tangent+run*normal
        return (x, .150016-run/6, z)
    a,b,c,e = point(-5,0),point(5,0),point(5,.9),point(-5,.9)
    ramps.append(pack(name,[up(v) for v in [(a,b,c),(a,c,e),(a,e,point(-6,0)),(b,c,point(6,0))]]))
print(json.dumps(dict(paving=paving, ramps=ramps),separators=(",",":")))
