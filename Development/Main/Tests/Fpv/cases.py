import json
from pathlib import Path
base=Path(__file__).parent
for mp in [False,True]:
 stem='ScoutPeers' if mp else 'Scout'
 name='FpvPeers' if mp else 'Fpv'
 cfg=json.loads((base.parent/'Scout'/(stem+'.scenario.jsonc')).read_text(encoding="utf-8-sig"))
 cfg['mission']=name+'.mission.json'
 old=(base.parent/'Scout'/ (stem+'.mission.json')).read_bytes()
 assert old.count(b'LEO_INF_DRONE_TEAM')==1
 (base/cfg['mission']).write_bytes(old.replace(b'LEO_INF_DRONE_TEAM',b'LEO_INF_FPV_TEAM'))
 steps=cfg["steps"][:1] if mp else []
 cfg["steps"]=steps
 def add(entry,host=False):
    if mp:entry["on"]="host" if host else "client"
    steps.append(entry)
 def expect(key,val=True,host=False,op="eq",t=16,check=False):
    e={"check" if check else "wait":{"path":"mods.leo.vcs.fpvcheck."+key,op:val},"label":f"{len(steps)} {key} {op} {val}"}
    if not check:e["timeout"]=t
    add(e,host)
 def step(i):
    add({"config":{"guid":"leo.vcs.fpvcheck","section":"Probe","key":"Step","value":i}})
    expect('step',i)
 def photo(label):
    if not mp:add({"screenshot":{"name":label,"hide_chat":True}})
 expect("ready",t=60)
 if mp:expect("ready",host=True,t=60)
 step(1);expect("foot");step(2);expect("desk");expect("stock",4,check=True);photo("Receiver")
 step(3);expect("alive");expect("alt",22,op="gt");expect("stock",3,check=True)
 if not mp:expect("cam")
 photo("Day")
 step(4);expect("dist",115,op="gt");expect("bank",host=mp);photo("Flight")
 step(5);expect("coast",host=mp);expect("pointed",host=mp);expect("power",host=mp)
 if not mp:expect("thermal")
 photo("Thermal")
 step(6);expect("desk",False);expect("alive");step(7);expect("desk");expect("id",1,check=True)
 step(8);expect("impact");expect("reverse",host=mp);expect("blasts",1,host=mp);expect("safe",host=mp,check=True)
 if mp:expect("denied",host=True,check=True)
 for i in [9,11,13]:
    step(i);expect('alive');expect('stock',(13-i)//2,check=True)
    step(i+1);expect('alive',False)
 expect('downed',host=mp,check=True)
 expect('fall',host=mp,check=True)
 step(15);expect('done');expect('stock',0,host=mp,check=True);expect('blasts',1,host=mp,check=True)
 step(16);expect('active',False,host=mp)
 expect('errors',0,check=True)
 if mp:expect('errors',0,host=True,check=True)
 (base/(name+'.scenario.jsonc')).write_text(json.dumps(cfg,indent=2))


