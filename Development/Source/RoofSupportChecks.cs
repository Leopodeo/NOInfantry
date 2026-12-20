using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Diagnostic probe for R238 (tall-roof fast rope). Spawns native buildings and
    // reports whether their roofs are solid, walkable surfaces inside the mod's
    // walkable mask. Controlled offline host; not a gameplay claim.
    internal static class RoofSupportChecks
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string text)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"roof238.txt"),text+"\n");Plugin.Log.LogInfo("ROOF238 "+text);}

        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"roof238.txt"),
                "Building-roof walkable-surface probe for tall-roof fast rope (R238); controlled offline host.\n");
            if(MissionManager.i==null)
            {
                var clock=new GameObject("ROOF238 clock");clock.SetActive(false);clock.AddComponent<Mirage.NetworkIdentity>();
                clock.AddComponent<MissionManager>().enabled=false;clock.SetActive(true);
            }
            Record("WalkSurface.Mask="+WalkSurface.Mask+" localSea="+Datum.LocalSeaY);
            var defs=Encyclopedia.i.buildings.Where(d=>d!=null&&d.unitPrefab!=null).ToArray();
            Record("building definitions="+defs.Length);
            foreach(var d in defs.Take(40))Record("  def "+d.name);
            var ranked=defs.OrderByDescending(d=>PrefabHeight(d.unitPrefab)).Take(3).ToArray();
            int index=0;
            foreach(var d in ranked)
            {
                float baseY=Mathf.Max(0,Datum.LocalSeaY)+40f;
                var pos=new Vector3(index*80f,baseY,200f);
                Unit unit;
                try{unit=Spawner.i.SpawnUnit(d,pos,Quaternion.identity,Vector3.zero,null,null);}
                catch(Exception e){Record("SPAWN FAIL "+d.name+": "+e.Message);index++;continue;}
                await UniTask.Delay(350);
                if(unit==null){Record("SPAWN NULL "+d.name);index++;continue;}
                Report(unit,d.name,index);
                index++;
            }
            Application.Quit(0);
        }

        private static float PrefabHeight(GameObject prefab)
        {
            var bounds=new Bounds(prefab.transform.position,Vector3.zero);bool any=false;
            foreach(var c in prefab.GetComponentsInChildren<Collider>(true)){if(!any){bounds=c.bounds;any=true;}else bounds.Encapsulate(c.bounds);}
            foreach(var r in prefab.GetComponentsInChildren<Renderer>(true)){if(!any){bounds=r.bounds;any=true;}else bounds.Encapsulate(r.bounds);}
            return any?bounds.size.y:0f;
        }

        private static void Report(Unit unit,string name,int index)
        {
            var colliders=unit.GetComponentsInChildren<Collider>(true);
            Record("BUILDING "+index+" "+name+" colliders="+colliders.Length);
            float top=float.MinValue;Collider topCollider=null;
            foreach(var c in colliders)
            {
                var layer=LayerMask.LayerToName(c.gameObject.layer);
                bool inMask=(WalkSurface.Mask&(1<<c.gameObject.layer))!=0;
                float y=c.bounds.max.y;
                if(y>top){top=y;topCollider=c;}
                Record("  collider "+c.name+" layer="+layer+"("+c.gameObject.layer+") inWalkMask="+inMask+" type="+c.GetType().Name+" top="+y.ToString("F1"));
            }
            var probe=new Vector3(unit.transform.position.x,top+30f,unit.transform.position.z);
            RaycastHit hit;
            bool hitAny=Physics.Raycast(probe,Vector3.down,out hit,80f,WalkSurface.Mask,QueryTriggerInteraction.Ignore);
            if(hitAny)
            {
                var owner=WalkSurface.Owner(hit.collider);
                Record("  probe hit="+hit.collider.name+" layer="+LayerMask.LayerToName(hit.collider.gameObject.layer)+
                    " y="+hit.point.y.ToString("F1")+" normalY="+hit.normal.y.ToString("F2")+
                    " ownerType="+(owner==null?"null":owner.GetType().Name)+
                    " isBuilding="+(owner is Building)+" isGroundVehicle="+(owner is GroundVehicle)+" isAircraft="+(owner is Aircraft));
                // Probe with no owner/carrier so the surface is not filtered out by
                // identity — this mirrors a squad landing with the building as terrain.
                Vector3 support;
                bool ground=WalkSurface.Ground(hit.point+Vector3.up*3f,null,null,0.05f,out support);
                bool groundNear=WalkSurface.GroundNear(hit.point+Vector3.up*.5f,null,null,.05f,.35f,.35f,out support);
                bool free=ground&&WalkSurface.Free(support,null,null);
                Record("  walkable.Ground="+ground+" support="+(ground?support.ToString():"n/a")+" GroundNear="+groundNear+" Free="+free+
                    " aboveSea="+(hit.point.y>=Datum.LocalSeaY-.05f));
            }
            else
            {
                Record("  probe MISS: no solid roof collider in WalkSurface.Mask within 80m below y="+(top+30f).ToString("F1"));
            }
        }
    }
}
