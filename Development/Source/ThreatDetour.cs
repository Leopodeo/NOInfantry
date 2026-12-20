using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class ThreatDetour
    {
        private struct Contact
        {
            internal Vector3 Point;
            internal float Strength;
            internal bool Armored;
        }

        private readonly List<Contact> contacts=new List<Contact>(12);
        private GlobalPosition entry,exit;
        private Unit threat;
        private float nextProbe,expires;
        private bool passedEntry;
        internal bool Active;

        internal void Clear()
        {
            if(Active)SquadNet.Dirty=true;
            Active=false;threat=null;nextProbe=0f;
        }

        internal bool Guide(Squad squad,GlobalPosition waypoint,out Vector3 next,out bool changed)
        {
            next=default;
            changed=false;
            if(!Plugin.CombatReactions.Value||!squad.AutonomousObjectives||squad.ManualDestination||
                squad.HasPendingManualOrder||squad.EditorHold||EditorWaypoints.Owns(squad)||MapRoutes.Count(squad)>0||
                squad.Engagement!=null||squad.ChargeOrder!=null||SFRescue.Owns(squad)||IndirectFire.Owns(squad))
            {
                changed=Active;
                Clear();
                return false;
            }

            var here=squad.transform.position;
            if(Active)
            {
                if(!passedEntry&&Flat(entry.ToLocalPosition()-here).sqrMagnitude<2.5f*2.5f)
                {passedEntry=true;changed=true;}
                next=(passedEntry?exit:entry).ToLocalPosition();
                if(Time.time<expires&&threat!=null&&!threat.disabled&&
                    (!passedEntry||Flat(next-here).sqrMagnitude>2.5f*2.5f))return true;
                Clear();
                squad.Route?.Rebuild(squad);
                changed=true;
                nextProbe=Time.time+4f;
                return false;
            }

            if(Time.time<nextProbe)return false;
            nextProbe=Time.time+3f+squad.Vehicle.persistentID.Id%11*.09f;
            if(!(squad.Vehicle.HQ.Value is FactionHQ faction))return false;
            var target=squad.Destination.ToLocalPosition();
            var direction=Flat(waypoint.ToLocalPosition()-here);
            if(direction.sqrMagnitude<18f*18f)direction=Flat(target-here);
            if(direction.sqrMagnitude<.01f)return false;
            direction.Normalize();
            var lateral=Vector3.Cross(Vector3.up,direction);
            var towardGoal=Flat(target-here);
            float horizon=Mathf.Min(440f,Vector3.Dot(towardGoal,direction));
            if(horizon<80f)return false;

            contacts.Clear();
            Unit nearest=null;
            float closest=horizon;
            Vector3 center=default;
            bool armoredThreat=false;
            foreach(var enemy in NativeContacts.For(faction))
            {
                if(!(enemy is GroundVehicle vehicle)||enemy.disabled||
                    !faction.trackingDatabase.TryGetValue(enemy.persistentID,out var report)||report==null)continue;
                var point=report.GetPosition().ToLocalPosition();
                var delta=Flat(point-here);
                float forward=Vector3.Dot(delta,direction);
                if(forward<20f||forward>horizon+90f||Mathf.Abs(Vector3.Dot(delta,lateral))>175f)continue;
                bool armored=vehicle.definition is VehicleDefinition def&&(def.vehicleType==VehicleType.AFV||def.vehicleType==VehicleType.MBT);
                var enemySquad=vehicle.GetComponent<Squad>();
                contacts.Add(new Contact{Point=point,Armored=armored,Strength=enemySquad!=null?enemySquad.AliveCount:armored?10f:4f});
                float corridor=armored?72f:48f;
                if(forward>=closest||Mathf.Abs(Vector3.Dot(delta,lateral))>corridor)continue;
                nearest=enemy;closest=forward;center=point;armoredThreat=armored;
            }
            if(nearest==null)return false;

            int launchers=0,armed=0;
            foreach(var member in squad.Members)
            {
                if(member.Model.Dead||member.Part.hitPoints<=0||FieldOperators.Detached(member))continue;
                if(member.Weapon is Gun gun&&SquadSupply.GunAmmo(gun)>0)armed++;
                if(member.Secondary==null||ShortAT.Remaining(member.Secondary)<=0)continue;
                if(member.Role==Role.GuidedAntiTank||member.Role==Role.AntiTank||
                    InfantryProjectiles.IsRocket(member.Secondary.info))launchers++;
            }
            float strength=0f;
            int armor=0;
            foreach(var contact in contacts)
            {
                if(Flat(contact.Point-center).sqrMagnitude>105f*105f)continue;
                strength+=contact.Strength;
                if(contact.Armored)armor++;
            }
            // One isolated rifle team is a fight a comparable infantry
            // squad can take. Armor without suitable weapons and an opposing
            // group with a substantial strength advantage trigger avoidance.
            if(!(armor>launchers||armed==0&&launchers==0||strength>Mathf.Max(3f,armed*1.55f+launchers*5f)))return false;

            float radius=armor>0||armoredThreat?70f:50f;
            if(Flat(here-center).sqrMagnitude<radius*radius||
                Flat(target-center).sqrMagnitude<radius*radius||
                closest+radius>horizon+35f)return false;
            float best=float.PositiveInfinity;
            GlobalPosition start=here.ToGlobalPosition();
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 first=center-direction*(radius*.95f)+lateral*(side*(radius+17f));
                Vector3 second=center+direction*(radius*1.05f)+lateral*(side*(radius+17f));
                if(!WalkSurface.Ground(first,squad.Vehicle,null,Plugin.GroundHeight.Value,out first)||
                    !WalkSurface.Ground(second,squad.Vehicle,null,Plugin.GroundHeight.Value,out second))continue;
                var onward=Flat(target-second);
                var join=second+Vector3.ClampMagnitude(onward,150f);
                if(!WalkSurface.Ground(join,squad.Vehicle,null,Plugin.GroundHeight.Value,out join))continue;
                float risk=0f;
                foreach(var contact in contacts)
                {
                    float space=contact.Armored?70f:50f;
                    float line=Mathf.Min(Separation(contact.Point,here,first),
                        Separation(contact.Point,first,second),Separation(contact.Point,second,join));
                    risk+=line<space?350f:Mathf.Max(0f,space*1.5f-line);
                }
                if(risk>=350f)continue;
                var a=first.ToGlobalPosition();var b=second.ToGlobalPosition();
                float cost=Flat(first-here).magnitude+Flat(second-first).magnitude+Flat(target-second).magnitude+risk;
                if(cost>=best||!RoadRoute.DirectClear(squad,start,a)||!RoadRoute.DirectClear(squad,a,b)||
                    !RoadRoute.DirectClear(squad,b,join.ToGlobalPosition()))continue;
                entry=a;exit=b;best=cost;
            }
            if(float.IsPositiveInfinity(best))return false;
            Active=true;threat=nearest;passedEntry=false;expires=Time.time+140f;
            next=entry.ToLocalPosition();changed=true;SquadNet.Dirty=true;
            InfantryDiagnostics.Event("threat_detour",squad,"reported ground contact="+nearest.persistentID.Id+" opposing strength="+strength.ToString("F1"));
            return true;
        }

        private static float Separation(Vector3 point,Vector3 a,Vector3 b)
        {
            var line=Flat(b-a);
            var offset=Flat(point-a);
            float t=Mathf.Clamp01(Vector3.Dot(offset,line)/Mathf.Max(.001f,line.sqrMagnitude));
            return (offset-line*t).magnitude;
        }

        private static Vector3 Flat(Vector3 value){value.y=0f;return value;}
    }
}
