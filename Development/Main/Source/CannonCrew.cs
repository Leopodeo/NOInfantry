using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // The portable 120 is part of the gunner's model. Neither its staff nor
    // its supplies are a separate FieldWeapon, squad or network entity.
    [HarmonyPatch]
    internal static partial class VcsCannonCrew
    {
        sealed class Hand
        {
            internal Member Soldier;
            internal bool InPlace;
            internal GlobalPosition Station,Goal;
            internal float LastGain,Closest,Working;
            internal LocalPaths.Query Detour;
            internal WorkRig Rig;
        }

        sealed class Detail
        {
            internal Member Gunner;
            internal uint Lease;
            internal Transform Carriage;
            internal float Until,Progress,NextProbe;
            internal readonly Hand[] Hands={new(),new()};
            internal readonly float[] Retry=new float[Catalog.MaxMembers];
        }

        static readonly ConditionalWeakTable<Squad,Detail> crews=new();
        // Most battles have no player-operated field gun. Keep the common
        // infantry gait, fire and movement hooks free of table lookups then.
        static int staffed;
        const float Timeout=.84f;
        static bool Living(Member m)=>m!=null&&m.Part&&m.Part.hitPoints>0&&m.Model!=null&&!m.Model.Dead&&
            !VcsMedical.Down(m)&&!VcsMedical.Treating(m)&&!VcsMedical.Dragging(m)&&!FieldOperators.Detached(m);

        static bool Owns(Squad s,Member g)=>s&&s.Vehicle&&!s.Vehicle.disabled&&s.Mode==SquadMode.Ground&&
            s.Members!=null&&g!=null&&g.Owner==s&&(uint)g.RuntimeIndex<s.Members.Length&&s.Members[g.RuntimeIndex]==g&&
            VcsLink.Active(s,g.RuntimeIndex)&&SupportTeams.Cannon(s.Spec)&&CannonRules.IsGun(g.Weapon)&&Living(g);

        // Never take the team's MANPADS or spotter off watch. An unmounted
        // machine gunner can relieve riflemen lost from the larger team.
        static bool SupportRole(Member m)=>m!=null&&(m.Role==Role.Rifle||m.Role==Role.MachineGun);
        static bool Available(Squad s,Member m)=>SupportRole(m)&&m.Owner==s&&
            (uint)m.RuntimeIndex<s.Members.Length&&s.Members[m.RuntimeIndex]==m&&Living(m)&&m.Turret&&
            !VcsLink.Active(s,m.RuntimeIndex)&&VcsMotor.Driver(m)==null&&!m.CombatProne&&!Emplacements.CrewServed(s,m);

        // A stationary HOLD is how a player stops the gun. It may change
        // GroundOrderRevision but it must not clear an otherwise valid detail.
        static bool FreeToWork(Squad s,Member g)
        {
            if(VcsMotor.Driver(g) is not VcsMotor.Drive drive||drive.Slot!=1&&drive.Slot!=2||
               drive.Velocity.sqrMagnitude>.015f||s.HasDestination||s.HasPendingManualOrder||s.BlockedRetryAt>0||
               s.WalkingSpeed>.04f||s.GroundPickupCarrier||s.F7PickupAircraft||s.Passage!=null||s.ChargeOrder!=null||
               s.ShelterSlots!=null||s.ShelterApproachFeet!=null||s.Combat.CoverFeet!=null||
               s.Combat.CoverOffset.sqrMagnitude>.01f||s.Combat.FlankMask!=0||
               Time.time<s.SafeDropUntil||VcsFollow.Active(s)||MapRoutes.Count(s)>0)return false;
            var orders=VcsSquadTactics.Find(s);
            return orders==null||orders.Revision!=s.GroundOrderRevision||
                !orders.Active&&!orders.Suppressing&&!orders.Disperse&&orders.Posts==null&&
                orders.Posture==VcsSquadTactics.Form.Auto;
        }

        static Detail Get(Squad s)
        {
            if(staffed==0||!s||!crews.TryGetValue(s,out var t))return null;
            if(Time.time<=t.Until&&t.Lease==VcsLink.Assignment(s)&&Owns(s,t.Gunner)&&
               (!s.Server||FreeToWork(s,t.Gunner)))return t;
            Release(t.Gunner);
            return null;
        }

        static Detail Begin(Squad s,Member g,float progress)
        {
            if(!crews.TryGetValue(s,out var t)||t.Gunner!=g||t.Lease!=VcsLink.Assignment(s))
            {
                if(t!=null)Release(t.Gunner);
                t=new Detail{Gunner=g,Lease=VcsLink.Assignment(s)};
                crews.Add(s,t);staffed++;
            }
            if(!t.Carriage)t.Carriage=g.Part.transform.Find("120mm field gun");
            t.Until=Time.time+Timeout;
            t.Progress=progress>=0&&progress<=1?progress:-1;
            return t;
        }

        internal static void Set(Member gunner,bool deployed,float reloadProgress=-1f)
        {
            var s=gunner?.Owner;
            if(!s||!s.Server)return;
            if(!deployed||!Owns(s,gunner)||!FreeToWork(s,gunner)||s.MemberMotion==null)
            {Release(gunner);return;}
            var t=Begin(s,gunner,reloadProgress);
            for(int i=0;i<2;i++)
            {
                var h=t.Hands[i];
                if(h.Soldier!=null&&!Available(s,h.Soldier))
                {Dismiss(s,h);t.NextProbe=0;}
            }
            if(Time.time>=t.NextProbe)
            {
                t.NextProbe=Time.time+.22f;
                Plan(s,t);
            }
            for(int i=0;i<2;i++)
            {
                var h=t.Hands[i];
                if(h.Soldier==null)continue;
                Face(s,t,h,i);
                if(!h.InPlace)IdleMaintenance.Wake(s);
            }
        }

        static void Dismiss(Squad s,Hand h)
        {
            var m=h.Soldier;
            if(m==null)return;
            h.Soldier=null;h.InPlace=false;h.Working=0;
            h.Rig?.Restore();h.Rig=null;
            // Cancel only a detour made by the walker for this particular
            // station. A new command may already have supplied another route.
            if(s.Server&&s.MemberMotion!=null&&(uint)m.RuntimeIndex<s.MemberMotion.Length)
            {
                var a=s.MemberMotion[m.RuntimeIndex];
                if(a!=null&&a.Route!=null&&ReferenceEquals(a.Route,h.Detour))
                {a.Route.Cancelled=true;a.Route=null;a.RouteIndex=0;a.RouteRetryAt=0;}
                if(a!=null)a.NextStep=0;
                IdleMaintenance.Wake(s);
            }
            h.Detour=null;
        }

        internal static void Release(Member gunner)
        {
            var s=gunner?.Owner;
            if(!s||!crews.TryGetValue(s,out var t)||t.Gunner!=gunner)return;
            crews.Remove(s);staffed--;
            foreach(var h in t.Hands)Dismiss(s,h);
        }

        [HarmonyPrefix,HarmonyPatch(typeof(VcsMotor),nameof(VcsMotor.Stop))]
        static void Leaving(Squad __0,int __1)
        {
            if(__0&&crews.TryGetValue(__0,out var t)&&t.Gunner.RuntimeIndex==__1)Release(t.Gunner);
        }

        static Hand TaskFor(Member m,out Detail t)
        {
            t=null;
            if(staffed==0||!SupportRole(m)||!m.Owner||!crews.TryGetValue(m.Owner,out var detail))return null;
            var h=detail.Hands[0].Soldier==m?detail.Hands[0]:detail.Hands[1].Soldier==m?detail.Hands[1]:null;
            if(h==null||Get(m.Owner)==null||!Available(m.Owner,m))return null;
            t=detail;
            return h;
        }

        internal static Member Helper(Member gunner,int role)
        {
            var t=(uint)role<2?Get(gunner?.Owner):null;
            if(t==null||t.Gunner!=gunner)return null;
            var m=t.Hands[role].Soldier;
            return Available(gunner.Owner,m)?m:null;
        }

        internal static int Ready(Member gunner)
        {
            var t=Get(gunner?.Owner);
            if(t==null||t.Gunner!=gunner)return 0;
            int n=0;
            foreach(var h in t.Hands)if(h.InPlace&&Available(gunner.Owner,h.Soldier))n++;
            return n;
        }

        // The native ground replica already carries every actual footstep.
        // One byte per role adds index+1 and a high bit for on-station work
        // to the existing host gun snapshot. No client ever requests a helper.
        internal static ushort Pack(Member gunner)
        {
            var s=gunner?.Owner;
            if(!s||!s.Server||Get(s) is not Detail t||t.Gunner!=gunner)return 0;
            int bits=0;
            for(int i=0;i<2;i++)
            {
                var h=t.Hands[i];
                if(Available(s,h.Soldier))bits|=(h.Soldier.RuntimeIndex+1|(h.InPlace?128:0))<<(8*i);
            }
            return (ushort)bits;
        }

        internal static void Replica(Member gunner,ushort packed,float reloadProgress)
        {
            var s=gunner?.Owner;
            if(!s||s.Server)return;
            int a=(packed&127)-1,b=((packed>>8)&127)-1;
            if(packed==0||!Owns(s,gunner)||a==b||a>=s.Members.Length||b>=s.Members.Length||
               a<0&&(packed&128)!=0||b<0&&(packed&32768)!=0)
            {Release(gunner);return;}
            var t=Begin(s,gunner,reloadProgress);
            for(int i=0;i<2;i++)
            {
                int k=i==0?a:b;
                var m=k<0?null:s.Members[k];
                if(!Available(s,m))m=null;
                var h=t.Hands[i];
                if(m!=h.Soldier){Dismiss(s,h);h.Soldier=m;}
                h.InPlace=m!=null&&(packed&(128<<(8*i)))!=0;
            }
        }
    }
}
