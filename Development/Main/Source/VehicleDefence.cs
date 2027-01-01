using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static bool missilePicture;
        static uint heldFireCard;
        static bool heldByPad;
        static bool CanIntercept(Mount m)=>m!=null&&m.Weapon&&m.Weapon.info&&
            m.Weapon.info.effectiveness.antiMissile>.001f;
        // The stock LADS gives aircraft zero AI priority. Keep its automatic
        // defence untouched. A crew may optically follow a reported aircraft
        // with that emitter under the same range, LOS and beam interlocks.
        static bool CanEngageAir(Mount m,Unit u)=>u is Missile?CanIntercept(m):
            u is Aircraft&&m!=null&&m.Weapon&&m.Weapon.info&&!FpvDefence.Blocked(m.Weapon,u)&&
                (m.Beam!=null||m.Weapon.info.effectiveness.antiAir>.001f);
        // A crew may point a direct-fire gun or ATGM at an aircraft even
        // when the stock AI would assign the weapon no anti-air priority.
        static bool SurfaceDirect(Station l,Mount m)=>l.Desk==OperatorDesk.Surface&&
            (m.Weapon is Gun||m.Missile)&&m.Weapon.info.effectiveness.antiSurface>.001f;
        static bool CompatibleTrack(Station l,Mount m,Unit u)
        {
            if(m==null||!m.Weapon||!m.Weapon.info||FpvDefence.Blocked(m.Weapon,u))return false;
            if(l.Desk==OperatorDesk.Air)
                return CanEngageAir(m,u)||u is GroundVehicle&&m.Weapon is Gun&&m.Weapon.info.effectiveness.antiSurface>.001f;
            if(l.Desk==OperatorDesk.Surface&&(u is Aircraft||u is Building))return SurfaceDirect(l,m);
            return l.Desk==OperatorDesk.Artillery||u is GroundVehicle;
        }
        static int CompatibleStore(Unit track)
        {
            for(int i=0;i<mine.Mounts.Length;i++)
            {
                int n=(mine.Input.Weapon+i)%mine.Mounts.Length;
                var m=mine.Mounts[n];
                if(Suitable(mine,m)&&CanEngageAir(m,track))return n;
            }
            return -1;
        }
        static bool MissileScope=>operatorPage&&AirDesk&&CanIntercept(CurrentMount)&&
            (missilePicture||localPicture||!filterTracks);
        static string AirFilter=>missilePicture?"MISSILE":localPicture?"SENSOR":filterTracks?"AIR":"ALL";
        static bool DirectThreat(Missile m)=>m&&m.targetID.Id!=0&&m.targetID.Id==mine.Unit.persistentID.Id;
        static string TrackName(Unit u)=>u is Missile missile?VcsDatalink.MissileName(missile):
            u&&u.definition&&!string.IsNullOrEmpty(u.definition.unitName)?Fit(u.definition.unitName.ToUpperInvariant(),20):"CONTACT";

        static void ChangePicture()
        {
            // Start with ALL. Keep the highest-priority intercept filter one click away.
            if(!filterTracks)
            {
                filterTracks=true;missilePicture=CanIntercept(CurrentMount);
                localPicture=!missilePicture;
            }
            else if(missilePicture){missilePicture=false;localPicture=true;}
            else if(localPicture)localPicture=false;
            else filterTracks=false;
            // Filter only the picture, never a crew designation.
        }
        static bool ShownOnScope(Unit u)
        {
            if(!u||!AirDesk)return false;
            if(u is Missile&&!MissileScope||missilePicture&&!(u is Missile)||
                filterTracks&&!localPicture&&!missilePicture&&!(u is Aircraft))return false;
            return !localPicture||Detected(mine,CurrentMount,u);
        }

        // Fast tracks do not wait for the half-second general map cache.
        // Look only at our faction's live reports. Never enumerate world units
        // or use an unreported seeker target as a source of position.
        readonly struct AirTrack
        {
            internal readonly Missile Missile;
            internal readonly Vector3 Point;
            internal readonly float Distance;
            internal readonly bool Own,Closing;
            internal AirTrack(Missile m,Vector3 p)
            {
                Missile=m;Point=p;Distance=(p-mine.Unit.transform.position).sqrMagnitude;
                Own=DirectThreat(m);Closing=!Own&&VcsDatalink.Approaching(m,mine.Unit,p);
            }
        }
        static readonly List<AirTrack> airTracks=new(16);
        static int CompareThreat(AirTrack a,AirTrack b)
        {
            int order=b.Own.CompareTo(a.Own);
            if(order==0)order=b.Closing.CompareTo(a.Closing);
            if(order==0)order=a.Distance.CompareTo(b.Distance);
            return order!=0?order:a.Missile.persistentID.Id.CompareTo(b.Missile.persistentID.Id);
        }
        static void ScanMissiles(bool sort)
        {
            airTracks.Clear();
            if(!MissileScope)return;
            var hq=mine.Unit.NetworkHQ;
            if(!hq||hq.trackingDatabase==null)return;
            foreach(var report in hq.trackingDatabase.Values)
            {
                if(report==null||!report.Observed()||!report.TryGetUnit(out var unit)||!(unit is Missile m)||
                    !m||!ShownOnScope(m)||!Report(mine,m,out var p)||!chart.Contains(ToChart(p)))continue;
                airTracks.Add(new AirTrack(m,p));
            }
            if(sort&&airTracks.Count>1)airTracks.Sort(CompareThreat);
        }
        static void PlotMissiles()
        {
            ScanMissiles(false);
            foreach(var track in airTracks)
            {
                var a=ToChart(track.Point);
                if(a.x<chart.x+6||a.y<chart.y+6||a.x>chart.xMax-6||a.y>chart.yMax-6)continue;
                if(previewPick)Preview(track.Missile,a);
                var c=track.Own?deckRed:deckOrange;
                if(!(painting?ink.Symbol(track.Missile,a,15,c,false,false,0):
                    MapSymbols.Draw(track.Missile,false,false,a,chart,15,0,c)))
                for(int t=-2;t<=2;t++)
                {
                    float d=Mathf.Abs(t)*2;
                    Tile(a.x-6+d,a.y+2*t-1,2.4f,2.4f,c);
                    Tile(a.x+4-d,a.y+2*t-1,2.4f,2.4f,c);
                }
                if(track.Own)Tile(a.x-1,a.y-1,2,2,deckWhite);
                else if(track.Closing)Tile(a.x-3,a.y-1,6,2,deckOrange);
            }
        }
        static bool NextMissile(bool wrap)
        {
            ScanMissiles(true);
            if(airTracks.Count==0)return false;
            int at=0;
            if(mine.Order?.Track is Missile m)
                for(int i=0;i<airTracks.Count;i++)if(airTracks[i].Missile==m){at=i+1;break;}
            if(at>=airTracks.Count&&!wrap)return false;
            SelectMark(airTracks[at%airTracks.Count].Missile,default);return true;
        }

        // Only a new physical press on an enabled key can begin a held burst.
        // Moving off that key or changing a track requires a fresh press.
        static void BeginKeyFire()
        {
            triggerKey=true;
            if(!HeldStore||mine.Order==null)return;
            heldFireCard=mine.Order.Serial;heldByPad=!overlayPointer&&stickPointer;
        }
        static bool HoldingKeyFire(Station l)
        {
            if(heldFireCard==0)return false;
            if((!console&&!overlayPointer)||!operatorPage||!HeldStore||l.Order==null||l.Order.Serial!=heldFireCard||
                l.Order.Lost||!l.Weapons||l.Input.AutoGun||
                l.Signal==VehicleSignal.Blocked||l.Signal==VehicleSignal.Friendly||
                (overlayPointer?heldByPad||!Input.GetMouseButton(0)||!OverFireSwitch():
                    heldByPad!=stickPointer||!reaching&&transition<.97f||
                    !(heldByPad?VcsPad.ConfirmHeld&&screenChoice==8:Input.GetMouseButton(0)&&HardwareIndex(Input.mousePosition)==8)))
            {
                heldFireCard=0;return false;
            }
            return true;
        }
    }
}
