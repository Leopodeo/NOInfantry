using System;
using System.Linq;
using NOInfantry.Squads;
using UnityEngine;

// A deterministic collision test in the operator sequence, and a separate
// hands-off case where both the FPV unit and the opposing battery use real AI.
public sealed partial class VcsPeerTest
{
    uint aiId;
    bool ai,wingModel,velocity,detected,locked,fired,hitByBattery,cleared,bulletDamage;
    GroundVehicle battery;
    WeaponStation defense;
    TrackingInfo objective;
    int initialAmmo;
    float reportAt;
    Aircraft automated;
    TargetDetector optic;

    uint seenHost;
    GlobalPosition observedStart,aiStart;
    bool observed,duplicate,leaked,hostGone;
    void SpectatorFrame()
    {
        if(Own||team.Server)throw new Exception("Observer should be a non-operating client");
        leaked|=VcsFpv.Find(team)?.Active==true;
        int n=0;
        foreach(var a in UnitRegistry.allAircraft)
        {
            if(!a||a.disabled||a.NetworkHQ!=team.Vehicle.NetworkHQ||!ReconDroneAirframe.IsFpv(a))continue;
            n++;
            if(!a.Player&&a.rb&&a.rb.isKinematic&&a.persistentID.IsValid)
            {
                if(seenHost==0)
                {
                    seenHost=a.persistentID.Id;
                    observedStart=a.GlobalPosition();
                    Logger.LogInfo($"Observer received native FPV #{seenHost}");
                }
                // Kinematic observer replicas need not expose the host's .speed field.
                // Measure world displacement directly, including across origin shifts.
                observed|=a.persistentID.Id==seenHost&&(a.GlobalPosition()-observedStart).sqrMagnitude>36f;
            }
        }
        duplicate|=n>1;
        if(observed&&n==0)hostGone=!new PersistentID{Id=seenHost}.TryGetUnit(out var unit)||!unit;
    }

    void ShootDrone(ReconDroneAirframe frame,Vector3 centre)
    {
        // Aim a single unmodified infantry projectile along a short known-clear
        // line. Do not call TakeDamage or set hit points/disabled directly.
        var rifle=team.Members.Select(m=>m.Weapon as Gun).First(g=>g&&g.info&&g.info.blastDamage<=0f);
        var muzzle=new GameObject("FPV native projectile test").transform;
        try
        {
            muzzle.SetPositionAndRotation(centre-Vector3.right,Quaternion.LookRotation(Vector3.right));
            var sim=BulletSim.Create(team.Vehicle,rifle,null);
            sim.AddBullet(muzzle,Vector3.right*rifle.info.muzzleVelocity,0,1,false,.01f,Color.white,0,null);
            Logger.LogInfo($"Native rifle shot at #{frame.Aircraft.persistentID.Id} with {rifle.info.shortName}");
        }
        finally{Destroy(muzzle.gameObject);}
    }

    static void Found(TargetDetector __instance,Unit __0)
    {
        if(!self||self.seen!=30||!self.team||!self.team.Server||!__instance||!__0)return;
        if(__0==self.battery&&ReconDroneAirframe.IsFpv(__instance.GetAttachedUnit())&&
           NativeContacts.KnownEnemy(self.team.Vehicle.NetworkHQ,self.battery))
            self.detected=true;
    }
    static void Damaged(UnitPart __instance,PersistentID __5)
    {
        if(!self||!self.team||!self.team.Server||!__instance||
           !ReconDroneAirframe.IsFpv(__instance.parentUnit))return;
        if(self.hit&&self.F?.AirframeId==__instance.parentUnit.persistentID.Id)
            self.bulletDamage=true;
        if(self.seen!=30||!self.battery||__5!=self.battery.persistentID||
           __instance.parentUnit.persistentID.Id!=self.aiId)return;
        self.hitByBattery=true;
        self.Logger.LogInfo($"C-RAM hit native FPV #{self.aiId} with {self.defense.WeaponInfo.shortName}, HP={__instance.hitPoints}, lost={__instance.parentUnit.disabled}");
    }

