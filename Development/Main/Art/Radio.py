"""Trim, fold and normalize the four original Sound cues for Unity."""
import array, pathlib, sys, wave
out = pathlib.Path(__file__).resolve().parents[1] / "Build/NOInfantry/VCS"
out.mkdir(parents=True, exist_ok=True)
with wave.open(sys.argv[1]) as w:
    assert (w.getframerate(), w.getsampwidth(), w.getnchannels()) == (48000, 2, 2)
    for i, (start, end) in enumerate([(0.017,.54),(1.54,1.98),(3.10,3.37),(4.415,5.25)]):
        w.setpos(round(start*48000))
        a=array.array("h",w.readframes(round((end-start)*48000)))
        x=[(l+r)/2 for l,r in zip(a[::2],a[1::2])]
        gain=20000/max(map(abs,x))
        y=array.array("h",(round(s*gain*min(1,j/85,(len(x)-1-j)/840)) for j,s in enumerate(x)))
        (out/f"Radio{i}.pcm").write_bytes(y.tobytes())
