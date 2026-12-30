"""Make mono 48 kHz intercom one-shots from the original stereo Sound take."""
import array, math, pathlib, wave
here = pathlib.Path(__file__).resolve().parent
out = here.parent / "Build" / "NOInfantry" / "VCS"
out.mkdir(parents=True, exist_ok=True)
with wave.open(str(here / "Transport.wav")) as w:
    assert (w.getframerate(), w.getsampwidth(), w.getnchannels()) == (48000, 2, 2)
    raw = array.array("h",w.readframes(w.getnframes()))
mono = [(a+b)*.5 for a,b in zip(raw[0::2],raw[1::2])]

def cut(begin, end, rate, peak):
    part = mono[round(48000*begin):round(48000*end)]
    scale = peak/max(map(abs,part))
    values = []
    for i in range(math.floor((len(part)-1)/rate)):
        t=i*rate
        j=int(t)
        x=part[j]+(part[j+1]-part[j])*(t-j)
        values.append(x*scale*min(1,i/85,(len(part)-1-t)/720))
    return values

def export(index, sound):
    pcm=array.array("h",[round(s) for s in sound])
    (out/f"Radio{index}.pcm").write_bytes(pcm.tobytes())

# Only use the push-to-talk click and the isolated electronic tones.
export(4, cut(.287,.445,1,11800)+cut(2.07,2.38,1.34,10500)+cut(2.82,3.015,1.18,6200))
export(5, cut(2.074,3.08,.94,11800))