    void PlaceBattery()
    {
        var faction=team.Vehicle.NetworkHQ;
        var enemy=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase)
            .Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=faction);
        bool wing=team.Fpv.Wing;
        var model=Encyclopedia.i.vehicles.First(x=>x.jsonKey==(wing?"Truck2-M":"CRAMTrailer1"));
        var here=team.Vehicle.transform.position+Vector3.up*8f;
        for(int n=0;n<128;n++)
        {
            float angle=-.14f-.0225f*(n%16),range=(wing?940f:1350f)-(wing?44f:95f)*(n/16);
            var site=new GlobalPosition(27914f+range*Mathf.Cos(angle),139f,-19320f+range*Mathf.Sin(angle));
            if(!SquadCommandUI.TryMapGround(site,out var ground))continue;
            ground.y+=.16f;
            if(!ShotPath.Segment(here,ground.ToLocalPosition()+Vector3.up*3f,team.Vehicle,null))continue;
            var facing=Quaternion.Euler(0,Mathf.Atan2(-Mathf.Cos(angle),-Mathf.Sin(angle))*Mathf.Rad2Deg,0);
            battery=Spawner.i.SpawnVehicle(model.unitPrefab,ground,facing,Vector3.zero,enemy,"FPV battery",1,true,null);
            if(!battery||!battery.rb)throw new Exception("Could not spawn AI test vehicle");
            if(wing)
            {
                battery.rb.constraints=RigidbodyConstraints.FreezeAll;
                objective=new TrackingInfo(battery);
                Logger.LogInfo($"Stationary vehicle #{battery.persistentID.Id} at {range} m for AI wing check");
                return;
            }
            defense=battery.GetComponentsInChildren<Turret>(true)
                .SelectMany(t=>NOInfantry.Squads.F.Get<WeaponStation[]>(t,"weaponStations")).First(s=>s.WeaponInfo.gun);
            initialAmmo=defense.Ammo;
            objective=new TrackingInfo(battery);
            Logger.LogInfo($"Native C-RAM #{battery.persistentID.Id} at {range} m, ammo={initialAmmo}, weapon={defense.WeaponInfo.shortName}");
            return;
        }
        throw new Exception("No unobstructed ground vehicle site at Sandrift");
    }

    void InterceptionFrame()
    {
        if(Own||VcsLink.Assignment(team)!=0)throw new Exception("AI test team under direct control");
        if(team.Server)
        {
            if(objective==null)PlaceBattery();
            if((!battery||battery.disabled)&&!team.Fpv.Wing)throw new Exception("C-RAM failed to intercept incoming FPV");
            if((!battery||battery.disabled)&&aiId==0)throw new Exception("Lost test vehicle before dispatch");
            // Provide the launching faction with an initial objective only.
            // No contact, aim or damage is injected on the defending side.
            if(aiId==0&&Time.time>=reportAt)
            {
                objective.UpdateInfo(battery.GlobalPosition());
                objective.lastSpottedTime=Time.timeSinceLevelLoad;
                team.Vehicle.NetworkHQ.trackingDatabase[battery.persistentID]=objective;
                reportAt=Time.time+.2f;
            }
            if(!team.Fpv.Wing)fired|=defense.Ammo<initialAmmo;
        }
        if(aiId==0&&team.Fpv.InFlight)
        {
            foreach(var a in UnitRegistry.allAircraft)
            {
                if(!a||a.disabled||a.NetworkHQ!=team.Vehicle.NetworkHQ||!ReconDroneAirframe.IsFpv(a))continue;
                if(automated)throw new Exception("Duplicate native FPV in AI test");
                automated=a;
            }
            if(automated)
            {
                aiId=automated.persistentID.Id;
                aiStart=automated.GlobalPosition();
                optic=automated.GetComponentsInChildren<TargetDetector>(true)
                    .Single(d=>!(d is Radar)&&d.GetVisualRange()>0);
                Logger.LogInfo($"Native AI FPV #{aiId} on {(team.Server?"host":"client")}");
            }
        }
        if(aiId!=0&&automated&&!automated.disabled&&team.Fpv.InFlight)
        {
            if(team.Fpv.Wing!=ReconDroneAirframe.IsWing(automated))throw new Exception("Wrong native airframe variant");
            ai|=!automated.Player&&team.Fpv.Left==team.Fpv.Maximum-1&&automated.rb&&automated.rb.isKinematic&&automated.persistentID.IsValid;
            wingModel|=ai&&team.Fpv.Wing&&(automated.GlobalPosition()-aiStart).sqrMagnitude>100f;
            if(team.Server)
            {
                var physical=DroneWeaponVelocity.Read(automated.rb);
                velocity|=physical.magnitude>8f&&(physical-optic.GetVelocity()).sqrMagnitude<.001f;
                if(!team.Fpv.Wing)locked|=NativeContacts.KnownEnemy(battery.NetworkHQ,automated);
            }
            if(!GameManager.IsHeadless&&DynamicMap.i)
                contact|=DynamicMap.i.TryGetIcon(automated,out var icon)&&icon!=null;
        }
        if(ai&&!team.Fpv.InFlight&&(!automated||automated.disabled))
        {
            cleared=!new PersistentID{Id=aiId}.TryGetUnit(out var unit)||!unit;
            if(team.Server)team.HoldFire=true;
        }
        if(Time.unscaledTime>=next)
        {
            next=Time.unscaledTime+1f;
            Logger.LogInfo($"AI FPV host={team.Server} #{aiId}, flight={team.Fpv.InFlight}, stock={team.Fpv.Left}, sensor={detected}, native velocity={velocity}, tracked by C-RAM={locked}, rounds={initialAmmo-(defense?.Ammo??0)}, struck={hitByBattery}, gone={cleared}");
        }
    }
}
