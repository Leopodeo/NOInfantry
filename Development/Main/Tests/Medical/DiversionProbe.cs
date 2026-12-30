using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private fixture only. Pair with the integrity probe's real single-patient
// AI flight. Reject the first touchdown only at the final field check. No
// aircraft, passenger, economy, base ownership or pilot state is overwritten.
[BepInPlugin("leo.vcs.medicaldiversion","VCS rescue diversion and equipment check","1.0")]
[BepInDependency("leo.vcs.evacproof")]
public sealed class VcsDiversionCheck:BaseUnityPlugin
{
    static VcsDiversionCheck self;
    Harmony hooks;
    string reason="";
    bool kit,rounds,launcher,satchel,published,checking,denied,sealedCabin,diverted,delivered;
    int errors,attempts;
    float offset;
    Squad team;
    Aircraft a;
    InfantrySortiePlan oldPlan;
    GlobalPosition firstStop;

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        hooks=new Harmony("leo.vcs.medicaldiversion");
        hooks.Patch(AccessTools.Method(typeof(InfantryTransportPilotState),"TryRelease"),
            prefix:new HarmonyMethod(typeof(VcsDiversionCheck),nameof(Before)){priority=Priority.First},
            postfix:new HarmonyMethod(typeof(VcsDiversionCheck),nameof(After)));
        hooks.Patch(AccessTools.Method(typeof(VcsMedicalEvac),"ReceivingAt"),
            postfix:new HarmonyMethod(typeof(VcsDiversionCheck),nameof(NoField)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"kit",kit},{"gun",rounds},{"launcher",launcher},{"satchel",satchel},{"published",published},
        {"denied",denied},{"sealed",sealedCabin},{"diverted",diverted},{"delivered",delivered},
        {"attempts",attempts},{"offset",offset},{"errors",errors},{"reason",reason}
    };
    void Fail(Exception ex){if(errors++==0){reason=ex.GetBaseException().Message;Logger.LogError(ex);}}
    void LateUpdate()
    {
        if(!self||errors>0||delivered||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||
            !NetworkManagerNuclearOption.i.Server.Active)return;
        try
        {
            if(!kit&&VcsLink.Local&&GameManager.GetLocalPlayer<Player>(out var player)&&player)
                CheckKit(player,VcsLink.Local);
            if(!team||!a||!sealedCabin)return;
            if(!diverted)
            {
                if(team.Mode!=SquadMode.Carried||team.CarrierId!=a.persistentID.Id)
                    throw new Exception("Patient dismounted before diversion");
                if(VcsAirPolicy.Trip(a,out var next,out _,out _)&&next!=null&&next!=oldPlan)
                {
                    offset=ParaFlight.Horizontal(firstStop-next.Site).magnitude;
                    if(offset<55.9f||next.Method!=Insertion.Ground)
                        throw new Exception("Replacement order reused the rejected arrival area");
                    diverted=true;
                }
            }
            delivered=diverted&&team.Mode==SquadMode.Ground&&team.AliveCount==1&&
                team.Members.Any(m=>m.Part&&m.Part.hitPoints>99)&&!VcsMedicalEvac.Assigned(a);
        }
        catch(Exception ex){Fail(ex);}
    }

    static void Before(InfantryTransportPilotState __instance)
    {
        if(!self||self.errors>0||__instance.releaseStarted||__instance.method!=Insertion.Ground)return;
        if(self.oldPlan!=null){self.attempts++;return;}
        foreach(var s in Squad.Live)
        {
            if(!s||!s.Server||!s.Initialized||s.Mode!=SquadMode.Carried||
               s.Spec.Key!="PARA_SUPPLY"||s.AliveCount!=1)continue;
            VcsMedicalEvac.Status(s,out byte phase,out uint flight);
            if(phase!=(byte)VcsMedicalEvac.Stage.Returning||s.CarrierId!=flight||
               !new PersistentID{Id=flight}.TryGetUnit(out var unit)||unit is not Aircraft craft||
               !craft||craft.Player!=null||!Transport.GroundSafe(craft)||Transport.Fresh(craft).Length!=0||
               Transport.Carried(craft).Length!=1||!VcsAirPolicy.Trip(craft,out var plan,out _,out _)||
               plan!=__instance.plan)continue;
            self.team=s;self.a=craft;self.oldPlan=plan;self.firstStop=craft.GlobalPosition();
            self.checking=true;self.attempts++;
            break;
        }
    }
    static void NoField(ref Airbase __result)
    {
        if(self&&self.checking&&__result){__result=null;self.denied=true;}
    }
    static void After(InfantryTransportPilotState __instance)
    {
        if(!self||!self.checking||__instance.plan!=self.oldPlan)return;
        self.checking=false;
        self.sealedCabin=self.denied&&!__instance.releaseStarted&&self.team&&
            self.team.Mode==SquadMode.Carried&&self.team.CarrierId==self.a.persistentID.Id;
        if(!self.sealedCabin)self.Fail(new Exception("Single-patient release skipped or ignored the final field check"));
    }

