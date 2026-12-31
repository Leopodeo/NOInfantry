using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class IndirectFire
    {
        internal sealed class Mission
        {
            internal uint Id,TargetId;internal FactionHQ HQ;internal GlobalPosition Point;internal int Remaining,Fired;
            internal readonly List<float> Timed=new List<float>();internal int ActiveFlights=>Flights.Count+Timed.Count;
            internal readonly HashSet<uint> Crews=new HashSet<uint>();internal readonly List<Missile> Flights=new List<Missile>();
            internal Unit Target{get{Unit u;return TargetId!=0&&new PersistentID{Id=TargetId}.TryGetUnit(out u)?u:null;}}
        }
        private static readonly List<Mission> missions=new List<Mission>();
        private static readonly Dictionary<Squad,Mission> assigned=new Dictionary<Squad,Mission>();
        private static readonly HashSet<Squad> shot=new HashSet<Squad>();
        private static readonly Dictionary<FieldWeapon,Mission> fieldAssignments=new Dictionary<FieldWeapon,Mission>();
        internal static bool EligibleUnit(Unit u)=>u!=null&&(Eligible(u.GetComponent<Squad>())||u.GetComponent<FieldHowitzer>()!=null&&!u.disabled);
        internal static IEnumerable<Unit> GunsForCrew(Squad squad)
        {
            if(squad==null)yield break;
            foreach(var member in squad.Members)
            {
                var a=FieldOperators.For(member);
                if(a!=null&&!a.Returning&&a.Field!=null&&a.Field.Kind==3&&!a.Field.Vehicle.disabled&&
                    a.Field.Vehicle.HQ.Value==squad.Vehicle.HQ.Value)yield return a.Field.Vehicle;
            }
        }
        private static string PendingReason(Unit[] accepted)
        {
            foreach(var unit in accepted)
            {
                var field=unit.GetComponent<FieldWeapon>();
                if(field==null)continue;
                string reason=field.FiringBlock;
                if(reason!=null)return " Waiting on #"+unit.persistentID.Id+": "+reason+".";
                if(field.Gun.GetAmmoTotal()==0)return " Howitzer #"+unit.persistentID.Id+" is out of shells.";
            }
            return "";
        }
        internal static bool IsTarget(FactionHQ faction,Unit target)=>
            target!=null&&!(target is Aircraft||target is Missile)&&NativeContacts.KnownEnemy(faction,target);
        private static bool Moving(Unit u)=>u.GetComponent<Squad>()?.HasDestination==true;
        internal static string Problem(Unit unit,GlobalPosition point,Unit target=null)
        {
            var squad=unit.GetComponent<Squad>();
            if(Crockett.Is(squad))
            {
                if(!Crockett.Allowed)return Crockett.Locked;
                if(SquadSupply.GunAmmo((Gun)squad.Members[0].Weapon)==0)return "Launcher spent";
            }
            if(squad!=null)return target==null?PointProblem(squad,point):MortarOrders.RangeProblem(squad,target);
            var field=unit.GetComponent<FieldWeapon>();
            if(field==null||field.Gun==null)return "no artillery weapon";
            if(unit.IsSlung()||field.Mobility?.Carried==true)return "unload the howitzer first";
            if(target!=null&&!BuildingDamage.CanDamage(field.Gun,target))return "weapon cannot damage this building";
            var ranges=field.Gun.info.targetRequirements;
            float distance=Flat(unit.transform.position.ToGlobalPosition(),point);
            return distance<ranges.minRange||distance>ranges.maxRange?"outside howitzer range":null;
        }

        private static void Ordered(Unit unit,Player player)
        {
            var squad=unit.GetComponent<Squad>();
            if(squad!=null)
            {
                squad.MortarAutomatic=false;squad.AutonomousObjectives=false;
                CombatIdleBudget.WakeNow(squad);Prepare(squad);
                return;
            }
            var field=unit.GetComponent<FieldWeapon>();
            if(field==null)return;
            // An accepted fire mission replaces relocation. The gun waits for
            // physical settling and enough operators before pulling the trigger.
            field.ClaimKillCredit(player);
            field.Mobility?.Stop();
            fieldAssignments.Remove(field);
            CombatSafety.ReleaseTrigger(field.Gun);
        }
        internal static bool CancelField(FieldWeapon field)
        {
            var owned=missions.Where(m=>m.Crews.Contains(field.Vehicle.persistentID.Id)).ToArray();
            foreach(var mission in owned)Detach(field.Vehicle,mission);
            missions.RemoveAll(m=>m.Crews.Count==0);
            if(owned.Length==0)return false;
            dirty=true;Publish();IndirectMapMarkers.Refresh(DynamicMap.i);SquadCommandUI.InvalidateMap();
            return true;
        }
        private static void Detach(Unit u,Mission m){var s=u.GetComponent<Squad>();if(s!=null){Detach(s,m);return;}m.Crews.Remove(u.persistentID.Id);var f=u.GetComponent<FieldWeapon>();if(f!=null){fieldAssignments.Remove(f);CombatSafety.ReleaseTrigger(f.Armament);}}
        internal static Mission ForField(FieldWeapon field)
        {
            if(!field.CanFire)return null;
            var choice=missions.Where(m=>m.HQ==field.Vehicle.HQ.Value&&m.Remaining>0&&
                   m.Crews.Contains(field.Vehicle.persistentID.Id)&&m.ActiveFlights<3&&
                   (m.TargetId==0||m.Target!=null&&!m.Target.disabled&&NativeContacts.KnownEnemy(m.HQ,m.Target)&&MortarSalvos.Count(m.HQ,m.Target)<3))
                .OrderBy(m=>m.Fired+assigned.Values.Count(v=>v==m)+fieldAssignments.Count(p=>p.Key!=field&&p.Value==m))
                .ThenBy(m=>m.Id).FirstOrDefault();
            if(choice==null)fieldAssignments.Remove(field);
            else fieldAssignments[field]=choice;
            return choice;
        }
        internal static bool HasOrders(Unit unit)
        {
            uint id=unit.persistentID.Id;
            return missions.Any(m=>m.HQ==unit.HQ.Value&&m.Crews.Contains(id));
        }
        internal static byte[] EncodeUnits(IEnumerable<Unit> units,GlobalPosition p,uint target,bool cancelPoint=false){using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){var ids=units.Where(u=>u!=null).Select(u=>u.persistentID.Id).Distinct().Take(128).ToArray();w.Write((byte)ids.Length);foreach(uint id in ids)w.Write(id);w.Write(target);w.Write(p.x);w.Write(p.y);w.Write(p.z);w.Write(cancelPoint);return ms.ToArray();}}
        internal static void RequestUnits(IEnumerable<Unit> units,GlobalPosition p,uint target=0,bool cancelPoint=false){var bytes=EncodeUnits(units,p,target,cancelPoint);var net=NetworkManagerNuclearOption.i;if(net.Server.Active){Player player;GameManager.GetLocalPlayer<Player>(out player);TransportUI.Notice(Apply(player,bytes));}else net.Client.Send(new InfantryPacket{Kind=29,Data=bytes},Channel.Reliable);}
        private static uint sequence;private static float next;private static bool dirty;
        private static readonly Dictionary<INetworkPlayer,Tuple<float,int>> budgets=new Dictionary<INetworkPlayer,Tuple<float,int>>();
        internal static IEnumerable<Mission> Visible(FactionHQ hq)=>missions.Where(m=>m.HQ==hq);
        internal static bool Eligible(Squad s)=>s!=null&&s.Initialized&&s.Mode==SquadMode.Ground&&!s.Vehicle.disabled&&s.Spec.HasMortar&&s.Members.Any(m=>m.Role==Role.Mortar&&m.Part.hitPoints>0&&!m.Model.Dead&&!FieldOperators.Detached(m));
        internal static void Reset(){missions.Clear();assigned.Clear();fieldAssignments.Clear();shot.Clear();budgets.Clear();sequence=0;next=0;dirty=false;lastHQ.Clear();IndirectMapMarkers.Reset();}
        internal static void CancelCrew(Squad s)
        {
            assigned.Remove(s);shot.Remove(s);
            foreach(var m in missions)if(m.Crews.Remove(s.Vehicle.persistentID.Id))dirty=true;
            missions.RemoveAll(m=>m.Crews.Count==0);
        }
        internal static byte[] Encode(IEnumerable<Squad> teams,GlobalPosition p,uint target,bool cancelPoint=false)
        {using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){var ids=teams.Select(s=>s.Vehicle.persistentID.Id).Distinct().Take(128).ToArray();w.Write((byte)ids.Length);foreach(uint id in ids)w.Write(id);w.Write(target);w.Write(p.x);w.Write(p.y);w.Write(p.z);w.Write(cancelPoint);return ms.ToArray();}}
        internal static void Request(IEnumerable<Squad> teams,GlobalPosition p,uint target=0,bool cancelPoint=false)
        {var bytes=Encode(teams,p,target,cancelPoint);var net=NetworkManagerNuclearOption.i;if(net.Server.Active){Player player;GameManager.GetLocalPlayer<Player>(out player);TransportUI.Notice(Apply(player,bytes));}else net.Client.Send(new InfantryPacket{Kind=29,Data=bytes},Channel.Reliable);}
        internal static string Apply(Player player,byte[] data)=>Apply(player,data,out _);
        internal static string Apply(Player player,byte[] data,out int affected)
        {
            affected=0;
            if(player?.HQ==null||data==null||data.Length<21)return "Select deployed friendly indirect-fire crews.";
            uint target;GlobalPosition p;uint[] ids;bool cancelPoint;
            using(var ms=new MemoryStream(data))using(var r=new BinaryReader(ms))
            {int count=r.ReadByte();if(count==0||count>128||data.Length!=18+count*4)return "Invalid fire mission.";ids=new uint[count];for(int i=0;i<count;i++)ids[i]=r.ReadUInt32();target=r.ReadUInt32();p=new GlobalPosition(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());cancelPoint=r.ReadBoolean();}
            if(!Finite(p.x)||!Finite(p.y)||!Finite(p.z))return "Invalid strike position.";
            var crews=Squad.Live.Where(s=>Eligible(s)&&SquadOwnership.CanCommand(s,player)).Select(s=>(Unit)s.Vehicle).Concat(FieldEmplacements.Live.Where(f=>f!=null&&f.Kind==3&&!f.Vehicle.disabled).Select(f=>f.Vehicle)).Where(u=>u.IsServer&&u.HQ.Value==player.HQ&&ids.Contains(u.persistentID.Id)).ToArray();
            if(crews.Length==0)return "Select deployed friendly mortar or artillery crews.";
            if(cancelPoint)
            {
                int cancelled=0;foreach(var m in missions.Where(m=>m.TargetId==0&&m.HQ==player.HQ&&Flat(m.Point,p)<2).ToArray())foreach(var s in crews)if(m.Crews.Contains(s.persistentID.Id)){Detach(s,m);cancelled++;}
                missions.RemoveAll(m=>m.Crews.Count==0);dirty=true;Publish();IndirectMapMarkers.Refresh(DynamicMap.i);SquadCommandUI.InvalidateMap();affected=cancelled;return cancelled>0?"Point mission cancelled for selected crews; airborne shells continue.":"No selected crew owns that point mission.";
            }
            Mission old=null;
            // Enemy icons retain a queue; a repeated target removes it only
            // for the selected crews. Point clicks always replace, never snap
            // to a nearby previous point or silently toggle an order off.
            if(target!=0)
            {
                old=missions.FirstOrDefault(m=>m.HQ==player.HQ&&m.TargetId==target);
                if(old!=null&&crews.All(s=>old.Crews.Contains(s.persistentID.Id)))
                {
                    foreach(var s in crews)Detach(s,old);
                    missions.RemoveAll(m=>m.Crews.Count==0);dirty=true;Publish();
                    IndirectMapMarkers.Refresh(DynamicMap.i);SquadCommandUI.InvalidateMap();
                    affected=crews.Length;
                    return "Enemy target removed from selected crews' queue. Airborne shells continue.";
                }
            }
            Unit unit=null;if(target!=0){new PersistentID{Id=target}.TryGetUnit(out unit);if(!IsTarget(player.HQ,unit))return "Choose a reported hostile ground target.";p=unit.transform.position.ToGlobalPosition();}
            else{GlobalPosition ground;if(!SquadCommandUI.TryMapGround(p,out ground))return "Choose supported dry land for the fire mission.";p=ground;p.y-=Plugin.GroundHeight.Value;}
            var accepted=crews.Where(s=>!Moving(s)&& (target!=0?Problem(s,p,unit)==null:Problem(s,p)==null)).ToArray();
            if(accepted.Length==0)return "Fire mission unavailable: "+(Moving(crews[0])?"finish squad movement or select HOLD":Problem(crews[0],p,unit))+".";
            var selectedIds=new HashSet<uint>(accepted.Select(s=>s.persistentID.Id));
            int removable=missions.Count(m=>m.HQ==player.HQ&&m.Crews.All(id=>selectedIds.Contains(id))&&(target==0||m.TargetId==0));
            if(missions.Count(m=>m.HQ==player.HQ)-removable+(target==0?accepted.Length:old==null?1:0)>200)return "Fire mission limit reached; current orders kept.";
            if(missions.Where(m=>m.HQ==player.HQ).Sum(m=>m.Crews.Count)+accepted.Length>2048)return "Fire assignment limit reached; current orders kept.";
            if(target==0)
            {
                foreach(var s in accepted)
                {
                    foreach(var previous in missions.Where(m=>m.Crews.Contains(s.persistentID.Id)).ToArray())Detach(s,previous);
                    var pointMission=new Mission{Id=++sequence,HQ=player.HQ,Point=p,Remaining=Crockett.Is(s.GetComponent<Squad>())?1:3};pointMission.Crews.Add(s.persistentID.Id);missions.Add(pointMission);
                    Ordered(s,player);
                }
                missions.RemoveAll(m=>m.Crews.Count==0);dirty=true;Publish();IndirectMapMarkers.Refresh(DynamicMap.i);SquadCommandUI.InvalidateMap();
                affected=accepted.Length;
                return "Point mission set for "+accepted.Length+" crew(s) at "+p.x.ToString("F0")+", "+p.z.ToString("F0")+"."+PendingReason(accepted);
            }
            foreach(var s in accepted)foreach(var previous in missions.Where(m=>m.TargetId==0&&m.Crews.Contains(s.persistentID.Id)).ToArray())Detach(s,previous);
            missions.RemoveAll(m=>m.Crews.Count==0);
            if(old==null){if(missions.Count(m=>m.HQ==player.HQ)>=200)return "Fire queue full.";old=new Mission{Id=++sequence,HQ=player.HQ,TargetId=target,Point=p,Remaining=accepted.All(u=>Crockett.Is(u.GetComponent<Squad>()))?Mathf.Min(3,accepted.Length):3};missions.Add(old);}
            foreach(var s in accepted){old.Crews.Add(s.persistentID.Id);Ordered(s,player);}
            dirty=true;Publish();IndirectMapMarkers.Refresh(DynamicMap.i);SquadCommandUI.InvalidateMap();affected=accepted.Length;return "Enemy target queued for "+accepted.Length+" crew(s): "+unit.unitName+"."+PendingReason(accepted);
        }
        private static void Detach(Squad s,Mission mission)
        {
            mission.Crews.Remove(s.Vehicle.persistentID.Id);
            Mission current;if(assigned.TryGetValue(s,out current)&&current==mission){assigned.Remove(s);shot.Remove(s);MortarOrders.ClearActive(s);CombatSafety.ReleaseTriggers(s);MortarFireControl.OnDesignated(s);}
        }
        internal static string Label(Mission m)
        {
            string crews=string.Join(",",m.Crews.OrderBy(id=>id).Select(id=>"#"+id).ToArray());
            string label=crews+" / "+m.Remaining+" shells";
            if(m.Remaining==0)return label+" · awaiting impacts";
            if(m.Crews.Count!=1)return label;
            if(!new PersistentID{Id=m.Crews.First()}.TryGetUnit(out var unit)||unit==null)return label;
            var howitzer=unit.GetComponent<FieldHowitzer>();
            if(howitzer==null)return label;
            string status=unit.IsServer?howitzer.FireStatus:unit.GetComponent<FieldWeapon>()?.FiringBlock;
            return string.IsNullOrEmpty(status)?label:label+" · "+status;
        }
        private static bool PointRange(Squad s,GlobalPosition p)=>PointProblem(s,p)==null;
        private static string PointProblem(Squad s,GlobalPosition p)
        {var gun=s.Members.FirstOrDefault(m=>m.Role==Role.Mortar&&m.Part.hitPoints>0&&!m.Model.Dead&&!FieldOperators.Detached(m))?.Weapon as Gun;if(gun==null)return "no living operator";float d=Vector3.Distance(F.Get<Transform[]>(gun,"muzzles")[0].position,p.ToLocalPosition());if(d<35||d>gun.info.targetRequirements.maxRange)return "point range"+d.ToString("F0")+"m exceeds allowed35-"+gun.info.targetRequirements.maxRange+"m";var restriction=CannonRules.Problem(s,null,p);if(restriction!=null)return restriction;return CombatSafety.FriendlyImpactClear(s,p)?null:"friendly units within impact safety radius";}
        private static float Flat(GlobalPosition a,GlobalPosition b)=>new Vector2(a.x-b.x,a.z-b.z).magnitude;
        internal static bool Authorize(Squad s)
        {if(!Owns(s))return true;Mission m;return assigned.TryGetValue(s,out m)&&m.Remaining>0&&m.ActiveFlights<3;}
        internal static bool Owns(Squad s)=>missions.Count>0&&missions.Any(m=>m.Crews.Contains(s.Vehicle.persistentID.Id));
        internal static bool Prepare(Squad s)
        {
            if(!s.Spec.HasMortar)return false;
            if(shot.Remove(s)){MortarFireControl.OnDesignated(s);Mission prior;if(assigned.TryGetValue(s,out prior)){assigned.Remove(s);MortarOrders.ClearActive(s);}}
            if(!Owns(s))return false;
            if(s.HoldFire||s.HasDestination||!s.DugIn)return true;
            Mission current;if(assigned.TryGetValue(s,out current))
            {if(missions.Contains(current)&&current.Remaining>0&&current.ActiveFlights<3&&(current.TargetId==0||current.Target!=null&&!current.Target.disabled)&&CannonRules.Problem(s,current.TargetId==0?null:current.Target,current.Point)==null&&!missions.Any(m=>m!=current&&m.Remaining>0&&m.Crews.Contains(s.Vehicle.persistentID.Id)&&m.ActiveFlights<3&&m.Fired+assigned.Count(a=>a.Key!=s&&a.Value==m)<current.Fired+assigned.Count(a=>a.Key!=s&&a.Value==current)))return true;assigned.Remove(s);MortarOrders.ClearActive(s);CombatSafety.ReleaseTriggers(s);}
            var choices=missions.Where(m=>m.HQ==s.Vehicle.HQ.Value&&m.Remaining>0&&m.Crews.Contains(s.Vehicle.persistentID.Id)&&m.ActiveFlights<3&&
                (m.TargetId==0?PointRange(s,m.Point):m.Target!=null&&NativeContacts.KnownEnemy(m.HQ,m.Target)&&MortarOrders.RangeProblem(s,m.Target)==null)).OrderBy(m=>m.Fired+assigned.Values.Count(a=>a==m)).ThenBy(m=>m.Id);
            foreach(var m in choices)
            {
                if(m.TargetId!=0&&!MortarSalvos.Allowed(s,m.Target))continue;
                string result=m.TargetId==0?MortarOrders.DesignatePoint(s,m.Point):MortarOrders.Designate(s,m.Target);
                if(m.TargetId==0?!MortarOrders.TryPoint(s,out var ignored):MortarOrders.Target(s)!=m.Target)continue;
                assigned[s]=m;return true;
            }
            MortarOrders.ClearActive(s);CombatSafety.ReleaseTriggers(s);return true;
        }
        internal static void Spawned(Missile round,Unit owner)
        {
            if(round==null||!InfantryProjectiles.IndirectShell(round.definition)||owner==null)return;
            var s=owner.GetComponent<Squad>();if(s==null){var f=owner.GetComponent<FieldWeapon>();Mission fm;if(f!=null&&fieldAssignments.TryGetValue(f,out fm)){var seeker=round.GetComponent<InertialSeekerShell>();if(fm.TargetId==0&&seeker!=null){F.Set(seeker,"useDatalink",false);F.Set(seeker,"knownPos",fm.Point);F.Set(seeker,"aimPos",fm.Point);}fm.Flights.Add(round);fm.Fired++;fm.Remaining=Mathf.Max(0,fm.Remaining-1);dirty=true;CombatSafety.ReleaseTrigger(f.Gun);}return;}shot.Add(s);
            Mission m;if(assigned.TryGetValue(s,out m)){m.Flights.Add(round);m.Fired++;m.Remaining=Mathf.Max(0,m.Remaining-1);dirty=true;}
        }
        internal static void Ballistic(Squad s,Unit target,float until)
        {shot.Add(s);Mission m;if(assigned.TryGetValue(s,out m)){m.Timed.Add(until);m.Fired++;m.Remaining=Mathf.Max(0,m.Remaining-1);dirty=true;}MortarSalvos.TrackBallistic(s,target,until);}
        internal static void Tick()
        {
            if(missions.Count==0&&!dirty)return;
            if(Time.unscaledTime<next)return;next=Time.unscaledTime+.25f;
            var alive=new HashSet<uint>(Squad.Live.Where(Eligible).Select(s=>s.Vehicle.persistentID.Id).Concat(FieldEmplacements.Live.Where(f=>f!=null&&f.Kind==3&&!f.Vehicle.disabled).Select(f=>f.Vehicle.persistentID.Id)));
            foreach(var m in missions.ToArray())
            {
                if(m.Crews.RemoveWhere(id=>!alive.Contains(id))>0)dirty=true;
                if(m.Flights.RemoveAll(r=>r==null||r.disabled)>0)dirty=true;
                if(m.Timed.RemoveAll(t=>t<=Time.time)>0)dirty=true;
                if(m.TargetId!=0){var u=m.Target;if(u==null||u.disabled||u.HQ.Value==m.HQ){m.Remaining=0;dirty=true;}else if(NativeContacts.KnownEnemy(m.HQ,u)){var pos=u.transform.position.ToGlobalPosition();if(Flat(pos,m.Point)>1)dirty=true;m.Point=pos;}}
                if(m.Remaining==0&&m.ActiveFlights==0||!m.Crews.Any(alive.Contains))
                {missions.Remove(m);foreach(var key in fieldAssignments.Where(p=>p.Value==m).Select(p=>p.Key).ToArray())fieldAssignments.Remove(key);foreach(var pair in assigned.Where(p=>p.Value==m).ToArray()){assigned.Remove(pair.Key);MortarOrders.ClearActive(pair.Key);CombatSafety.ReleaseTriggers(pair.Key);MortarFireControl.OnDesignated(pair.Key);}dirty=true;}
            }
            if(dirty)Publish();
        }
        private static bool Finite(float x)=>!float.IsNaN(x)&&!float.IsInfinity(x)&&Mathf.Abs(x)<1000000;
        internal static void Server(INetworkPlayer sender,Player player,byte[] bytes)
        {Tuple<float,int> b;if(!budgets.TryGetValue(sender,out b)||Time.unscaledTime-b.Item1>1)b=Tuple.Create(Time.unscaledTime,0);budgets[sender]=Tuple.Create(b.Item1,b.Item2+1);if(b.Item2>=24)return;sender.Send(new InfantryPacket{Kind=3,Data=System.Text.Encoding.UTF8.GetBytes(Apply(player,bytes))},Channel.Reliable);}
        internal static byte[] Snapshot(FactionHQ hq)
        {using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){var rows=Visible(hq).Take(200).ToArray();w.Write((ushort)rows.Length);foreach(var m in rows){w.Write(m.Id);w.Write(m.TargetId);w.Write(m.Point.x);w.Write(m.Point.y);w.Write(m.Point.z);w.Write(m.Remaining);w.Write((byte)m.ActiveFlights);var ids=m.Crews.Take(128).ToArray();w.Write((byte)ids.Length);foreach(uint id in ids)w.Write(id);}return ms.ToArray();}}
        internal static void SendSnapshot(INetworkPlayer sender,Player player){if(player?.HQ!=null)sender.Send(new InfantryPacket{Kind=30,Data=Snapshot(player.HQ)},Channel.Reliable);}
        private static void Publish(){foreach(var h in missions.Select(m=>m.HQ).Concat(lastHQ).Distinct().ToArray())SquadNet.BroadcastFaction(h,30,Snapshot(h));lastHQ.Clear();lastHQ.UnionWith(missions.Select(m=>m.HQ));dirty=false;}
        private static readonly HashSet<FactionHQ> lastHQ=new HashSet<FactionHQ>();
        internal static void Mirror(byte[] bytes)
        {
            Player player;if(!GameManager.GetLocalPlayer<Player>(out player)||player?.HQ==null||bytes==null||bytes.Length<2)return;
            using(var ms=new MemoryStream(bytes))using(var r=new BinaryReader(ms))
            {
                int n=r.ReadUInt16();if(n>200)return;var rows=new List<Mission>();
                for(int i=0;i<n;i++)
                {
                    if(ms.Length-ms.Position<26)return;
                    var m=new Mission{Id=r.ReadUInt32(),TargetId=r.ReadUInt32(),Point=new GlobalPosition(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),Remaining=r.ReadInt32(),HQ=player.HQ};r.ReadByte();int count=r.ReadByte();
                    if(count>128||ms.Length-ms.Position<count*4||!Finite(m.Point.x)||!Finite(m.Point.y)||!Finite(m.Point.z))return;
                    for(int j=0;j<count;j++)m.Crews.Add(r.ReadUInt32());rows.Add(m);
                }
                if(ms.Position!=ms.Length)return;missions.Clear();missions.AddRange(rows);SquadCommandUI.InvalidateMap();IndirectMapMarkers.Refresh(DynamicMap.i);
            }
        }
    }
}
