using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static bool drivePage,localPicture;
        static int HardwareIndex(Vector3 pixel)
        {
            var c=VcsView.Camera;
            if(!face||!c)return -1;
            var ray=c.ScreenPointToRay(pixel);
            var point=face.InverseTransformPoint(ray.origin);
            var axis=face.InverseTransformDirection(ray.direction);
            if(axis.z<.1f)return -1;
            // Each hardware plane has its own depth. A click on a glass legend
            // cannot hit its key or the safety lever below the face instead.
            Vector3 OnPlane(float z)=>point+axis*((z-point.z)/axis.z);
            var p=OnPlane(CabPivot(0).z);
            for(int i=0;i<keyRows.Length;i++)
            {
                var d=p-CabPivot(keyRows[i]);
                if(Mathf.Abs(d.x)<.0145f&&Mathf.Abs(d.y)<.0153f)return i;
            }
            p=OnPlane(CabPivot(12).z-.02f);
            for(int i=12;i<=13;i++)
            {
                var d=p-CabPivot(i);
                if(Mathf.Abs(d.x)<.0235f&&Mathf.Abs(d.y)<.009f)return i==12?-2:-3;
            }
            p=OnPlane(CabPivot(16).z);
            for(int i=16;i<18;i++)
            {
                var d=p-CabPivot(i);
                if(d.x*d.x+d.y*d.y<.031f*.031f)return i==16?-4:-5;
            }
            return -1;
        }
        static void BrakeSelector()
        {
            if(!BrakeAuthority||!mine.Ground||Handling(mine.Ground)){CabCue(denied:true);return;}
            if(!mine.ParkBrake)mine.Park();
            else
            {
                mine.Input.AutoDrive=!mine.Helm;mine.ParkBrake=mine.Input.Brake=false;
                mine.Input.Turn=mine.Input.Throttle=0;
            }
            CabCue("VehicleLever");
        }
        static bool AirDesk=>mine.Desk==OperatorDesk.Air;
        static Mount CurrentMount=>mine.Input.Weapon<mine.Mounts.Length?mine.Mounts[mine.Input.Weapon]:null;
        static float MountRange(Mount m)=>m?.Weapon&&m.Weapon.info?m.Weapon.info.targetRequirements.maxRange:0;
        static float Envelope=>MountRange(mine.Weapons?CurrentMount:FeedSeat(mine).Selected);
        static bool SurfaceDesk=>mine.Desk==OperatorDesk.Surface;
        static bool ArtilleryDesk=>mine.Desk==OperatorDesk.Artillery;
        static bool FreePick=>CanMarkPoint;
        static string DeskLabel=>AirDesk?"AIR DEF":SurfaceDesk?"SURFACE":systems?.Role=="MLRS"?"MLRS":"ARTY";
        static int surfaceFilter;
        static string SurfaceFilter=>surfaceFilter==0?"ALL":surfaceFilter==1?"VEHICLE":"SQUAD";
        static bool SurfaceShown(Unit u)=>surfaceFilter==0||u is GroundVehicle&&u.TryGetComponent<Squad>(out _)==(surfaceFilter==2);
        static bool HeldStore=>(AirDesk||SurfaceDesk)&&CurrentMount?.Missile==false&&
            (!SurfaceDesk||CurrentMount.Weapon&&CurrentMount.Weapon.info&&CurrentMount.Weapon.info.fireInterval<.25f);
        static float FitSpan()=>Mathf.Clamp(Envelope*2.15f,4000,80000);

        static void SetOperatorPage(bool on)
        {
            if(!on&&mine.Order?.Salvo?.Running==true)EndSalvo(mine,"CEASED");
            if(on)
            {
                if(!FireDesk(mine)||!mine.Weapons)return;
                if(!Suitable(mine,CurrentMount))SelectStore();
                // Opening a page is observation. Locking a mark or operating
                // the weapon is an explicit manual handover.
                crewSpan=span;filterTracks=!AirDesk;localPicture=missilePicture=false;surfaceFilter=0;
                EnsureStationary(mine);
            }
            else crewSpan=span;
            drivePage=systemsPage=false;operatorPage=on;triggerKey=false;
            screenChoice=on?0:11;chartCursor=chart.center;nextPaint=0;
            CabCue();
        }
        static void SelectStore()
        {
            for(int i=1;i<=mine.Mounts.Length;i++)
            {
                int n=(mine.Input.Weapon+i)%mine.Mounts.Length;
                if(!Suitable(mine,mine.Mounts[n]))continue;
                if(n!=mine.Input.Weapon)SwitchMount(n);
                filterTracks=!AirDesk;missilePicture=localPicture=false;
                return;
            }
        }
        static bool AlternateStore()
        {
            for(int i=0;i<mine.Mounts.Length;i++)
                if(i!=mine.Input.Weapon&&Suitable(mine,mine.Mounts[i]))return true;
            return false;
        }
        static bool OperatorAvailable(int i)
        {
            var op=mine.Order;
            if(i==0||i==10)return true;
            if(!FireDesk(mine)||!mine.Weapons)return false;
            if(volleyActive)return i==3||i==5||i==8;
            if(ArtilleryDesk&&!MultipleMissiles&&SalvoAvailable(i,out bool enabled))return enabled;
            return i switch
            {
                1=>AirDesk||SurfaceDesk||FreePick,2=>true,3=>op!=null,4=>AlternateStore(),
                5=>mapPinned||op!=null&&!op.Lost,
                6=>span<80000,7=>BrakeAuthority,
                8=>!mine.Input.AutoGun&&op!=null&&!op.Lost&&(mine.Signal==VehicleSignal.Ready||MultipleMissiles),
                9=>op!=null&&!op.Lost,11=>span>4000,
                _=>false
            };
        }
        static void OperatorSwitch(int i)
        {
            if(volleyActive&&i==8){HaltVolley("CANCELLED");CabCue();return;}
            if(ArtilleryDesk&&!MultipleMissiles&&SalvoKey(i))return;
            switch(i)
            {
                case 0:SetOperatorPage(false);return;
                case 1:
                    if(AirDesk)ChangePicture();
                    else if(SurfaceDesk)
                    {
                        surfaceFilter=(surfaceFilter+1)%3;
                        // A picture filter changes visibility only.
                    }
                    else filterTracks=!filterTracks;
                    break;
                case 2:NextTrack();return;
                case 3:DropLock(mine,false);return;
                case 4:SelectStore();return;
                case 5:
                    if(mapPinned)FollowHull();
                    else if(mine.Order!=null&&!mine.Order.Lost)
                    {
                        var mark=mine.Order.Mark;
                        CancelPan();PinMap(new Vector2(mark.x,mark.z));
                    }
                    break;
                case 6:case 11:
                    StepScale(i==11?-1:1);
                    nextPaint=0;break;
                case 7:BrakeSelector();return;
                case 8:if(MultipleMissiles)CommitVolley();else BeginKeyFire();return;
                case 9:
                    ChooseView(Sensor);
                    return;
                case 10:ToggleConsole(false);return;
            }
            CabCue();
        }
        static void NextTrack()
        {
            if(targets.Count>1){CyclePrimary();return;}
            if(MissileScope&&(missilePicture||mine.Order?.Track is Missile||mine.Order==null)&&NextMissile(missilePicture))return;
            if(missilePicture){Vcs.Notify("No reported missiles in this sector.");CabCue(denied:true);return;}
            var tracks=PlotReports();
            int start=-1;
            if(mine.Order?.Track)for(int i=0;i<tracks.Count;i++)
                if(tracks[i].Unit==mine.Order.Track){start=i;break;}
            for(int n=1;n<=tracks.Count;n++)
            {
                var report=tracks[(start+n)%tracks.Count];
                if(report.Friendly||report.LastKnown)continue;
                var u=report.Unit;
                if(u is Missile||!Report(mine,u,out var at)||!chart.Contains(ToChart(at))||
                    AirDesk&&!ShownOnScope(u)||SurfaceDesk&&!SurfaceShown(u))continue;
                if(MissileScope&&start>=0&&start+n>=tracks.Count&&NextMissile(true))return;
                SelectMark(u,default);return;
            }
            if(MissileScope&&NextMissile(true))return;
            Vcs.Notify(AirDesk?"No compatible tracks in this sector.":"No reported vehicles in this sector.");
            CabCue(denied:true);
        }
        // A faded symbol is not empty road. Only a deliberate artillery
        // pick may reuse the stored coordinates, never the moving unit ID.
        static bool PickHistoricalPoint(Vector2 pixel,float best)
        {
            if(operatorPage&&AirDesk&&localPicture)return false;
            Vector2 offset=default;
            bool found=false,ground=false;
            foreach(var report in PlotReports())
            {
                if(!report.LastKnown||report.Friendly)continue;
                if(operatorPage&&(SurfaceDesk&&!SurfaceShown(report.Unit)||
                    AirDesk&&filterTracks&&(missilePicture?!report.Missile:!(report.Unit is Aircraft))))continue;
                var pin=ToChart(report.Point);
                float cost=(pin-pixel).sqrMagnitude;
                if(cost>=best||pin.x<chart.x+6||pin.y<chart.y+6||pin.x>chart.xMax-6||pin.y>chart.yMax-6)continue;
                var delta=report.Point-mine.Unit.transform.position;
                offset=new Vector2(delta.x,delta.z);
                found=true;ground=report.Unit is GroundVehicle;best=cost;
            }
            if(!found)return false;
            if(ground&&ArtilleryDesk&&FreePick)SelectMark(null,offset);
            else {Vcs.Notify("Last known position   /   No live track");CabCue(denied:true);}
            return true;
        }
        static void OperatorClick(Vector2 pixel)
        {
            if(!mine.Weapons||!FireDesk(mine)){CabCue(denied:true);return;}
            // Explicit ground selection bypasses contact snapping, including
            // when the plotted symbol is directly over the desired location.
            if(PointModifier)
            {
                if(FreePick)SelectMark(null,MapOffset(pixel));
                else {Vcs.Notify("This store requires a unit track");CabCue(denied:true);}
                return;
            }
            Unit selected=null;
            float best=PickPixels*PickPixels;
            if(MissileScope)
            {
                ScanMissiles(false);
                foreach(var track in airTracks)
                {
                    float cost=(ToChart(track.Point)-pixel).sqrMagnitude;
                    if(cost>=best)continue;
                    best=cost;selected=track.Missile;
                }
            }
            // Clicks resolve the faction's latest reports, including contacts
            // that arrived since the shared navigation map last refreshed.
            var database=mine.Unit.NetworkHQ?.trackingDatabase;
            if(database!=null&&(AirDesk?!missilePicture:filterTracks||!FreePick))
                foreach(var report in database.Values)
                {
                    if(report==null||!report.TryGetUnit(out var u)||!report.Observed()&&!(u is Building)||u is Missile&&!ArtilleryDesk||
                        !Report(mine,u,out var p)||AirDesk&&!ShownOnScope(u)||SurfaceDesk&&!SurfaceShown(u))continue;
                    float cost=(ToChart(p)-pixel).sqrMagnitude;
                    if(cost>=best)continue;
                    best=cost;selected=u;
                }
            if((AirDesk||filterTracks||!FreePick)&&PickHistoricalPoint(pixel,best))return;
            if(selected){ToggleTrack(selected);return;}
            if(!FreePick)
            {
                Vcs.Notify(AirDesk?missilePicture?"Select a reported hostile missile.":"Select a compatible hostile air track.":SurfaceDesk?"Select a compatible reported contact.":"This launcher needs a reported ground contact.");
                CabCue(denied:true);return;
            }
            SelectMark(null,MapOffset(pixel));
        }
    }
}
