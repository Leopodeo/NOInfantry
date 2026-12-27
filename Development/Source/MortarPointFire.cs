using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // No fake target Unit: native gun ammo/reloads/projectiles plus a copied
    // native shell aimpoint. A three-shell mission counts actual emissions.
    internal static class MortarPointFire
    {
        private sealed class Budget{internal float Until;internal int Count;}
        private static readonly Dictionary<INetworkPlayer,Budget> requests=new Dictionary<INetworkPlayer,Budget>();
        private static readonly Dictionary<Missile,GlobalPosition> shots=new Dictionary<Missile,GlobalPosition>();
        private static Gun emitting,ballistic;private static int beforeAmmo;private static bool confirmed;
        private static GlobalPosition emissionPoint;
        internal static byte[] Encode(uint id,GlobalPosition point,byte remaining=3)
        {using(var s=new MemoryStream())using(var w=new BinaryWriter(s)){w.Write(id);w.Write(point.x);w.Write(point.y);w.Write(point.z);w.Write(remaining);return s.ToArray();}}
        private static bool Decode(byte[] data,out uint id,out GlobalPosition point,out byte remaining)
        {
            id=0;point=default(GlobalPosition);remaining=0;if(data==null||data.Length!=17)return false;
            id=BitConverter.ToUInt32(data,0);float x=BitConverter.ToSingle(data,4),y=BitConverter.ToSingle(data,8),z=BitConverter.ToSingle(data,12);remaining=data[16];
            if(id==0||remaining>3||!Finite(x)||!Finite(y)||!Finite(z))return false;
            point=new GlobalPosition(x,y,z);return true;
        }
        private static bool Finite(float n)=>!float.IsNaN(n)&&!float.IsInfinity(n)&&Mathf.Abs(n)<10000000f;
        internal static string Apply(Player player,byte[] data)
        {
            uint id;GlobalPosition point;byte count;
            if(player?.HQ==null||!Decode(data,out id,out point,out count)||count!=3)return "Mortar point order invalid.";
            var squad=Squad.Live.FirstOrDefault(s=>s!=null&&s.Vehicle.persistentID.Id==id);
            if(squad==null||!squad.Server||!SquadOwnership.CanCommand(squad,player))return "Select a mortar team you can command.";
            string result=MortarOrders.DesignatePoint(squad,point);
            if(MortarOrders.TryPoint(squad,out point))Publish(squad,point,(byte)MortarOrders.PointRounds(squad));
            return result;
        }
        internal static void Request(Squad squad,GlobalPosition point)
        {
            var data=Encode(squad.Vehicle.persistentID.Id,point);var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active){Player player;GameManager.GetLocalPlayer<Player>(out player);TransportUI.Notice(Apply(player,data));}
            else net.Client.Send(new InfantryPacket{Kind=20,Data=data},Channel.Reliable);
        }
        internal static void Server(INetworkPlayer sender,Player player,byte[] data)
        {
            Budget budget;if(!requests.TryGetValue(sender,out budget))requests[sender]=budget=new Budget();
            if(Time.unscaledTime>=budget.Until){budget.Count=0;budget.Until=Time.unscaledTime+1f;}
            if(++budget.Count>24)return;
            sender.Send(new InfantryPacket{Kind=3,Data=System.Text.Encoding.UTF8.GetBytes(Apply(player,data))},Channel.Reliable);
        }
        internal static void Publish(Squad squad,GlobalPosition point,byte remaining)
        {if(squad.Server)SquadNet.BroadcastMortarPoint(squad.Vehicle.HQ.Value as FactionHQ,Encode(squad.Vehicle.persistentID.Id,point,remaining));}
        internal static void Mirror(byte[] data)
        {
            uint id;GlobalPosition point;byte remaining;if(!Decode(data,out id,out point,out remaining))return;
            Unit unit;Player player;if(!GameManager.GetLocalPlayer<Player>(out player)||player?.HQ==null||!new PersistentID{Id=id}.TryGetUnit(out unit)||unit==null||unit.HQ.Value!=player.HQ)return;
            var squad=unit.GetComponent<Squad>();if(squad!=null&&!squad.Server)MortarOrders.MirrorPoint(squad,point,remaining);
        }
        internal static void Reset(){requests.Clear();shots.Clear();emitting=null;}
        internal static void Before(Gun gun)
        {
            emitting=null;ballistic=null;confirmed=false;
            var member=InfantryTurretIndex.Shooter(gun);
            if(member==null||member.Role!=Role.Mortar||member.Weapon!=gun)return;
            var squad=member.Owner;
            if(squad==null||!squad.Server)return;
            if(F.Get<MissileDefinition>(gun,"guidedProjectile")==null){ballistic=gun;beforeAmmo=gun.GetAmmoTotal();}
            if(!MortarOrders.TryPoint(squad,out emissionPoint))return;
            emitting=gun;
        }
        internal static void After(Gun gun)
        {
            if(ballistic==gun&&gun.GetAmmoTotal()<beforeAmmo)
            {
                var s=gun.attachedUnit.GetComponent<Squad>();var target=F.Get<Unit>(gun,"currentTarget");var muzzle=F.Get<Transform[]>(gun,"muzzles")[0];GlobalPosition p;bool isArea=MortarOrders.TryPoint(s,out p);
                if(!isArea&&target!=null)p=target.transform.position.ToGlobalPosition();
                float flight=new Vector2(p.x-muzzle.position.ToGlobalPosition().x,p.z-muzzle.position.ToGlobalPosition().z).magnitude/Mathf.Max(1,F.Get<float>(gun,"muzzleVelocity")*new Vector2(muzzle.forward.x,muzzle.forward.z).magnitude);
                IndirectFire.Ballistic(s,target,Time.time+Mathf.Min(Mathf.Max(1,flight),F.Get<float>(gun,"bulletSelfDestruct")));confirmed=true;ballistic=null;
            }
            if(emitting!=gun||!confirmed){emitting=null;return;}
            var squad=gun.attachedUnit.GetComponent<Squad>();var point=emissionPoint;emitting=null;
            MortarOrders.PointFired(squad);Publish(squad,point,(byte)MortarOrders.PointRounds(squad));
        }
        internal static void Spawned(Missile round,Unit owner)
        {
            if(emitting==null||round==null||emitting.attachedUnit!=owner||
                !InfantryProjectiles.IndirectShell(round.definition))return;
            foreach(var old in shots.Keys.Where(s=>s==null||s.disabled).ToArray())shots.Remove(old);
            confirmed=true;shots[round]=emissionPoint;round.SetAimpoint(emissionPoint,Vector3.zero);Aim(round.GetComponent<InertialSeekerShell>());
        }
        internal static void Aim(InertialSeekerShell seeker)
        {
            if(seeker==null)return;GlobalPosition point;var round=seeker.GetComponent<Missile>();
            if(round==null||!shots.TryGetValue(round,out point))return;
            F.Set(seeker,"knownPos",point);F.Set(seeker,"aimPos",point);F.Set(seeker,"knownVel",Vector3.zero);
            F.Set(seeker,"targetTransform",null);F.Set(seeker,"useDatalink",false);
        }
    }
    [HarmonyPatch(typeof(Gun),"SpawnBullet")]
    internal static class MortarPointEmission
    {
        [HarmonyPriority(Priority.First)] private static void Prefix(Gun __instance)=>MortarPointFire.Before(__instance);
        private static void Postfix(Gun __instance)=>MortarPointFire.After(__instance);
    }
    [HarmonyPatch(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)})]
    internal static class MortarPointSpawn
    {private static void Postfix(Missile __result,Unit __5)=>MortarPointFire.Spawned(__result,__5);}
    [HarmonyPatch(typeof(InertialSeekerShell),"Initialize")]
    internal static class MortarPointAim
    {private static void Postfix(InertialSeekerShell __instance)=>MortarPointFire.Aim(__instance);}
}