    void CheckKit(Player player,Squad field)
    {
        // A separate short-lived squad allows an optional chute, a changed
        // magazine size, a partly processed reload and an empty charge bag.
        // Never change a live member of the main evacuation experiment.
        GroundVehicle original=null,clone=null;
        try
        {
            int index=Array.FindIndex(Catalog.Specs,s=>s.Key=="ASSAULT_SQUAD");
            original=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,
                (field.transform.position+Vector3.right*42).ToGlobalPosition(),Quaternion.identity,
                Vector3.zero,player.HQ,"Optional kit fixture",1f,false,null);
            var s=original.GetComponent<Squad>();
            s.Initialize();
            ParachuteKit.Equip(s);
            if(!s.OptionalParachutes)throw new Exception("Optional kit was not equipped on the source");
            var gun=(Gun)s.Members.First(m=>m.Role==Role.Rifle).Weapon;
            F.Set(gun,"magazineCapacity",19);F.Set(gun,"maxMagazines",2);
            F.Set(gun,"bulletsLoaded",0);F.Set(gun,"magazines",1);
            F.Set(gun,"reloadTime",5.75f);F.Set(gun,"timeUntilReload",1.625f);
            gun.ammo=SquadSupply.GunAmmo(gun);
            var weapons=s.Members.SelectMany(m=>new[]{m.Weapon,m.Secondary});
            var missile=weapons.OfType<MissileLauncher>().First();
            F.Set(missile,"maxAmmo",3);missile.ammo=1;
            var charges=weapons.OfType<DemolitionWeapon>().First();
            charges.SetCapacity(4);charges.ammo=0;

            var type=AccessTools.Inner(typeof(VcsMedicalEvac),"Flight");
            var record=Activator.CreateInstance(type,true);
            AccessTools.Field(type,"Squad").SetValue(record,s);
            AccessTools.Field(type,"Requester").SetValue(record,player);
            AccessTools.Field(type,"Side").SetValue(record,player.HQ);
            uint mask=0;
            foreach(var m in s.Members)
            {
                if(m.Role==Role.Sniper)continue;
                mask|=1u<<m.RuntimeIndex;
                m.Part.hitPoints=35f;
            }
            object[] args={record,mask,null};
            var split=(Squad)AccessTools.Method(typeof(VcsMedicalEvac),"Split").Invoke(null,args);
            clone=(GroundVehicle)args[2];
            if(!split||!split.OptionalParachutes||!ParachuteKit.Available(split))
                throw new Exception("Split soldier lost optional parachutes");
            var last=MagazineLayout.For(split,true);
            published=last!=null&&last[9]==1&&SquadState.Capture(split).OptionalParachutes&&split.PushWeaponState;
            for(int i=0;i<s.Members.Length;i++)
            {
                if((mask&(1u<<i))==0)continue;
                var src=s.Members[i];var dst=split.Members[i];
                Compare(src.Weapon,dst.Weapon,gun,missile,charges);
                Compare(src.Secondary,dst.Secondary,gun,missile,charges);
            }
            kit=rounds&&launcher&&satchel&&published;
            if(!kit)throw new Exception("Missing fixture slot or native publication");
        }
        finally
        {
            if(clone)Spawner.i.ServerObjectManager.Destroy(clone.gameObject);
            if(original)Spawner.i.ServerObjectManager.Destroy(original.gameObject);
        }
    }
    void Compare(Weapon src,Weapon dst,Gun gun,MissileLauncher missile,DemolitionWeapon charges)
    {
        if(!src&&!dst)return;
        if(!src||!dst||src.GetType()!=dst.GetType()||src.GetFullAmmo()!=dst.GetFullAmmo())
            throw new Exception("Split soldier lost issued capacity");
        if(src is Gun from&&dst is Gun to)
        {
            foreach(var key in new[]{"magazineCapacity","maxMagazines","bulletsLoaded","magazines"})
                if(F.Get<int>(from,key)!=F.Get<int>(to,key))throw new Exception("Changed "+key);
            foreach(var key in new[]{"timeUntilReload","reloadTime"})
                if(F.Get<float>(from,key)!=F.Get<float>(to,key))throw new Exception("Changed "+key);
            if(SquadSupply.GunAmmo(from)!=SquadSupply.GunAmmo(to)||to.ammo!=SquadSupply.GunAmmo(to))
                throw new Exception("Split soldier gained or lost rounds");
            if(from==gun)rounds=to.ammo==38;
        }
        else
        {
            if(src.ammo!=dst.ammo)throw new Exception("Split soldier's finite store was refilled");
            if(src==missile)launcher=dst.ammo==1&&dst.GetFullAmmo()==3;
            if(src==charges)satchel=dst.ammo==0&&dst.GetFullAmmo()==4;
        }
    }
}
