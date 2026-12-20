using System;
using System.Linq;
using NuclearOption.SavedMission;
using Cysharp.Threading.Tasks;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class IbisViewportDiagnostic
    {
        internal static async UniTask Run()
        {
            bool all=Environment.GetCommandLineArgs().Contains("--infantry-cabin-all");
            await CheckCabin("Ibis",0,1);
            if(!all)return;
            await CheckCabin("Tarantula",100,2);
            await CheckCabin("Mercator",200,2);
        }

        private static async UniTask CheckCabin(string name,float offset,int teams)
        {
            var def=Encyclopedia.i.aircraft.Single(x=>x.unitName.Contains(name));
            var prefab=def.unitPrefab.GetComponent<Aircraft>();
            int i=Array.FindIndex(Catalog.Specs,s=>s.Key=="RIFLE_SQUAD");
            if(i<0)throw new InvalidOperationException("Rifle squad missing.");
            var loadout=new Loadout();
            foreach(var set in prefab.weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            var first=prefab.weaponManager.hardpointSets.Select((set,index)=>new {set,index}).First(x=>CargoConfiguration.Extra(x.set));
            for(int t=0;t<teams;t++)loadout.WeaponSlots()[first.index+t]=Catalog.MountFor(i,t==1);
            var before=Squad.Live.Count;
            var plane=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),new Vector3(120+offset,500,40).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,name+" preview check",1,1);
            await UniTask.Delay(300);
            TransportOverhaulChecks.Register(plane);
            try{plane.weaponManager.InitializeWeaponManager();}catch(NullReferenceException ex){if(CombatHUD.i!=null||!ex.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            await UniTask.Delay(500);
            var mounted=Transport.Fresh(plane);
            if(mounted.Length!=teams)throw new InvalidOperationException(name+" mounted "+mounted.Length+" teams, expected "+teams);
            foreach(var cargo in mounted)
            {
                var view=cargo.GetComponent<CabinPassengers>();
                var models=F.Get<GameObject[]>(view,"views");
                if(models==null||models.Length!=Catalog.Specs[i].Members.Length||models.Any(m=>m==null))
                    throw new InvalidOperationException(name+" cabin didn't render its configured seats.");
                var layout=Cabin.For(plane);
                var clonedRenderers = Enumerable.Range(0,cargo.transform.childCount).Select(j=>cargo.transform.GetChild(j))
                    .Where(c=>c.GetComponent<MeshFilter>()!=null).Select(c=>c.GetComponent<MeshRenderer>()).Where(m=>m!=null).ToArray();
                int visibleClones=clonedRenderers.Count(m=>m.enabled&&!m.forceRenderingOff);
                Plugin.Log.LogInfo(name+" VIEW native render-only clones="+clonedRenderers.Length+" visible="+visibleClones+
                    " outside cabin="+clonedRenderers.Count(m=>Mathf.Abs(plane.transform.InverseTransformPoint(m.transform.position).x)>layout.HalfWidth));
                if(clonedRenderers.Length!=0)
                    throw new InvalidOperationException(name+" still built ground proxies in the passenger mount.");
                foreach(var model in models)
                {
                    if(!model.activeInHierarchy||!model.GetComponentsInChildren<Renderer>().Any(r=>r.enabled&&!r.forceRenderingOff))
                        throw new InvalidOperationException(name+" passenger rig has no visible renderer.");
                    var point=plane.transform.InverseTransformPoint(model.transform.position);
                    var skinned=model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(x=>x.sharedMesh?.name??"-");
                    Plugin.Log.LogInfo(name+" VIEW model="+model.name+" local="+point+" meshes="+string.Join(",",skinned));
                    if(Mathf.Abs(point.x)>layout.HalfWidth || Mathf.Abs(point.y-layout.Floor)>.25f || point.z<layout.Rear-.2f || point.z>layout.Front+.2f)
                        throw new InvalidOperationException("Passenger view outside cabin before deployment: "+point);
                }
            }
            if(before!=Squad.Live.Count)throw new InvalidOperationException("Loading passengers spawned a live squad.");
            Plugin.Log.LogInfo(name+" VIEW PASS: "+teams+" mounted teams, seated models in cabin, no duplicate squad. Native detail="+Plugin.IbisBodyModels.Value);
        }
    }
}
