using System;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    [HarmonyPatch]
    internal static class VcsFeedback
    {
        const byte Report=121;
        internal const byte Hit=1,Kill=2,Ally=3,Injury=4,Downed=5;
        static float crackAt,dirtAt,ringAt,decay;
        static bool wasLoading,wasSeated,wasWheel;
        static Member watching;
        static ParticleSystem fragments;
        internal static float Threat,HitAt=-20,DamageAt=-20,Suppressed;
        internal static byte Last;
        internal static int Casts,Near,Impacts;

        internal static void Emit(Player player,byte kind,float direction=0)
        {
            if(!player)return;
            if(GameManager.GetLocalPlayer<Player>(out var local)&&player==local){Show(kind,direction);return;}
            if(player.Owner==null)return;
            var bytes=new byte[5];bytes[0]=kind;BitConverter.GetBytes(direction).CopyTo(bytes,1);
            SquadNet.SendAuthenticated(player.Owner,Report,bytes);
        }
        internal static bool Receive(byte kind,byte[] data)
        {
            if(kind!=Report)return false;
            if(data!=null&&data.Length==5&&data[0]>=1&&data[0]<=Downed)
            {
                float angle=BitConverter.ToSingle(data,1);
                if(Mathf.Abs(angle)<=360)Show(data[0],angle);
            }
            return true;
        }
        static void Show(byte kind,float dir)
        {
            if(kind==Injury){Threat=dir;DamageAt=Time.time;return;}
            if(Last==Kill&&(((kind==Hit||kind==Downed)&&Time.time-HitAt<.85f)||(kind==Kill&&HitAt==Time.time)))return;
            Last=kind;HitAt=Time.time;
            if(Time.time>=ringAt||kind==Kill||kind==Ally)
            {
                ringAt=Time.time+.09f;
                if(kind==Kill)
                {
                    VcsSoundPack.Play("Kill",Recording.Latch,.84f);
                }
                else if(kind==Ally){if(!VcsSoundPack.Play("FriendlyHit"))VcsAudio.Cue(3);}
                else VcsSoundPack.Play("Hit",Recording.Latch,.24f,0,1.65f);
            }
        }

        // Confirm only a transition to death in the authoritative damage call.
        // Downed members can still be rescued. Money remains on ReportKilled.
        [HarmonyPatch(typeof(UnitPart),"TakeDamage")]
        static class Casualty
        {
            static void Prefix(UnitPart __instance,PersistentID __5,out Player __state)
            {
                __state=null;
                if(__instance.hitPoints<=0||!(__instance.parentUnit is GroundVehicle u)||!u.IsServer||u.disabled)return;
                var p=VcsCredit.SourcePlayer(__5);
                if(!p||!p.HQ||!u.NetworkHQ||u.NetworkHQ==p.HQ||!u.TryGetComponent<Squad>(out var s)||!s.Initialized)return;
                var m=s.Find(__instance);
                if(m!=null&&!m.Model.Dead)__state=p;
            }
            static void Postfix(UnitPart __instance,Player __state)
            {
                if(!__state||!__instance)return;
                if(__instance.hitPoints<=0)Emit(__state,Kill);
                else if(__instance.parentUnit&&__instance.parentUnit.TryGetComponent<Squad>(out var s))
                    VcsMedical.ConfirmDown(s.Find(__instance),__state);
            }
        }

        // Runs before health changes and replication, for player-owned rounds only.
        // Never reclassify AI shots from another member of the same squad.
        [HarmonyPrefix,HarmonyPatch(typeof(UnitPart),"TakeDamage")]
        static bool Struck(UnitPart __instance,PersistentID __5)
        {
            var unit=__instance.parentUnit;
            if(!unit||!unit.IsServer||unit.disabled)return true;
            var shooter=VcsCredit.SourcePlayer(__5);
            if(shooter&&shooter.HQ&&unit.NetworkHQ==shooter.HQ)
            {
                Emit(shooter,Ally);
                if(!VcsSettings.FriendlyFire)return false;
            }
            if(!VcsLink.AnyLease||!(unit is GroundVehicle)||!unit.TryGetComponent<Squad>(out var squad)||!squad.Initialized)return true;
            var m=squad.Find(__instance);
            if(m==null||!VcsLink.Active(squad,m.RuntimeIndex)||!__5.TryGetUnit(out var attacker)||!attacker)return true;
            var offset=attacker.transform.position-__instance.transform.position;
            if(offset.sqrMagnitude<.01f)return true;
            float bearing=Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg;
            Emit(VcsLink.Controller(squad),Injury,bearing);
            return true;
        }

        // The core already tests every travel segment once. Reuse its actual
        // intersection instead of tracing from each shooter to the camera.
        [HarmonyPostfix,HarmonyPatch(typeof(InfantryNearImpacts),"TraceImpact")]
        static void Trace(Vector3 __0,Vector3 __1,RaycastHit __2,Unit __4,bool __result)
        {
            var squad=VcsLink.Local;
            if(!squad||squad.Mode!=SquadMode.Ground||GameManager.IsHeadless||!VcsView.Camera||!__4)return;
            var cam=VcsView.Camera.transform;
            var ear=cam.position;var end=__result?__2.point:__1;
            var span=end-__0;float n=span.sqrMagnitude;
            if(n<.001f)return;
            Casts++;
            if(__result&&Time.time>=dirtAt&&(end-ear).sqrMagnitude<76*76&&__2.collider)
            {
                dirtAt=Time.time+.045f;Impacts++;
                Debris(end,__2.normal,__2.collider.GetComponent<UnitPart>()!=null);
            }
            if(__4==squad.Vehicle||__4.HQ.Value==squad.Vehicle.HQ.Value||Time.time<crackAt)return;
            var closest=__0+span*Mathf.Clamp01(Vector3.Dot(ear-__0,span)/n);
            var delta=closest-ear;
            float dist=delta.sqrMagnitude;
            if(dist>15||delta.y<-.9f||dist<.012f)return;
            float strength=1-Mathf.Sqrt(dist)/4;
            if(Physics.Linecast(ear,closest,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))return;
            Near++;crackAt=Time.time+.145f;
            Suppressed=Mathf.Clamp01(Suppressed+.18f+strength*.58f);
            decay=Time.time+.085f;
            float pan=Mathf.Clamp(Vector3.Dot(cam.right,delta.normalized),-.96f,.96f);
            VcsSoundPack.Play("Crack",Recording.ReportTail,.22f+.4f*strength,pan,1.55f);
            if(Suppressed>.57f)VcsSoundPack.Play("Suppression",Recording.LowTail,.25f,-pan*.36f,.84f);
        }
        static void Debris(Vector3 p,Vector3 normal,bool metal)
        {
            if(!fragments)
            {
                var mat=VcsGrenadeEffects.Smoke();
                if(!mat)return;
                fragments=VcsGrenadeEffects.Particles(new GameObject("VCS / impact flecks"),140,mat);
                var main=fragments.main;main.simulationSpace=ParticleSystemSimulationSpace.World;
                main.gravityModifier=1.1f;
                var color=fragments.colorOverLifetime;color.enabled=true;
                var g=new Gradient();
                g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.gray,1)},
                    new[]{new GradientAlphaKey(.94f,0),new GradientAlphaKey(0,1)});
                color.color=g;
            }
            fragments.transform.position=p;
            fragments.Play(false);
            for(int i=0;i<9;i++)
            {
                float phase=(i+Impacts)*2.39996f;
                var dir=(normal+new Vector3(Mathf.Cos(phase),.5f+Mathf.Sin(phase*.5f),Mathf.Sin(phase))*.8f).normalized;
                var bit=new ParticleSystem.EmitParams{position=p+normal*.04f,velocity=dir*(i%3+1)*1.13f,
                    startLifetime=.2f+.044f*i,startSize=(i%3==0?.23f:.055f)*(metal?.62f:1),
                    startColor=metal?new Color32(255,195,102,238):new Color32(168,147,117,193)};
                fragments.Emit(bit,1);
            }
            var eye=VcsView.Camera.transform;
            float d=Vector3.Distance(p,eye.position);
            if(d<15)VcsSoundPack.Play("Impact",metal?Recording.ShellBreak:Recording.Gravel,.38f*(1-d/15),
                Vector3.Dot((p-eye.position).normalized,eye.right),1.25f);
        }
        internal static void Tick()
        {
            if(GameManager.IsHeadless)return;
            var s=VcsLink.Local;
            if(Time.time>=decay)Suppressed=Mathf.MoveTowards(Suppressed,0,Time.deltaTime*1.35f);
            if(!s||VcsLink.Index<0){Suppressed=0;wasLoading=false;watching=null;return;}
            var current=s.Members[VcsLink.Index];
            bool loading=VcsIndirect.Loading(current);
            if(watching==current)
            {
                if(VcsView.Seated!=wasSeated)VcsSoundPack.Play(VcsView.Seated?"Board":"Dismount");
                if(VcsTactical.Open&&!wasWheel)VcsSoundPack.Play("CommandOpen");
            }
            watching=current;wasSeated=VcsView.Seated;wasWheel=VcsTactical.Open;
            if(loading&&!wasLoading)VcsSoundPack.Play("Load",Recording.Bolt,.76f,0,.78f);
            wasLoading=loading;
        }
        internal static void Clear()
        {
            HitAt=DamageAt=-20;Suppressed=decay=crackAt=dirtAt=ringAt=0;wasLoading=false;Casts=Near=Impacts=0;watching=null;
            VcsHud.ReleaseSuppression();
            if(fragments)Object.Destroy(fragments.gameObject);fragments=null;
        }
    }

    internal static partial class VcsHud
    {
        static Texture2D fadeX,fadeY;
        static Texture2D EdgeFalloff(int width,int height)
        {
            var t=new Texture2D(width,height,TextureFormat.RGBA32,false)
            {
                hideFlags=HideFlags.DontSave,name="VCS / near miss",
                wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear
            };
            var pixels=new Color32[width*height];
            for(int i=0;i<pixels.Length;i++)
                pixels[i]=new Color32(255,255,255,(byte)(255-255*i/(pixels.Length-1)));
            t.SetPixels32(pixels);t.Apply(false,true);return t;
        }
        internal static void ReleaseSuppression()
        {
            if(fadeX)Object.Destroy(fadeX);
            if(fadeY)Object.Destroy(fadeY);
            fadeX=fadeY=null;
        }
        static void CombatOverlay(Squad s)
        {
            float cx=w*.5f,cy=h*.5f;
            float fog=VcsFeedback.Suppressed*VcsSettings.Effects;
            if(fog>.01f)
            {
                if(!fadeX)fadeX=EdgeFalloff(64,1);
                if(!fadeY)fadeY=EdgeFalloff(1,64);
                float edge=h*.156f;
                GUI.color=new Color(.08f,.095f,.095f,.492f*fog);
                GUI.DrawTextureWithTexCoords(new Rect(0,0,w,edge),fadeY,new Rect(0,1,1,-1));
                GUI.DrawTexture(new Rect(0,h-edge,w,edge),fadeY);
                GUI.DrawTexture(new Rect(0,0,edge,h),fadeX);
                GUI.DrawTextureWithTexCoords(new Rect(w-edge,0,edge,h),fadeX,new Rect(1,0,-1,1));
            }
            var matrix=GUI.matrix;
            try
            {
                float elapsed=Time.time-VcsFeedback.DamageAt;
                if(elapsed>=0&&elapsed<1.6f)
                {
                    float bearing=Mathf.DeltaAngle(Vcs.Yaw,VcsFeedback.Threat);
                    for(int i=-5;i<=5;i++)
                    {
                        GUI.matrix=matrix;VcsHud.Rotate(bearing+i*4,new Vector2(cx,cy));
                        var c=Danger;c.a=(1-Mathf.Abs(i)*.13f)*(1-elapsed/1.6f);
                        Box(cx-5,cy-119,11,6,c);
                    }
                }
                elapsed=Time.time-VcsFeedback.HitAt;
                byte kind=VcsFeedback.Last;
                bool kill=kind==VcsFeedback.Kill,ally=kind==VcsFeedback.Ally,downed=kind==VcsFeedback.Downed;
                if(elapsed>=0&&elapsed<(kill?1.4f:ally||downed?.92f:.23f))
                {
                    var c=ally||downed?Amber:kill?Danger:Bright;
                    if(elapsed<(kill?.53f:.23f))
                    {
                        float offset=(kill?14:10)+Mathf.Max(0,1-elapsed*13)*6;
                        for(int i=0;i<4;i++)
                        {
                            GUI.matrix=matrix;VcsHud.Rotate(45+i*90,new Vector2(cx,cy));
                            Box(cx-1.6f,cy-offset-8,3,10,Ink);if(kill)Box(cx-1.6f,cy-offset-10,3.2f,12,c);else Box(cx-.9f,cy-offset-7,1.8f,8,c);
                        }
                    }
                    GUI.matrix=matrix;
                    if(ally||kill||downed)
                    {
                        Box(cx-81,cy+53,162,25,Ink);Center(cx,cy+65,ally?"FRIENDLY HIT":downed?"DOWNED":"KILL CONFIRMED",c,12);
                    }
                }
            }
            finally{GUI.matrix=matrix;}
        }
    }
}
