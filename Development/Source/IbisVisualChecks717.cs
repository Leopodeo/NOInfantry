using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class IbisVisualChecks717
    {
        private static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Ibis visuals: "+detail);
        }

        private static void Sample(Animation animation,string clip,float normalized)
        {
            animation.Stop();
            animation.Play(clip);
            animation.cullingType=AnimationCullingType.AlwaysAnimate;
            animation[clip].speed=0f;
            animation[clip].normalizedTime=normalized;
            animation.Sample();
        }

        private static void InspectStockCrews()
        {
            var report=Path.Combine(BepInEx.Paths.GameRootPath,"stock-crew717.txt");
            using(var output=new StreamWriter(report))
            {
                foreach(var definition in Encyclopedia.i.buildings.Where(d=>d?.unitPrefab!=null &&
                    (d.name.StartsWith("Emplacement1",StringComparison.Ordinal) ||
                     d.name.IndexOf("bunker",StringComparison.OrdinalIgnoreCase)>=0 ||
                     d.name.IndexOf("pillbox",StringComparison.OrdinalIgnoreCase)>=0)))
                {
                    if(definition.name.StartsWith("LEO",StringComparison.Ordinal))continue;
                    output.WriteLine($"{definition.name} ({definition.jsonKey})");
                    foreach(var render in definition.unitPrefab.GetComponentsInChildren<Renderer>(true))
                    {
                        var skin=render as SkinnedMeshRenderer;
                        var mesh=skin!=null?skin.sharedMesh:render.GetComponent<MeshFilter>()?.sharedMesh;
                        if(mesh==null)continue;
                        var materials=string.Join(",",render.sharedMaterials.Select(m=>m?.name??"-"));
                        output.WriteLine($"  {render.name} mesh={mesh.name} vertices={mesh.vertexCount} submeshes={mesh.subMeshCount} " +
                            $"bones={(skin==null?0:skin.bones.Length)} bounds={mesh.bounds} materials={materials}");
                    }
                }
            }
        }

        internal static async UniTask Run(FactionHQ own,float y)
        {
            InspectStockCrews();
            var setting=Plugin.IbisHeadModels;
            var config=setting.ConfigFile;
            bool saved=setting.Value,autoSave=config.SaveOnConfigSet;
            config.SaveOnConfigSet=false;
            try
            {
                var stage=new GameObject("Ibis visual comparison");
                stage.transform.position=new Vector3(150,y,60);
                setting.Value=false;
                var original=SoldierAppearance.CreateVisual(Role.Rifle,stage.transform);
                Check(original!=null && original.GetComponentsInChildren<MeshFilter>(true).All(filter=>filter.name!="Ibis soldier head"),
                    "the default does not retain the authored head");
                var originalSkin=original.GetComponentInChildren<SkinnedMeshRenderer>();
                var originalAnimation=original.GetComponentInChildren<Animation>();
                originalSkin.updateWhenOffscreen=true;
                Sample(originalAnimation,"Idle",0f);
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                EquipmentChecks088.Capture("ibis717-authored.png",stage.transform.position+Vector3.up*.99f,new Vector3(.66f,.49f,2.5f),42);
                original.SetActive(false);

                setting.Value=true;
                var index=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="RIFLE_SQUAD");
                var at=stage.transform.position+Vector3.forward*3f;
                var squad=IndirectChecks068.Spawn(index,at+Vector3.up*.04f,own);
                await UniTask.WaitUntil(()=>squad.Members.All(member=>member.Part.transform.Find("Blueprinter soldier visual")!=null))
                    .Timeout(TimeSpan.FromSeconds(10));
                Mesh sharedHead=null;
                foreach(var member in squad.Members)
                {
                    var model=member.Part.transform.Find("Blueprinter soldier visual");
                    var filter=model.GetComponentsInChildren<MeshFilter>(true).SingleOrDefault(mesh=>mesh.name=="Ibis soldier head");
                    var skin=model.GetComponentInChildren<SkinnedMeshRenderer>();
                    Check(filter!=null && filter.transform.parent.name=="Head" &&
                        filter.GetComponent<Renderer>().sharedMaterial.name.StartsWith("soldier1",StringComparison.Ordinal) &&
                        skin.sharedMesh.name.EndsWith("_IbisHeadless",StringComparison.Ordinal) && skin.sharedMesh!=originalSkin.sharedMesh,
                        $"native head present={filter!=null}, material={filter?.GetComponent<Renderer>()?.sharedMaterial?.name}, mesh={skin.sharedMesh.name}, original={originalSkin.sharedMesh.name}");
                    if(sharedHead==null)sharedHead=filter.sharedMesh;
                    Check(filter.sharedMesh==sharedHead,"squad members did not share the extracted head mesh");
                }

                stage.transform.position+=Vector3.right*20f;
                var preview=SoldierAppearance.CreateVisual(Role.Rifle,stage.transform);
                preview.GetComponentInChildren<SkinnedMeshRenderer>().updateWhenOffscreen=true;
                foreach(var role in new[]{Role.MachineGun,Role.AntiTank,Role.Manpads,Role.Sniper})
                {
                    var specialist=SoldierAppearance.CreateVisual(role,stage.transform);
                    var native=specialist?.GetComponentsInChildren<MeshFilter>(true).SingleOrDefault(mesh=>mesh.name=="Ibis soldier head");
                    Check(native!=null && native.sharedMesh==sharedHead &&
                        specialist.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh.name==role+"_IbisHeadless",
                        "missing native appearance for "+role);
                    specialist.SetActive(false);
                    UnityEngine.Object.Destroy(specialist);
                }
                var head=preview.GetComponentsInChildren<MeshFilter>().Single(filter=>filter.name=="Ibis soldier head");
                var animation=preview.GetComponentInChildren<Animation>();
                Check(animation["Walk"]!=null && animation["Sit"]!=null && animation["StandUp"]!=null,"required animation clips are missing");
                Sample(animation,"Idle",0f);
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                var idle=head.transform.position;
                var restMount=head.transform.localPosition;
                Check(idle.y-stage.transform.position.y>1.3f && idle.y-stage.transform.position.y<1.6f,
                    "head was placed outside the upper body");
                EquipmentChecks088.Capture("ibis717-standing.png",stage.transform.position+Vector3.up*.99f,new Vector3(.66f,.49f,2.5f),42);
                Sample(animation,"Sit",.3f);
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                Check(idle.y-head.transform.position.y>.22f && head.transform.localPosition==restMount,
                    "the Ibis head did not follow the existing seated pose");
                EquipmentChecks088.Capture("ibis717-seated.png",stage.transform.position+Vector3.up*.70f,new Vector3(1.17f,.63f,2.21f),39);
                Sample(animation,"Walk",.35f);
                Check(Mathf.Abs(head.transform.position.y-idle.y)<.2f && head.transform.localPosition==restMount,
                    "the Ibis head did not follow the standing locomotion rig");
                animation.Stop();
                UnityEngine.Object.Destroy(stage);
                File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"ibis717.txt"),
                    "PASS: option-off original, five role variants, a live rifle squad and shared native head geometry.\n"+
                    "PASS: native material and headless authored body loaded; pose checks cover standing, seating and walking.\n");
            }
            finally
            {
                setting.Value=saved;
                config.SaveOnConfigSet=autoSave;
            }
        }
    }
}