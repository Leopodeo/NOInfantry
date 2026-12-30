using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static class MarisShelterChecks
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath,"maris037.txt");
        private static void Record(string line) => File.AppendAllText(Report,line+"\n");
        private static void Check(bool condition,string error)
        {
            if(!condition)throw new InvalidOperationException(error);
        }

        private static async UniTask WaitFor(Func<bool> ready,Func<string> error,float seconds)
        {
            float until=Time.realtimeSinceStartup+seconds;
            while(!ready()&&Time.realtimeSinceStartup<until)await UniTask.Yield();
            Check(ready(),error());
        }

        private static Vector3 FindStandPoint(MapBuilding[] buildings,string group,int count,float minimum,MapBuilding ignore,
            out MapBuilding selected)
        {
            int samples=0,onGround=0,modelHits=0,otherBuilding=0,tooSmall=0;
            foreach(var building in buildings)
            {
                if(building==ignore||building.name.IndexOf(group,StringComparison.OrdinalIgnoreCase)<0)continue;
                foreach(var collider in building.GetComponentsInChildren<Collider>())
                {
                    if(collider.gameObject.layer!=PhysicsLayers.Statics)continue;
                    var bounds=collider.bounds;
                    for(int i=0;i<16;i++)
                    {
                        var direction=Quaternion.Euler(0f,17f+i*22.5f,0f)*Vector3.forward;
                        var edge=Vector3.Dot(new Vector3(Mathf.Abs(direction.x),0,Mathf.Abs(direction.z)),bounds.extents);
                        var sample=bounds.center+direction*(edge+minimum);
                        sample.y=bounds.max.y+6f;
                        samples++;
                        if(!Physics.Raycast(sample,Vector3.down,out var terrain,bounds.size.y+55f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
                            terrain.collider.GetComponentInParent<MapBuilding>()!=null||terrain.normal.y<.85f)continue;
                        onGround++;
                        var stand=terrain.point+Vector3.up*.04f;
                        var origin=stand+Vector3.up*1.1f;
                        if(collider.Raycast(new Ray(origin,(bounds.center-origin).normalized),out _,100f))modelHits++;
                        if(!UrbanShelter.TryFind(stand,count,out var chosen,out _))
                        {
                            if(UrbanShelter.TryFind(stand,2,out _,out _))tooSmall++;
                            continue;
                        }
                        if(chosen!=building){otherBuilding++;continue;}
                        selected=chosen;
                        return stand;
                    }
                }
            }
            Record($"Missing {group}: samples={samples}, ground={onGround}, model hit={modelHits}, other eligible building={otherBuilding}, only small squad={tooSmall}.");
            selected=null;
            return default;
        }

        internal static async UniTask Run(FactionHQ hq,FactionHQ other,float fixtureY)
        {
            File.WriteAllText(Report,"Maris civilian scenery, embarked map markers and ground hatch motion.\n");
            var airbase=Object.FindObjectsOfType<Airbase>().FirstOrDefault(site=>
                (site.SavedAirbase?.DisplayName??site.name).IndexOf("Maris",StringComparison.OrdinalIgnoreCase)>=0);
            Check(airbase!=null,"The Terrain1 fixture did not load Maris Airport.");
            var center=F.Get<Transform>(airbase,"center").position;
            var allBuildings=Object.FindObjectsOfType<MapBuilding>();
            Record($"Maris center {center:F0}; total map buildings {allBuildings.Length}");
            var buildings=allBuildings.Where(b=>(b.transform.position-center).sqrMagnitude<14500f*14500f)
                .OrderBy(b=>(b.transform.position-center).sqrMagnitude).ToArray();
            foreach(var group in allBuildings.Where(UrbanShelter.IsCityBuilding).GroupBy(b=>b.name.TrimEnd('0','1','2','3','4','5','6','7','8','9')).OrderByDescending(g=>g.Count()).Take(35))
                Record($"CITY {group.Key} {group.Count()} nearMs={(group.Min(b=>Vector3.Distance(b.transform.position,center))):F0}");
            int standard=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="STANDARD_SQUAD");
            int count=Catalog.Specs[standard].Members.Length;
            var suburb=FindStandPoint(buildings,"residential",count,7f,null,out var house);
            var city=FindStandPoint(buildings,"highrise",count,24f,house,out var tower);
            await CheckGroundHatchAndMap(hq,fixtureY);
            Check(house!=null&&tower!=null,$"Failed to find real Maris approaches: suburb={house?.name}, highrise={tower?.name}.");
            Record($"Selected {house.name} at {suburb:F1} and {tower.name} at {city:F1}.");
            var near=IndirectChecks068.Spawn(standard,suburb,hq);
            var far=IndirectChecks068.Spawn(standard,city,hq);
            Check(!near.AutonomousObjectives&&!far.AutonomousObjectives,"Idle setup accidentally follows objectives.");
            bool sawWalk=false;
            var houseTrace=new UrbanShelter.EntryTrace(near,"residential");
            var towerTrace=new UrbanShelter.EntryTrace(far,"tower");
            await WaitFor(()=>{
                houseTrace.Sample(Record);
                towerTrace.Sample(Record);
                sawWalk|=far.Combat.WalkingToCover;
                return near.ShelterSlots!=null&&far.ShelterSlots!=null;
            },()=>$"Idle shelter failed: suburb={near.ShelterBuilding?.name}, highrise={far.ShelterBuilding?.name}, walking={sawWalk}, destination={far.HasDestination}, settled={far.SettledIdle}.",36f);
            Check(near.ShelterBuilding==house&&far.ShelterBuilding==tower&&sawWalk,"Maris shelter used an unexpected building or skipped the distant walk.");
            Record($"PASS: idle squads with objective-following off occupied {house.name} and walked to {tower.name} on Terrain1.");
            foreach(var group in new[]{near,far})
            {
                int countInside=Enumerable.Range(0,group.Members.Length).Count(i=>UrbanShelter.Inside(group,i));
                Record($"Idle occupation {group.ShelterBuilding.name} {countInside}/{group.Members.Length}.");
                if(Environment.GetCommandLineArgs().Contains("--infantry-full-occupation"))
                    Check(countInside==group.Members.Length,$"Idle entrance at {group.ShelterBuilding.name} left {group.Members.Length-countInside} behind.");
            }
            Check(AirborneTracking.PresentationPosition(near.Vehicle,out var centerInside,out _)&&
                Vector3.Distance(centerInside,near.transform.position)>1f&&
                AirborneTracking.FollowPosition(near.transform)==centerInside,
                "The spectator still followed the old exterior squad root.");
            var native=DynamicMap.i;
            Check(native.TryGetOrAddIcon(near.Vehicle,out var icon)&&icon!=null,"The native map did not supply the near icon.");
            icon.UpdateIcon(1f,1f,native.transform,true);
            var image=F.Get<UnityEngine.UI.Image>(icon,"iconImage");
            var badge=image.transform.Find("Sheltered infantry");
            Check(badge!=null&&badge.gameObject.activeSelf&&
                F.Get<Vector3>(icon,"globalPosition")==centerInside.ToGlobalPosition().AsVector3(),
                "The native marker did not move to shelter or show its house badge.");
            var mark=badge.GetComponent<OccupiedMapBadge>();
            var imageSize=image.rectTransform.rect.size;
            var firstWidth=mark==null?0f:mark.rectTransform.rect.width;
            Check(firstWidth>0f&&!mark.raycastTarget&&badge.childCount==0&&
                Mathf.Abs(firstWidth-Mathf.Min(imageSize.x,imageSize.y)*.48f)<.01f,
                "The occupied mark should be one background-free, proportionate graphic.");
            icon.UpdateIcon(1f,3f,native.transform,true);
            Check((badge.localScale-Vector3.one).sqrMagnitude<.0001f&&
                Mathf.Abs(mark.rectTransform.rect.width-firstWidth)<.01f,
                "Native zoom introduced a second scale on the house badge.");
            Record("PASS: native occupied-house indicator is background-free and inherits the marker zoom.");
            UrbanShelter.Exit(near);
            icon.UpdateIcon(1f,1f,native.transform,true);
            Check(!badge.gameObject.activeSelf&&AirborneTracking.FollowPosition(near.transform)==near.transform.position,
                "The sheltered presentation persisted after exit.");
            Record("PASS: native map and orbit tracking follow the occupied building and return to normal on exit.");
            // The first team must release its reserved residential building
            // while the combat fixture assigns a new unit to the same facade.
            near.Vehicle.DisableUnit();
            if(Environment.GetCommandLineArgs().Contains("--infantry-full-occupation"))
            {
                var markOutside=city.ToGlobalPosition();
                Check(GroundMovement.SetDestination(far,markOutside,true),"High-rise move order was rejected.");
                var before=far.Members.Select(m=>m.Part.transform.position.ToGlobalPosition()).ToArray();
                var start=Time.time;
                int steps=0;
                while((far.Passage!=null||far.ShelterSlots!=null||far.ExitBlocked)&&Time.time-start<16f)
                {
                    await UniTask.Yield(PlayerLoopTiming.LastFixedUpdate);
                    for(int i=0;i<before.Length;i++)
                    {
                        var foot=far.Members[i].Part.transform.position.ToGlobalPosition();
                        Check((foot-before[i]).magnitude<.10f+Time.fixedDeltaTime*8f,
                            $"Member {i} jumped when leaving the tower.");
                        before[i]=foot;
                    }
                    steps++;
                }
                Check(steps>1&&far.Passage==null&&far.ShelterSlots==null&&!far.ExitBlocked&&
                    !UrbanShelter.HasReservation(tower)&&far.ManualDestination,"High-rise exit timed out or lost its order.");
                await WalkerMissionChecks.ConfirmEvacuation(far,markOutside,tower,null);
                Record($"PASS: all {before.Length} left the high-rise and returned to their original street under one order.");
            }
            await CheckContactHold(hq,other,fixtureY);
            await CheckBuildingAndCover(hq,other,house,suburb,standard);


        }

        private static async UniTask CheckBuildingAndCover(FactionHQ own,FactionHQ other,MapBuilding house,Vector3 suburb,int standard)
        {
            var away=ParaFlight.Horizontal(suburb-house.transform.position).normalized;
            var side=Vector3.Cross(Vector3.up,away);
            bool checkDamage=Environment.GetCommandLineArgs().Contains("--infantry-loss-mixed");
            float intact=checkDamage?UrbanLossChecks.BeforeArrival(house,Report):0f;
            var team=IndirectChecks068.Spawn(standard,suburb,own);
            var hostile=IndirectChecks068.Spawn(standard,suburb+away*57f,other);
            for(int i=-1;i<=1;i+=2)
            {
                var point=suburb+away*3f+side*(i*4.8f);
                if(WalkSurface.Ground(point,team.Vehicle,null,.04f,out var floor))
                    SoldierCoverChecks.LowCover(floor+Vector3.up*.62f,new Vector3(3.2f,1.24f,2.1f));
            }
            team.AutonomousObjectives=true;
            bool available=UrbanShelter.TryFind(suburb,team.Members.Length,out var candidate,out _);
            Record($"Mixed combat setup: shelter available={available}, nearest={candidate?.name}.");
            await UniTask.Delay(180);Physics.SyncTransforms();
            var part=team.Members[0].Part;
            part.TakeDamage(2f,0f,1f,0f,0f,hostile.Vehicle.persistentID);
            part.TakeDamage(2f,0f,1f,0f,0f,hostile.Vehicle.persistentID);
            Record($"Reaction: {UrbanShelter.Description(team)}, available={available}, nearest={candidate?.name}, pressure={team.Combat.UnderFire}, first cover={string.Join(",",team.Combat.CoverPoses??Array.Empty<byte>())}, free={string.Join(",",team.Members.Select(m=>WalkSurface.Free(m.Part.transform.position,team.Vehicle,null)))}.");
            await WaitFor(CityCombatChecks044.Monitor(team,"split",()=>team.ShelterSlots!=null&&team.ShelterCoverPoses!=null),
                ()=>$"City squad did not split. Building={team.ShelterBuilding?.name}, approach={UrbanShelter.IsApproaching(team)}, separate cover={team.Combat.CoverFeet!=null}, under fire={team.Combat.UnderFire}.",15f);
            for(int i=0;i<team.Members.Length;i++)
                if(!UrbanShelter.Inside(team,i))
                    Check(WalkSurface.Free(team.Members[i].Part.transform.position,team.Vehicle,null),$"Outdoor member {i} was still touching a solid prop.");
            int indoors=Enumerable.Range(0,team.Members.Length).Count(i=>UrbanShelter.Inside(team,i));
            Check(indoors>0&&indoors<team.Members.Length,"The split occupied no building or put everyone inside.");
            Record($"PASS: {indoors} of {team.Members.Length} soldiers occupied the building, with the others clear of solid scenery outside.");
            if(checkDamage)
            {
                Check(team.ShelterBuilding==house,"The group did not use the pre-damaged house.");
                UrbanLossChecks.Standing(team,Report,intact);
                await UrbanLossChecks.Collapse(team,Report,false);
                return;
            }
            var positions=team.Members.Select(m=>m.Part.transform.position).ToArray();
            var inside=Enumerable.Range(0,team.Members.Length).Select(i=>UrbanShelter.Inside(team,i)).ToArray();
            foreach(var member in team.Members.Where((m,i)=>inside[i]))
                member.Part.TakeDamage(1000f,0f,0f,0f,0f,hostile.Vehicle.persistentID);
            Check(team.Combat.UnderFire&&team.AliveCount>0,"The mixed-shelter casualty setup lost the squad or pressure.");
            await WaitFor(()=>team.ShelterSlots==null&&team.ShelterBuilding==null,
                ()=>"Outdoor survivors kept the building reservation after every indoor casualty.",1.8f);
            Check(team.Members.Where((m,i)=>!inside[i]).All(m=>
                    Vector3.Distance(m.Part.transform.position,positions[Array.IndexOf(team.Members,m)])<.8f),
                "Releasing the building displaced an outdoor survivor.");
            Record("PASS: after the last indoor casualty, the building reservation cleared and outdoor survivors kept their positions.");
            GroundMovement.SetDestination(team,(suburb+side*22f).ToGlobalPosition(),true);
            Check(team.ShelterSlots==null&&team.ShelterCoverPoses==null,"Moving out left an occupied building.");
        }

        private static async UniTask CheckContactHold(FactionHQ own,FactionHQ other,float y)
        {
            int rifle=Array.FindIndex(Catalog.Specs,s=>s.Key=="RIFLE_SQUAD");
            var point=new Vector3(165f,y+.08f,50f);
            var team=IndirectChecks068.Spawn(rifle,point,own);
            var hostile=IndirectChecks068.Spawn(rifle,point+Vector3.forward*95f,other);
            hostile.HoldFire=true;
            team.HoldFire=false;
            IndirectChecks068.Observe(own,hostile.Vehicle);
            team.AutonomousObjectives=true;
            var order=(point+Vector3.forward*155f).ToGlobalPosition();
            Check(GroundMovement.SetDestination(team,order),"Autonomous exercise could not issue its route.");
            await WaitFor(()=>{
                F.Set(team.Members[0].Turret,"target",hostile.Vehicle);
                return team.Combat.PausedAdvance&&team.WalkingSpeed<.1f;
            },()=>$"Active ground contact did not hold. target={team.Members[0].Turret.GetTarget()?.unitName}, underFire={team.Combat.UnderFire}, walking={team.WalkingSpeed:F1}, coverWalk={team.Combat.WalkingToCover}, shelter={team.ShelterSlots!=null}, mayMove={InfantryCombat.CanMove(team)}.",6f);
            Check(team.Destination==order&&team.HasDestination,"The combat hold lost its original objective.");
            hostile.Vehicle.DisableUnit();
            float releasedAt=Time.time,nextSample=Time.time;
            await WaitFor(()=>{
                if(Time.time>=nextSample)
                {
                    nextSample=Time.time+1;
                    var contact=team.Members[0].Turret?.GetTarget();
                    Record($"Contact gone +{Time.time-releasedAt:F2}s: moving={team.WalkingSpeed:F2} goal={team.HasDestination} paused={team.Combat.PausedAdvance} pressure={team.Combat.UnderFire} active={team.EngagementPause.Active} target={contact?.unitName} disabled={contact?.disabled} posts={team.Combat.CoverFeet!=null} offset={team.Combat.CoverOffset} stalled={MemberNavigation.StalledCount(team)}.");
                }
                return !team.Combat.PausedAdvance&&team.WalkingSpeed>.2f;
            },()=>"Squad never resumed its route after the contact was lost.",9f);
            Check(team.Destination==order,"The squad resumed toward the wrong destination.");
            Record("PASS: actual turret contact paused an advancing squad without an incoming hit, and its original route resumed when the contact cleared.");
        }

        private static async UniTask CheckGroundHatchAndMap(FactionHQ hq,float y)
        {
            var carrier=Spawner.i.SpawnVehicle(Encyclopedia.i.vehicles.First(d=>d.jsonKey=="6x6_1_APC").unitPrefab,
                new Vector3(30f,y+1.4f,30f).ToGlobalPosition(),Quaternion.identity,Vector3.zero,hq,
                "Maris map and rear hatch fixture",1f,true,null);
            UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            await WaitFor(()=>GroundTransport.Passenger(carrier)!=null,()=>"Native APC did not receive its squad.",5f);
            var squad=GroundTransport.Passenger(carrier);
            var native=DynamicMap.i;
            native.Maximize();
            F.Set(native,"HQ",hq);
            Check(native.TryGetOrAddIcon(squad.Vehicle,out var marker)&&marker!=null,"The native map did not supply the squad icon.");
            marker.UpdateIcon(1f,1f,native.transform,true);
            native.SelectIcon(squad.Vehicle);
            var markerGroup=marker.GetComponent<CanvasGroup>();
            Check(markerGroup!=null&&markerGroup.alpha==0f&&!markerGroup.blocksRaycasts&&!F.Get<bool>(marker,"isSelected"),
                "Embarked infantry remained visible or selectable.");
            var hatch=carrier.GetComponent<GroundTransportHatch>();
            Check(hatch!=null&&hatch.Fraction==0f,"APC hatch did not start closed.");
            Record("PASS: an actual native tactical-map icon and selection stayed hidden for an embarked squad.");

            await UniTask.Delay(300);
            GroundTransport.Unload(carrier,out bool started);
            Check(started,"Open rear lane did not accept dismount.");
            await WaitFor(()=>squad.Mode==SquadMode.Deploying,()=>"Dismount never entered the hatch-opening stage.",7f);
            await WaitFor(()=>hatch.Fraction>.15f,()=>"The rear hatch did not start moving.",3f);
            Check(squad.Deployment!=null&&!squad.Deployment.Outside(0),"The first passenger left while the hatch was still opening.");
            await WaitFor(()=>hatch.Fraction>.96f,()=>"The rear hatch never opened fully.",3f);
            await WaitFor(()=>squad.Mode==SquadMode.Ground,()=>"Dismount did not complete.",20f);
            // 0.35 can recycle map icons while units change presentation mode.
            Check(native.TryGetOrAddIcon(squad.Vehicle,out marker)&&marker!=null,"Missing deployed map icon.");
            marker.UpdateIcon(1f,1f,native.transform,true);
            markerGroup=marker.GetComponent<CanvasGroup>();
            Check(marker.gameObject.activeSelf&&(markerGroup==null||markerGroup.alpha>0f),"The native map icon did not return after dismount.");
            await WaitFor(()=>hatch.Fraction<.02f,()=>"The hatch did not close after the last passenger.",5f);
            Record("PASS: a stock APC opened before egress, closed after clearance, and restored the deployed native map marker.");
        }
    }

    internal static partial class UrbanShelter
    {
        // Used only by the Maris test. Record each step so a partly occupied
        // building cannot disguise people stuck at its front wall.
        internal sealed class EntryTrace
        {
            private readonly Squad group;
            private readonly string label;
            private float next;
            private int last=-1;
            internal EntryTrace(Squad squad,string name){group=squad;label=name;}
            internal void Sample(Action<string> log)
            {
                if(group.ShelterSlots!=null)
                {
                    if(last!=3)log($"Entry {label} inside=0x{group.ShelterInsideMask:X}.");
                    last=3;
                    return;
                }
                if(group.Passage!=null)
                {
                    if(last!=2)log($"Entry {label} crossing=0x{group.Passage.Mask:X}.");
                    last=2;
                    return;
                }
                if(!approaches.TryGetValue(group,out var a)){last=0;return;}
                if(last==1&&Time.time<next)return;
                last=1;
                next=Time.time+.5f;
                var line=a.Windows;line.Center=a.WindowCenter.ToLocalPosition();
                var text=new System.Text.StringBuilder();
                ushort arrived=0;
                for(int i=0;i<group.Members.Length;i++)
                {
                    if(!Alive(group,i))continue;
                    var planned=a.Feet[i].ToLocalPosition();
                    var actual=group.Members[i].Part.transform.position;
                    float dist=Vector3.Distance(actual,planned);
                    var room=a.Rooms[i].ToLocalPosition();
                    bool ok=OutsidePoint(group,line,room,i,0f,out var floor);
                    bool clear=ClearThreshold(group,a.Building,planned,room,out var obstruction);
                    if(dist<=.235f)arrived|=(ushort)(1<<i);
                    text.Append($" {i}={dist:F2}/{line.Slot(room,group.Members.Length,i)}");
                    if(!ok||Vector3.Distance(planned,floor)>.02f)text.Append("!floor");
                    if(!clear)text.Append("!door-"+(obstruction.collider?obstruction.collider.name:"origin"));
                    if(Mathf.Abs(room.y-line.Center.y+1.11f)>.05f)text.Append($"!floorAdj{room.y-line.Center.y+1.11f:F2}");
                    if(!LaneClear(group,a.Indoors,planned,room))text.Append("!person");
                    if(Mathf.Abs(planned.y-actual.y)>.15f)text.Append($"!dy{actual.y-planned.y:F2}");
                }
                log($"Entry {label} left={a.Expires-Time.time:F2} plan=0x{a.Indoors:X} ready=0x{arrived:X}{text}");
            }
        }
    }
}
