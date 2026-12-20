using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class IbisBodyChecks718
    {
        private static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"ibisbody718.txt");

        private static void Check(bool ok,string detail)
        {
            if(!ok)throw new InvalidOperationException("Ibis body: "+detail);
        }

        private static async UniTask<Bounds> Sample(GameObject model,SkinnedMeshRenderer body,string clip,float normalized)
        {
            var animation=model.GetComponentInChildren<Animation>();
            animation.Stop();
            animation.cullingType=AnimationCullingType.AlwaysAnimate;
            animation.Play(clip);
            animation[clip].speed=0;
            animation[clip].normalizedTime=normalized;
            animation.Sample();
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            var sampled=new Mesh();
            body.BakeMesh(sampled);
            var bounds=sampled.bounds;
            var uniform=model.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(f=>f.name=="Ibis fitted equipment");
            if(uniform!=null)
            {
                var coat=new Mesh();
                uniform.BakeMesh(coat);
                // BakeMesh already applies the garment's imported 100x
                // scale. Only rotate and translate into body coordinates.
                var toBody=body.transform.worldToLocalMatrix*
                    Matrix4x4.TRS(uniform.transform.position,uniform.transform.rotation,Vector3.one);
                foreach(var vertex in coat.vertices)bounds.Encapsulate(toBody.MultiplyPoint3x4(vertex));
                UnityEngine.Object.Destroy(coat);
            }
            var vertices=sampled.vertices;
            var triangles=sampled.triangles;
            float longest=0;
            for(int i=0;i<triangles.Length;i+=3)
            {
                Vector3 a=vertices[triangles[i]],b=vertices[triangles[i+1]],c=vertices[triangles[i+2]];
                longest=Mathf.Max(longest,(a-b).sqrMagnitude,(b-c).sqrMagnitude,(c-a).sqrMagnitude);
            }
            File.AppendAllText(Report,$"{clip} bounds {bounds}, longest edge {Mathf.Sqrt(longest):F3} m.\n");
            UnityEngine.Object.Destroy(sampled);
            bool reaching=clip=="FastRope"||clip=="Parachute";
            float maxEdge=reaching?.54f:.33f;
            Check(bounds.size.x>.25f && bounds.size.x<1.6f && bounds.size.y>.72f &&
                bounds.size.y<(reaching?2.45f:1.95f) && !float.IsNaN(longest) && longest<maxEdge*maxEdge,
                "invalid body bounds or excessive stretching for "+clip);
            return bounds;
        }

        internal static async UniTask Run(FactionHQ own,float y)
        {
            var config=Plugin.IbisBodyModels.ConfigFile;
            bool previous=Plugin.IbisBodyModels.Value,headPrevious=Plugin.IbisHeadModels.Value,saved=config.SaveOnConfigSet;
            config.SaveOnConfigSet=false;
            try
            {
                Plugin.IbisHeadModels.Value=false;
                Plugin.IbisBodyModels.Value=true;
                var stage=new GameObject("Ibis body inspection");
                stage.transform.position=new Vector3(150,y,60);
                var view=SoldierAppearance.CreateVisual(Role.Rifle,stage.transform);
                Check(view!=null,"missing visual bundle");
                var skins=view.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var body=skins.SingleOrDefault(r=>r.name=="Ibis animated native body");
                Check(body!=null && body.bones.Length==12 && body.sharedMesh.triangles.Length>1200 && skins.Any(r=>r.name=="Ibis fitted equipment"&&r.sharedMesh.vertexCount>8500)
                    && skins.Any(r=>r.name=="Articulated field gloves"&&r.bones.Length==4) &&
                    body.sharedMaterial.name=="soldier1" && skins.Any(r=>r.sharedMesh.name=="Rifle_IbisWeapons") &&
                    view.GetComponentsInChildren<MeshFilter>(true).Any(m=>m.name=="Ibis soldier head"),
                    "missing stock body, native texture, head or separate rifle gear");
                foreach(var skin in skins)skin.updateWhenOffscreen=true;
                File.WriteAllText(Report,"Animated stock Ibis body and authored weapon gear.\n");
                var at=stage.transform.position;
                await Sample(view,body,"Idle",0f);
                EquipmentChecks088.Capture("ibisbody718-idle.png",at+Vector3.up*.92f,new Vector3(.66f,.49f,2.52f),42);
                var standing=await Sample(view,body,"Aim",.2f);
                EquipmentChecks088.Capture("ibisbody718-standing.png",at+Vector3.up*.90f,new Vector3(.84f,.47f,2.55f),42);
                var seated=await Sample(view,body,"Sit",.3f);
                EquipmentChecks088.Capture("ibisbody718-seated.png",at+Vector3.up*.70f,new Vector3(1.31f,.62f,2.25f),40);
                var walking=await Sample(view,body,"Walk",.35f);
                EquipmentChecks088.Capture("ibisbody718-walking.png",at+Vector3.up*.95f,new Vector3(1.40f,.38f,2.6f),42);
                Check(standing.max.y-seated.max.y>.20f && walking.max.y>seated.max.y+.16f,
                    "the native body did not follow the existing animation poses");

                await Sample(view,body,"StandUp",.56f);
                await Sample(view,body,"Run",.24f);
                await Sample(view,body,"FastRope",.4f);
                EquipmentChecks088.Capture("ibisbody718-rope.png",at+Vector3.up*1.03f,new Vector3(1.18f,.18f,2.77f),46);
                await Sample(view,body,"Parachute",.4f);

                int type=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="STANDARD_SQUAD");
                var squad=IndirectChecks068.Spawn(type,stage.transform.position+Vector3.right*25f+Vector3.up*.04f,own);
                await UniTask.WaitUntil(()=>squad.Members.All(member=>member.Part.transform.Find("Blueprinter soldier visual")!=null))
                    .Timeout(TimeSpan.FromSeconds(10));
                foreach(var member in squad.Members)
                {
                    var skin=member.Part.GetComponentsInChildren<SkinnedMeshRenderer>(true).SingleOrDefault(r=>r.name=="Ibis animated native body");
                    Check(skin!=null&&skin.sharedMesh==body.sharedMesh,"live squad did not reuse the stock body for "+member.Role);
                    var gear=member.Part.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r!=skin&&r.sharedMesh?.name.EndsWith("_IbisWeapons",StringComparison.Ordinal)==true);
                    Check(gear!=null&&gear.bones.Any(bone=>bone!=null&&bone.name=="Weapon"),
                        "live "+member.Role+" weapon gear broke its rig");
                }
                await Sample(view,body,"Board",.32f);
                await Sample(view,body,"Dismount",.66f);
                await Sample(view,body,"Land",.25f);
                await Sample(view,body,"CrewAim",.2f);
                await Sample(view,body,"CrewLoad",.2f);
                foreach(var member in squad.Members)
                {
                    var kit=member.Part.GetComponentsInChildren<MeshFilter>(true).SingleOrDefault(filter=>filter.name=="Ibis role equipment");
                    Check(kit!=null&&kit.sharedMesh.vertexCount>20&&kit.transform.parent.name=="Kit"&&
                        kit.GetComponent<MeshRenderer>().enabled,"Missing visible Ibis kit for "+member.Role);
                }
                File.AppendAllText(Report,"PASS: all eight live soldiers have visible role gear bound to the torso.\n");

                var crew=IndirectChecks068.Spawn(22,stage.transform.position+Vector3.left*26f+Vector3.back*7f+Vector3.up*.08f,own);
                crew.HoldFire=false;
                var field=FieldEmplacements.Spawn(0,own,stage.transform.position+Vector3.left*26f+Vector3.up*.08f,Quaternion.identity);
                await UniTask.Delay(250);
                field.Assign(crew);
                float until=Time.time+18f;
                while(!field.CanFire&&Time.time<until)await UniTask.Yield();
                Check(field.CanFire,"23 mm crew did not reach their positions.");
                await UniTask.Delay(500);
                foreach(var op in FieldOperators.Operators(field))
                {
                    var model=op.Member.Part.transform.Find("Blueprinter soldier visual");
                    var crewAnimation=model.GetComponentInChildren<Animation>();
                    string posture=op.Slot==0?"CrewAim":"CrewLoad";
                    var bones=model.GetComponentsInChildren<Transform>();
                    Check(crewAnimation.IsPlaying(posture),"Operator missing the "+posture+" pose.");
                    var weaponSkin=model.GetComponentsInChildren<SkinnedMeshRenderer>()
                        .Single(renderer=>renderer.sharedMesh.name.EndsWith("_IbisWeapons",StringComparison.Ordinal));
                    Check(weaponSkin.forceRenderingOff&&bones.Single(bone=>bone.name=="Weapon").localScale.sqrMagnitude<.001f,
                        "Operator primary weapon remained visible at the controls.");
                    for(int hand=0;hand<2;hand++)
                    {
                        var palm=bones.Single(bone=>bone.name==(hand==0?"Palm_L":"Palm_R"));
                        var atControl=field.CannonCrew.Control(op.Slot,hand,0f);
                        File.AppendAllText(Report,$"{posture} palm {hand} gap {Vector3.Distance(palm.position,atControl):F3} m.\n");
                        Check(Vector3.Distance(palm.position,atControl)<.22f,"Operator hand did not reach its control.");
                    }
                }
                EquipmentChecks088.Capture("ibisbody718-crew.png",field.transform.position+Vector3.up*.85f,
                    new Vector3(3.9f,1.8f,-3.1f),42);
                File.AppendAllText(Report,"PASS: live 23 mm gunner and loader use their distinct working clips at the controls.\n");
                UnityEngine.Object.Destroy(stage);
                File.AppendAllText(Report,"PASS: stock geometry and materials on a live eight-person squad with separate native and authored weapon meshes.\n"+
                    "PASS: sampled standing aim, seating and walking move the stock body through the existing rig.\n");
                await AnimationChecks.Run(squad);
            }
            finally
            {
                Plugin.IbisBodyModels.Value=previous;
                Plugin.IbisHeadModels.Value=headPrevious;
                config.SaveOnConfigSet=saved;
            }
        }
    }
}
