"""Build the portable mono field-recording library. No oscillators or generated noise.
Edit/encode in a workstation venv with numpy, scipy and soundfile. Original clips in
Studio/Audio are credited by source ID and kept separate from game recordings.
"""
from pathlib import Path
import math, json, sys, re
from functools import lru_cache
studio = Path(__file__).resolve().parents[1]
sys.path.insert(0,str(studio/'pylib'))
import numpy as np
from scipy.signal import butter,sosfilt,resample_poly
import soundfile as sf

media = studio/'Audio'
out = studio.parent/'Distribution/NOInfantry/Audio'
out.mkdir(parents=True,exist_ok=True)
sr=44100
frames=lambda d: int(round(sr*d))
def scale(a):return a/max(.0001,float(np.max(abs(a))))
def filter_audio(x,hp=34,lp=None):
    if hp: x=sosfilt(butter(2,hp,btype='high',fs=sr,output='sos'),x)
    if lp: x=sosfilt(butter(2,lp,btype='low',fs=sr,output='sos'),x)
    return x
@lru_cache(maxsize=6)
def recording(identifier):
    src=media/(str(identifier)+'.mp3') if type(identifier)==int else media/identifier
    a,rate=sf.read(src,dtype='float32',always_2d=True)
    a=a.mean(axis=1)
    return a if sr==rate else resample_poly(a,sr,rate)
def fadeout(x,start,end):
    y=x.copy()
    a=min(len(y),max(0,frames(start)))
    b=min(len(y),max(0,frames(end)))
    if a:y[:a]*=np.linspace(0,1,a)**1.25
    if b:y[-b:]*=np.linspace(1,0,b)**1.25
    return y
def take(n,t,d,rate=1.,hp=36,lp=0,attack=.003,release=.03,delay=0,trim=False):
    used.add(n)
    x=recording(n)[frames(t):frames(t+d)]
    if not len(x):raise RuntimeError('Empty cut '+str((n,t,d)))
    if rate!=1.:x=resample_poly(x,100,round(100*rate))
    x=scale(filter_audio(x,hp,lp))
    if trim:x=x[max(0,np.where(abs(x)>.056)[0][0]-frames(.013)):]
    return np.pad(fadeout(x,attack,release),(frames(delay),0))
def layers(*parts):
    length=max(len(x) for x in parts)
    return sum(np.pad(x,(0,length-len(x))) for x in parts)
