using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static float ScopeMetres=>DetailTitle=="TRACKS"?(rangeStep==0?10000:rangeStep==1?25000:5000):
            rangeStep==0?1000:rangeStep==1?3000:300;
        static string ScopeRangeLabel=>Distance(ScopeMetres);

        readonly struct CabContact
        {
            internal readonly Unit Unit;
            internal readonly Vector3 Offset;
            internal readonly float Range;
            internal readonly bool Local;
            internal CabContact(Unit u,Vector3 d,bool local)
            {
                Unit=u;Offset=d;Range=new Vector2(d.x,d.z).magnitude;Local=local;
            }
        }
        sealed partial class CabSystems
        {
            internal readonly List<CabContact> Nearby=new(32);
            internal int Broken,Parts,Layer;
            internal float ScanAt;
            internal uint SelectedId;
            internal void SampleSupport(Station l)
            {
                bool hostile=DetailTitle=="TRACKS";
                if(Time.unscaledTime<ScanAt)return;
                ScanAt=Time.unscaledTime+.28f;
                Nearby.Clear();
                if(ServicePage){SampleService(l);return;}
                if(DetailTitle=="STORES"||DetailTitle=="MANIFEST")return;
                var hq=l.Unit.NetworkHQ;
                if(!hq)return;
                if(!hostile)
                {
                    Parts=Broken=0;
                    var parts=l.Unit.GetAllParts();
                    if(parts!=null)foreach(var part in parts)if(part)
                    {
                        Parts++;if(part.hitPoints<=0||part.IsDetached())Broken++;
                    }
                }
                float range=ScopeMetres;
                void Consider(Unit u)
                {
                    if(!u||u.disabled||!u.definition&&!(u is Missile)||u==l.Unit||
                        (hostile?((Layer==0?!(u is Aircraft):Layer==1?!(u is Missile):!(u is Missile||u is Aircraft))||
                        !NativeContacts.KnownEnemy(hq,u)):(!(u is GroundVehicle||u is Aircraft)||u.NetworkHQ!=hq))||
                        !hq.TryGetKnownPosition(u,out var p)||u.TryGetComponent<Squad>(out var team)&&
                        team.Mode==SquadMode.Carried)return;
                    var d=p.ToLocalPosition()-l.Unit.transform.position;
                    if(d.x*d.x+d.z*d.z>range*range)return;
                    bool local=hostile&&Scanning&&Sensor&&Sensor.detectedTargets!=null&&Sensor.detectedTargets.Contains(u);
                    if(hostile&&Layer==2&&!local)return;
                    Nearby.Add(new CabContact(u,d,local));
                }
                if(hostile)
                {
                    if(Layer==0){foreach(var u in NativeContacts.For(hq))Consider(u);}
                    else if(hq.trackingDatabase!=null)
                        foreach(var entry in hq.trackingDatabase.Values)
                            if(entry!=null&&entry.Observed()&&entry.TryGetUnit(out var unit))Consider(unit);
                }
                else foreach(var id in hq.factionUnits)if(id.TryGetUnit(out var ally))Consider(ally);
                Nearby.Sort((a,b)=>a.Range.CompareTo(b.Range));
                if(SelectedId!=0)for(int i=0;i<Nearby.Count;i++)
                    if(Nearby[i].Unit.persistentID.Id==SelectedId){rosterPage=i;break;}
                if(rosterPage>=Nearby.Count)rosterPage=0;
            }
        }

        static void DrawSystemPage()
        {
            if(systemsTab==0){if(ShowRear)ReverseDisplay();else SystemDiagram();SystemRows();return;}
            if(systemsTab==1){DriveDetail();return;}
            if(RearPage){ManifestDetail();return;}
            if(DetailTitle=="PICKUP"){PickupDisplay();return;}
            if(SectionPage){SectionDisplay();return;}
            if(ServicePage){ServiceDisplay();return;}
            if(DetailTitle=="STORES"){StoresDetail();return;}
            SupportDetail();
        }

        static void BarReadout(float y,string title,string value,float fraction,Color32 tint,bool signed=false)
        {
            TypeAt(140,y,155,title,deckGrey,14,TextAnchor.MiddleLeft,true);
            TypeAt(294,y,167,value,tint,16,TextAnchor.MiddleRight,true);
            const float length=320;
            float start=140+(signed?length*.5f:0),end=start+Mathf.Clamp(fraction,signed?-1:0,1)*length*(signed?.5f:1);
            Tile(140,y+16,length,7,plotLine);
            Tile(Mathf.Min(start,end),y+16,Mathf.Abs(start-end),7,tint);
            if(signed)Tile(start-1,y+11,2,17,plotText);
        }
        static void DriveDetail()
        {
            var v=mine.Ground;
            float speed=Speed(mine);
            bool locked=Handling(v);
            float max=Mathf.Max(1f,v.GetTopSpeed());
            if(rearView)ReverseDisplay();
            else
            {
                CenterAt(300,63,316,"DRIVELINE     /     "+Bearing(Heading(v.transform.forward)),phosphor,17);
                CenterAt(300,133,310,Mathf.Abs(speed).ToString("00"),plotText,78);
                CenterAt(300,181,300,(speed<-.8f?"REV   /   ":speed>.8f?"FWD   /   ":"")+"KM/H",deckGrey,16);
                BarReadout(216,"SPEED LIMIT",LimitText,mine.Limiter!=0?limits[mine.Limiter]/max:1,
                    mine.Limiter!=0?deckOrange:phosphor);
                BarReadout(264,"STEERING",mine.Manual?(100*mine.Input.Turn).ToString("+0;-0;0")+" %":"CREW",
                    mine.Manual?mine.Input.Turn:0,phosphor,true);
                BarReadout(312,"THROTTLE",mine.Manual?(100*mine.Input.Throttle).ToString("+0;-0;0")+" %":"CREW",
                    mine.Manual?mine.Input.Throttle:0,phosphor,true);
                CenterAt(300,366,317,locked?"RAMP INTERLOCK":PowerLabel(),locked||mine.ParkBrake?deckOrange:plotText,17);
            }
            DataRow(0,"DRIVER   /   "+Bearing(Heading(v.transform.forward)),Driver(mine),phosphor,16);
            DataRow(1,"PITCH   /   ROLL",Pitch(v.transform.forward)+"    "+Pitch(v.transform.right),plotText,17);
            DataRow(2,"SPEED   /   KM/H",speed.ToString("0.0"),plotText,20);
            DataRow(3,"AI ORDERS",v.GetHoldOrderedByPlayer()?"HOLD":v.GetHoldPosition()?"STATIONARY":"RELEASED",v.GetHoldPosition()?deckOrange:phosphor,16);
            DataRow(4,"DESTINATION",systems.Route,phosphor,16);
            DataRow(5,"MANUAL LIMIT",LimitText,mine.Limiter==0?deckGrey:deckOrange);
        }

        static void ManifestDetail()
        {
            var s=systems;var team=s.Section;
            TypeAt(138,64,320,team?Fit(team.Spec.Name.ToUpperInvariant(),28):"TROOP COMPARTMENT",phosphor,17,TextAnchor.MiddleLeft,true);
            Tile(136,82,325,1,plotLine);
            int seats=team?.Members?.Length??0;
            int leader=team?VcsRules.Leader(team):-1;
            if(seats==0)
            {
                CenterAt(298,182,318,"VACANT",plotText,27);
                CenterAt(298,218,318,s.Seats+"   PASSENGER SEATS",deckGrey,16);
            }
            else
            {
                int columns=seats>9?2:1;
                float width=325f/columns;
                int rows=(seats+columns-1)/columns;
                float height=Mathf.Min(37,253f/rows);
                for(int i=0;i<seats;i++)
                {
                    var m=team.Members[i];
                    bool present=m.Part&&!m.Model.Dead&&m.Part.hitPoints>0;
                    bool wound=present&&VcsMedical.Patient(m)!=null;
                    bool outside=present&&team.Mode==SquadMode.Deploying&&team.Deployment?.ReleaseTimes?.Length==seats&&team.Deployment.Outside(i);
                    bool seated=present&&team.Mode==SquadMode.Boarding&&team.Boarding?.Phases?.Length==seats&&
                        team.Boarding.Phases[i]>=2&&team.Boarding.Phases[i]<=5;
                    Color32 tint=!present?inactive:wound?deckOrange:i==leader?deckGreen:plotText;
                    float x=136+i/rows*width,y=89+(i%rows)*height;
                    if(i%rows%2==0)Tile(x,y,width-3,height-1,deckTile);
                    float mid=y+height*.5f;
                    TypeAt(x+7,mid,32,(i+1).ToString("00"),tint,14,TextAnchor.MiddleLeft,true);
                    TypeAt(x+38,mid,width-42,Fit(VcsHud.RoleName(m).ToUpperInvariant(),columns==2?13:19),tint,columns==2?13:15,TextAnchor.MiddleLeft,true);
                    if(columns==1)TypeAt(x+219,mid,94,!present?VcsMedicalEvac.Absence(m):outside?"CLEAR":seated?"INSIDE":wound?"DOWN":i==leader?"LEAD":"READY",tint,13,TextAnchor.MiddleRight,true);
                    else if(i==leader||!present||wound)Tile(x,y+3,3,height-6,tint);
                }
            }
            BarReadout(353,"REAR ACCESS",s.RampText,s.Ramp,s.Interlock?deckOrange:phosphor);
            DataRow(0,"MANIFEST",s.Riders+"  /  "+s.Seats,plotText,21);
            DataRow(1,"SQUAD",s.Transfer,s.Section?phosphor:inactive,16);
            DataRow(2,"DISMOUNT",!HasTeam?"--":s.Section.GroundAutoDismount?"AUTOMATIC":"MANUAL",phosphor,16);
            DataRow(3,"TRAVEL LOCK",s.Interlock?"ENGAGED":"CLEAR",s.Interlock?deckOrange:phosphor,16);
            DataRow(4,"SPEED",Speed(mine).ToString("0.0")+" KM/H",plotText,17);
            DataRow(5,"DESTINATION",s.Route,phosphor,16);
        }

        static void StoresDetail()
        {
            int stores=mine.Mounts.Length;
            int selected=rosterPage;
            selected=Mathf.Clamp(selected,0,stores-1);
            TypeAt(140,61,320,"ARMAMENT     /     "+stores.ToString("00")+" STATIONS",phosphor,17,TextAnchor.MiddleLeft,true);
            int first=selected/5*5;
            for(int i=first;i<Math.Min(stores,first+5);i++)
            {
                var m=mine.Mounts[i];var w=m.Weapon;
                float y=81+56*(i-first);
                if(i==selected){Tile(137,y,325,53,deckTile);Tile(137,y,4,53,phosphor);}
                TypeAt(147,y+17,221,(i+1).ToString("00")+"    "+Fit(m.Label,18),i==selected?phosphor:plotText,15,TextAnchor.MiddleLeft,true);
                int total=w?w.GetAmmoTotal():0;
                TypeAt(369,y+17,83,!w?"OUT":w is Laser?"BEAM":total.ToString(),w?plotText:deckRed,16,TextAnchor.MiddleRight,true);
                float load=w&&w is not Laser?Mathf.Clamp01((float)total/Mathf.Max(1,w.GetFullAmmo())):0;
                Tile(148,y+35,303,6,plotLine);Tile(148,y+35,303*load,6,load<.2f?deckOrange:phosphor);
            }
            var gun=mine.Mounts[selected];var weapon=gun.Weapon;
            CenterAt(300,369,320,mine.Weapons?mine.Input.AutoGun?"GUNNER   /   AUTO":"GUNNER   /   MANUAL":"INVENTORY   /   VIEW ONLY",deckGrey,14);
            DataRow(0,"STATION   "+(selected+1),Fit(gun.Label,18),phosphor,16);
            if(!weapon){DataRow(1,"STATUS","OFF LINE",deckRed);return;}
            int loaded=weapon.GetAmmoLoaded(),reserve=Mathf.Max(0,weapon.GetAmmoTotal()-loaded);
            if(weapon is Laser)DataRow(1,"BEAM",LaserState(mine),plotText,15);
            else DataRow(1,"LOADED   /   RESERVE",loaded+"   /   "+reserve,plotText,19);
            DataRow(2,"BEARING",gun.Muzzle?Bearing(Heading(gun.Muzzle.forward)):"--",phosphor);
            DataRow(3,gun.Missile?"TUBE EL":"BORE EL",gun.Muzzle?Pitch(gun.Muzzle.forward):"--",plotText);
            DataRow(4,"MAX RANGE",weapon.info&&weapon.info.targetRequirements.maxRange>0?Distance(weapon.info.targetRequirements.maxRange):"--",phosphor);
            DataRow(5,"FIRE CONTROL",!mine.Weapons?TurretOwner():mine.Input.Weapon!=selected?"PREVIEW":Indicator(mine),plotText,16);
        }
    }
}
