"""Verify the JSON actually loaded by DRouteGround against the original probe."""
import contextlib
import io
import json
import runpy
from pathlib import Path

import numpy as np
import shapely as s

D = Path(__file__).resolve().parent
with contextlib.redirect_stdout(io.StringIO()):
    original = runpy.run_path(str(D / "D-route-probe.py"))
layout = json.loads((original["GEO"] / "Resources/DRouteGround.json").read_text("utf-8"))
zone = original["zone"]
Down = original["Down"]


def triangles(group):
    return np.array([[p["x"], p["y"], p["z"]] for patch in layout[group]
                     for p in patch["vertices"]], dtype=np.float32).astype(float).reshape(-1,3,3)


patches = triangles("paving")
ramps = triangles("ramps")
added = np.concatenate([patches, ramps])
normals = np.cross(added[:,1]-added[:,0],added[:,2]-added[:,0])
assert (normals[:,1]>=0).all() and (np.linalg.norm(normals,axis=1)>0).all()
assert s.covers(zone.buffer(.00001),s.multipoints(added[:,:,[0,2]].reshape(-1,2)))
print("Paving faces",len(patches),"ramp faces",len(ramps))
collision = Down(np.concatenate([original["collision"].tri, added]))
visible = Down(np.concatenate([original["visible"].tri, patches]))
cover = s.union_all(collision.poly)
surface = s.union_all(visible.poly)
gaps = sorted(original["gaps"], key=lambda p: original["line"].project(p.centroid))
for gap in gaps:
    pos = np.array(gap.centroid.coords)
    y = collision(pos)[0]
    v = visible(pos)[0]
    print("Probe",pos,"hit Y",y,"render Y",v,"uncovered m2",gap.difference(cover).area,
          "visible gap m2",gap.difference(surface).area)
    assert gap.difference(surface).area < .0001
    if gap.area > .1:
        assert np.isfinite(y) and abs(v-y)<1e-6
        assert gap.difference(cover).area < .0001
    else:
        assert not np.isfinite(y)
for key in ("xz","grid"):
    pts = original[key]
    before = original["y" if key=="xz" else "hits"]
    after = collision(pts)
    print(key, len(pts), "misses", np.isneginf(before).sum(), "->", np.isneginf(after).sum())
    assert not (np.isfinite(before) & np.isneginf(after)).any()
    if key=="xz":
        print("Adjacent center heights >8 cm", (abs(np.diff(before))>.08).sum(), "->",
              (abs(np.diff(after))>.08).sum(), "max", abs(np.diff(after)).max())
        assert len(pts)==20215 and np.isfinite(after).all() and abs(np.diff(after)).max()<.08

for version in ("before","after"):
    path = D/("D-"+version)/"walk.csv"
    walk = np.genfromtxt(path, names=True, delimiter=",")
    section = walk[(walk["s"]>124)&(walk["s"]<142)]
    print(version, "moves", len(walk)-1, "ungrounded", sum(walk["grounded"]==0),
          "max horizontal error",walk["trackingError"].max())
    print("Rocket peak frame dy",abs(np.diff(section["y"])).max(),
          "max |foot-ground-skin|",abs(section["y"]-section["groundY"]-.04).max())
    if version=="before":
        baseline = walk
    else:
        for key in ["step","s","frame","qx","qy","qz","qw"]:
            assert np.array_equal(walk[key],baseline[key])
        print("Max paired XZ difference", np.hypot(walk["x"]-baseline["x"],walk["z"]-baseline["z"]).max())
        assert (walk["grounded"]==1).all() and walk["trackingError"].max()<.01
        assert abs(np.diff(section["y"])).max()<.01
        assert (walk["frame"]>=0).sum()==900
print("PASS")