def loop(x,fade=.25):
    n=min(frames(fade),len(x)//4)
    ramp=np.linspace(0,math.pi*.5,n)
    # Use different stretches of real engine ambience on either side of the edit.
    return np.concatenate([x[n:-n], x[-n:]*np.cos(ramp)+x[:n]*np.sin(ramp)])
used=set()
names={}
provenance={}
stats=[]
def render(name,data,saturation=1.1,peak=.76):
    code=names.get(name,0)
    names[name]=code+1
    file=out/(name+'-'+str(code)+'.ogg')
    x=scale(np.tanh(scale(data)*saturation))*peak
    try:sf.write(file,x,sr,format='OGG',subtype='VORBIS',compression_level=.29)
    except TypeError:sf.write(file,x,sr,format='OGG',subtype='VORBIS')
    check,f=sf.read(file)
    assert len(check)>sr*.04 and np.isfinite(check).all()
    if np.max(abs(check))> .97:
        sf.write(file,x*.9/np.max(abs(check)),sr,format='OGG',subtype='VORBIS')
        check,f=sf.read(file)
    stats.append((file.stem,len(check)/sr,float(np.max(np.abs(check))),float(np.sqrt(np.mean(check**2)))))
    for source in used:provenance.setdefault(source,set()).add(name)
    used.clear()

# Weave boot sole, cloth and a separate resonant floor layer. Every variant is a
# separate footfall from the recording, not one sample retriggered at random pitch.
toe=[.1,.69,1.27,1.81,2.4,3.02]; turf=[.11,.81,1.51,2.28,3.06,3.81]
rocks=[.11,.88,1.58,2.24]; board=[.12,.54,.94,1.4,1.82,2.26]
def web(i,delay=.015):
    return take(171592,[1.,1.77,2.42,5.55,48.22,49.75][i%6],.26,.9+i%3*.04,130,6200,.015,.04,delay)
def boot(i):return take(521590,toe[i]-.098,.45,.96,hp=48,trim=True)
for i in range(6):
    render('Turf',layers(take(521587,turf[i]-.1,.49,.95,hp=46,trim=True),.077*web(i),.135*boot(i)))
    render('Hard',layers(.92*boot(i),.052*web(i+2),.2*take(521589,board[i]-.09,.30,.82,48,950,trim=True)))
    render('Deck',layers(.59*boot(i),.66*take('oga/footsteps/metal/%d.ogg'%i,0,.4,.87,72,4500,delay=.009,trim=True),.049*web(i)))
    render('Plank',layers(take(521589,board[i]-.097,.325,.96,trim=True),.19*boot(i),.035*web(i+1)))
    if i<4:
        render('Gravel',layers(.9*take(521588,rocks[i]-.098,.52,.96,hp=75,trim=True),.54*boot(i),.06*web(i+3)))
for i in range(3): render('Cloth',layers(web(i+3,0),.34*web(i,.105)),peak=.67)

# All reports start with an actual recorded attack. The per-shot dry part ends
# quickly on automatic guns. The long outdoor reflections use a separate budget.
for i,cut in enumerate([48.181,48.323,66.229]):
    bolt=take(205588,cut,.105,[1.,.94,1.04][i],65,0,.001,.019,trim=True)
    render('Rifle',layers(.29*bolt,take(378204,.019,.55,[1.03,1.,.96][i],56,0,.001,.19),.17*take(427597,.576,.25,1.02,180,5200,.001,.115)),1.02)
    # Different automatic-fire transients from the same field recorder.
    # Keep one impulse per native round, including on the rapid-fire 23 mm.
    burst=take(205588,[65.401,65.566,66.245][i],.075,.73+i*.033,44,11400,.001,.012,trim=True)
    render('MachineGun',layers(.95*burst,.47*take(205588,cut,.1,.79,42,0,.001,.021,trim=True),
        .55*take(378204,.023,.285,.78+i*.034,50,8900,.001,.15,.003),
        .27*take(427597,.576,.128,.86+i*.032,660,12500,.0009,.081),
        .50*take(239137,3.066,.26,.87,37,1900,.003,.12)),1.09)
for spd in [.93,1.02]:
    render('Marksman',layers(take(427597,.575,1.7,spd,58,11000,.002,.35),
        .55*take(378204,.023,.47,.81,60,0,.002,.16)),.9)
    render('BurstCannon',layers(take(187767,6.38,.22,spd,48,6900,.002,.112),
        .46*take(427597,.575,.218,.76*spd,560,7800,.001,.168),
        .27*take(378204,.021,.205,.83*spd,120,10500,.001,.150,.015),
        .66*take(205588,48.18,.119,.74,50,0,.001,.018),.56*take(239137,3.06,.39,1.1,48,0,.002,.245)),1.01)
    render('FieldGun',layers(take(239137,3.058,1.91,spd,35,0,.002,.42),
        .55*take(187767,6.37,.35,.72,35,4700,.003,.19),
        .21*take(404166,1.04,2.8,.98,36,560,.011,.64,.082)),1.02)
    render('Mortar',layers(take(187767,6.38,.34,.82*spd,41,3000,.002,.14),
        .47*take(239137,.55,1.38,spd,63,5800,.006,.44),.23*take(161970,.059,.61,spd*.81,123,7050,.067,.166,.024)),1.0)
    render('ReportTail',take(427597,.729,2.72,spd,68,4450,.019,.38),.83,.56)
    render('LowTail',take(239137,3.32,1.68,spd,33,1780,.059,.45),.87,.56)

# Rifle handling, folding hardware and metal door movement.
for label,t,d in (('MagOut',.014,.38),('MagIn',.50,.5),('Bolt',1.33,.532)):
    render(label,take(815879,t,d,trim=True),peak=.7)
for i,t in enumerate((1.92,4.41,5.70)):
    render('HatchClose',layers(take(852664,t,.72,.71,42,7100,.007,.13,trim=True),
        .042*take(733838,[14.32,66.02,161.10][i],.61,1.17,86,1580,.01,.39),
        .22*take(521589,.05,.38,.54,46,690,.003,.09,.019,True)),1.13)
    render('HatchOpen',layers(take(852664,[.651,3.12,.677][i],.79,.91,60,7500,.005,.169,trim=True),
        .043*take(733838,[66.06,14.31,161.11][i],.58,1.18,98,1980,.07,.29,.066)),1.13)
render('Latch',layers(take(815879,1.314,.28,.69,trim=True),.26*take(521589,.02,.28,.73,delay=.04,trim=True)))
render('Traverse',take(733838,161.07,.91,1.26,62,1650,.052,.23),peak=.58)
render('Pack',layers(take(171592,2.78,.65,.82,90,6400,.018,.12,trim=True),.5*web(4,.18)))
for i in [0,1]:
    render('Chute',layers(.70*take(171592,[.12,.47][i],1.22,.65+i*.04,64,4300,.017,.32,trim=True),
        .67*take(521589,1.75,.34,.47,46,360,.012,.16,.152,True),
        .42*take(171592,4.76,.81,.76,90,4050,.096,.29,.26),
        .19*take(162417,.7,1.77,1,79,5260,.22,.84)),.94)
render('BootLand',layers(take(521590,1.19,.47,.81,trim=True),.5*take(521588,1.44,.55,.88,delay=.049,trim=True),.48*web(2,.065)))

# Close real electric drive, steady airframe and intake. Spectral shape and
# recorded RPM vary naturally within the loop; crossfade prevents seam clicks.
def bed(n,t,d,spd,hp,lp):
    return take(n,t,d*spd+.025,spd,hp,lp,0,0)[:frames(d)]
render('Pusher',loop(.72*bed(188242,5.87,5.32,.82,80,1690)+.41*bed(188243,11.,5.32,.67,162,3150)+
                     .43*bed(184723,1.3,5.32,1,77,3900)+.12*bed(162417,.1,5.32,.9,370,3700),.43),.91,.54)
render('Microjet',loop(.95*bed(184723,1.08,5.45,1.24,64,6100)+.51*bed(162417,.06,5.45,1.1,150,6900)+
                      .29*bed(188242,5.96,5.45,1.24,320,4600),.47),.92,.59)
render('Ignition',layers(take(182794,.544,1.67,1.13,52,6400,.01,.58,trim=True),
                         .4*take(211617,2.77,1.56,1.12,45,1450,.021,.63)),1.0,.73)
render('Launcher',layers(take(182794,7.212,1.34,.99,45,6500,.003,.534,trim=True),
                         .57*take(187767,6.37,.32,1.15,61,6500,.006,.177,trim=True)),1.)
render('Earth',layers(take(521588,1.45,.54,.595,39,3600,trim=True),.85*take(521589,.044,.33,.41,32,590,trim=True),
       .4*take(521587,2.93,.53,.73,delay=.063,trim=True),.27*take(404166,1.07,1.8,1.27,43,550,.016,.32)),1.3)
render('Paving',layers(take(521590,.605,.47,.49,57,7800,trim=True),
       .9*take(852664,5.702,.7,.76,51,2900,trim=True),.27*take(521588,.778,.4,.88,delay=.095,trim=True)),1.18)
render('ShellBreak',layers(take(160213,.09,.91,1.05,64,7200,.004,.13,trim=True),
       .21*take(171592,3.8,.69,.8,150,5500,.012,.27,.11),.26*take(521589,.843,.3,.665,delay=.382,trim=True),
       .21*take(521589,.058,.3,.876,delay=.626,trim=True)),1.08)

# Create a deterministic runtime index and a human-readable record of edits.
# Reflections are short, separately budgeted early returns indoors or
# in front of a hard wall. The other tails are full outdoor reports.
for rate in [.98,1.09]:
    render("InteriorReturn",layers(take(427597,.668,.485,rate,127,7700,.017,.275),
        .22*take(733838,66.235,.47,.87,105,1240,.028,.206,.025)),.80,.58)
    render("FacadeReturn",layers(take(427597,.612,1.211,rate,85,4920,.005,.4),
        .18*take(239137,3.255,.871,.91,58,900,.03,.35,.052)),.86,.68)
    render("RigShift",layers(take(171592,.91,.49,rate,112,4950,.032,.106),
        .30*web(4,.13)),.82,.62)
    render("CellInflate",layers(take(162417,.87,1.32,rate,97,6430,.125,.51),
        .28*take(171592,.57,.99,.86,140,6700,.064,.24,.081)),.86,.74)
# A real bike at idle under throttle, a separate roll-on and a short starter cut.
render('Motorcycle',loop(bed(182859,8.35,6.42,1.02,52,6450),.40),1.04,.47)
render('RollOn',take(182859,39.56,2.43,1.05,63,6800,.11,.44),.92,.56)
render('StartBike',take(182859,.41,1.71,1.,74,7900,.076,.52),.90,.57)
rows=['// Generated by Studio/Tools/mix_field_audio.py. IDs are local presentation only.',
      'namespace NOInfantry.Squads','{','    internal enum Recording : byte','    {']
rows.extend('        '+name+',' for name in names)
rows.extend(['        Count','    }','    internal static class RecordingIndex','    {',
             '        internal static readonly byte[] Variants = { '+', '.join(map(str,names.values()))+' };',
             '        internal const int Clips = '+str(len(stats))+';','    }','}'])
(studio.parent/'Source/RecordingIndex.cs').write_text('\n'.join(rows)+'\n',encoding='utf-8')
notes=['# NO Infantry recording credits','',
       'These recordings were trimmed, filtered, mixed into new effects, level matched and encoded in mono Ogg Vorbis. Engine loops were crossfaded and some cuts were resampled. Sources marked CC0 were offered under the [CC0 1.0 dedication](https://creativecommons.org/publicdomain/zero/1.0/). Source recordings retain their listed terms.','',
       '## Freesound contributors','']
for n in sorted(n for n in provenance if type(n)==int):
    x=json.loads((media/(str(n)+'.json')).read_text(encoding='utf-8'))
    title={188242:'Toy Drone Engine Close by qubodup',188243:'Toy Drone Engine Different Speeds by qubodup',
           733838:'Metal door rusty opening/closing - contact mic by Salomé_Lubczanski'}.get(n,x['title'])
    lic=x['license'].replace('http://','https://')
    tag='CC0' if '/zero/' in lic else 'CC BY '+lic.strip('/').split('/')[-1]
    notes.append('- ['+title+']('+x['source']+') · ['+tag+']('+lic+') · '+', '.join(sorted(provenance[n])))
notes.extend(['','## Deck footfalls','','The metal layer in Deck uses the metal cuts from [Footsteps on different surfaces](https://opengameart.org/content/footsteps-on-different-surfaces) by congusbongus, derived from [fboots on aluminum ladder 01](https://freesound.org/people/Eelke/sounds/462598/) by Eelke, [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/). Cuts 0 through 5 were retimed, filtered and blended with boot and fabric recordings.',''])
(out/'CREDITS.md').write_text('\n'.join(notes),encoding='utf-8')
(studio/'audio-inputs.json').write_text(json.dumps({str(k):sorted(v) for k,v in provenance.items()},indent=2))
(studio/'audio-levels.tsv').write_text('recording\tseconds\tpeak\trms\n'+''.join('%s\t%.4f\t%.4f\t%.4f\n'%it for it in stats))
print(len(stats),'cuts;',len(names),'families;',round(sum(s[1] for s in stats),2),'seconds;',max(s[2] for s in stats),'peak')
