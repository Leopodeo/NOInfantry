"""Set the NOInfantry visual pack target and verify every non-manifest object.
Run after SoldierBundleBuild.Build. Requires UnityPy 1.25.4.
"""
import json
from pathlib import Path
import sys
import UnityPy

def table(env):
    return {(o.path_id,o.type.name):o.get_raw_data() for o in env.objects}

def manifest(env):
    items=[o for o in env.objects if o.type.name=="TextAsset" and o.read().m_Name=="patch_manifest"]
    if len(items)!=1:
        raise ValueError("Expected one Blueprinter patch_manifest")
    return items[0]

def update(src,dst):
    env=UnityPy.load(str(src))
    before=table(env)
    obj=manifest(env)
    data=obj.read()
    tag=json.loads(data.m_Script.lstrip('\ufeff'))
    assert tag["modName"]=="NOInfantryVisuals" and tag["schemaVersion"] in (3,4)
    tag.update(modVersion="0.8.35", gameVersion="0.35")
    data.m_Script="\ufeff"+json.dumps(tag,indent=4)
    data.save()
    blob=env.file.save(packer="lz4")
    test=UnityPy.load(blob)
    assert json.loads(manifest(test).read().m_Script.lstrip('\ufeff'))==tag
    after=table(test)
    assert len(before)>100 and before.keys()==after.keys()
    assert all(v==after[k] for k,v in before.items() if k!=(obj.path_id,obj.type.name))
    print("Verified",len(before)-1,"non-manifest objects. Target",tag["gameVersion"],"pack",tag["modVersion"])
    dst.write_bytes(blob)

if __name__=="__main__":
    update(Path(sys.argv[1]),Path(sys.argv[2]))
