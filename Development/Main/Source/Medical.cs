using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Wounded soldiers keep their original native part, hitbox, slot and weapon.
    // They never enter NOInfantry's irreversible death path until a final hit or
    // timeout. This avoids resurrecting destroyed turrets or duplicating squads.
    [HarmonyPatch]
    internal static class VcsMedical
    {
        internal sealed class Wound
        {
            internal Member Patient,Helper,Dragger;
            internal Player DownedBy;
            internal bool Remote,AI;
            internal float Expires,Began,LastPulse,NextProbe,RemoteUntil,RemoteProgress;
            internal float LastClock,Protected;
            internal uint Token;
            internal GlobalPosition Position;
            internal float Progress=>Remote?RemoteProgress:Helper==null?0:
                Mathf.Clamp01((Time.time-Began)/(AI?6f:TacticalRules.ReviveSeconds));
            internal int Seconds=>Mathf.Max(0,Mathf.CeilToInt(Expires-Time.time));
        }
        static readonly Dictionary<Member,Wound> wounds=new();
        static readonly List<Member> finished=new();
        static readonly HashSet<Squad> dirty=new();
        static ConditionalWeakTable<Member,object> spent=new();
        static float nextSync,lastLocalUntil;
        static Member lastLocal;
        static void TrackLocal()
        {
            // Preserve the displaced slot until the three-second blackout
            // has lifted. An immediate notice would expire behind the mask.
            if(VcsDeath.Blocked)return;
            // The assignment may switch to the next surviving soldier before
            // the faction wound snapshot arrives. Remember the displaced slot
            // briefly, then surface its status over the generic handback toast.
            var s=VcsLink.Local;int i=VcsLink.Index;
            var current=s&&s.Members!=null&&(uint)i<s.Members.Length?s.Members[i]:null;
            if(lastLocal!=null&&lastLocal!=current)
            {
                if(current!=null&&Down(lastLocal)&&!VcsMedicalEvac.Transferred(lastLocal))
                {
                    var w=Patient(lastLocal);
                    string next=current.Owner==lastLocal.Owner?
                        (VcsPad.Last?"   /   Hold RS nearby":"   /   Hold J nearby"):"   /   AI can assist nearby";
                    Vcs.Notify($"INF {lastLocal.RuntimeIndex+1:00} wounded   /   {w.Seconds} s"+next);
                }
                else if(Time.unscaledTime<lastLocalUntil)return;
            }
            lastLocal=current;
            lastLocalUntil=Time.unscaledTime+.55f;
        }
        internal static void ConfirmDown(Member m,Player shooter)
        {
            if(m==null||!wounds.TryGetValue(m,out var w)||w.Remote||w.DownedBy)return;
            w.DownedBy=shooter;
            VcsFeedback.Emit(shooter,VcsFeedback.Downed);
        }
        internal static bool Down(Member m)=>m!=null&&wounds.Count!=0&&wounds.ContainsKey(m);
        internal static Wound Patient(Member m)=>m!=null&&wounds.TryGetValue(m,out var w)?w:null;
        internal static bool Dragging(Member m)=>With(m,true)!=null;
        internal static bool Treating(Member m)=>With(m,false)!=null;
        internal static bool Assisting(Member m)=>m!=null&&m.Owner&&m.Owner==VcsLink.Local&&
            m.Owner.Mode==SquadMode.Ground&&m.RuntimeIndex==VcsLink.Index&&
            (VcsTactical.Helping||Treating(m)||Dragging(m));
        static Wound With(Member m,bool drag)
        {
            if(m==null||wounds.Count==0)return null;
            foreach(var w in wounds.Values)if((drag?w.Dragger:w.Helper)==m)return w;
            return null;
        }
        internal static int Count(Squad s)
        {
            if(wounds.Count==0||!s||s.Members==null)return 0;
            int n=0;foreach(var m in s.Members)if(Down(m))n++;
            return n;
        }
        // A scratch does not qualify for a rescue payment. Keep the existing
        // emergency threshold, including anyone down or just field-stabilized.
        internal static bool Casualty(Member m)=>Alive(m)&&(Down(m)||m.Part.hitPoints<=65f);
        internal static int CountForEvac(Squad s)
        {
            if(!s||s.Members==null)return 0;
            int n=0;
            foreach(var m in s.Members)if(Casualty(m))n++;
            return n;
        }
        internal static bool NeedsEvac(Squad s)=>CountForEvac(s)!=0;

        // A mixed squad has two native manifests after pickup. Retire only
        // the original field slot and its treatment job. No damage RPC, kill
        // report, trigger pulse or resurrection of a destroyed turret.
        internal static void HandOver(Member original,Member patient)
        {
            if(wounds.TryGetValue(original,out var wound))
            {
                Stop(wound);
                wounds.Remove(original);
            }
            if(spent.TryGetValue(original,out var stamp))
            {
                spent.Add(patient,stamp);
                spent.Remove(original);
            }
            if(original.Weapon)CombatSafety.ReleaseTrigger(original.Weapon);
            if(original.Secondary)CombatSafety.ReleaseTrigger(original.Secondary);
            original.Part.hitPoints=0;
            dirty.Add(original.Owner);
        }
        static ushort WoundMask(Squad s)
        {
            ushort mask=0;
            if(wounds.Count!=0)for(int i=0;i<s.Members.Length;i++)
                if(Down(s.Members[i])&&VcsMotor.Driver(s.Members[i])==null)mask|=(ushort)(1<<i);
            return mask;
        }
        [HarmonyPrefix,HarmonyPatch(typeof(CombatProne),"Apply")]
        static void Prone(Squad __0,ref ushort __1)
        {
            if(__0&&__0.Mode==SquadMode.Ground)
                __1|=(ushort)(WoundMask(__0)|VcsSquadTactics.Low(__0));
        }
        [HarmonyPostfix,HarmonyPatch(typeof(SquadState),"Fill")]
        static void Replicate(Squad __0,SquadState __result)
        {
            if(__0.Mode==SquadMode.Ground)__result.Prone|=(ushort)(WoundMask(__0)|VcsSquadTactics.Low(__0));
        }
        [HarmonyPostfix,HarmonyPatch(typeof(CombatProne),"Qualified")]
        static void Protected(Member __1,ref bool __result)
        {if(__result&&(Down(__1)||VcsLink.Active(__1.Owner,__1.RuntimeIndex)))__result=false;}
        [HarmonyPostfix,HarmonyPatch(typeof(Squad),"UpdateExposure")]
        static void Exposure(Squad __instance)
        {
            var s=__instance;
            if(wounds.Count==0||!s.Server||s.Mode!=SquadMode.Ground||!s.Vehicle)return;
            int n=Count(s);
            if(n!=0)s.Vehicle.ModifyCaptureStrength(Mathf.Max(0,s.AliveCount-n)-s.Vehicle.CaptureStrength);
        }
        [HarmonyPostfix,HarmonyPatch(typeof(Squad),"CanFire")]
        static void Safe(Weapon __0,ref bool __result)
        {
            if(!__result||wounds.Count==0)return;
            var m=InfantryTurretIndex.Shooter(__0);
            if(Down(m)||Treating(m)||Dragging(m))__result=false;
        }
        [HarmonyPostfix,HarmonyPatch(typeof(FieldOperators),"Candidates")]
        static void Candidates(Squad __0,ref IEnumerable<int> __result)
        {
            if(__0&&wounds.Count!=0&&__result!=null)
                __result=__result.Where(i=>!Down(__0.Members[i])&&!Treating(__0.Members[i])&&!Dragging(__0.Members[i]));
        }

        // Cap the *replicated* hit once, before the stock damage RPC is sent.
        // Modifying only the server-side part after damage would let a remote
        // client destroy the soldier before learning he was incapacitated.
        [HarmonyPrefix,HarmonyPatch(typeof(Unit),"RpcDamage")]
        static void Damage(Unit __instance,DamageableIndex __0,ref DamageInfo __1)
        {
            if(!(__instance is GroundVehicle u)||!u.IsServer||u.disabled||!u.TryGetComponent<Squad>(out var s)||
               !s.Initialized||!s.Server||s.Mode!=SquadMode.Ground||s.Passage!=null||s.ShelterSlots!=null||
               Motorbikes.Riding(s)||s.Members==null)return;
            Member m=null;
            foreach(var candidate in s.Members)if(candidate.Part&&candidate.Part.id.Index==__0.Index){m=candidate;break;}
            if(m==null||m.Model.Dead||Down(m)||FieldOperators.Detached(m)||Emplacements.CrewServed(s,m)||
               Demolition.Planting(s,m))return;
            float heat=NetworkFloatHelper.Decompress(__1.fireDamage);
            float loss=heat+NetworkFloatHelper.Decompress(__1.pierceDamage)+
                NetworkFloatHelper.Decompress(__1.blastDamage)+NetworkFloatHelper.Decompress(__1.impactDamage);
            float hp=m.Part.hitPoints;
            if(!TacticalRules.Recoverable(hp,loss,heat,spent.TryGetValue(m,out _),s.AliveCount-Count(s)>=2))return;
            __1=new DamageInfo(hp-TacticalRules.DownHealth,0,0,0);
            spent.Add(m,new object());
            wounds[m]=new Wound{Patient=m,Position=m.Part.transform.position.ToGlobalPosition(),
                Expires=Time.time+TacticalRules.BleedSeconds,LastClock=Time.time,NextProbe=Time.time+7};
            dirty.Add(s);SquadNet.Dirty=true;
            IndividualCoverPose.Release(m);
            if(m.Weapon)CombatSafety.ReleaseTrigger(m.Weapon);
            if(m.Secondary)CombatSafety.ReleaseTrigger(m.Secondary);
        }

        static bool Alive(Member m)=>m!=null&&m.Owner&&m.Owner.Vehicle&&!m.Owner.Vehicle.disabled&&m.Part&&
            m.Part.hitPoints>0&&m.Model!=null&&!m.Model.Dead;
        static bool Reach(Member helper,Member patient,float distance)
        {
            if(!Alive(helper)||!Alive(patient)||patient==helper||Down(helper)||helper.Owner!=patient.Owner||
               helper.Owner.Mode!=SquadMode.Ground||FieldOperators.Detached(helper))return false;
            var a=helper.Part.transform.position;var b=patient.Part.transform.position;
            return (a-b).sqrMagnitude<=distance*distance&&ShotPath.Segment(a+Vector3.up*.83f,b+Vector3.up*.41f,helper.Owner.Vehicle,null);
        }
        internal static bool Nearby(Squad s,int i,out Wound patient)
        {
            patient=null;
            if(wounds.Count==0||!s||s.Members==null||(uint)i>=s.Members.Length)return false;
            var m=s.Members[i];
            // Keep the first patient for the full hold. Another casualty
            // passing closer cannot reset progress or steal the drag prompt.
            var held=With(m,true)??With(m,false);
            if(held!=null)
            {
                if(held.Dragger!=m&&!Reach(m,held.Patient,TacticalRules.AidRange))return false;
                patient=held;return true;
            }
            float best=TacticalRules.AidRange*TacticalRules.AidRange;
            foreach(var other in s.Members)
            {
                if(!wounds.TryGetValue(other,out var w)||!Reach(m,other,TacticalRules.AidRange)||
                    w.Dragger!=null&&w.Dragger!=m||w.Helper!=null&&!w.AI&&w.Helper!=m)continue;
                float gap=(m.Part.transform.position-other.Part.transform.position).sqrMagnitude;
                if(gap<=best){patient=w;best=gap;}
            }
            return patient!=null;
        }
        static void Stop(Wound w)
        {
            if(w==null)return;
            w.AI=false;w.Dragger=w.Helper=null;w.Token=0;w.Began=w.LastPulse=0;
            w.NextProbe=Time.time+4;
            if(w.Patient.Owner)dirty.Add(w.Patient.Owner);
        }
        internal static string Order(Member m,TacticalTask kind,out bool ok)
        {
            ok=false;
            var s=m.Owner;var prior=With(m,false);var carry=With(m,true);
            if(kind==TacticalTask.StopAid){Stop(prior);ok=true;return "Aid stopped";}
            if(kind==TacticalTask.Drop){Stop(carry);ok=true;return "Casualty released";}
            if(carry!=null)return "Release the casualty before treating";
            if(!Nearby(s,m.RuntimeIndex,out var w))return "Move within 2.8 m of a wounded squadmate";
            if(kind==TacticalTask.Drag)
            {
                Stop(prior);Stop(w);
                w.Dragger=m;w.Token=VcsLink.Assignment(s);
                ok=true;return "Casualty attached";
            }
            if(prior!=w){Stop(prior);Stop(w);w.Helper=m;w.Began=Time.time;w.Token=VcsLink.Assignment(s);}
            w.LastPulse=Time.time;ok=true;return "Aiding";
        }
        static bool Validate(Wound w,Member m)
        {
            if(!Reach(m,w.Patient,TacticalRules.AidRange))return false;
            var s=m.Owner;
            if(w.AI)return !VcsLink.Active(s,m.RuntimeIndex)&&!s.HasDestination&&!s.Combat.UnderFire&&
                MemberNavigation.Speed(s,m.RuntimeIndex)<.25f;
            if(!VcsLink.Active(s,m.RuntimeIndex)||VcsLink.Assignment(s)!=w.Token)return false;
            var d=VcsMotor.Driver(m);
            if(d==null)return false;
            if(w.Dragger==m)return !d.Input.Sprint&&!d.Input.Fire;
            return !TacticalRules.Expired(Time.time,w.LastPulse)&&
                TacticalRules.MayTreat((m.Part.transform.position-w.Position.ToLocalPosition()).sqrMagnitude,
                    true,d.Velocity.sqrMagnitude>.12f,d.Input.Fire);
        }
        static void Move(Wound w)
        {
            var patient=w.Patient;var s=patient.Owner;
            if(w.Dragger!=null)
            {
                var m=w.Dragger;
                if(!Validate(w,m)){Stop(w);return;}
                var at=w.Position.ToLocalPosition();
                var to=m.Part.transform.position;
                var direction=ParaFlight.Horizontal(to-at);
                float gap=direction.magnitude;
                if(gap>1.2f)
                {
                    var requested=at+direction.normalized*Mathf.Min(Time.deltaTime*2.6f,gap-1.18f);
                    if(!WalkSurface.Step(at,requested,s.Vehicle,null,.04f,out var floor))
                    {if(gap>1.8f)Stop(w);return;}
                    w.Position=floor.ToGlobalPosition();
                    patient.Part.transform.rotation=Quaternion.LookRotation(direction.normalized);
                }
            }
            var foot=w.Position.ToLocalPosition();
            patient.Part.transform.position=foot;
            if(s.MemberMotion!=null&&s.MemberMotion[patient.RuntimeIndex]!=null)
            {
                var state=s.MemberMotion[patient.RuntimeIndex];
                state.Speed=0;state.World=foot;state.GlobalWorld=state.PreviousGlobalWorld=w.Position;
            }
        }
        static void Assist(Wound w)
        {
            var s=w.Patient.Owner;
            if(w.Helper!=null)
            {
                if(!Validate(w,w.Helper)){Stop(w);return;}
                if(w.Progress>=1)
                {
                    w.Patient.Part.hitPoints=42f;
                    if(s==VcsLink.Local)Vcs.Notify("Squadmate revived");
                    finished.Add(w.Patient);
                }
                return;
            }
            if(w.Dragger!=null||Time.time<w.NextProbe)return;
            w.NextProbe=Time.time+2.25f;
            if(s.Combat.UnderFire||s.HasDestination||VcsLink.Assignment(s)!=0)return;
            foreach(var m in s.Members)
            {
                if(m==w.Patient||Down(m)||!Alive(m)||FieldOperators.Detached(m)||Emplacements.CrewServed(s,m)||
                   Treating(m)||VcsLink.Active(s,m.RuntimeIndex)||MemberNavigation.Speed(s,m.RuntimeIndex)>.20f||
                   !Reach(m,w.Patient,TacticalRules.AidRange))continue;
                w.Helper=m;w.AI=true;w.Began=Time.time;dirty.Add(s);break;
            }
        }
        static void Finish(Member m,bool server)
        {
            if(!wounds.Remove(m))return;
            var s=m.Owner;
            if(s==VcsLink.Local&&Alive(m)&&m.Part.hitPoints>TacticalRules.DownHealth)
                VcsSoundPack.Play("Revive",Recording.Unclip,.5f);
            if(!s||!s.Vehicle||s.Vehicle.disabled||s.Members==null)return;
            if(server)
            {
                dirty.Add(s);SquadNet.Dirty=true;
                if(Alive(m)&&s.Mode==SquadMode.Ground)
                {
                    if(s.MemberMotion!=null)
                    {
                        var foot=m.Part.transform.position;
                        MemberNavigation.Reseed(s,m.RuntimeIndex,foot);
                        var state=s.MemberMotion[m.RuntimeIndex];
                        if(state!=null)
                        {
                            state.HasCoverGoal=false;
                            state.CatchingUp=ParaFlight.Horizontal(foot-s.transform.position).sqrMagnitude>36f;
                        }
                    }
                    IdleMaintenance.Wake(s);CombatIdleBudget.WakeNow(s);
                }
                s.RefreshCasualties();
            }
            CombatProne.Apply(s,s.Combat.ProneMask);
        }
        internal static void Stabilize(Squad s)
        {
            foreach(var m in s.Members)
            {
                if(!Down(m)||!Alive(m))continue;
                m.Part.hitPoints=24;
                Finish(m,true);
            }
        }
        [HarmonyPostfix,HarmonyPatch(typeof(SupplyCare),nameof(SupplyCare.Eligible))]
        static void CareSlot(Member __0,ref bool __result)
        {
            if(__result&&VcsMedicalEvac.Absence(__0)!="KIA")__result=false;
        }
        [HarmonyPostfix,HarmonyPatch(typeof(SupplyCare),nameof(SupplyCare.Treated))]
        static void CareComplete(Member __0)
        {
            spent.Remove(__0);
            if(Down(__0))Finish(__0,true);
        }
        internal static void Recovered(Squad s,uint manifest)
        {
            if(!s||!s.Server||s.Vehicle.disabled)return;
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];
                if((manifest&(1u<<i))==0||!Alive(m))continue;
                m.Part.hitPoints=100;spent.Remove(m);
                if(Down(m))Finish(m,true);
            }
            SquadNet.Dirty=true;
        }
        internal static void Tick(bool server)
        {
            TrackLocal();
            if(wounds.Count==0&&dirty.Count==0)return;
            finished.Clear();
            foreach(var kv in wounds)
            {
                var w=kv.Value;var m=w.Patient;var s=m.Owner;
                if(!Alive(m)||s.Mode!=SquadMode.Ground||s.Passage!=null||s.ShelterSlots!=null||
                   w.Remote&&Time.time>w.RemoteUntil||w.Remote==server)
                {finished.Add(m);continue;}
                if(w.Remote)continue;
                float now=Time.time;
                float grace=TacticalRules.EvacGrace(VcsMedicalEvac.Waiting(s),now-w.LastClock,w.Protected);
                w.LastClock=now;w.Protected+=grace;w.Expires+=grace;
                if(now>=w.Expires)
                {
                    m.Part.hitPoints=0;
                    if(w.DownedBy&&w.DownedBy.HQ&&w.DownedBy.HQ!=s.Vehicle.NetworkHQ)
                        VcsFeedback.Emit(w.DownedBy,VcsFeedback.Kill);
                    finished.Add(m);continue;
                }
                if(!m.CombatProne&&VcsMotor.Driver(m)==null)CombatProne.Apply(s,s.Combat.ProneMask);
                Move(w);Assist(w);
            }
            foreach(var m in finished)Finish(m,server);
            if(!server)return;
            if(Time.time>=nextSync)
            {
                nextSync=Time.time+.55f;
                foreach(var w in wounds.Values)if(w.Patient.Owner)dirty.Add(w.Patient.Owner);
            }
            if(dirty.Count==0)return;
            if(SquadNet.HasRemotePeers)foreach(var s in dirty)Send(s);
            dirty.Clear();
        }
        static void Send(Squad s)
        {
            if(!s||!s.Vehicle||!s.Vehicle.NetworkHQ)return;
            int count=Count(s);
            var data=new byte[9+5*count];
            VcsMedicalEvac.Put(data,0,s.Vehicle.persistentID.Id);
            VcsMedicalEvac.Put(data,4,s.Vehicle.NetId);
            data[8]=(byte)count;
            int at=9;
            for(int i=0;i<s.Members.Length;i++)
            {
                if(!wounds.TryGetValue(s.Members[i],out var patient))continue;
                data[at++]=(byte)i;data[at++]=(byte)Mathf.Clamp(patient.Seconds,0,255);
                data[at++]=(byte)(patient.Dragger==null?0:1+patient.Dragger.RuntimeIndex);
                data[at++]=(byte)(patient.Helper==null?0:1+patient.Helper.RuntimeIndex);
                data[at++]=(byte)Mathf.RoundToInt(patient.Progress*255);
            }
            SquadNet.BroadcastFaction(s.Vehicle.NetworkHQ,VcsTactical.MedicalReport,data);
        }
        internal static void Receive(byte[] data)
        {
            if(data==null||data.Length<9||data.Length!=9+data[8]*5||!VcsTactical.Team(data,out var s)||
               data[8]>s.Members.Length)return;
            int mask=0;
            for(int at=9;at<data.Length;at+=5)
            {
                if(data[at]>=s.Members.Length||data[at+2]>s.Members.Length||data[at+3]>s.Members.Length||
                   (mask&(1<<data[at]))!=0)return;
                mask|=1<<data[at];
            }
            for(int i=0;i<s.Members.Length;i++)if((mask&(1<<i))==0)Finish(s.Members[i],false);
            for(int at=9;at<data.Length;at+=5)
            {
                var m=s.Members[data[at]];
                if(!wounds.TryGetValue(m,out var w))wounds.Add(m,w=new Wound{Patient=m,Remote=true});
                w.RemoteUntil=Time.time+3f;w.Expires=Time.time+data[at+1];
                w.Dragger=data[at+2]==0?null:s.Members[data[at+2]-1];
                w.Helper=data[at+3]==0?null:s.Members[data[at+3]-1];
                w.RemoteProgress=data[at+4]/255f;
            }
            if(s.Mode==SquadMode.Ground)CombatProne.Apply(s,s.Combat.ProneMask);
        }
        internal static void Clear()
        {
            wounds.Clear();dirty.Clear();finished.Clear();spent=new();nextSync=lastLocalUntil=0;lastLocal=null;
        }
    }
}
