using System.IO;using System;using System.Runtime.CompilerServices;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class FieldOperators
    {
        internal sealed class Assignment
        {
            internal Squad Squad;internal Member Member;internal int Index, Slot;internal bool Ready;internal FieldWeapon Field;internal bool Returning;internal GlobalPosition World;internal float Speed,Phase,Retry,WorkingPose,NextMirror;
            internal float Yaw, HatchUntil;
            internal bool InsideHatch;internal LocalPaths.Query Path;internal int PathIndex;
            internal GlobalPosition[] Access;
            internal int AccessIndex;
            internal Collider[] FieldContacts, SoldierContacts;
        }
        private static readonly Dictionary<Member,Assignment> assigned=new Dictionary<Member,Assignment>();
        internal static void Write(BinaryWriter writer)
        {
            int maximum=(24000-(int)writer.BaseStream.Position-sizeof(ushort))/25;
            var records=assigned.Values.Take(maximum).ToArray();
            writer.Write((ushort)records.Length);
            foreach(var a in records)
            {
                writer.Write(a.Squad.Vehicle.persistentID.Id);
                writer.Write((byte)a.Index);
                writer.Write((byte)a.Slot);
                writer.Write(a.Field==null?0u:a.Field.Vehicle.persistentID.Id);
                writer.Write((byte)((a.Returning?1:0)|(a.Ready?2:0)|(a.Speed>.1f?4:0)|(a.InsideHatch?8:0)));
                writer.Write(a.World.x);
                writer.Write(a.World.y);
                writer.Write(a.World.z);
                writer.Write((ushort)Mathf.RoundToInt(Mathf.Repeat(a.Yaw,360)*182f));
            }
        }

        internal static void Read(BinaryReader reader)
        {
            int count=reader.ReadUInt16();
            if(count>1024||reader.BaseStream.Length-reader.BaseStream.Position!=count*25)return;
            var squads=Squad.Live.Where(s=>s!=null&&!s.Server).ToDictionary(s=>s.Vehicle.persistentID.Id);
            var fields=FieldEmplacements.Live.Where(f=>f!=null).ToDictionary(f=>f.Vehicle.persistentID.Id);
            var seen=new HashSet<Member>();
            for(int i=0;i<count;i++)
            {
                uint parent=reader.ReadUInt32();
                int index=reader.ReadByte(), slot=reader.ReadByte();
                uint gun=reader.ReadUInt32();
                byte flags=reader.ReadByte();
                var position=new GlobalPosition(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                float yaw=reader.ReadUInt16()/182f;
                if(!Finite(position.x)||!Finite(position.y)||!Finite(position.z)||flags>15)continue;
                if(!squads.TryGetValue(parent,out var squad)||index>=squad.Members.Length)continue;
                bool back=(flags&1)!=0;
                fields.TryGetValue(gun,out var field);
                if(!back&&(field==null||slot>=field.RequiredCrew))continue;
                var member=squad.Members[index];
                seen.Add(member);
                if(!Detached(member))
                {
                    Bind(field,squad,index,slot,position);
                    member.Part.transform.position=position.ToLocalPosition();
                }
                var a=For(member);
                a.World=position;
                a.Field=field;
                a.Slot=slot;
                a.Returning=back;
                a.Ready=(flags&2)!=0;
                a.Speed=(flags&4)!=0?2f:0;
                a.Yaw=yaw;
                a.InsideHatch=(flags&8)!=0;
                Dismount.Visibility(member,!a.InsideHatch);
            }
            foreach(var pending in assigned.Values.Where(a=>!a.Squad.Server&&!seen.Contains(a.Member)).ToArray())Finish(pending);
        }

        private static bool Finite(float f)=>!float.IsNaN(f)&&!float.IsInfinity(f)&&Mathf.Abs(f)<1000000;
        internal static void Present(Member member)
        {
            var assignment=For(member);
            if(assignment==null||assignment.Squad.Server)return;
            var view=member.Part.transform;
            var destination=assignment.World.ToLocalPosition();
            float dt=Time.deltaTime;
            var start=view.position;
            view.position=Vector3.MoveTowards(start,destination,Mathf.Max(3f,Plugin.MoveSpeed.Value)*dt);
            view.rotation=Quaternion.RotateTowards(view.rotation,Quaternion.Euler(0,assignment.Yaw,0),150f*dt);
            UpdateGait(assignment,start,view.position,dt);
        }
        internal static bool Detached(Member m)=>m!=null&&assigned.ContainsKey(m);
        internal static int Count(Squad s)=>s.Members.Count(Detached);
        internal static Assignment For(Member m){Assignment a;return m!=null&&assigned.TryGetValue(m,out a)?a:null;}
        internal static FieldWeapon Gun(Squad s)=>assigned.Values.FirstOrDefault(a=>a.Squad==s&&!a.Returning)?.Field;
        internal static IEnumerable<int> Candidates(Squad s)
        {
            return Enumerable.Range(0,s.Members.Length).Where(i=>!Detached(s.Members[i])&&!s.Members[i].Model.Dead&&s.Members[i].Part.hitPoints>0).OrderBy(i=>(s.Members[i].Role==Role.Rifle?0:s.Members[i].Role==Role.LightMachineGun?20:s.Members[i].Role==Role.MachineGun?30:100)+(i==0?500:0)).ThenByDescending(i=>i);
        }
        internal static int Choose(Squad squad)=>Candidates(squad).DefaultIfEmpty(-1).First();
        internal static IEnumerable<Assignment> Operators(FieldWeapon field)
        {
            return assigned.Values.Where(a=>a.Field==field&&!a.Returning);
        }
        internal static void Bind(FieldWeapon field,Squad squad,int index,int slot,GlobalPosition? world=null,GlobalPosition[] access=null)
        {
            var m=squad.Members[index];if(Detached(m))return;
            var a=new Assignment{Field=field,Squad=squad,Member=m,Index=index,Slot=slot,Access=access,World=world??m.Part.transform.position.ToGlobalPosition(),Yaw=m.Part.transform.eulerAngles.y};assigned[m]=a;
            m.Part.transform.SetParent(null,true);m.Model.Tripod.SetActive(false);m.Weapon.enabled=false;m.Turret.SetStowed(true);m.SecondaryTurret?.SetStowed(true);CombatSafety.ReleaseTrigger(m.Weapon);CombatSafety.ReleaseTrigger(m.Secondary);m.Hitbox.enabled=true;Dismount.Visibility(m,true);
            IgnoreMountedContact(a);
        }

        private static void IgnoreMountedContact(Assignment a)
        {
            if(a.Field==null||a.Field.Vehicle is Building)return;
            a.FieldContacts=a.Field.GetComponentsInChildren<Collider>(true);
            a.SoldierContacts=a.Member.Part.GetComponentsInChildren<Collider>(true);
            SetMountedContact(a,false);
        }

        private static void SetMountedContact(Assignment a,bool contact)
        {
            if(a.FieldContacts==null||a.SoldierContacts==null)return;
            foreach(var soldier in a.SoldierContacts)
                foreach(var carriage in a.FieldContacts)
                    if(soldier!=null&&carriage!=null&&soldier.enabled&&carriage.enabled&&
                        soldier.gameObject.activeInHierarchy&&carriage.gameObject.activeInHierarchy)
                        Physics.IgnoreCollision(soldier,carriage,!contact);
        }
        internal static void ReturningTick(){foreach(var a in assigned.Values.Where(x=>x.Returning).ToArray()){if(a.Squad!=null&&a.Squad.Server&&!Recall(a))Move(a,Time.deltaTime);}}
        internal static void RecallForDeployment(Squad s){foreach(var a in assigned.Values.Where(x=>x.Squad==s).ToArray()){Release(a);if(Detached(a.Member))Finish(a);}}
        internal static int Leave(FieldWeapon field,Squad squad=null,NuclearOption.Networking.Player commander=null)
        {
            int released=0;
            foreach(var a in Operators(field).ToArray())
            {
                if(squad!=null&&a.Squad!=squad)continue;
                if(commander!=null&&!SquadOwnership.CanCommand(a.Squad,commander))continue;
                Release(a);
                released++;
            }
            return released;
        }
        private static void Release(Assignment a)
        {
            a.Returning=true;
            a.Ready=false;
            if(a.Path!=null)a.Path.Cancelled=true;
            a.Path=null;
            Recall(a);
            SquadNet.Dirty=true;
        }
        private static bool Recall(Assignment a)
        {
            var s=a.Squad;var m=a.Member;
            if(s==null||s.Vehicle==null||s.Vehicle.disabled||m.Part==null){assigned.Remove(m);if(m.Part!=null)UnityEngine.Object.Destroy(m.Part.gameObject);return true;}
            if(m.Model.Dead||m.Part.hitPoints<=0)
            {
                SetMountedContact(a,true);
                m.Part.transform.SetParent(s.transform,true);
                assigned.Remove(m);
                return true;
            }
            if(s.Mode==SquadMode.Carried)
            {
                Unit u;if(!new PersistentID{Id=s.CarrierId}.TryGetUnit(out u)||!(u is Aircraft)||u.disabled)return false;
                var carrier=(Aircraft)u;int rank=0;for(int i=0;i<a.Index;i++)if(!s.Members[i].Model.Dead&&s.Members[i].Part.hitPoints>0)rank++;
                int slot=Motorbikes.Slot(s.Spec,s.SeatOffset,s.AliveCount-1-rank);
                if(slot<0||slot>=CargoBayOccupancy.MaxInfantry(carrier,CargoBayOccupancy.ForLoadout(carrier)))return false;
                Finish(a);Cabin.Pose(s,carrier);CabinPhysics.Enter(s);Transport.UpdateMasses();return true;
            }
            var delta=s.transform.position-a.World.ToLocalPosition();delta.y=0;
            if(delta.magnitude>20||s.Mode!=SquadMode.Ground||a.Access==null&&(MemberNavigation.FormationTarget(s,a.Index,1)-a.World.ToLocalPosition()).sqrMagnitude<.2f){Finish(a);return true;}
            return false;
        }
        private static void Finish(Assignment a)
        {
            var s=a.Squad;var m=a.Member;assigned.Remove(m);m.Part.transform.SetParent(s.transform,true);
            if(s.Mode==SquadMode.Ground){var p=MemberNavigation.FormationTarget(s,a.Index,1);Vector3 ground;if(WalkSurface.Ground(p,s.Vehicle,null,.04f,out ground))p=ground;m.Part.transform.position=p;m.Hitbox.enabled=true;m.Weapon.enabled=true;m.Turret.SetStowed(false);if(m.Secondary!=null){m.Secondary.enabled=true;m.SecondaryTurret?.SetStowed(false);}MemberNavigation.Reseed(s,a.Index,p);}
            SetMountedContact(a,true);
            RestoreVisual(m);SquadNet.Dirty=true;
        }
        internal static void Cleanup(Squad s)
        {foreach(var a in assigned.Values.Where(a=>a.Squad==s).ToArray()){assigned.Remove(a.Member);SquadNet.Dirty=true;if(a.Member.Part!=null)UnityEngine.Object.Destroy(a.Member.Part.gameObject);}}
        internal static void Tick(FieldWeapon field,float dt)
        {
            foreach(var a in Operators(field).ToArray())
            {
                if(a.Squad==null||a.Squad.Vehicle==null||a.Squad.Vehicle.disabled||a.Squad.Vehicle.HQ.Value!=field.Vehicle.HQ.Value||
                   a.Member.Part==null||a.Member.Model.Dead||a.Member.Part.hitPoints<=0)
                {
                    Release(a);
                    continue;
                }
                if(!a.Squad.Server)continue;
                bool ready=Move(a,dt);
                if(a.Ready!=ready){a.Ready=ready;SquadNet.Dirty=true;}
            }
        }
        private static bool Move(Assignment a,float dt)
        {
            var field=a.Field;
            Vector3 start=a.World.ToLocalPosition();
            var goal=a.Returning?MemberNavigation.FormationTarget(a.Squad,a.Index,1):field.Slot(a.Slot);
            bool routed=a.Access!=null;
            if(routed && (field==null||field.Vehicle.disabled))
            {
                a.Access=null;
                routed=false;
            }
            if(routed && a.Returning && a.AccessIndex==0)a.Access=null;
            if(a.Access!=null && ((a.Returning&&a.AccessIndex>=2)||(!a.Returning&&a.AccessIndex==2)))
            {
                if(a.HatchUntil==0)
                {
                    a.HatchUntil=Time.time+.57f;
                    a.InsideHatch=true;
                    a.Ready=false;
                    SquadNet.Dirty=true;
                }
                if(Time.time<a.HatchUntil)
                {
                    a.Speed=0;
                    Dismount.Visibility(a.Member,false);
                    return false;
                }
                a.HatchUntil=0;
                a.InsideHatch=false;
                a.AccessIndex=a.Returning?1:a.Access.Length;
                int resume=a.Returning?1:a.Access.Length-1;
                a.World=a.Access[resume];
                start=a.World.ToLocalPosition();
                SquadNet.Dirty=true;
            }
            if(a.Access!=null)
            {
                int index=a.Returning?a.AccessIndex-1:Mathf.Min(a.AccessIndex,a.Access.Length-1);
                goal=a.Access[index].ToLocalPosition();
            }
            var delta=goal-start;
            delta.y=0;
            bool crouching=a.Access!=null&&(a.AccessIndex>0||a.Returning);
            float pace=crouching?Mathf.Min(1.65f,Plugin.MoveSpeed.Value):Plugin.MoveSpeed.Value;
            a.Speed=0;
            if(delta.magnitude>.13f)
            {
                var next=start+delta.normalized*Mathf.Min(delta.magnitude,pace*dt);
                if(crouching)
                {
                    next.y=Mathf.MoveTowards(start.y,goal.y,pace*dt);
                    if(WalkSurface.Free(next,a.Squad.Vehicle,field.Vehicle))Advance(a,start,next,dt);
                }
                else
                {
                    var ignored=a.Access==null?field?.Vehicle:null;
                    if(a.Path!=null)FollowApproach(a,start,goal,ignored,pace,dt);
                    else if(WalkSurface.Step(start,next,a.Squad.Vehicle,ignored,.04f,out var support)
                        &&WalkSurface.Free(support,a.Squad.Vehicle,ignored))
                    {
                        Advance(a,start,support,dt);
                    }
                    else FollowApproach(a,start,goal,ignored,pace,dt);
                }
            }
            else if(a.Access!=null)
            {
                if(a.Returning)a.AccessIndex--;
                else if(a.AccessIndex<a.Access.Length)a.AccessIndex++;
            }

            a.Member.Part.transform.position=a.World.ToLocalPosition();
            var facing=a.Speed>.1f?a.World.ToLocalPosition()-start:
                a.Returning||field==null?a.Squad.transform.forward:
                field.CannonCrew!=null?field.CannonCrew.Facing(a.Slot):field.Turret.transform.forward;
            facing.y=0;
            if(facing.sqrMagnitude>.01f)
                a.Member.Part.transform.rotation=Quaternion.RotateTowards(a.Member.Part.transform.rotation,
                    Quaternion.LookRotation(facing),145*dt);
            bool hitboxReturned=!a.Member.Hitbox.enabled;
            a.Member.Hitbox.enabled=true;
            if(hitboxReturned)SetMountedContact(a,false);
            a.Member.Weapon.enabled=false;
            a.Member.Turret.SetStowed(true);
            Dismount.Visibility(a.Member,true);
            a.Yaw=a.Member.Part.transform.eulerAngles.y;
            if(a.Speed>.1f&&Time.time>=a.NextMirror)
            {
                a.NextMirror=Time.time+.2f;
                SquadNet.Dirty=true;
            }
            float seatingTolerance=!a.Returning&&a.Ready&&field.CannonCrew!=null?.45f:.25f;
            return !a.Returning&&delta.magnitude<seatingTolerance&&(a.Access==null||a.AccessIndex>=a.Access.Length);
        }

        private static void FollowApproach(Assignment a,Vector3 start,Vector3 goal,Unit ignored,float pace,float dt)
        {
            if(Time.time<a.Retry)return;
            if(a.Path==null)
            {
                a.Path=LocalPaths.Request(a.Squad.Vehicle,start,goal,32,.04f,ignored,null);
                a.PathIndex=0;
            }
            if(!a.Path.Done)return;
            if(a.PathIndex>=a.Path.Points.Count)
            {
                a.Path=null;
                a.Retry=Time.time+.8f;
                return;
            }
            var delta=a.Path.Points[a.PathIndex].ToLocalPosition()-start;
            delta.y=0;
            if(delta.magnitude<.25f){a.PathIndex++;return;}
            var next=start+delta.normalized*Mathf.Min(delta.magnitude,pace*dt);
            if(WalkSurface.Step(start,next,a.Squad.Vehicle,ignored,.04f,out var support)&&
                WalkSurface.Free(support,a.Squad.Vehicle,ignored))
                Advance(a,start,support,dt);
            else
            {
                a.Path=null;
                a.Retry=Time.time+.8f;
            }
        }

        private static void Advance(Assignment a,Vector3 start,Vector3 next,float dt)
        {
            a.World=next.ToGlobalPosition();
            UpdateGait(a,start,next,dt);
        }
        private static void UpdateGait(Assignment a,Vector3 start,Vector3 next,float dt)
        {
            var travel=next-start;
            travel.y=0f;
            a.Speed=travel.magnitude/Mathf.Max(.001f,dt);
            a.Phase=Mathf.Repeat(a.Phase+StepSupport.Advance(a.Speed>2.6f?"Run":"Walk",travel.magnitude,dt),1f);
        }
        internal static void RestoreVisual(Member m)
        {var v=m.Part.transform.Find("Blueprinter soldier visual");if(v!=null){
            var clip=v.GetComponentInChildren<Animation>(true);
            if(clip!=null)clip.cullingType=AnimationCullingType.BasedOnRenderers;
            v.localPosition=Vector3.zero;v.localRotation=Quaternion.identity;
            var weapon=v.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Weapon");if(weapon!=null)weapon.gameObject.SetActive(true);}if(m.Model.Gun!=null)m.Model.Gun.gameObject.SetActive(true);}
        private sealed class Arms
        {
            internal readonly Transform[] Arm=new Transform[2],Forearm=new Transform[2],Hand=new Transform[2];
            internal readonly Transform Spine;
            internal readonly Transform[] UpperLeg=new Transform[2],Shin=new Transform[2],Ankle=new Transform[2];
            internal readonly GloveFit Gloves;
            internal float LastStep;
            internal bool Arrived;
            internal Arms(GameObject visual)
            {
                var bones=visual.GetComponentsInChildren<Transform>(true);
                Spine=Array.Find(bones,t=>t.name=="Spine");
                Gloves=visual.GetComponent<GloveFit>();
                for(int i=0;i<2;i++)
                {
                    string side=i==0?"L":"R";
                    Arm[i]=Array.Find(bones,t=>t.name=="Arm_"+side);
                    Forearm[i]=Array.Find(bones,t=>t.name=="Forearm_"+side);
                    Hand[i]=Array.Find(bones,t=>t.name=="Palm_"+side);
                    UpperLeg[i]=Array.Find(bones,t=>t.name=="Thigh_"+side);
                    Shin[i]=Array.Find(bones,t=>t.name=="Shin_"+side);
                    Ankle[i]=Array.Find(bones,t=>t.name=="Foot_"+side);
                }
            }
        }
        private static readonly ConditionalWeakTable<GameObject,Arms> arms=new ConditionalWeakTable<GameObject,Arms>();

        internal static bool Pose(Member m,GameObject visual,Animation animation,out bool atControls)
        {
            atControls=false;
            var a=For(m);
            if(a==null)return false;
            if(m.Model.Gun!=null)m.Model.Gun.gameObject.SetActive(false);
            bool operating=a.Ready&&!a.Returning&&a.Field!=null&&!a.Field.Repositioning;
            a.WorkingPose=Mathf.MoveTowards(a.WorkingPose,operating?1:0,Time.deltaTime*3.2f);
            atControls=operating||a.WorkingPose>.10f;
            var cannon=!a.Returning && a.Field!=null ? a.Field.CannonCrew : null;
            var view=a.Field!=null&&!a.Returning?a.Field.StationView:null;
            var seat=view!=null?view.Station(a.Slot):null;
            float loading=operating&&a.Slot!=0?(view!=null?view.Reach:cannon!=null?cannon.LoadingReach:0f):0f;
            string posture=operating?(a.Field.Kind==3?"Idle":"Crouch"):
                a.Access!=null&&a.AccessIndex==1?"Crouch":a.Speed>.1f?"Walk":"Idle";
            if((cannon!=null||seat!=null&&a.Field.Kind<3)&&operating)
                posture=a.Slot==0?"CrewAim":"CrewLoad";
            var bones=arms.GetValue(visual,key=>new Arms(key));
            bool seated=seat!=null&&a.WorkingPose>.001f;
            var body=visual.transform;
            // Keep the member and hitbox on their simulation path. The short
            // visual approach blends out before the operator rejoins a squad.
            body.localPosition=seated?Vector3.ClampMagnitude(m.Part.transform.InverseTransformPoint(seat.position),.5f)*a.WorkingPose:
                Vector3.MoveTowards(body.localPosition,Vector3.zero,Time.deltaTime*2.7f);
            var heading=seated?seat.rotation:m.Part.transform.rotation;
            body.rotation=Quaternion.RotateTowards(body.rotation,heading,(seated?290f:190f)*Time.deltaTime);
            if(!operating&&a.Speed>.08f&&Mathf.FloorToInt(a.Phase*2)!=Mathf.FloorToInt(bones.LastStep*2))
                InfantryFootsteps.Plant(body.position,FieldAudio.Listener,false,a.Speed>2.6f,false);
            bones.LastStep=a.Phase;
            if(operating!=bones.Arrived)
            {
                bones.Arrived=operating;
                FieldAudio.Play(Recording.Pack,body.position,FieldAudio.Bus.Hardware,.26f,23,.95f,.16f);
            }
            if(animation!=null && animation[posture]!=null)
            {
                if(posture=="Walk"&&a.Speed>2.6f&&animation["Run"]!=null)posture="Run";
                // A renderer entering the camera view can re-sample the authored
                // clip after hand IK. Detached operators need the same pose on
                // their first visible frame. Return to normal culling on release.
                animation.cullingType=AnimationCullingType.AlwaysAnimate;
                if(!animation.IsPlaying(posture))
                {
                    if(operating&&posture!="Walk")animation.CrossFade(posture,.14f);
                    else animation.Play(posture);
                }
                var clip=animation[posture];
                clip.speed=0;
                clip.normalizedTime=posture=="Walk"||posture=="Run"?a.Phase:posture=="Crouch"?.65f*a.WorkingPose:
                    Mathf.Repeat(Time.time*.43f+.37f*a.Slot,1f);
                animation.Sample();
            }
            if(a.WorkingPose>.01f&&a.Field!=null)
            {
                if(bones.Spine!=null)
                {
                    float brace=view!=null?view.Kick:0;
                    float lean=(seat!=null&&a.Field.Kind==3?12f:2f)+loading*11f-4.5f*brace;
                    bones.Spine.rotation=Quaternion.AngleAxis(lean*a.WorkingPose,body.right)*bones.Spine.rotation;
                }
                bones.Gloves?.Handles(heading);
                for(int i=0;i<2;i++)
                {
                    if(bones.Hand[i]==null)continue;
                    if(seat!=null&&a.Field.Kind<3&&bones.Ankle[i]!=null)
                    {
                        var target=seat.TransformPoint(new Vector3(i==0?-.139f:.139f,.224f,.28f));
                        var rot=bones.Ankle[i].rotation;
                        RopeGripPose.Solve(bones.UpperLeg[i],bones.Shin[i],bones.Ankle[i],
                            Vector3.Lerp(bones.Ankle[i].position,target,a.WorkingPose),seat.forward);
                        bones.Ankle[i].rotation=rot;
                    }
                    var control=seat!=null?view.Handle(a.Slot,i):cannon!=null?cannon.Control(a.Slot,i,loading):a.Field.Controls(a.Slot,i);
                    var grip=Vector3.Lerp(bones.Hand[i].position,control,a.WorkingPose);
                    RopeGripPose.Solve(bones.Arm[i],bones.Forearm[i],bones.Hand[i],grip,
                        visual.transform.right*(i==0?-1:1)*.71f-Vector3.up*.97f);
                }
            }
            return true;
        }
    }
}
