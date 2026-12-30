using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class UrbanShelter
    {
        private const float NearbyEntryRange = 14f;
        private const float IdleEntryRange = 100f;
        private const float ManualEntryRange = 20f;
        private const float FacadeEngagementBonus = 7f;
        private const float ShelterQuietTime = 6f;
        private static readonly Collider[] nearbyShells = new Collider[96];
        // Expanded passive range should not allocate an overlap array in ordinary city searches.
        private static readonly Collider[] idleShells = new Collider[512];
        private static readonly float[] facadeShifts = { 0f, -1.6f, 1.6f, -3f, 3f };


        private sealed class Approach
        {
            internal MapBuilding Building;
            internal GlobalPosition[] Feet, Rooms;
            internal GlobalPosition WindowCenter;
            internal UrbanWindowLine Windows;
            internal ushort Indoors;
            internal byte[] OutdoorPoses;
            internal float Expires;
            internal float OutdoorWaitUntil,LastArrival,BestRemaining,LastAdvance,NextSort;
            internal int Sorts;
            internal ushort BestReached;
            internal bool ManualRoute, Passive;
        }

        private static readonly Dictionary<Squad,Approach> approaches=new Dictionary<Squad,Approach>();

        internal static GlobalPosition TargetPosition(Unit unit) =>
            Observe(unit,out var center,out _)?center.ToGlobalPosition():unit.GlobalPosition();

        internal static bool Observe(Unit unit, out Vector3 center, out float radius)
        {
            center=Vector3.zero;
            radius=0f;
            var squad=unit==null?null:unit.GetComponent<Squad>();
            if(squad==null||squad.Mode!=SquadMode.Ground||squad.ShelterSlots==null)return false;
            int count=0;
            int index=0;
            Vector3 min=Vector3.one*float.MaxValue, max=-min;
            foreach(var member in squad.Members)
            {
                if(!Inside(squad,index++)||member.Part.hitPoints<=0||member.Model.Dead||FieldOperators.Detached(member))continue;
                var point=member.Part.transform.position;
                min=Vector3.Min(min, point);max=Vector3.Max(max, point);
                center+=point;
                count++;
            }
            if(count==0)return false;
            center=center/count+Vector3.up;
            radius=Mathf.Clamp((max-min).magnitude*.45f+2f,3f,42f);
            return true;
        }

        internal static bool Inside(Squad squad,int index) => squad.ShelterSlots!=null&&
            index>=0&&(squad.ShelterInsideMask&(1<<index))!=0;

        private static bool HasLivingOccupant(Squad squad)
        {
            for(int i=0;i<squad.Members.Length;i++)
            {
                var member=squad.Members[i];
                if(Inside(squad,i)&&member.Part.hitPoints>0&&!member.Model.Dead&&!FieldOperators.Detached(member))return true;
            }
            return false;
        }

        internal static bool IsApproaching(Squad squad)=>squad.ShelterApproachFeet!=null;
        private static readonly Dictionary<MapBuilding, Squad> occupants = new Dictionary<MapBuilding, Squad>();

        internal static bool TryGetOccupiedSquad(MapBuilding building,out Squad squad)
        {
            squad=null;
            return building!=null&&building.isActiveAndEnabled&&occupants.TryGetValue(building,out squad)&&
                squad!=null&&squad.Server&&!squad.Vehicle.disabled&&squad.Mode==SquadMode.Ground&&
                squad.ShelterBuilding==building&&squad.ShelterSlots!=null;
        }

        internal static bool IsCityBuilding(MapBuilding building)
        {
            if (building == null || !building.isActiveAndEnabled) return false;
            string name = building.name;
            // These are static city assets. Native military Building units are outside this prototype.
            return building.GetComponentInParent<Building>() == null &&
                (name.IndexOf("suburb", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 name.IndexOf("commercial", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 name.IndexOf("midrise", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 name.IndexOf("highrise", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 name.IndexOf("skyscraper", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 name.IndexOf("residential", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 name.IndexOf("apartment", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool Busy(Squad squad, bool keepingManualRoute=false) =>
            squad.HasDestination && !squad.CombatShelter || squad.HasPendingManualOrder ||
            !keepingManualRoute && (squad.ManualDestination || squad.BlockedRetryAt > 0 || MapRoutes.Count(squad) > 0) ||
            squad.GroundPickupCarrier != null || squad.Engagement != null ||
            squad.ChargeOrder != null || squad.AutoRescue || SFRescue.Owns(squad) || Motorbikes.Riding(squad) ||
            MortarOrders.HasMission(squad) || IndirectFire.Owns(squad) || EngineeringWork.Backing(squad) ||
            squad.Combat.WalkingToCover || squad.Combat.CoverOffset.sqrMagnitude > .01f;

        internal static bool Tick(Squad squad)
        {
            if(squad.Passage!=null)return MoveThrough(squad);
            if(squad.ExitBlocked&&squad.ShelterSlots!=null)
            {
                if(Time.time>=squad.NextExitProbe)Exit(squad);
                return squad.ShelterSlots!=null||squad.Passage!=null;
            }
            if(approaches.TryGetValue(squad,out var approach))
            {
                if(!Plugin.AutoUrbanShelter.Value||!InfantryCombat.CanMove(squad,requireAutonomy:!approach.Passive,allowManual:approach.ManualRoute)||
                    approach.ManualRoute&&!squad.Combat.ManualCoverActive(squad)||!IsCityBuilding(approach.Building))
                {CancelApproach(squad);return false;}
                ushort arrived=0;
                bool waitingIndoors=false,waitingOutdoors=false;
                float remaining=0;
                for(int i=0;i<approach.Feet.Length;i++)
                {
                    var member=squad.Members[i];
                    ushort bit=(ushort)(1<<i);
                    if(member.Model.Dead||member.Part.hitPoints<=0||FieldOperators.Detached(member))
                    {
                        approach.Indoors&=(ushort)~bit;
                        continue;
                    }
                    var at=member.Part.transform.position;
                    if((at-approach.Feet[i].ToLocalPosition()).sqrMagnitude<=.235f*.235f)
                    {
                        arrived|=bit;
                        continue;
                    }
                    if((approach.Indoors&bit)!=0)
                    {
                        waitingIndoors=true;
                        remaining+=ParaFlight.Horizontal(at-approach.Feet[i].ToLocalPosition()).magnitude;
                    }
                    else waitingOutdoors=true;
                }
                // Allow a late walker to finish while it is still making progress.
                // A single blocked approach must not pin the rest of the group.
                if((arrived&approach.Indoors&~approach.BestReached)!=0)
                {
                    approach.BestReached|=(ushort)(arrived&approach.Indoors);
                    approach.LastArrival=Time.time;
                }
                // People may have gone around opposite ends of the same
                // obstacle. Allow a few early corrections among walkers only.
                // Arrivals and independently reserved outdoor posts stay put.
                if(waitingIndoors&&approach.Sorts<4&&Time.time>=approach.NextSort)
                {
                    approach.Sorts++;
                    approach.NextSort=Time.time+.58f;
                    ushort changed=EntranceOrder.Assign(squad,approach.Feet,approach.Rooms,
                        (ushort)(approach.Indoors&~arrived));
                    if(changed!=0)
                    {
                        for(int i=0;i<approach.Feet.Length;i++)
                            if((changed&(1<<i))!=0)MemberNavigation.RefreshMember(squad,i);
                        SquadNet.Dirty=true;
                    }
                }
                if(approach.LastAdvance<=0||remaining<approach.BestRemaining-.32f)
                {approach.BestRemaining=remaining;approach.LastAdvance=Time.time;}
                if(Time.time<approach.Expires&&((approach.Indoors&arrived)==0||
                   Time.time-Mathf.Max(approach.LastArrival,approach.LastAdvance)<2.8f))
                {
                    if(waitingIndoors)return false;
                    // Outdoor stragglers should not pin a squad at the entrance.
                    if(waitingOutdoors&&approach.Indoors!=0)
                    {
                        if(approach.OutdoorWaitUntil<=0f)approach.OutdoorWaitUntil=Time.time+2f;
                        if(Time.time<approach.OutdoorWaitUntil)return false;
                    }
                }
                approach.Indoors&=arrived;
                if(approach.Passive&&waitingIndoors)
                {
                    // Keep the outside group in its current place if the approach
                    // was interrupted. Never move a straggler through a blockage.
                    InfantryDiagnostics.Event("city_approach_partial",squad,"arrived mask "+arrived);
                }
                if(approach.Indoors==0){CancelApproach(squad);return false;}
                for(int i=0;i<approach.Feet.Length;i++)
                {
                    if((approach.Indoors&(1<<i))!=0)continue;
                    approach.Rooms[i]=squad.Members[i].Part.transform.position.ToGlobalPosition();
                    if(approach.OutdoorPoses!=null&&(arrived&(1<<i))==0)approach.OutdoorPoses[i]=0;
                }
                approaches.Remove(squad);
                squad.ShelterApproachFeet=null;
                squad.Combat.Interrupt(squad,clearManualCover:false);
                var entryWindows=approach.Windows;
                entryWindows.Center=approach.WindowCenter.ToLocalPosition();
                return BeginEntry(squad,approach,entryWindows);
            }
            if (squad.ShelterSlots != null)
            {
                bool manualCover=squad.CombatShelter&&InfantryCombat.HasManualRoute(squad);
                if (!Plugin.AutoUrbanShelter.Value || !IsCityBuilding(squad.ShelterBuilding) || !HasLivingOccupant(squad) || Busy(squad,manualCover))
                {
                    Exit(squad);
                    return squad.Passage!=null||squad.ExitBlocked;
                }
                squad.ShelterWindows?.Tick(squad);
                if(squad.CombatShelter)
                {
                    if(squad.Combat.HasRecentGroundContact(squad)||squad.ShelterWindows?.Engaged==true)
                        squad.CombatShelterUntil=Mathf.Max(squad.CombatShelterUntil,Time.time+ShelterQuietTime);
                    else if(Time.time>=squad.CombatShelterUntil)
                    {
                        Exit(squad);
                        return squad.Passage!=null||squad.ExitBlocked;
                    }
                }
                return true;
            }

            return TryTakeIdleCover(squad);
        }

        internal static bool TryTakeIdleCover(Squad squad, bool arrived=false)
        {
            if (squad.Combat.UnderFire||squad.Combat.CoverFeet!=null||IsApproaching(squad)||squad.ShelterSlots!=null||!Plugin.AutoUrbanShelter.Value || !MissionManager.IsRunning || (!arrived && !squad.ShelterIdleReady) ||
                squad.EditorHold || squad.Spec.HasMortar || SupportTeams.Engineer(squad.Spec) ||
                Busy(squad) || (!arrived && Time.time < squad.NextShelterSearch)) return false;
            squad.NextShelterSearch = Time.time + 4f + squad.Vehicle.persistentID.Id % 7 * .2f;
            foreach (var member in squad.Members)
                if (FieldOperators.Detached(member) || Emplacements.CrewServed(squad, member)) return false;

            if (!TryFind(squad.transform.position, squad.Members.Length, out var building, out var positions, out var windows, squad, IdleEntryRange, idleSearch:true))
                return false;
            if (FacadeDistance(squad, windows) > NearbyEntryRange)
            {
                if (!arrived && InfantryCombat.CanMove(squad, requireAutonomy:false))
                    WalkToBuilding(squad, windows, idleApproach:true);
                return false;
            }
            // A nearby idle squad also has to walk to the selected wall.
            StartApproach(squad,building,positions,windows,false,true);
            return false;
        }

        private static void Enter(Squad squad,MapBuilding building,Vector3[] positions,UrbanWindowLine windows,bool inCombat,ushort indoors=ushort.MaxValue,byte[] outdoorPoses=null)
        {
            squad.ShelterBuilding = building;
            InfantryDiagnostics.Event("city_shelter_entered", squad, building.name);
            squad.CombatShelter=inCombat;
            squad.CombatShelterUntil=Time.time+8f;
            occupants[building] = squad;
            var slots = Array.ConvertAll(positions, squad.transform.InverseTransformPoint);
            CombatSafety.ReleaseTriggers(squad);
            windows.Center = squad.transform.InverseTransformPoint(windows.Center);
            windows.Outward = squad.transform.InverseTransformDirection(windows.Outward);
            Apply(squad, slots, windows,indoors,outdoorPoses);
            SquadNet.Dirty = true;
            SquadCommandUI.InvalidateMap();
        }

        internal static bool TryTakeCombatCover(Squad squad,bool manualRoute=false)
        {
            if(!Plugin.AutoUrbanShelter.Value||squad.ShelterSlots!=null||Time.time<squad.CombatShelterRetryAt||approaches.ContainsKey(squad)||squad.Spec.HasMortar||
                SupportTeams.Engineer(squad.Spec))return false;
            squad.NextShelterSearch=Time.time+4f;
            var center=squad.transform.position;
            if(!TryFind(center,squad.Members.Length,out var building,out var rooms,out var windows,squad,
                manualRoute?ManualEntryRange:InfantryCombat.SearchRange,manualRoute,squad.Combat.Attacker))return false;
            if(!manualRoute&&FacadeDistance(squad,windows)>NearbyEntryRange)
            {
                if(FacadeDistance(squad,windows)<=ManualEntryRange&&
                    StartApproach(squad,building,rooms,windows,false,false))return true;
                return squad.Combat.TryUseStreetCover(squad)||WalkToBuilding(squad,windows);
            }
            return StartApproach(squad,building,rooms,windows,manualRoute,false);
        }

        // A nearby facade can be usable even when the centre of its bounding
        // box is far away. Resolve it before asking the squad root to walk away.
        internal static bool TryNearby(Squad squad)
        {
            if(!Plugin.AutoUrbanShelter.Value||squad.ShelterSlots!=null||IsApproaching(squad)||
                Time.time<squad.CombatShelterRetryAt||squad.Spec.HasMortar||SupportTeams.Engineer(squad.Spec))return false;
            return TryFind(squad.transform.position,squad.Members.Length,out var building,out var rooms,out var line,
                squad,ManualEntryRange,true,squad.Combat.Attacker)&&StartApproach(squad,building,rooms,line,false,false);
        }

        private static float FacadeDistance(Squad squad,UrbanWindowLine windows)
        {
            var delta=windows.Center-squad.transform.position;
            return new Vector2(delta.x,delta.z).magnitude;
        }

        private static bool WalkToBuilding(Squad squad,UrbanWindowLine windows,bool idleApproach=false)
        {
            var approach=windows.Center+windows.Outward*5f;
            return InfantryCombat.TryCoverGround(squad,approach,out var ground)&&squad.Combat.WalkToCover(squad,ground,true,idleApproach);
        }

        private static void CancelApproach(Squad squad)
        {
            if(!approaches.TryGetValue(squad,out var approach))return;
            approaches.Remove(squad);
            squad.ShelterApproachFeet=null;
            MemberNavigation.RefreshCover(squad);
            squad.CombatShelterRetryAt=Time.time+4f;
            SquadNet.Dirty=true;
            if(!ReferenceEquals(approach.Building,null)&&occupants.TryGetValue(approach.Building,out var owner)&&owner==squad)
                occupants.Remove(approach.Building);
            squad.Combat.Interrupt(squad);
        }

        internal static bool TryFind(Vector3 outside, int count, out MapBuilding selected, out Vector3[] positions)
            => TryFind(outside, count, out selected, out positions, out _);

        private static bool TryFind(Vector3 outside, int count, out MapBuilding selected, out Vector3[] positions,
            out UrbanWindowLine windows, Squad mover=null,float range=InfantryCombat.SearchRange,bool nearbyOnly=false,Unit threat=null,bool idleSearch=false)
        {
            selected = null;
            positions = null;
            windows = default;
            float best = float.PositiveInfinity;
            int bypassBudget=3;
            if(mover)SoldierCover.Claims(mover);
            if(threat is not GroundVehicle||threat.disabled||mover==null||threat.HQ.Value==null||
                threat.HQ.Value==mover.Vehicle.HQ.Value)threat=null;
            var origin = outside + Vector3.up * 1.10f;
            var buffer = idleSearch ? idleShells : nearbyShells;
            var found = buffer;
            int hits = Physics.OverlapSphereNonAlloc(origin, range, found, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore);
            if (hits == found.Length)
            {
                found = Physics.OverlapSphere(origin, range, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore);
                hits = found.Length;
            }
            for (int i = 0; i < hits; i++)
            {
                var rangeLimit=Mathf.Min(range,best+(threat!=null?FacadeEngagementBonus:0f));
                var shell = found[i];
                if (shell == null || shell is TerrainCollider) continue;
                var building = shell.GetComponentInParent<MapBuilding>();
                if (!IsCityBuilding(building) || !(F.Get<float>(building,"hitPoints")>0f)) continue;
                if (occupants.TryGetValue(building, out var other) && other != null && !other.Vehicle.disabled) continue;
                var bounds = shell.bounds;
                var flat = new Vector3(origin.x, bounds.center.y, origin.z);
                if ((bounds.ClosestPoint(flat) - flat).sqrMagnitude > rangeLimit * rangeLimit) continue;
                if (!TryFacade(shell, bounds, origin, rangeLimit, out var wall)) continue;

                var outward = new Vector3(wall.normal.x, 0f, wall.normal.z).normalized;
                var across = Vector3.Cross(Vector3.up, -outward);
                foreach (float shift in facadeShifts)
                {
                    var face = wall.point + across * shift;
                    if (!shell.Raycast(new Ray(face + outward, -outward), out var panel, 1.65f) ||
                        Vector3.Dot(panel.normal, outward) < .75f) continue;
                    float distance = new Vector2(panel.point.x - origin.x, panel.point.z - origin.z).magnitude;
                    if (distance > rangeLimit || !TryShelterSlots(panel, outward, across, outside.y,
                        count, out var candidate, out var line)) continue;
                    float score=distance;
                    // In a narrow street the centre line can touch a parked hull even
                    // when individual foot routes to opposite ends of the wall are open.
                    // Check each such approach with the same ground solver as walking.
                    if (mover != null)
                    {
                        var approach = line.Center + line.Outward * (!nearbyOnly && distance > NearbyEntryRange ? 5f : 1.65f);
                        if(!InfantryCombat.TryCoverGround(mover,approach,out var foot))continue;
                        if(!RoadRoute.DirectClear(mover,outside.ToGlobalPosition(),foot.ToGlobalPosition()))
                        {
                            // A short, checked route round a parked vehicle is
                            // still a usable entrance. Cap extra work per scan.
                            if(!WalkSurface.Free(foot,mover.Vehicle,null))continue;
                            if(!WalkSurface.ConnectedGround(outside,foot,mover.Vehicle,null,.04f))
                            {
                                if(bypassBudget<=0||distance>38f||score+3f>=best)continue;
                                bypassBudget--;
                                if(!StreetCorners.ShortAccess(mover,outside,foot))continue;
                                score+=3f;
                            }
                            if(!idleSearch)score+=2.5f;
                        }
                        if(distance<=ManualEntryRange)
                        {
                            // An attractive centre can hide blocked outer
                            // lanes. Prefer a wall the whole group can use.
                            int available=0,live=0;
                            for(int k=0;k<count;k++)
                            {
                                if(!Alive(mover,k))continue;
                                live++;
                                if(OutsidePoint(mover,line,candidate[k],k,0f,out var apron)&&
                                    !SoldierCover.Reserved(apron)&&StreetSpacing.ClearOfGroups(mover,apron,apron,.69f)&&
                                    ClearEntryLane(mover,building,apron,ref candidate[k]))available++;
                            }
                            if(available==0)continue;
                            score+=Mathf.Min(7f,(live-available)*1.25f);
                        }
                        if(threat!=null)
                        {
                            var target=RocketFireControl.TargetPoint(threat);
                            if(ShotPath.Segment(foot+Vector3.up*.8f,target,mover.Vehicle,threat))score+=4f;
                            if(CanFireFromFacade(mover,line,target,threat))score-=FacadeEngagementBonus;
                        }
                    }
                    if(score>=best)continue;
                    selected = building;
                    positions = candidate;
                    windows = line;
                    best = score;
                    if(threat==null&&!idleSearch)break;
                }
            }
            if (ReferenceEquals(found, buffer)) Array.Clear(buffer, 0, hits);
            else Array.Clear(buffer, 0, buffer.Length);
            return selected != null;
        }

        private static bool CanFireFromFacade(Squad squad,UrbanWindowLine line,Vector3 aim,Unit threat)
        {
            for(int i=0;i<Mathf.Min(3,squad.Members.Length);i++)
            {
                var member=squad.Members[i];
                if((line.Mask&(1<<i))==0||member.Model.Dead||member.Part.hitPoints<=0||
                    member.Weapon is not Gun gun||gun.info.blastDamage>0f||gun.GetAmmoTotal()<=0||
                    !BuildingDamage.CanDamage(gun,threat))continue;
                var muzzle=line.Window(i,squad.Members.Length)+line.Outward*.22f;
                var delta=aim-muzzle;
                float weaponRange=Mathf.Min(500f,gun.info.targetRequirements.maxRange);
                if(delta.sqrMagnitude<=weaponRange*weaponRange&&Vector3.Dot(delta.normalized,line.Outward)>=.55f&&
                    ShotPath.Segment(muzzle,aim,squad.Vehicle,threat))return true;
            }
            return false;
        }

        private static bool TryFacade(Collider shell, Bounds bounds, Vector3 origin, float range, out RaycastHit wall)
        {
            // Aim at actual nearby collision geometry rather than compass bearings.
            var closest = bounds.ClosestPoint(origin);
            var low = Mathf.Min(bounds.max.y - .15f, bounds.min.y + 1.2f);
            var front = new Vector3(closest.x, Mathf.Clamp(origin.y, low, bounds.max.y - .15f), closest.z);
            var direction = front - origin;
            var center = bounds.center;
            center.y = Mathf.Clamp(origin.y, low, bounds.max.y - .15f);
            if (direction.sqrMagnitude > .0001f &&
                shell.Raycast(new Ray(origin, direction.normalized), out wall, range + 2f) &&
                Mathf.Abs(wall.normal.y) < .38f) return true;
            return shell.Raycast(new Ray(origin, (center - origin).normalized), out wall, range + 2f) &&
                Mathf.Abs(wall.normal.y) < .38f;
        }

        private static bool TryShelterSlots(RaycastHit wall, Vector3 outward, Vector3 across, float currentGround,
            int count, out Vector3[] positions, out UrbanWindowLine windows)
        {
            positions = null;
            windows = new UrbanWindowLine { Center = wall.point, Outward = outward };
            var shell = wall.collider;
            var near = wall.point + outward * 1.35f;
            near.y = wall.point.y - 1.05f;
            if (!WalkSurface.GroundNear(near, null, null, .04f, 2.2f, 3f, out var ground) ||
                Mathf.Abs(ground.y - currentGround) > 8f) return false;

            // Ground-floor slots stay under this building's shell. Use the
            // validated facet for external fire apertures as in the native setup.
            windows.Center.y = ground.y + 1.11f;
            int columns = Mathf.Min(3, count);
            for (int i = 0; i < columns; i++)
            {
                var aperture = windows.Window(i, count);
                if (shell.Raycast(new Ray(aperture + outward * .6f, -outward), out var panel, .75f) &&
                    Mathf.Abs(panel.distance - .6f) < .09f && Vector3.Dot(panel.normal, outward) > .95f)
                    windows.Mask |= (byte)(1 << i);
            }
            float roofStart = shell.bounds.max.y + .5f;
            var candidate = new Vector3[count];
            for (int i = 0; i < candidate.Length; i++)
            {
                var slot = windows.Center + across * ((i % columns - (columns - 1) * .5f) * UrbanWindowLine.ColumnPitch) -
                    outward * ((i < columns && (windows.Mask & (1 << i)) != 0 ? .7f : UrbanWindowLine.BackInset) + i / columns * UrbanWindowLine.RowPitch);
                slot.y = ground.y;
                var above = new Vector3(slot.x, roofStart, slot.z);
                if (!shell.Raycast(new Ray(above, Vector3.down), out _, roofStart - slot.y - 1.7f)) return false;
                candidate[i] = slot;
            }
            positions = candidate;
            return true;
        }

        internal static void Exit(Squad squad,bool forced=false)
        {
            CancelApproach(squad);
            if(forced||!squad.Server||squad.Mode!=SquadMode.Ground)
            {
                Release(squad);
                Apply(squad,null);
                return;
            }
            if(squad.Passage!=null)
            {
                if(!squad.Passage.Leaving)Reverse(squad);
                return;
            }
            if(squad.ShelterSlots==null)return;
            if(squad.CombatShelter)squad.CombatShelterRetryAt=Time.time+5f;
            StartExit(squad);
        }

        internal static void Release(Squad squad)
        {
            CancelApproach(squad);
            squad.ExitBlocked=false;squad.ExitBlockedSince=0;
            var transit=squad.Passage?.Building;
            if(!ReferenceEquals(transit,null)&&occupants.TryGetValue(transit,out var crossing)&&crossing==squad)occupants.Remove(transit);
            squad.Passage=null;
            squad.ShelterApproachFeet=null;
            squad.AfterShelterPickup=null;
            squad.CombatShelter=false;
            var building = squad.ShelterBuilding;
            if (!ReferenceEquals(building, null) && occupants.TryGetValue(building, out var occupant) && occupant == squad)
                occupants.Remove(building);
            squad.ShelterBuilding = null;
            squad.ShelterWindows?.Dispose();
            squad.ShelterWindows = null;
        }

        internal static void Apply(Squad squad, Vector3[] slots, UrbanWindowLine windows = default,ushort indoors=ushort.MaxValue,byte[] outdoorPoses=null)
        {
            if (slots == null && squad.ShelterSlots == null) return;
            if (slots != null && squad.ShelterSlots == null)
            {
                squad.ShelterOutside = new Vector3[squad.Members.Length];
                for (int i = 0; i < squad.Members.Length; i++)
                    squad.ShelterOutside[i] = squad.Members[i].Part.transform.localPosition;
            }
            var pose = slots ?? squad.ShelterOutside;
            bool leaving=slots==null;
            var previousInside=squad.ShelterInsideMask;
            squad.Facade=windows;
            squad.ShelterSlots = slots;
            squad.ShelterInsideMask=leaving?(ushort)0:indoors;
            squad.ShelterCoverPoses=leaving?null:outdoorPoses;
            if (slots == null)
            {
                squad.ShelterOutside = null;
                squad.ShelterWindows?.Dispose();
                squad.ShelterWindows = null;
                CombatSafety.ReleaseTriggers(squad);
            }
            else if (indoors!=0 && windows.Outward.sqrMagnitude>.8f && squad.ShelterWindows == null)
                squad.ShelterWindows = new UrbanWindowFire(squad, windows);
            for (int i = 0; i < squad.Members.Length; i++)
            {
                var member = squad.Members[i];
                if (member.Model.Dead || member.Part.hitPoints <= 0 || FieldOperators.Detached(member)) continue;
                if(leaving&&(previousInside&(1<<i))==0)continue;
                var at = squad.transform.TransformPoint(pose[i]);
                member.Part.transform.position = at;
                MemberNavigation.Reseed(squad, i, at);
            }
        }
    }
}
