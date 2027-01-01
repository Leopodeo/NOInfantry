"""Compare QA-SeatMotion runs by folder, or the two latest completed runs."""
import csv, sys, math
from statistics import median
from pathlib import Path

def p95(values):
    return sorted(values)[(len(values)-1)*95//100]

def run(folder):
    source = folder if folder.suffix==".csv" else folder/"peers/client/outputs/SeatMotion.csv"
    with source.open(encoding="utf-8-sig") as file:
        data = list(csv.DictReader(file))
    print(folder.name)
    reference = {}
    points = ["cam", "seat", "head", "spine", "head_cam", "spine_cam"]
    for member in sorted({r["member"] for r in data}):
        rest = [r for r in data if r["phase"]=="park" and r["member"]==member]
        if not rest:
            print("  no stationary baseline")
            return
        for p in points:
            reference[(member,p)] = [median(float(r[p+"_"+d]) for r in rest) for d in "xyz"]
    for phase in ["park","cruise","yaw"]:
        current = [r for r in data if r["phase"]==phase]
        if not current:continue
        number = len({r["frame"] for r in current})
        viewed = [r for r in current if r["in_view"]=="1"]
        print(f"  {phase}, {number} rendered frames, {len(viewed)} in-frame head+spine samples")
        offsets={}
        for p in points:
            values = [math.dist([float(r[p+"_"+d]) for d in "xyz"],reference[(r["member"],p)])*1000 for r in current]
            offsets[p] = p95(values)
        print("    p95 distance from parked pose (mm)  "+"  ".join(f"{p}={v:.2f}" for p,v in offsets.items()))
        metrics={}
        for metric in ("seat_mm","eye_mm","head_mm","spine_mm","head_bone_mm","spine_bone_mm","head_eye_mm","spine_eye_mm","pixels"):
            sel=viewed if metric=="pixels" else current
            if sel:metrics[metric]=p95([float(r[metric]) for r in sel])
        print("    p95 interframe step  "+"  ".join(f"{p}={v:.2f}" for p,v in metrics.items()))
if __name__=="__main__":
    runs=map(Path,sys.argv[1:]) if len(sys.argv)>1 else sorted(
        r for r in (Path(__file__).resolve().parents[2]/".agentic/runs").glob("*-QA-SeatMotion")
        if (r/"peers/client/outputs/SeatMotion.csv").exists())[-2:]
    for folder in runs:run(folder)
