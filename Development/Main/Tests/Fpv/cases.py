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
 expect("native");expect("scouting");expect("tracked",host=mp)
 if mp:expect("native",host=True)
 if not mp:expect("cam")
 photo("Day")
 step(4);expect("dist",115,op="gt");expect("bank",host=mp);photo("Flight")
 step(5);expect("coast",host=mp);expect("pointed",host=mp);expect("power",host=mp)
 if not mp:expect("thermal")
 photo("Thermal")
 step(6);expect("desk",False);expect("alive");step(7);expect("desk");expect("id",1,check=True)
 step(8);expect("impact");expect("reverse",host=mp);expect("blasts",1,host=mp);expect("safe",host=mp,check=True)
 expect("retired")
 if mp:expect("retired",host=True);expect("denied",host=True,check=True)
 for i in [9,11,13]:
    step(i);expect('alive');expect('stock',(13-i)//2,check=True)
    step(i+1);expect('alive',False)
 expect('damage',host=mp,check=True)
 expect('downed',host=mp,check=True)
 if mp:expect('downed',check=True)
 expect('fall',host=mp,check=True)
 step(15);expect('done');expect('stock',0,host=mp,check=True);expect('blasts',1,host=mp,check=True)
 step(16);expect('active',False,host=mp)
 expect('errors',0,check=True)
 if mp:expect('errors',0,host=True,check=True)
 (base/(name+'.scenario.jsonc')).write_text(json.dumps(cfg,indent=2))



# Run the AI case on a fully vanilla crew using the same two friendly
# joiners and airborne loadout. Neither player possesses the squad.
def ai_case(stem,wing=False):
    src=base/(stem+'.scenario.jsonc')
    obj=json.loads(src.read_text(encoding="utf-8-sig"))
    peers="peers" in obj
    if wing:
        mission=(base/obj["mission"]).read_bytes()
        assert mission.count(b"LEO_INF_FPV_TEAM")==1
        obj["mission"]="WingAiPeers.mission.json"
        mission=mission.replace(b"LEO_INF_FPV_TEAM",b"LEO_INF_LANCET_TEAM").replace(
            b"Private Agentic fixture for vehicle crew and native wheel, weapon and seat controls.",
            b"Private two-player check of AI fixed-wing dispatch, shared sightings and flight cleanup.")
        (base/obj["mission"]).write_bytes(mission)
    steps=obj["steps"][:3 if peers else 1]
    def push(item,peer="host"):
        if peers:item["on"]=peer
        steps.append(item)
    def wait(key,desc,peer="host",limit=18,eq=True):
        push({"label":desc,"wait":{"path":"mods.leo.vcs.fpvcheck."+key,"eq":eq},"timeout":limit},peer)
    for peer in (["client","host"] if peers else ["host"]):
        if wing:
            wait("wingTeam","Three crew with a two-round fixed-wing store",peer)
            wait("stock","Full store before AI launch",peer,8,2)
        push({"config":{"guid":"leo.vcs.fpvcheck","section":"Probe","key":"Step","value":30}},peer)
        wait("step","Prepare AI wing check" if wing else "Activate AI interception probe",peer,8,30)
    wait("ai","Stock AI dispatches one FPV",limit=28)
    if peers:wait("ai","Peer receives the native AI drone and store state" if wing else "Peer sees the native AI drone and three remaining rounds","client")
    if wing:
        wait("wingModel","Moving fixed-wing aircraft on host")
        wait("wingModel","Moving fixed-wing aircraft on client","client")
    wait("tracked","Friendly tactical map adds the AI drone")
    wait("velocity","Sensor reads scripted aircraft velocity")
    wait("reports","Drone optics share a native contact",limit=28)
    if wing:
        wait("blasts","Stock AI flight completes one native impact",limit=30,eq=1)
    else:
        wait("locked","Hostile sensors discover the incoming drone")
        wait("fired","C-RAM expends ammunition")
        wait("hitByBattery","A native air-defense projectile damages the drone",limit=32)
    for peer in (["host","client"] if peers else ["host"]):
        wait("cleared","Native airframe retires without a ghost contact",peer)
        push({"label":"Stock consumed a single drone" if wing else "Interception consumed a single drone","check":{"path":"mods.leo.vcs.fpvcheck.stock","eq":1 if wing else 3}},peer)
        if wing and peer=="host":
            push({"label":"Single impact","check":{"path":"mods.leo.vcs.fpvcheck.blasts","eq":1}},peer)
        push({"label":"No probe exceptions","check":{"path":"mods.leo.vcs.fpvcheck.errors","eq":0}},peer)
    obj["steps"]=steps
    out=base/("WingAiPeers.scenario.jsonc" if wing else stem.replace("Fpv","FpvAi")+".scenario.jsonc")
    out.write_text(json.dumps(obj,indent=2))

for stem in ["Fpv","FpvPeers"]:
    ai_case(stem)
ai_case("FpvPeers",True)

# Host flies first. The client must see native motion without operator packets,
# then acquire the same team, stock and sequence after the host releases.
def handover(stem):
    src=base/(stem+'.scenario.jsonc')
    obj=json.loads(src.read_text(encoding="utf-8-sig"))
    steps=obj["steps"][:3]
    def wait(peer,key,value=True,limit=15):
        steps.append({"label":f"{peer} {key} {value}", "on":peer, "timeout":limit,
          "wait":{"path":"mods.leo.vcs.fpvcheck."+key,"eq":value}})
    def check(peer,key,value):
        steps.append({"label":f"{peer} {key} {value}", "on":peer,
          "check":{"path":"mods.leo.vcs.fpvcheck."+key,"eq":value}})
    def stage(peer,n):
        steps.append({"config":{"guid":"leo.vcs.fpvcheck","section":"Probe","key":"Step","value":n},"on":peer})
        wait(peer,"step",n)
    def enter(peer):
        stage(peer,1);wait(peer,"foot")
        stage(peer,2);wait(peer,"desk")
    stage("client",31)
    enter("host")
    stage("host",3);wait("host","alive");wait("host","native")
    wait("client","observed");wait("client","stock",3)
    stage("host",16);wait("host","active",False)
    wait("client","hostGone");check("client","leaked",False);check("client","duplicate",False)
    enter("client");wait("client","id",1)
    stage("client",3);wait("client","alive");wait("client","id",2);wait("host","id",2)
    stage("client",10);wait("client","alive",False);wait("host","alive",False)
    stage("client",16);wait("host","active",False)
    for peer in ("host","client"):
        check(peer,"stock",2);check(peer,"errors",0)
    obj["steps"]=steps
    out=base/(stem.replace("Fpv","FpvHandover")+".scenario.jsonc")
    out.write_text(json.dumps(obj,indent=2))

handover("FpvPeers")
