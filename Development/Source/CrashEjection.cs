using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Independently simulated rigidbody passenger ejection for catastrophic
    // helicopter damage. Each member keeps its existing identity, weapon ammo
    // and casualty state. No fictional "single squad parachute".
    //
    // Crash bodies are physics handles only; the actual soldier transforms
    // follow them. A death is recorded through the existing UnitPart hitpoints.
    internal static class CrashEjection
    {
        private sealed class Passenger
        {
            internal Rigidbody Body;
            internal bool Finished,Chute,Dead;
            internal float Spawn;
        }
        private sealed class State
        {
            internal Passenger[] Members;
            internal float Started;
        }
        private static readonly Dictionary<Squad,State> active=new Dictionary<Squad,State>();
        private static readonly Dictionary<uint,float> nextInspect=new Dictionary<uint,float>();
        private static readonly string[] DamageMaxFields={"maxHitPoints","maximumHitPoints","maxHealth",
            "initialHitPoints","startingHitPoints","maxHP"};
        internal static void Reset()
        {
            foreach(var squad in new List<Squad>(active.Keys))Clean(squad);
            nextInspect.Clear();
        }
        private static float MaxHealth(UnitPart part)
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            foreach(string name in DamageMaxFields)
            {
                try
                {
                    var field=part.GetType().GetField(name,flags);
                    object value=field==null?null:field.GetValue(part);
                    if(value==null){var prop=part.GetType().GetProperty(name,flags);if(prop!=null)value=prop.GetValue(part,null);}
                    if(value==null)continue;
                    float max=Convert.ToSingle(value);
                    if(max>.1f&&max<1e8f)return max;
                }catch(Exception){}
            }
            return 0;
        }
        private static bool SeverelyDamaged(Aircraft carrier)
        {
            if(carrier==null||carrier.disabled)return true;
            float hp=0,max=0;int recognized=0;
            foreach(var part in carrier.GetAllParts())
            {
                if(part==null)continue;
                float m=MaxHealth(part);
                if(m<=0)continue;
                recognized++;max+=m;hp+=Mathf.Max(0,part.hitPoints);
            }
            // Require several trustworthy native max-health references to avoid
            // ejecting everybody on the first harmless component hit.
            return recognized>=3&&max>1&&hp/max<=Plugin.CrashDamageThreshold.Value;
        }
        internal static void Check(Aircraft carrier)
        {
            if(carrier==null||!carrier.IsServer||
                Plugin.CrashPassengerEjection==null||!Plugin.CrashPassengerEjection.Value)return;
            // Destruction is always handled by the native DisableUnit callback.
            // Legacy pre-destruction evacuation requires explicit opt-in.
            if(carrier.disabled){EjectAll(carrier,"destroyed");return;}
            if(Plugin.CrashPreDestructionEvacuation==null||!Plugin.CrashPreDestructionEvacuation.Value)return;
            uint id=carrier.persistentID.Id;
            float until;
            if(nextInspect.TryGetValue(id,out until)&&Time.time<until)return;
            nextInspect[id]=Time.time+.35f;
            if(!SeverelyDamaged(carrier))return;
            EjectAll(carrier,carrier.disabled?"destroyed":"critical aircraft damage");
        }
        internal static void EjectAll(Aircraft carrier,string reason)
        {
            if(carrier==null||!carrier.IsServer||
                Plugin.CrashPassengerEjection==null||!Plugin.CrashPassengerEjection.Value)return;
            // Snapshot before SetMode mutates CarrierId, to avoid skipping one
            // of multiple squads in the same transport.
            var board=new List<Squad>();
            foreach(var s in Squad.Live)
                if(s!=null&&s.Server&&!s.Vehicle.disabled&&s.CarrierId==carrier.persistentID.Id&&
                    s.Mode==SquadMode.Carried)board.Add(s);
            foreach(var s in board)Begin(s,carrier,reason);
        }
        internal static bool Active(Squad squad){return squad!=null&&active.ContainsKey(squad);}
        private static float Noise(uint seed)
        {return Mathf.Sin(seed*13.371f+7.63f)*.5f+.5f;}
        internal static void Begin(Squad squad,Aircraft carrier,string reason)
        {
            if(active.ContainsKey(squad)||squad.Members==null)return;
            int length=squad.Members.Length;
            var positions=new Vector3[length];
            for(int i=0;i<length;i++)positions[i]=squad.Members[i].Part.transform.position;
            Vector3 airVelocity=carrier==null||carrier.rb==null?Vector3.zero:carrier.rb.velocity;
            uint seed=squad.Vehicle.persistentID.Id;
            squad.SetMode(SquadMode.Ejected,0,0);
            if(squad.Vehicle.rb!=null)
            {if(!squad.Vehicle.rb.isKinematic)squad.Vehicle.rb.velocity=Vector3.zero;squad.Vehicle.rb.isKinematic=true;squad.Vehicle.rb.useGravity=false;}
            var crash=new State{Started=Time.time,Members=new Passenger[length]};
            active[squad]=crash;
            for(int i=0;i<length;i++)
            {
                var member=squad.Members[i];
                if(FieldOperators.Detached(member)||member.Model.Dead||member.Part.hitPoints<=0)continue;
                member.Weapon.enabled=false;member.Turret.SetStowed(true);
                member.Turret.enabled=false;
                if(member.Secondary!=null)member.Secondary.enabled=false;
                if(member.SecondaryTurret!=null)member.SecondaryTurret.enabled=false;
                member.Hitbox.enabled=false;
                Vector3 outward=positions[i]-(carrier==null?squad.transform.position:carrier.transform.position);
                outward.y=0;
                if(outward.sqrMagnitude<.1f)
                {
                    float theta=(Noise(seed+(uint)(i*3))*2f-1f)*Mathf.PI;
                    outward=new Vector3(Mathf.Cos(theta),0,Mathf.Sin(theta));
                }
                outward.Normalize();
                var body=new GameObject("NO Infantry ejected passenger "+(i+1));
                body.transform.position=positions[i]+outward*.55f+Vector3.up*.15f;
                var collider=body.AddComponent<CapsuleCollider>();
                collider.radius=.23f;collider.height=1.65f;collider.center=new Vector3(0,.8f,0);
                var rigid=body.AddComponent<Rigidbody>();rigid.mass=85f;rigid.drag=.12f;
                rigid.angularDrag=.28f;rigid.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                rigid.interpolation=RigidbodyInterpolation.Interpolate;
                Vector3 push=outward*(3f+Noise(seed+(uint)(i*19))*7f)+
                    Vector3.up*(2f+Noise(seed+(uint)(i*13))*4f);
                rigid.velocity=airVelocity+push;
                rigid.angularVelocity=new Vector3(Noise(seed+(uint)(i*23))-0.5f,
                    Noise(seed+(uint)(i*29))-.5f,Noise(seed+(uint)(i*31))-.5f)*5f;
                if(carrier!=null)foreach(var part in carrier.GetAllParts())
                    if(part!=null)
                        foreach(var c in part.GetComponentsInChildren<Collider>(true))
                            if(c!=null)Physics.IgnoreCollision(collider,c,true);
                crash.Members[i]=new Passenger{Body=rigid,Spawn=Time.time};
            }
            InfantryDiagnostics.Event("aircraft_ejection",squad,reason+
                ", surviving="+squad.AliveCount+" velocity="+airVelocity.magnitude.ToString("F1"));
            SquadNet.Dirty=true;
        }
        internal static void Tick(Squad squad)
        {
            State state;if(!active.TryGetValue(squad,out state))return;
            int complete=0,alive=0;
            for(int i=0;i<state.Members.Length;i++)
            {
                var passenger=state.Members[i];
                var member=squad.Members[i];
                if(passenger==null||member.Model.Dead||member.Part.hitPoints<=0)
                {complete++;continue;}
                var rb=passenger.Body;
                if(rb==null){passenger.Finished=true;complete++;continue;}
                member.Part.transform.position=rb.position;
                if(!passenger.Finished)
                {
                    member.Part.transform.rotation=Quaternion.Slerp(member.Part.transform.rotation,
                        rb.rotation,Time.deltaTime*2f);
                    Vector3 below=rb.position+Vector3.up*.7f;
                    RaycastHit hit=default(RaycastHit);
                    bool impact=Time.time-passenger.Spawn>.45f&&rb.velocity.y<=1f&&
                        Physics.Raycast(below,Vector3.down,out hit,1.5f,
                            PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore)&&
                        hit.normal.y>=.55f;
                    bool water=rb.position.y<Datum.LocalSeaY-.1f;
                    if(impact||water||Time.time-passenger.Spawn>35f)
                    {
                        float impactSpeed=rb.velocity.magnitude;
                        bool fatal=water||!impact||impactSpeed>18f;
                        passenger.Finished=true;passenger.Dead=fatal;
                        if(fatal)member.Part.hitPoints=0;
                        else
                        {
                            rb.velocity=Vector3.zero;rb.isKinematic=true;
                            rb.position=hit.point;
                            member.Part.transform.position=rb.position;
                            member.Part.transform.rotation=Quaternion.Euler(0,
                                squad.transform.eulerAngles.y,0);
                            alive++;
                        }
                        if(member.Model.Chute!=null)member.Model.Chute.SetActive(false);
                    }
                    else if(!passenger.Chute&&Time.time-passenger.Spawn>1.4f&&
                        rb.velocity.y<-.5f&&rb.position.y>Datum.LocalSeaY+24f)
                    {
                        // High-altitude survivors may deploy a parachute; keep
                        // each individual body, rather than changing whole-squad mode.
                        passenger.Chute=true;
                        if(member.Model.Chute!=null)member.Model.Chute.SetActive(true);
                    }
                    if(passenger.Chute&&!passenger.Finished)
                    {
                        var velocity=rb.velocity;
                        rb.velocity=new Vector3(velocity.x*.992f,
                            Mathf.Max(velocity.y,-Plugin.ChuteSpeed.Value),velocity.z*.992f);
                    }
                }
                if(passenger.Finished)complete++;
            }
            if(complete<state.Members.Length)return;
            // Ground the survivors as a normal, reduced squad only after
            // independent physics finishes for every passenger.
            var placed=new Vector3[state.Members.Length];
            int count=0;Vector3 center=Vector3.zero;
            for(int i=0;i<state.Members.Length;i++)
            {
                var m=squad.Members[i];
                var passenger=state.Members[i];
                if(passenger==null||passenger.Dead||m.Part.hitPoints<=0)continue;
                placed[i]=m.Part.transform.position;center+=placed[i];count++;
            }
            Clean(squad);
            squad.RefreshCasualties();
            if(count==0){squad.Vehicle.DisableUnit();return;}
            center/=count;
            squad.Vehicle.rb.position=center;squad.transform.position=center;
            squad.SetMode(SquadMode.Ground,0,0);
            for(int i=0;i<state.Members.Length;i++)
            {
                if(squad.Members[i].Model.Dead||squad.Members[i].Part.hitPoints<=0)continue;
                squad.Members[i].Part.transform.position=placed[i];
                squad.ReseedFootSupport(i,placed[i]);
                squad.Members[i].Hitbox.enabled=true;
                if(squad.Members[i].Turret!=null)squad.Members[i].Turret.enabled=true;
                if(squad.Members[i].SecondaryTurret!=null)squad.Members[i].SecondaryTurret.enabled=true;
            }
            GroundFormation.Begin(squad);
            InfantryDiagnostics.Event("crash_survivors_grounded",squad,
                count+" / "+state.Members.Length+" survivors");
        }
        internal static void Clean(Squad squad)
        {
            State state;if(squad==null||!active.TryGetValue(squad,out state))return;
            active.Remove(squad);
            foreach(var passenger in state.Members)
                if(passenger!=null&&passenger.Body!=null)
                    UnityEngine.Object.Destroy(passenger.Body.gameObject);
        }
    }
    // Attempt before the native disabled unit is removed from the scene.
    [HarmonyPatch(typeof(Unit),"ServerDisableUnit")]
    internal static class AircraftPassengerEjectionPatch
    {
        private static void Prefix(Unit __instance)
        {
            var aircraft=__instance as Aircraft;
            if(aircraft==null)return;
            // Render-only ragdolls use the still-valid cabin pose before the existing
            // server ejection / native cargo destruction alters passenger ownership.
            if(!aircraft.disabled)try{CrashRagdollVisual.AircraftDestroyed(aircraft);}
            catch(Exception ex){Plugin.Log.LogWarning("Crash passenger presentation skipped: "+ex.Message);}
            CrashEjection.EjectAll(aircraft,"destroyed");
        }
    }
    // Native disabled is a replicated SyncVar. Clients receive the actual
    // state transition in Aircraft.UnitDisabled(old,new), not DisableUnit().
    // This observes only the state change, never calls server ejection.
    [HarmonyPatch(typeof(Aircraft),"UnitDisabled")]
    internal static class RemoteAircraftPassengerCrashPresentation
    {
        private static void Prefix(Aircraft __instance,bool __0,bool __1)
        {
            if(__instance==null||__instance.IsServer||__0||!__1)return;
            try{CrashRagdollVisual.AircraftDestroyed(__instance,true);}
            catch(Exception ex){Plugin.Log.LogWarning("Remote crash passenger presentation skipped: "+ex.Message);}
        }
    }
}
