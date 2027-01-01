using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsMedicalEvac
    {
        internal const byte Report=141;
        // A quarter of a rank-zero pilot recovery per soldier, before the
        // mission's native allocation tax. The faction owns all bookkeeping.
        internal const float RescueValue=.5f;
        sealed class Record { internal bool Paid; }
        static ConditionalWeakTable<Member,Record> identities=new();

        // A squad is the indivisible cargo object in NOInfantry. Split only
        // at the receiving door and only if fit members are staying behind.
        // Using original slot numbers keeps the native role, steering, weapon
        // definition, formation and replication layout for each patient.
        enum PickupState:byte { Inbound, PilotRequest, Starting }
        sealed class Roll
        {
            internal Squad Team;
            internal uint Sent,Empty;
            internal PickupState State;
            internal GlobalPosition? Pickup;
            internal byte[] Snapshot;
        }
        static ConditionalWeakTable<Squad,Roll> rolls=new();
        static readonly List<Roll> retained=new();
        static float nextRolls;

        static Roll Roster(Squad s)
        {
            if(rolls.TryGetValue(s,out var r))return r;
            r=new Roll{Team=s};
            rolls.Add(s,r);
            if(s.Server)retained.Add(r);
            return r;
        }
        internal static bool Transferred(Member m)=>m!=null&&m.Owner&&rolls.TryGetValue(m.Owner,out var r)&&
            (r.Sent&(1u<<m.RuntimeIndex))!=0;
        internal static string Absence(Member m)
        {
            if(m==null||!m.Owner||!rolls.TryGetValue(m.Owner,out var r))return "KIA";
            uint bit=1u<<m.RuntimeIndex;
            return (r.Sent&bit)!=0?"EVAC":(r.Empty&bit)!=0?"-":"KIA";
        }
        internal static string Approach(Squad s)
        {
            if(s&&rolls.TryGetValue(s,out var r))
            {
                if(r.State==PickupState.PilotRequest)return "PILOT REQUEST";
                if(r.State==PickupState.Starting)return "STARTING";
            }
            return "INBOUND";
        }
        internal static bool Mark(Squad s,out GlobalPosition pickup)
        {
            pickup=default;
            if(!s||!rolls.TryGetValue(s,out var r)||!r.Pickup.HasValue)return false;
            pickup=r.Pickup.Value;
            return true;
        }
        static void SetOffer(Squad s,bool pending,GlobalPosition? pickup=null,bool starting=false)
        {
            if(!s||(!pending&&!pickup.HasValue&&!rolls.TryGetValue(s,out _)))return;
            var r=Roster(s);
            var state=starting?PickupState.Starting:pending?PickupState.PilotRequest:PickupState.Inbound;
            if(!pickup.HasValue&&!r.Pickup.HasValue&&state==r.State)return;
            r.State=state;r.Pickup=pickup;r.Snapshot=null;Send(r);
        }
        static void Send(Roll r)
        {
            var s=r.Team;
            if(!SquadNet.HasRemotePeers||!s||!s.Server||!s.Vehicle||s.Vehicle.disabled||!s.Vehicle.NetworkHQ)return;
            // Older rosters are usually unchanged for the rest of the match.
            // Reuse immutable bytes for late joins. A changed record gets a
            // fresh buffer so an in-flight packet cannot be changed in place.
            var data=r.Snapshot;
            uint id=s.Vehicle.persistentID.Id,net=s.Vehicle.NetId;
            if(data==null||BitConverter.ToUInt32(data,0)!=id||BitConverter.ToUInt32(data,4)!=net||
               BitConverter.ToUInt32(data,8)!=r.Sent||BitConverter.ToUInt32(data,12)!=r.Empty||
               data[16]!=(byte)r.State)
            {
                data=new byte[r.Pickup.HasValue?29:17];
                Put(data,0,id);Put(data,4,net);Put(data,8,r.Sent);Put(data,12,r.Empty);
                data[16]=(byte)r.State;
                if(r.Pickup.HasValue)
                {
                    var p=r.Pickup.Value;
                    Put(data,17,unchecked((uint)BitConverter.SingleToInt32Bits(p.x)));
                    Put(data,21,unchecked((uint)BitConverter.SingleToInt32Bits(p.y)));
                    Put(data,25,unchecked((uint)BitConverter.SingleToInt32Bits(p.z)));
                }
                r.Snapshot=data;
            }
            SquadNet.BroadcastFaction(s.Vehicle.NetworkHQ,Report,data);
        }
        internal static void Put(byte[] data,int at,uint n)
        {
            data[at]=(byte)n;data[at+1]=(byte)(n>>8);data[at+2]=(byte)(n>>16);data[at+3]=(byte)(n>>24);
        }
        static void RefreshRolls()
        {
            if(retained.Count==0||Time.time<nextRolls)return;
            nextRolls=Time.time+3f;
            // Only rosters touched by a transfer or a pending offer are
            // revisited. Late joiners also receive these compact snapshots.
            for(int i=retained.Count-1;i>=0;i--)
            {
                var r=retained[i];var s=r.Team;
                if(!s||!s.Vehicle||s.Vehicle.disabled||!r.Pickup.HasValue&&(r.Empty|r.Sent)==0)
                {rolls.Remove(s);retained.RemoveAt(i);continue;}
                Send(r);
            }
        }
        internal static void Receive(byte[] data)
        {
            if(data==null)return;
            if(data.Length>29){ReceiveOffer(data);return;}
            if(data.Length==6&&data[0]>0&&data[0]<=32&&data[1]<=data[0])
            {
                float paid=BitConverter.ToSingle(data,2);
                if(paid>=0&&paid<=RescueValue*data[1]+.01f)DeliveryNotice(data[0],paid);
                return;
            }
            if(data.Length!=17&&data.Length!=29||data[16]>(byte)PickupState.Starting||
               data.Length==17&&data[16]!=0||!VcsTactical.Team(data,out var s))return;
            GlobalPosition? point=null;
            if(data.Length==29)
            {
                float x=BitConverter.ToSingle(data,17),y=BitConverter.ToSingle(data,21),z=BitConverter.ToSingle(data,25);
                if(!(Mathf.Abs(x)<1e7f&&Mathf.Abs(y)<1e7f&&Mathf.Abs(z)<1e7f))return;
                point=new GlobalPosition(x,y,z);
            }
            uint sent=BitConverter.ToUInt32(data,8),empty=BitConverter.ToUInt32(data,12);
            if((sent&empty)!=0||s.Members.Length<32&&((sent|empty)>>s.Members.Length)!=0)return;
            var r=Roster(s);
            if(empty!=0&&r.Empty==0)KeepFieldStores(s);
            r.Sent=sent;r.Empty=empty;r.State=(PickupState)data[16];r.Pickup=point;
        }
        static void ClearRolls()
        {
            retained.Clear();rolls=new();identities=new();nextRolls=0;
        }

        // Native prefabs include shared equipment as well as personal kit.
        // Only the original field squad retains the finite supply station
        // and scout rail. Do this before Embark measures the patient's mass,
        // and once on each replica when it first sees this subgroup's roll.
        static void KeepFieldStores(Squad patientTeam)
        {
            if(SupportTeams.Supply(patientTeam.Spec)&&patientTeam.TryGetComponent<Rearmer>(out var stores))
            {
                stores.Capacity=0;stores.AvailableForMission=false;stores.Range=0;
            }
            if(patientTeam.DroneTeam&&patientTeam.DroneTeam.Team)
                F.Set(patientTeam.DroneTeam,"fired",(byte)1);
        }

        static void CopyWeapon(Weapon source,Weapon destination)
        {
            if(!source||!destination)return;
            // Keep the member's issued layout even if the player changed
            // the configuration after this squad originally spawned.
            if(source is Gun from&&destination is Gun to)
            {
                F.Set(to,"magazineCapacity",F.Get<int>(from,"magazineCapacity"));
                F.Set(to,"maxMagazines",F.Get<int>(from,"maxMagazines"));
                F.Set(to,"reloadTime",F.Get<float>(from,"reloadTime"));
                F.Set(to,"bulletsLoaded",F.Get<int>(from,"bulletsLoaded"));
                F.Set(to,"magazines",F.Get<int>(from,"magazines"));
                F.Set(to,"timeUntilReload",F.Get<float>(from,"timeUntilReload"));
                F.Set(to,"queuedBullets",0f);
                VcsSupply.CopyReserve(from,to);
                to.ammo=SquadSupply.GunAmmo(to);
                return;
            }
            if(source is MissileLauncher&&destination is MissileLauncher launcher)
                F.Set(launcher,"maxAmmo",source.GetFullAmmo());
            else if(source is DemolitionWeapon&&destination is DemolitionWeapon charges)
                charges.SetCapacity(source.GetFullAmmo());
            // SetCapacity fills the charge bag. Always restore the actual
            // inventory last, including an exhausted launcher or satchel.
            destination.ammo=source.ammo;
        }
        static void RefreshAmmo(Squad team)
        {
            foreach(var m in team.Members)
            {
                if(m.Part&&m.Part.hitPoints>0&&!m.Model.Dead)continue;
                if(m.Weapon)m.Weapon.Rearmable=false;
                if(m.Secondary)m.Secondary.Rearmable=false;
            }
            if(team.Vehicle.weaponStations!=null)
                foreach(var station in team.Vehicle.weaponStations)
                    if(station!=null){station.AssessAmmo();station.AccountAmmo();}
            team.PushWeaponState=true;
        }
        static Squad Split(Flight t,uint mask,out GroundVehicle spawned)
        {
            var s=t.Squad;
            spawned=Spawner.i.SpawnVehicle(Catalog.Definitions[s.SpecIndex].unitPrefab,
                s.transform.position.ToGlobalPosition(),s.transform.rotation,Vector3.zero,
                t.Side,"MEDEVAC "+s.Vehicle.persistentID.Id,1f,false,null);
            if(!spawned||!spawned.TryGetComponent<Squad>(out var team))return null;
            team.Initialize();
            if(!team.Initialized||!team.Server||team.Members.Length!=s.Members.Length)return null;
            // Match the native replica order. Fitting a kit rescales
            // magazines and clears timers, so it must precede the copy.
            if(s.OptionalParachutes)ParachuteKit.Equip(team);
            KeepFieldStores(team);
            team.CommandOwner=s.CommandOwner;team.CommandPlayerId=s.CommandPlayerId;
            if(team.CommandOwner==0&&t.Requester)SquadOwnership.RecordDeployment(team,t.Requester);
            NavigationPolicy.Hold(team,false);
            team.HoldFire=s.HoldFire;
            team.MortarAutomatic=s.MortarAutomatic;
            for(int i=0;i<team.Members.Length;i++)
            {
                var src=s.Members[i];var dst=team.Members[i];
                if((mask&(1u<<i))==0){dst.Part.hitPoints=0;continue;}
                dst.Part.hitPoints=VcsMedical.Down(src)?24f:src.Part.hitPoints;
                dst.Part.transform.SetPositionAndRotation(src.Part.transform.position,src.Part.transform.rotation);
                CopyWeapon(src.Weapon,dst.Weapon);
                CopyWeapon(src.Secondary,dst.Secondary);
            }
            team.RefreshCasualties(false);
            team.PublishedLayout=null; // publish the fitted layout with the new identity
            RefreshAmmo(team);
            return team;
        }
        static void Commit(Flight t,uint mask)
        {
            var s=t.Squad;var team=t.Lift;
            if(team!=s)
            {
                var field=Roster(s);var patients=Roster(team);
                field.Sent|=mask;
                field.Pickup=null;field.Snapshot=null;
                for(int i=0;i<s.Members.Length;i++)
                {
                    uint bit=1u<<i;
                    if((mask&bit)==0){patients.Empty|=bit;continue;}
                    var src=s.Members[i];var dst=team.Members[i];
                    if(identities.TryGetValue(src,out var record))identities.Add(dst,record);
                    VcsGrenades.Evacuate(src,dst);
                    VcsMedical.HandOver(src,dst);
                }
                // Identify a transfer before any assignment handoff or
                // casualty snapshot can be mistaken for a player death.
                Send(field);Send(patients);
                s.RefreshCasualties(false);
                RefreshAmmo(s);
                var state=VcsSquadTactics.Find(s);
                if(state!=null){state.Alive=s.AliveCount;state.Injured=VcsMedical.Count(s);}
                IdleMaintenance.Wake(s);CombatIdleBudget.WakeNow(s);
            }
            else {SetOffer(s,false);VcsMedical.Stabilize(team);}
            // Bind only after the native ramp accepted the transfer.
            // Failed splits leave no orphan reservation. An intact public
            // squad retains its existing shared ownership.
            if(team!=s||s.CommandOwner!=0||VcsDeployment.PassengerOwner(s,t.Requester))
                VcsTransport.RecordPatients(team,t.Requester,t.Aircraft);
            t.Manifest=mask;
            t.Phase=Stage.Boarding;
            t.Deadline=Time.time+140;
            t.Settled=0;
            SquadNet.Dirty=true;
            VcsSquadTactics.Report(s,"MEDEVAC   /   "+team.AliveCount+" boarding");
        }
        // A delayed door notification can refer to an earlier dispatch of
        // the same aircraft. Only the flight currently holding both records
        // is allowed to create a patient team or credit a delivery.
        static bool Registered(Flight t,Stage phase)=>t!=null&&t.Phase==phase&&
            !t.Delivered&&!t.Offered&&!t.Loading&&!ReferenceEquals(t.Aircraft,null)&&
            flights.TryGetValue(t.Aircraft,out var flight)&&ReferenceEquals(flight,t)&&
            !ReferenceEquals(t.Squad,null)&&byTeam.TryGetValue(t.Squad,out var request)&&
            ReferenceEquals(request,t)&&(phase==Stage.Returning&&t.CareOnly||
                t.Aircraft&&t.Aircraft.IsServer&&!t.Aircraft.disabled&&t.Aircraft.NetworkHQ==t.Side&&
                (t.Human?Crew(t):Autonomous(t.Aircraft)));
        static bool Board(Flight t)
        {
            if(!Registered(t,Stage.Inbound)||t.Manifest!=0||t.Lift)return false;
            var s=t.Squad;var a=t.Aircraft;
            if(!PickupReady(t)||!Transport.GroundSafe(a)||!AircraftBoardingOrder.Near(s,a)||
               !Dismount.TryAnchors(a,out _,out _)||s.Members.Length>32)return false;
            uint mask=0;int count=0;
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];
                if(!VcsMedical.Casualty(m)||FieldOperators.Detached(m)||!m.Part||
                   (m.Part.transform.position-a.transform.position).sqrMagnitude>60f*60f)continue;
                mask|=1u<<i;count++;
            }
            if(count==0||!Seats(a,s,count))return false;
            GroundVehicle spawned=null;
            bool began=false;
            try
            {
                var team=count==s.AliveCount?s:Split(t,mask,out spawned);
                if(!team)return false;
                t.Lift=team;t.Loading=true;
                began=Embark.Begin(team,a)&&team.Mode==SquadMode.Boarding&&team.Boarding!=null&&
                      team.CarrierId==a.persistentID.Id;
                if(!began)return false;
                Commit(t,mask);
                return true;
            }
            finally
            {
                t.Loading=false;
                // A blocked door or a failed spawn cannot cost a soldier.
                if(!began)
                {
                    t.Lift=null;
                    if(spawned)Spawner.i.ServerObjectManager.Destroy(spawned.gameObject);
                }
            }
        }

        static bool Online(Player p,FactionHQ side)
        {
            if(!p||!p.IsServer||p.HQ!=side||!side||!side.IsServer)return false;
            if(GameManager.GetLocalPlayer<Player>(out var me)&&p==me)return true;
            return p.Owner!=null&&SquadNet.ResolvePlayer(p.Owner)==p;
        }
        static void DeliveryNotice(int count,float paid)
        {
            Vcs.Notify("MEDEVAC   /   "+count+" treated"+(paid>0?"   +$"+paid.ToString("0.##")+"m":""));
        }
        static int Deliver(Flight t)
        {
            if(!Registered(t,Stage.Returning)||t.Manifest==0)return 0;
            var team=t.Lift;
            if(!team||!team.Server||!team.Vehicle||team.Vehicle.disabled||
               team.Vehicle.NetworkHQ!=t.Side||team.Mode!=SquadMode.Ground||
               !t.Departed||!Receiving(t.Landed,t.Side)||!Inside(t.Landed,team.transform.position))return 0;
            t.Delivered=true;
            var receiver=t.Human?t.Pilot:t.Requester;
            bool pay=!t.CareOnly&&Online(receiver,t.Side);
            int count=0,credit=0;
            for(int i=0;i<team.Members.Length;i++)
            {
                var m=team.Members[i];
                if((t.Manifest&(1u<<i))==0||!m.Part||m.Part.hitPoints<=0||m.Model.Dead)continue;
                count++;
                var record=identities.GetValue(m,_=>new Record());
                if(record.Paid||!pay)continue;
                record.Paid=true;credit++;
            }
            if(count==0)return 0;
            VcsMedical.Recovered(team,t.Manifest);
            if(pay)
            {
                float before=receiver.Allocation;
                if(credit>0)t.Side.RewardPlayer(receiver,null,credit*RescueValue,credit*RescueValue,FactionHQ.RewardType.None);
                float received=Mathf.Max(0,receiver.Allocation-before);
                if(GameManager.GetLocalPlayer<Player>(out var local)&&local==receiver)DeliveryNotice(count,received);
                else if(receiver.Owner!=null)
                {
                    using var stream=new MemoryStream(6);using var w=new BinaryWriter(stream);
                    w.Write((byte)count);w.Write((byte)credit);w.Write(received);
                    SquadNet.SendAuthenticated(receiver.Owner,Report,stream.ToArray());
                }
            }
            return count;
        }
    }

    internal static partial class VcsGrenades
    {
        internal static void Evacuate(Member original,Member patient)
        {
            if(bags.TryGetValue(original,out var pouch))
            {bags.Remove(patient);bags.Add(patient,pouch);bags.Remove(original);}
        }
    }
}
