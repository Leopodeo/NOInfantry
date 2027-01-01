using System.Collections.Generic;using System.Linq;using UnityEngine;
namespace NOInfantry.Squads {
internal static class SquadSupply {
static readonly Dictionary<Squad,float> polls=new Dictionary<Squad,float>();
internal static void Reset(){polls.Clear();}
internal static int GunAmmo(Gun gun)
{
    int magazines=Mathf.Max(0,F.Get<int>(gun,"magazines"));
    // Native Gun reserves the magazine when reload begins. Its rounds are
    // still carried while the chamber is empty and the animation is playing.
    if(F.Get<float>(gun,"timeUntilReload")>0)magazines++;
    return Mathf.Max(0,F.Get<int>(gun,"bulletsLoaded"))+magazines*Mathf.Max(1,F.Get<int>(gun,"magazineCapacity"));
}
internal static bool Reachable(Squad s,Rearmer rearmer)
{
    if(s==null||s.Mode!=SquadMode.Ground||rearmer==null||rearmer.attachedUnit==null||rearmer.attachedUnit.disabled||
       rearmer.attachedUnit.HQ.Value!=s.Vehicle.HQ.Value||rearmer.Capacity<=0||rearmer.Range<=0)return false;
    var point=rearmer.GetPosition().ToLocalPosition();float radius=rearmer.Range;
    // Native logistics rearms one squad unit. A living crew member must
    // reach the real3D service envelope; an extended formation must not
    // require every soldier to fit inside a small ammunition container.
    foreach(var m in s.Members)
    {
        if(m.Model.Dead||m.Part.hitPoints<=0)continue;
        if((m.Part.transform.position-point).sqrMagnitude<=radius*radius)return true;
    }
    return false;
}
internal static void Tick(Squad s){if(s==null||!s.Server||s.Vehicle.disabled||s.Mode!=SquadMode.Ground)return;float at;if(polls.TryGetValue(s,out at)&&Time.time<at)return;polls[s]=Time.time+2;
 var stock=s.Fpv?.Stock??s.DroneTeam?.Stock;
 bool missing=false;
 var hq=s.Vehicle.HQ.Value as FactionHQ;
 if(hq!=null&&hq.RearmMissionController!=null)
 {
     bool care=false;
     foreach(var m in s.Members)
         if(m.Part&&m.Part.hitPoints<100&&SupplyCare.Eligible(m)){care=true;break;}
     if(care)foreach(var station in hq.RearmMissionController.Rearmers)
         if(SupplyCare.Service(s,station))break;
 }
 if(stock){stock.Refresh();missing=stock.GetAmmoTotal()<stock.GetFullAmmo();}
 foreach(var m in s.Members)
 {
     bool alive=!m.Model.Dead&&m.Part.hitPoints>0;
     for(int slot=0;slot<2;slot++)
     {
         var w=slot==0?m.Weapon:m.Secondary;
         if(w==null)continue;
         // The Davy and Green Light payloads are issued once at spawn.
         // A drone restock or a rifle refill must never re-enable them.
         bool oneUse=slot==0?m.Role==Role.Mortar&&s.Spec.Key==Crockett.Key:
             m.Role==Role.Demolition&&s.Spec.Key=="GREEN_LIGHT";
         w.Rearmable=alive&&!oneUse;
         if(!w.Rearmable)continue;
         if(w is Gun gun)gun.ammo=GunAmmo(gun);
         if(w.GetAmmoTotal()<w.GetFullAmmo())missing=true;
     }
 }
 foreach(var station in s.Vehicle.weaponStations){station.AssessAmmo();station.AccountAmmo();}
 if(missing&&hq!=null&&hq.RearmMissionController!=null)
 {
     foreach(var rearmer in hq.RearmMissionController.Rearmers)
     {
         if(!Reachable(s,rearmer))continue;
         int result=0;
         if(rearmer.ProcessRearmRequest(s.Vehicle,out result))
         {SquadNet.Dirty=true;InfantryDiagnostics.Event("native_footprint_rearm",s,"station="+rearmer.name+" native inventory/capacity transaction");return;}
     }
 }
 if(missing&&!s.Vehicle.HasRequestedRearm&&hq!=null&&hq.RearmMissionController!=null&&hq.RearmMissionController.IsServer){s.Vehicle.RequestRearm();InfantryDiagnostics.Event("native_rearm_requested",s,"primary/secondary ammunition missing; native logistics notified");}
 if(!missing&&s.Vehicle.HasRequestedRearm&&hq!=null&&hq.RearmMissionController!=null){hq.RearmMissionController.DeregisterNeedsRearm(s.Vehicle);s.Vehicle.HasRequestedRearm=false;}
}
}}
