using System.Collections.Generic;
using System.Runtime.CompilerServices;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsGrenades
    {
        sealed class Plan { internal float Next,Screen; }
        static ConditionalWeakTable<Squad,Plan> plans=new();
        static readonly Queue<Squad> pending=new();
        static readonly System.Reflection.FieldInfo withdrawal=HarmonyLib.AccessTools.Field(typeof(InfantryCombat),"moraleWalk");
        static float nextPass;
        static int previews;
        struct Target { internal Vector3 Point; internal bool Covered; internal int Score; }
        static readonly List<Target> targets=new();
        static Vector3 Predict(Squad enemy,Member victim,Vector3 position)
        {
            var motion=enemy.MemberMotion;
            int index=victim.RuntimeIndex;
            if(motion==null||index<0||index>=motion.Length||motion[index]==null)return position;
            var step=motion[index];
            var travel=step.GlobalWorld-step.PreviousGlobalWorld;
            travel.y=0;
            float lead=VcsGrenadeRules.Lead(step.Speed,Time.time-step.LastMoved);
            if(lead<=0||travel.sqrMagnitude<.000001f)return position;
            var heading=travel.normalized;
            if(enemy.HasDestination)
            {
                float remaining=Vector3.Dot(enemy.Destination.ToLocalPosition()-position,heading);
                if(remaining>0)lead=Mathf.Min(lead,remaining);
            }
            var eye=position+Vector3.up;
            if(Physics.Raycast(eye,heading,out var wall,lead,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))
                lead=Mathf.Max(0,wall.distance-.5f);
            var next=position+heading*lead;
            return Physics.Raycast(next+Vector3.up*4,Vector3.down,out var ground,9,
                ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)?ground.point:position;
        }
        // Filter each native snapshot once per side instead of asking every
        // waiting fireteam for the component and transform of every report.
        // Never cache the position, allegiance or visibility of a candidate.
        sealed class InfantryReports
        {
            internal Unit[] Source;
            internal readonly List<Squad> Teams=new();
        }
        static readonly Dictionary<FactionHQ,InfantryReports> bySide=new();
        static List<Squad> ReportedSquads(FactionHQ side)
        {
            var reports=NativeContacts.For(side);
            if(!bySide.TryGetValue(side,out var index))bySide.Add(side,index=new InfantryReports());
            if(!ReferenceEquals(reports,index.Source))
            {
                index.Teams.Clear();
                foreach(var unit in reports)
                    if(unit is GroundVehicle vehicle&&vehicle&&vehicle.TryGetComponent<Squad>(out var team))
                        index.Teams.Add(team);
                index.Source=reports;
            }
            return index.Teams;
        }
        static void ClearAI(){pending.Clear();targets.Clear();bySide.Clear();plans=new();nextPass=0;}
        static void Think()
        {
            if(!NetworkManagerNuclearOption.IsLoaded||!NetworkManagerNuclearOption.i.Server.Active||Time.timeScale<=0)return;
            if(pending.Count==0)
            {
                if(Time.time<nextPass)return;
                nextPass=Time.time+.75f;
                foreach(var team in Squad.Live)pending.Enqueue(team);
            }
            previews=4;
            for(int n=0;n<6&&previews>0&&pending.Count>0;n++)
            {
                var s=pending.Dequeue();
                if(!s||!s.Server||!s.Initialized||!s.Vehicle||s.Vehicle.disabled||s.Mode!=SquadMode.Ground||
                   s.HoldFire||s.ShelterSlots!=null||s.Passage!=null||Motorbikes.Riding(s)||s.GroundPickupCarrier||s.F7PickupAircraft)continue;
                var side=s.Vehicle.HQ.Value as FactionHQ;
                if(!side)continue;
                var plan=plans.GetValue(s,_=>new Plan());
                if(Time.time<plan.Next)continue;
                var at=s.transform.position;
                bool retreat=s.Combat.WalkingToCover&&withdrawal?.GetValue(s.Combat) is true;
                var threat=s.Combat.Attacker;
                bool known=threat&&NativeContacts.KnownEnemy(side,threat);
                bool moving=s.WalkingSpeed>.1f&&s.HasDestination;
                var route=moving?(s.Destination.ToLocalPosition()-at).normalized:Vector3.zero;
                var toward=known?(threat.transform.position-at).normalized:-s.transform.forward;
                if(known&&moving&&s.Combat.UnderFire&&Vector3.Dot(route,toward)<-.45f)retreat=true;
                if(Time.time>=plan.Screen&&(retreat||moving&&s.Combat.UnderFire))
                {
                    if(!known&&!retreat)toward=route;
                    var eye=at+Vector3.up*1.35f;
                    bool exposed=!Physics.Raycast(eye,toward,9,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
                    if(VcsGrenadeRules.ScreenNeeded(retreat,moving,s.Combat.UnderFire,exposed))
                    {
                        var aim=at+Vector3.ProjectOnPlane(toward,Vector3.up).normalized*8+route*(retreat?0:4);
                        if(!Blocked(eye,eye+toward*16)&&Physics.Raycast(aim+Vector3.up*4,Vector3.down,out var hit,9,
                            ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)&&TryAI(s,side,hit.point,true))
                        {plan.Screen=Time.time+26;plan.Next=Time.time+5;return;}
                        continue;
                    }
                }
                if(moving||retreat)continue;
                targets.Clear();
                foreach(var enemy in ReportedSquads(side))
                {
                    if(!enemy||!enemy.Initialized||enemy.Mode!=SquadMode.Ground||
                       (enemy.transform.position-at).sqrMagnitude>55*55||
                       !NativeContacts.KnownEnemy(side,enemy.Vehicle))continue;
                    foreach(var victim in enemy.Members)
                    {
                        if(victim.Model.Dead||victim.Part.hitPoints<=0)continue;
                        var aim=victim.Part.transform.position;
                        bool covered=victim.CoverPose!=null||enemy.DugIn||enemy.Combat.CoverOffset.sqrMagnitude>.1f;
                        if(!VcsGrenadeRules.FragCandidate(Blocked(at+Vector3.up,aim+Vector3.up),Vector3.Distance(at,aim)))continue;
                        var point=Predict(enemy,victim,aim);
                        if(VcsGrenadeRules.FragCandidate(Blocked(at+Vector3.up,point+Vector3.up),Vector3.Distance(at,point)))
                            targets.Add(new Target{Point=point,Covered=covered});
                    }
                }
                if(targets.Count==0)continue;
                // Compare positions at expiry across squad boundaries before spending the preview budget.
                for(int j=0;j<targets.Count;j++)
                {
                    var candidate=targets[j];int nearby=0;
                    foreach(var other in targets)
                        if((candidate.Point-other.Point).sqrMagnitude<=36)nearby++;
                    candidate.Score=VcsGrenadeRules.Priority(nearby,candidate.Covered);
                    targets[j]=candidate;
                }
                targets.Sort((a,b)=>b.Score.CompareTo(a.Score));
                foreach(var target in targets)
                {
                    if(TryAI(s,side,target.Point,false)){plan.Next=Time.time+12;return;}
                    if(previews<=0)return;
                }
            }
        }
        static bool Safe(Squad s,FactionHQ side,Vector3 point)
        {
            if(!s||!side||!s.Vehicle||s.Vehicle.disabled||s.Vehicle.HQ.Value!=side)return false;
            foreach(var team in Squad.Live)
            {
                if(!team||!team.Initialized||!team.Vehicle||team.Vehicle.HQ.Value!=side)continue;
                foreach(var m in team.Members)
                    if(!m.Model.Dead&&m.Part.hitPoints>0&&!VcsGrenadeRules.FriendlyClear((point-m.Part.transform.position).sqrMagnitude))return false;
            }
            return CombatSafety.FriendlyImpactClear(s,point.ToGlobalPosition());
        }
        static bool TryAI(Squad s,FactionHQ side,Vector3 aim,bool screen)
        {
            foreach(var t in flying)
                if(t.Smoke==screen&&(t.Position.ToLocalPosition()-aim).sqrMagnitude<15*15)return false;
            if(screen)foreach(var c in smoke)if((c.Ground.ToLocalPosition()-aim).sqrMagnitude<12*12)return false;
            bool checkedAim=screen;
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];
                if(m.Model.Dead||m.Part.hitPoints<=0||VcsMedical.Down(m)||VcsLink.Active(s,i)||VcsMotor.Driver(m)!=null||
                   FieldOperators.Detached(m)||Emplacements.CrewServed(s,m)||Demolition.Planting(s,m))continue;
                var bag=Bag(m);
                if(Time.time<bag.Next||(screen?bag.Smoke:bag.Frag)<=0)continue;
                var from=m.Part.transform.position+Vector3.up*(m.CombatProne ? .55f : 1.45f);
                var delta=aim-from;
                if(!screen&&!VcsGrenadeRules.FragCandidate(Blocked(from,aim+Vector3.up),delta.magnitude))continue;
                float duration=screen?1.15f:2.1f;
                var velocity=delta/duration-Physics.gravity*((duration+Step)*.5f);
                if(velocity.sqrMagnitude>22*22)continue;
                if(previews<=0)return false;
                // Defer this team-wide scan until a throw is possible. Landing
                // and detonation still have their own live friendly checks.
                if(!checkedAim)
                {
                    if(!Safe(s,side,aim))return false;
                    checkedAim=true;
                }
                previews--;
                var pos=from;var v=velocity;
                // Replay the actual swept movement including deflections before spending a grenade.
                for(int step=0;step<(screen?92:165)&&v.sqrMagnitude>.00001f;step++)
                    Advance(ref pos,ref v,Step);
                if((pos-aim).sqrMagnitude>25||!screen&&!Safe(s,side,pos))continue;
                if(screen)bag.Smoke--;else bag.Frag--;
                bag.Next=Time.time+.8f;
                var shot=new Throw{Id=VcsGrenadeRules.NextReport(ref sequence),Source=s.Vehicle.persistentID,Auto=s,Side=side,Smoke=screen,
                    Local=true,Position=from.ToGlobalPosition(),Velocity=velocity};
                Spawn(shot);Broadcast(shot,false);return true;
            }
            return false;
        }
    }
}
