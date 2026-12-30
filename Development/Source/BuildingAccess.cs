using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class UrbanShelter
    {
        // City scenery has closed shells. The only wall that can be crossed is
        // the selected, checked facade between the street and its virtual room.
        // No global collision flags, nav layers or game buildings are modified.
        internal sealed class Crossing
        {
            internal MapBuilding Building;
            internal bool Leaving,Passive,TranslateTogether;
            internal ushort Mask;
            internal UrbanWindowLine Windows;
            internal GlobalPosition Center;
            internal GlobalPosition[] From,To,NextLeg;
            internal byte[] Outdoor;
            internal float Clock,Duration;
        }

        private static bool Alive(Squad squad,int i)
        {
            var m=squad.Members[i];
            return m!=null&&m.Part!=null&&m.Part.hitPoints>0&&!m.Model.Dead&&!FieldOperators.Detached(m);
        }

        private static int Count(Squad squad,ushort mask)
        {
            int n=0;
            for(int i=0;i<squad.Members.Length;i++)if((mask&(1<<i))!=0&&Alive(squad,i))n++;
            return n;
        }

        internal static string Description(Squad s)
        {
            if(s.ExitBlocked)return "Exit blocked · checking another opening";
            if(s.Passage!=null)return (s.Passage.Leaving?"Leaving building":"Entering building")+" · "+Count(s,s.Passage.Mask);
            if(s.ShelterSlots!=null)
            {
                int n=Count(s,s.ShelterInsideMask);
                int outside=0;
                for(int i=0;i<s.Members.Length;i++)if(!Inside(s,i)&&Alive(s,i))outside++;
                return "Inside city building · "+n+" inside"+(outside>0?" · "+outside+" outside":"");
            }
            if(s.ShelterApproachFeet!=null)
            {
                int arrived=0,total=0;
                for(int i=0;i<s.Members.Length;i++)
                {
                    if(!Alive(s,i))continue;
                    total++;
                    if((s.Members[i].Part.transform.position-s.ShelterApproachFeet[i].ToLocalPosition()).sqrMagnitude<.06f)arrived++;
                }
                return "Moving to building · "+arrived+"/"+total;
            }
            return null;
        }

        private static bool StartApproach(Squad s,MapBuilding building,Vector3[] rooms,
            UrbanWindowLine line,bool manual,bool passive)
        {
            if(s.Passage!=null||s.ShelterSlots!=null||IsApproaching(s)||building==null)return false;
            var center=s.transform.position;
            SoldierCover.Claims(s);
            int n=rooms.Length;
            var feet=new GlobalPosition[n];
            var poses=new byte[n];
            ushort indoor=0,street=0;
            float longest=0;
            for(int i=0;i<n;i++)
            {
                var m=s.Members[i];
                if(!Alive(s,i)){rooms[i]=center;feet[i]=center.ToGlobalPosition();continue;}
                var start=m.Part.transform.position;
                feet[i]=start.ToGlobalPosition();
                if(!passive&&i>=3&&s.Combat.CoverFeet!=null&&s.Combat.CoverPoses?[i]>0&&
                   (s.Combat.CoverFeet[i].ToLocalPosition()-center).sqrMagnitude<22f*22f&&
                   WalkSurface.Free(s.Combat.CoverFeet[i].ToLocalPosition(),s.Vehicle,null))
                {
                    feet[i]=s.Combat.CoverFeet[i];rooms[i]=feet[i].ToLocalPosition();
                    street|=(ushort)(1<<i);poses[i]=s.Combat.CoverPoses[i];
                    longest=Mathf.Max(longest,Vector3.Distance(start,rooms[i]));
                    continue;
                }
                if(!passive&&i>=3&&SoldierCover.Eligible(s,m)&&
                    SoldierCover.Find(s,s.Combat.Attacker,start,feet,(ushort)(street|indoor),out var nearby,out byte pose)&&
                    (nearby-center).sqrMagnitude<22f*22f)
                {
                    feet[i]=nearby.ToGlobalPosition();
                    rooms[i]=nearby;
                    poses[i]=pose;street|=(ushort)(1<<i);
                    longest=Mathf.Max(longest,Vector3.Distance(start,nearby));
                    continue;
                }
                if((rooms[i]-center).sqrMagnitude>23.7f*23.7f||
                    !OutsidePoint(s,line,rooms[i],i,0f,out var floor)||SoldierCover.Reserved(floor)||
                    !StreetSpacing.ClearOfGroups(s,floor,floor,.69f)||
                    (floor-start).sqrMagnitude>24f*24f||
                    !ClearEntryLane(s,building,floor,ref rooms[i]))
                {rooms[i]=start;continue;}
                indoor|=(ushort)(1<<i);
                feet[i]=floor.ToGlobalPosition();
                longest=Mathf.Max(longest,Vector3.Distance(start,floor));
            }
            if(indoor==0)return false;
            var roomsGlobal=Array.ConvertAll(rooms,p=>p.ToGlobalPosition());
            EntranceOrder.Assign(s,feet,roomsGlobal,indoor);
            occupants[building]=s;
            approaches[s]=new Approach
            {
                Building=building,Feet=feet,Rooms=roomsGlobal,NextSort=Time.time+.58f,
                Windows=line,Indoors=indoor,OutdoorPoses=street!=0?poses:null,
                WindowCenter=line.Center.ToGlobalPosition(),ManualRoute=manual,Passive=passive,
                Expires=Time.time+Mathf.Clamp(6f+longest/Mathf.Max(1f,Motorbikes.Speed(s))*1.55f,8f,16f)
            };
            s.ShelterApproachFeet=feet;
            if(!passive)s.Combat.ApproachShelter(s);
            else MemberNavigation.RefreshCover(s);
            IdleMaintenance.Wake(s);
            SquadNet.Dirty=true;
            SquadCommandUI.InvalidateMap();
            InfantryDiagnostics.Event("city_approach",s,building.name+" inside="+Count(s,indoor)+" outside="+Count(s,street));
            return true;
        }

        // Lanes are ordered outside-in. The deepest room starts closest to the
        // entrance so walkers don't pass through one another inside the shell.
        private static bool OutsidePoint(Squad s,UrbanWindowLine line,Vector3 room,int index,float shift,out Vector3 foot)
        {
            var normal=line.Outward;
            var across=Vector3.Cross(normal,Vector3.up);
            var wall=room+normal*Vector3.Dot(line.Center-room,normal)+across*shift;
            // Sample the street at the wall height even when the room had to
            // rise to clear sloped terrain deeper inside the same structure.
            wall.y=line.Center.y-1.11f;
            int columns=Mathf.Min(3,s.Members.Length);
            int depth=(s.Members.Length-1)/columns-line.Slot(room,s.Members.Length,index)/columns;
            float distance=.89f+depth*.89f;
            var guess=wall+normal*distance;
            foot=guess;
            if(!WalkSurface.GroundNear(wall+normal*.57f,s.Vehicle,null,.04f,.78f,.75f,out var threshold)||
                !WalkSurface.Free(threshold,s.Vehicle,null)||
                !WalkSurface.Step(threshold,guess,s.Vehicle,null,.04f,out foot)||
                !WalkSurface.Free(foot,s.Vehicle,null)||Mathf.Abs(foot.y-room.y)>1.25f)return false;
            return (foot-s.transform.position).sqrMagnitude<23.85f*23.85f;
        }

        private static GlobalPosition[] CurrentFeet(Squad s)
        {
            var points=new GlobalPosition[s.Members.Length];
            for(int i=0;i<points.Length;i++)points[i]=(Alive(s,i)?s.Members[i].Part.transform.position:s.transform.position).ToGlobalPosition();
            return points;
        }

        private static bool BeginEntry(Squad s,Approach a,UrbanWindowLine line)
        {
            // Validate the actual edge again after traffic has had time to move.
            var source=CurrentFeet(s);
            // Do not start a crossing if a straggler would exceed the 24 m
            // packet envelope. Leave the formation together for normal recovery.
            for(int i=0;i<source.Length;i++)
                if((source[i].ToLocalPosition()-s.transform.position).sqrMagnitude>23.95f*23.95f)
                {a.Indoors=0;break;}
            for(int i=0;i<source.Length;i++)
            {
                var bit=(ushort)(1<<i);
                if((a.Indoors&bit)==0)continue;
                if(!OutsidePoint(s,line,a.Rooms[i].ToLocalPosition(),i,0f,out var edge)||
                   (source[i].ToLocalPosition()-edge).sqrMagnitude>.38f*.38f)
                    a.Indoors&=(ushort)~bit;
            }
            // A late or outside walker may still occupy another member's
            // approach. A shortened queue can in turn block the next person,
            // so validate the remaining line until the moving set is stable.
            ushort previous;
            do
            {
                previous=a.Indoors;
                for(int i=0;i<source.Length;i++)
                {
                    if((a.Indoors&(1<<i))==0)continue;
                    var foot=source[i].ToLocalPosition();
                    var room=a.Rooms[i].ToLocalPosition();
                    if(!LaneClear(s,a.Indoors,foot,room)||!ClearThreshold(s,a.Building,foot,room))
                        a.Indoors&=(ushort)~(1<<i);
                }
            }while(previous!=a.Indoors);
            if(a.Indoors==0)
            {
                occupants.Remove(a.Building);
                s.CombatShelterRetryAt=Time.time+3f;
                s.NextShelterSearch=Time.time+4f;
                MemberNavigation.RefreshCover(s);
                SquadNet.Dirty=true;
                return false;
            }
            Begin(s,new Crossing{Building=a.Building,Center=a.WindowCenter,From=source,
                To=a.Rooms,Mask=a.Indoors,Windows=line,Outdoor=a.OutdoorPoses,Passive=a.Passive});
            return true;
        }

        private static void Begin(Squad s,Crossing c)
        {
            s.Passage=c;
            float distance=0f;
            for(int i=0;i<c.From.Length;i++)
            {
                if((c.Mask&(1<<i))==0){c.To[i]=c.From[i];continue;}
                distance=Mathf.Max(distance,Vector3.Distance(c.From[i].ToLocalPosition(),c.To[i].ToLocalPosition()));
            }
            // Lateral translations and alternate facades move the entire block.
            // Replaying row delays on a sideways route would close gaps between
            // neighbours. Infer this from the endpoints on either peer.
            c.TranslateTogether=c.NextLeg!=null;
            if(!c.TranslateTogether&&c.Leaving)
            {
                bool started=false;
                Vector3 travel=default;
                for(int i=0;i<c.From.Length;i++)
                {
                    if((c.Mask&(1<<i))==0)continue;
                    var displacement=ParaFlight.Horizontal(c.To[i].ToLocalPosition()-c.From[i].ToLocalPosition());
                    if(!started){started=true;travel=displacement;c.TranslateTogether=true;}
                    else if((displacement-travel).sqrMagnitude>.015f*.015f){c.TranslateTogether=false;break;}
                }
            }
            c.Clock=0;
            c.Duration=Mathf.Max(.28f,distance/2.1f);
            s.ShelterApproachFeet=c.To;
            s.WalkingSpeed=s.Vehicle.speed=0;
            CombatSafety.ReleaseTriggers(s);
            if(s.MemberMotion==null)MemberNavigation.Reset(s);
            MemberNavigation.RefreshCover(s);
            IdleMaintenance.Wake(s);
            if(s.Server){SquadNet.Dirty=true;SquadCommandUI.InvalidateMap();}
        }

        private static readonly float[] shifts={0f,1.05f,-1.05f,2.1f,-2.1f,3.15f,-3.15f,4.2f,-4.2f,5.25f,-5.25f};
        private static bool ExitLanes(Squad s,UrbanWindowLine line,ushort mask,GlobalPosition[] from,GlobalPosition[] goals,out float lateral)
        {
            lateral=0f;
            // A whole row shifts together if a vehicle now covers the old exit.
            // A sideways shift is legal only on the same uninterrupted facade.
            int attempts=s.ExitBlocked&&Time.time-s.ExitBlockedSince>=1.2f?29:shifts.Length;
            for(int j=0;j<attempts;j++)
            {
                float shift=j<shifts.Length?shifts[j]:(j%2==1?-1:1)*((j+1)/2)*1.05f;
                bool open=true;
                for(int i=0;i<from.Length;i++)
                {
                    if((mask&(1<<i))==0){goals[i]=from[i];continue;}
                    var room=from[i].ToLocalPosition();
                    if(!OutsidePoint(s,line,room,i,shift,out var street)){open=false;break;}
                    var probe=street+Vector3.up*1.1f;
                    if(!Physics.Raycast(probe,-line.Outward,out var face,5f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
                        face.collider.GetComponentInParent<MapBuilding>()!=s.ShelterBuilding||
                        Vector3.Dot(face.normal,line.Outward)<.85f||
                        Mathf.Abs(Vector3.Dot(face.point-line.Center,line.Outward))>.24f)
                    {open=false;break;}
                    var threshold=face.point;threshold.y=street.y;
                    var aligned=room+Vector3.Cross(line.Outward,Vector3.up)*shift;
                    if(!LaneClear(s,mask,threshold,street)||!ClearThreshold(s,s.ShelterBuilding,street,aligned))
                    {open=false;break;}
                    if(Mathf.Abs(shift)>.25f)
                    {
                        // Do not align a row through a recess or along an open
                        // gap between two disconnected parts of one prop.
                        var shell=face.collider;
                        float high=shell.bounds.max.y+.5f;
                        float span=Mathf.Abs(shift);
                        var along=Vector3.Cross(line.Outward,Vector3.up)*Mathf.Sign(shift);
                        if((room+along*span-s.transform.position).sqrMagnitude>23.85f*23.85f){open=false;break;}
                        for(float d=.7f;d<span+.69f;d+=.7f)
                        {
                            var v=room+along*Mathf.Min(d,span);v.y=high;
                            if(!shell.Raycast(new Ray(v,Vector3.down),out _,high-room.y-1.6f)){open=false;break;}
                        }
                        if(!open)break;
                    }
                    goals[i]=street.ToGlobalPosition();
                }
                if(open){lateral=shift;return true;}
            }
            return false;
        }

        private static void StartExit(Squad s)
        {
            if(s.ExitBlocked&&Time.time<s.NextExitProbe)return;
            var b=s.ShelterBuilding;
            var from=CurrentFeet(s);
            var to=new GlobalPosition[from.Length];
            var line=s.Facade;
            line.Center=s.transform.TransformPoint(line.Center);
            line.Outward=s.transform.TransformDirection(line.Outward);
            ushort mask=0;
            for(int i=0;i<from.Length;i++)
                if(Alive(s,i)&&Inside(s,i))mask|=(ushort)(1<<i);
            float lateral=0f;
            if(mask!=0&&IsCityBuilding(b)&&!ExitLanes(s,line,mask,from,to,out lateral)&&
                !(s.ExitBlocked&&Time.time-s.ExitBlockedSince>=1.2f&&AlternateExit(s,line,mask,from,to)))
            {
                if(!s.ExitBlocked)
                {
                    s.ExitBlockedSince=Time.time;
                    InfantryDiagnostics.Event("city_exit_obstructed",s,b.name);
                    SquadCommandUI.InvalidateMap();
                }
                s.ExitBlocked=true;
                s.NextExitProbe=Time.time+(Time.time-s.ExitBlockedSince>5f?1.8f:.65f);
                return;
            }
            // Drop protection as soon as the exit is ordered. The reservation
            // lasts until the last body clears the facade.
            s.ExitBlocked=false;s.ExitBlockedSince=0;
            s.ShelterWindows?.Dispose();s.ShelterWindows=null;
            s.ShelterSlots=s.ShelterOutside=null;s.ShelterInsideMask=0;s.ShelterCoverPoses=null;
            s.CombatShelter=false;
            foreach(var m in s.Members)IndividualCoverPose.Release(m);
            if(mask==0||!IsCityBuilding(b))
            {
                FinishExit(s);
                return;
            }
            var path=new Crossing{Building=b,Center=line.Center.ToGlobalPosition(),From=from,To=to,Mask=mask,
                Windows=line,Leaving=true};
            // Align with the alternate opening inside the shell, so the outside
            // walk stays perpendicular to the wall and follows the checked lane.
            if(lateral!=0f)
            {
                var shift=Vector3.Cross(line.Outward,Vector3.up)*lateral;
                path.NextLeg=to;path.To=new GlobalPosition[from.Length];
                for(int i=0;i<from.Length;i++)path.To[i]=from[i]+shift;
            }
            Begin(s,path);
        }

        private static void Reverse(Squad s)
        {
            var c=s.Passage;
            c.To=c.From;c.From=CurrentFeet(s);
            c.Leaving=true;
            Begin(s,c);
        }

        private static void FinishExit(Squad s)
        {
            var pickup=s.AfterShelterPickup;
            var building=s.ShelterBuilding;
            if(ReferenceEquals(building,null))building=s.Passage?.Building;
            if(!ReferenceEquals(building,null)&&occupants.TryGetValue(building,out var owner)&&owner==s)occupants.Remove(building);
            s.Passage=null;s.ShelterApproachFeet=null;s.ShelterBuilding=null;
            s.NextShelterSearch=Time.time+6f;
            s.AfterShelterPickup=null;
            s.CombatShelterRetryAt=Time.time+5f;
            MemberNavigation.RefreshCover(s);IdleMaintenance.Wake(s);
            SquadNet.Dirty=true;SquadCommandUI.InvalidateMap();
            InfantryDiagnostics.Event("city_exit_complete",s,"outside");
            if(pickup!=null&&!pickup.disabled&&s.AliveCount>0&&pickup.HQ.Value==s.Vehicle.HQ.Value&&SquadOwnership.CanCollect(s,pickup.Player)&&
                (pickup.transform.position-s.transform.position).sqrMagnitude<Plugin.PickupRadius.Value*Plugin.PickupRadius.Value)
                Embark.Begin(s,pickup);
        }

        // During a crossing the moving members are neither seated nor protected.
        // Keep the walk history in sync so render interpolation can't pull a foot
        // back to the pavement on the last frame.
        internal static bool MoveThrough(Squad s)
        {
            var c=s.Passage;
            if(c==null)return false;
            if(s.Server&&!c.Leaving&&!IsCityBuilding(c.Building)){Reverse(s);c=s.Passage;}
            float dt=s.Server?Time.fixedDeltaTime:Time.deltaTime;
            if(dt<=0f)return true;
            c.Clock=Mathf.Min(c.Duration,c.Clock+dt);
            var t=c.Clock/c.Duration;
            // Small easing zones at either end, with most of the walk at normal speed.
            t=t<.15f?t*t/.255f:t>.85f?1f-(1f-t)*(1f-t)/.255f:(t-.075f)/.85f;
            for(int i=0;i<c.From.Length;i++)
            {
                if((c.Mask&(1<<i))==0)continue;
                if(!Alive(s,i)){c.Mask&=(ushort)~(1<<i);continue;}
                // Small per-row starts keep the three lanes readable, without
                // allowing a rear row to overtake the one in front of it.
                var local=t;
                if(!c.TranslateTogether&&c.Duration>1f)
                {
                    int columns=Mathf.Min(3,c.From.Length),rows=(c.From.Length-1)/columns;
                    int row=i/columns;
                    if(c.Windows.Outward.sqrMagnitude>.8f)
                    {
                        // The exterior endpoint exists even on reversal. Its
                        // depth identifies the actual row after queue sorting.
                        var pavement=(c.Leaving?c.To[i]:c.From[i])-c.Center;
                        row=rows-Mathf.Clamp(Mathf.RoundToInt(Vector3.Dot(pavement,c.Windows.Outward)/.89f)-1,0,rows);
                    }
                    int rank=c.Leaving?row:rows-row;
                    float slice=Mathf.Min(.035f,.09f/c.Duration);
                    float u=Mathf.Clamp01((t-slice*rank)/(1f-slice*rows));
                    local=u;
                }
                var at=Vector3.Lerp(c.From[i].ToLocalPosition(),c.To[i].ToLocalPosition(),local);
                var m=s.MemberMotion?[i];
                var body=s.Members[i].Part.transform;
                var travel=at-(m==null?body.position:m.GlobalWorld.ToLocalPosition());
                travel.y=0f;
                if(m!=null)
                {
                    m.PreviousGlobalWorld=m.GlobalWorld;m.GlobalWorld=at.ToGlobalPosition();m.World=at;
                    m.PreviousPhase=m.Phase;m.Phase+=travel.magnitude*3.8f;
                    m.Speed=travel.magnitude/dt;m.LastStep=Time.time;m.LastMoved=Time.time;
                    m.Motion=MemberNavigation.Motion.Follow;
                }
                body.position=at;
                if(travel.sqrMagnitude>.0000001f)
                    body.rotation=Quaternion.RotateTowards(body.rotation,Quaternion.LookRotation(travel),dt*360f);
            }
            if(c.Clock<c.Duration||!s.Server)return true;
            var positions=new Vector3[s.Members.Length];
            for(int i=0;i<positions.Length;i++)
            {
                positions[i]=Alive(s,i)?s.Members[i].Part.transform.position:s.transform.position;
                if((c.Mask&(1<<i))!=0)MemberNavigation.Reseed(s,i,positions[i]);
            }
            if(c.NextLeg!=null&&c.Mask!=0)
            {
                c.From=c.To;c.To=c.NextLeg;c.NextLeg=null;
                Begin(s,c);
                return true;
            }
            if(c.Leaving||c.Mask==0){FinishExit(s);return true;}
            var line=c.Windows;line.Center=c.Center.ToLocalPosition();
            s.Passage=null;s.ShelterApproachFeet=null;
            Enter(s,c.Building,positions,line,!c.Passive,c.Mask,c.Outdoor);
            // Forced state changes may skip a physical exit. Preserve the actual
            // outside positions, never the just-applied indoor slots, for that fallback.
            for(int i=0;i<positions.Length;i++)
                if((c.Mask&(1<<i))!=0)
                    s.ShelterOutside[i]=s.transform.InverseTransformPoint(c.From[i].ToLocalPosition());
            return true;
        }

        // Existing slot and approach arrays can coexist only while crossing.
        // Late joins get the current feet and remaining walk, never an occupancy bonus.
        internal static void CaptureCrossing(Squad s,SquadState state)
        {
            var c=s.Passage;
            if(c==null)return;
            state.ShelterInsideMask=c.Mask;
            state.ShelterSlots=new Vector3[s.Members.Length];
            for(int i=0;i<s.Members.Length;i++)
                if(Alive(s,i))state.ShelterSlots[i]=Vector3.ClampMagnitude(s.transform.InverseTransformPoint(
                    s.Members[i].Part.transform.position),23.95f);
        }

        internal static void Remote(Squad s,Vector3[] slots,UrbanWindowLine line,ushort mask,byte[] poses)
        {
            if(slots!=null&&s.ShelterApproachFeet!=null)
            {
                // A repeated snapshot for an unchanged leg must not restart its ease-in.
                bool leaving=s.ShelterSlots!=null||s.Passage?.Leaving==true;
                if(s.Passage!=null&&s.Passage.Mask==mask)
                {
                    bool changed=false;
                    for(int i=0;i<slots.Length;i++)
                    {
                        if((mask&(1<<i))==0)continue;
                        if((s.Passage.To[i]-s.ShelterApproachFeet[i]).sqrMagnitude>.0001f)
                        {changed=true;leaving=true;break;}
                        if((s.Members[i].Part.transform.position-s.transform.TransformPoint(slots[i])).sqrMagnitude>.45f*.45f)
                            changed=true;
                    }
                    if(!changed)return;
                }
                var from=Array.ConvertAll(slots,p=>s.transform.TransformPoint(p).ToGlobalPosition());
                s.ShelterWindows?.Dispose();s.ShelterWindows=null;
                s.ShelterSlots=s.ShelterOutside=null;s.ShelterInsideMask=0;s.ShelterCoverPoses=null;
                Begin(s,new Crossing{Leaving=leaving,Mask=mask,From=from,To=s.ShelterApproachFeet});
                return;
            }
            if(s.Passage!=null)
            {
                var crossing=s.Passage;
                if(slots==null&&crossing.Leaving)
                    for(int i=0;i<s.Members.Length;i++)
                        if(Alive(s,i)&&(crossing.Mask&(1<<i))!=0)
                        {
                            var at=crossing.To[i].ToLocalPosition();
                            s.Members[i].Part.transform.position=at;
                            MemberNavigation.Reseed(s,i,at);
                        }
                s.Passage=null;
            }
            Apply(s,slots,line,mask,poses);
        }
    }
}
