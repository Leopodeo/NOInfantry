"""Cut short nonverbal Foley from the NOInfantry team's original Sound takes.
Rebuilding the add-on only needs the packed Handling.pcm, not the raw session.
Use python VCS/Art/Handling.py --source AudioStudio to re-edit the original takes.
"""
from pathlib import Path
import math, wave, array, sys, struct, argparse

ROOT = Path(__file__).resolve().parents[1]
args = argparse.ArgumentParser(description=__doc__)
args.add_argument("--source", type=Path, default=ROOT.parent / "AudioStudio")
args.add_argument("--preview", type=Path)
opts = args.parse_args()
HZ = 32000
raw = {}
clips = []

def source(name):
    if name not in raw:
        path = next((opts.source / name).glob("*.wav"))
        with wave.open(str(path), "rb") as f:
            assert f.getframerate() == 48000 and f.getsampwidth() == 2 and f.getnchannels() == 2
            data = array.array("h", f.readframes(f.getnframes()))
            if sys.byteorder == "big":
                data.byteswap()
        raw[name] = array.array("f", ((l+r)/65536 for l,r in zip(data[::2],data[1::2])))
    return raw[name]

def take(name, start, duration, level=1., speed=1., delay=0, hp=115, lp=9000):
    data = source(name)
    high = math.exp(-2*math.pi*hp/HZ)
    low = math.exp(-2*math.pi*lp/HZ)
    count = int(duration*HZ)
    step = (48000/HZ)*speed
    z = a = 0.
    out = []
    for i in range(count):
        u = 48000*start+i*step
        p = int(u)
        x = data[p]+(data[p+1]-data[p])*(u-p)
        z = high*z+(1-high)*x
        a = low*a+(1-low)*(x-z)
        env = min(1,i/55)*min(1,(count-i-1)/min(count*.43,HZ*.052))
        out.append(a*env)
    factor = level/max(.00001,max(map(abs,out)))
    return [0.]*int(delay*HZ)+[x*factor for x in out]

def event(key, *layers, body=.16, peak=.87):
    size = max(map(len,layers))
    mix = [0.]*size
    for layer in layers:
        for i,sample in enumerate(layer):
            mix[i] += sample
    gain = min(body/math.sqrt(sum(x*x for x in mix)/size),1.25*peak/max(map(abs,mix)))
    rendered = array.array('h',(round(math.tanh(s*gain/peak)*peak*32760) for s in mix))
    if sys.byteorder=="big":
        rendered.byteswap()
    first = next(i for i,s in enumerate(rendered) if abs(s)>600)
    assert first/HZ<.04,(key,first)
    clips.append((key,rendered.tobytes()))

# Short fabric friction is heard at input. The stock and sling contacts are
# separate events keyed to the actual pose, even for an interrupted raise.
for a,b,c in [(6.508,8.059,5.366),(.109,5.494,7.823)]:
    event('AimIn',take('cloth2',a,.16,1,1.14),take('web',b,.136,.63,1.37),
        take('armour',c,.113,.19,1.13,.027),body=.145)
    event('AimOut',take('cloth2',a+.041,.17,.81,.94),take('web',b+.025,.154,.53,1.05),
        take('cloth2',3.31,.102,.41,1.17,.063),body=.126)
    event('Shoulder',take('web',3.054,.151,.93,.99,0,66,2800),
        take('armour',c,.105,.32,.88,.008),take('crate',5.953,.155,.38,1.1,.003,64,1950))
    event('Sling',take('web',b,.207,.89,.98),take('armour',13.49,.117,.29,.88,.071),
        take('cloth2',a,.115,.36,.95),body=.135)
    event('ShiftGrip',take('cloth2',a,.121,.94,.98),take('web',b,.102,.32,1.08),
        take('armour',c,.107,.11,1.14,.015),body=.113)
    event('KitSweep',take('cloth2',3.25,.182,.9,1.28),take('web',b,.22,.52,.9),
        take('armour',c,.12,.19,.76,.045),body=.109)
event('ReleaseMag',take('armour',2.94,.163,.92,1.08),take('cloth2',6.54,.136,.67,1.08))
event('SeatMag',take('crate',.174,.149,.68,1.36),take('armour',7.826,.195,1,.91,.016))
event('Action',take('armour',13.489,.154,.76,1.08),take('armour',5.367,.158,1,.95,.064))
event('BoltSnap',take('armour',17.763,.112,1,.97),take('armour',7.824,.14,.6,1.12,.038))
event('OpticStep',take('armour',13.49,.094,.72,1.42),take('cloth2',1.17,.078,.52),body=.118)
event('Switch',take('cloth2',6.49,.194,.66,1.1),take('web',5.488,.245,.73,1.31),
      take('armour',13.025,.105,.44,1,.105),body=.145)

# Steel assembly, retainer, tray and brass made from different existing
# material takes. The sliding part and its end stop are separate samples.
event('BreechEnter',take('cloth2',.117,.203),take('web',8.054,.31,.89))
event('BreechExit',take('cloth2',3.21,.266),take('web',5.488,.288,.71))
event('BreechGrip',take('cloth2',6.525,.135),take('web',3.055,.128,.81,1.17),body=.12)
event('BreechSlide',take('armour',11.37,.209,.84,.83),take('web',.4,.202,.51,1.18),body=.12)
event('BreechOpen',take('armour',.136,.343,.9,.82),take('crate',8.897,.309,.86,.75,.026,50),
      take('armour',5.366,.18,.47,.86,.129),body=.181)
event('CaseDrop',take('armour',7.822,.234,.78,1.13),take('armour',15.263,.321,.8,1.33,.038),
      take('crate',3.08,.24,.64,1.46,.11),body=.17)
event('RackClip',take('armour',10.38,.13),take('armour',13.034,.112,.68,1.19,.068))
event('TraySet',take('crate',.172,.22,.85,.82,0,68),take('armour',.125,.292,.63,.94,.033))
event('RoundSeat',take('crate',20.469,.234,.79,.78,0,53),take('armour',2.94,.194,1,.87,.024))
event('BreechShut',take('crate',17.752,.316,.81,.74,0,44),take('armour',7.822,.233,1,.75,.028),
      take('armour',13.48,.152,.7,.95,.096),body=.176)

target = ROOT / 'Build/NOInfantry/VCS/Handling.pcm'
with target.open('wb') as stream:
    stream.write(struct.pack('<4sii',b'VHF1',HZ,len(clips)))
    for key,pcm in clips:
        stream.write(struct.pack('B',len(key))+key.encode('ascii')+struct.pack('<i',len(pcm)//2)+pcm)
print('Prepared',len(clips),'handling cues from',len(raw),'original recordings,',target.stat().st_size,'bytes')
if opts.preview:
    with wave.open(str(opts.preview),'wb') as wavefile:
        wavefile.setparams((1,2,HZ,0,'NONE','not compressed'))
        for key,pcm in clips:
            wavefile.writeframes(pcm+bytes(HZ//3))

