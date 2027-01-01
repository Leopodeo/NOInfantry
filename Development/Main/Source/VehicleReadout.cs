using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static string FocusLine()
        {
            if(systemsPage)
            {
                if(PickupPage)return "PICKUP   /   "+(systems.PickupId==0?"NO SQUAD":systems.ArmedPickup?"CONFIRM":"SQUAD SELECTED");
                if(ServicePage||TrackPage)
                {
                    if(rosterPage<systems.Nearby.Count)
                    {
                        var job=systems.Nearby[rosterPage];
                        if(job.Unit)return Fit(TrackName(job.Unit),17)+"   "+Distance(job.Range);
                    }
                    return ServicePage?"NO REQUESTS":"NO TRACKS";
                }
                if(systemsTab==2&&DetailTitle=="STORES"&&rosterPage<mine.Mounts.Length)
                    return "SELECT   /   "+Fit(mine.Mounts[rosterPage].Label,19);
                if(RearPage)return systems.Riders+" / "+systems.Seats+"   "+systems.Transfer+"   "+systems.RampText;
                if(systemsTab==1)return "LIMIT   "+LimitText+"     "+systems.Route;
                return systemsTab==0?systems.Role+"   /   HULL":DetailTitle+"   "+ScopeRangeLabel;
            }
            if(operatorPage)
            {
                var op=mine.Order;
                if(op?.Salvo?.Running==true)return ProgramName+"     "+op.Salvo.Remaining+" LEFT";
                if(op!=null)return op.Lost?"TRACK LOST":(op.Track?MarkedName(op.Track,true):"POINT")+
                    "    "+Distance((op.Mark.ToLocalPosition()-mine.Unit.transform.position).magnitude);
                return DeskLabel+"   /   "+(AirDesk?AirFilter:SurfaceDesk?SurfaceFilter:"SELECT MARK");
            }
            if(AirDesk)return (systems.RadarState=="NO RADAR"?"OPTICAL":systems.RadarState)+"    "+(Envelope>0?"MAX "+Distance(Envelope):"");
            if(ArtilleryDesk)return Envelope>0?"ENVELOPE   "+Distance(Envelope):systems.Route;
            if(systems.Seats>0)return systems.Riders+" / "+systems.Seats+"    BAY   "+systems.RampText;
            if(systems.Store!=null)return systems.Service+"   "+systems.Store;
            return mine.Helm?systems.Route:mine.Input.AutoGun?"AUTOMATIC":"MANUAL";
        }
        static float weaponPulse;
        static string BackupName(string label)
        {
            if(string.IsNullOrEmpty(label))return "—";
            if(label.EndsWith(" CANNON",System.StringComparison.Ordinal))label=label.Substring(0,label.Length-7);
            if(label.StartsWith("GUN ",System.StringComparison.Ordinal))label=label.Substring(4);
            return Fit(label,10);
        }
        static void StoreStrip(float w,float h)
        {
            float width=overlayPointer?304:251;
            float height=129;
            float x=w-width-ledge,y=h-ledge-height;
            bool gun=mine.Weapons&&CurrentMount?.Weapon;
            bool laser=gun&&LaserStation(mine);
            Color state=gun?Status(mine):(Color)aqua;
            Glass(x,y,width,height,true);
            var channel=FeedSeat(mine);
            bool remote=!gun&&channel!=mine&&channel.Selected?.Weapon;
            string label=gun?Fit(Armament(mine),18):remote?Fit(Armament(channel),18):"MOBILITY";
            bool cycling=ReloadProgress(mine,out float progress,out float seconds);
            string phase=gun?Indicator(mine):Title(mine.Role);
            
            int stores=mine.Mounts.Length;
            bool many=gun&&stores>1&&!laser;
            TypeAt(x+(many?44:18),y+18,width-(many?76:36),label,ice,label.Length>15?13:15,TextAnchor.MiddleLeft,true);
            if(many)
            {
                float pulse=Mathf.Clamp01((weaponPulse-Time.unscaledTime)/.42f);
                if(pulse>0)
                {
                    Color accent=aqua;accent.a=pulse*.22f;
                    FadeBar(x+14,y+5,width-28,26,accent);
                }
                Tile(x+18,y+9,18,18,Color.Lerp(aqua,ice,pulse));
                int active=mine.Input.Weapon+1;
                CenterAt(x+27,y+18,18,(active==10?0:active).ToString(),deckInk,12);
            }
            Tile(x+16,y+34,width-32,1,dimLine);
            float charge=0;
            if(gun)
            {
                if(laser)TypeAt(x+14,y+57,width-124,LaserState(mine),ice,15,TextAnchor.MiddleLeft,true);
                else
                {
                    string loaded=SupplyCurrent?mine.Loaded.ToString("00"):"--";
                    float split=loaded.Length<=2?72:loaded.Length==3?87:96;
                    TypeAt(x+14,y+56,84,loaded,ice,loaded.Length>3?29:34,TextAnchor.MiddleLeft,true);
                    BeamLine(new Vector2(x+split,y+66),new Vector2(x+split+6,y+48),1.6f,subtle);
                    TypeAt(x+split+14,y+59,58,SupplyCurrent?mine.Reserve.ToString():"--",deckGrey,16,TextAnchor.MiddleLeft,true);
                }
                int capacity=CurrentMount.Weapon.GetFullAmmo();
                charge=cycling?progress:!SupplyCurrent?0:capacity>0?Mathf.Clamp01((mine.Loaded+mine.Reserve)/(float)capacity):1;
                if(cycling)phase="RELOAD";
            }
            else
            {
                TypeAt(x+14,y+56,width-117,remote?Title(channel.Role):Fit(systems.DriveNote(mine),16),ice,14,TextAnchor.MiddleLeft,true);
                charge=Mathf.Clamp01(Mathf.Abs(mine.Input.Throttle));
            }
            TypeAt(x+width-106,y+57,91,phase,state,phase.Length>8?11:13,TextAnchor.MiddleRight,true);
            VcsHud.Segments(new Rect(x+16,y+77,width-30,3),charge,16,dimLine,state);
            string info=FocusLine();
            if(cycling)info="RELOAD   /   "+CycleLabel(seconds);
            else if(!overlayPointer&&mine.Order==null)
            {
                if(AirDesk)info=(systems.RadarState=="NO RADAR"?"OPTICAL":systems.RadarState)+"     /     "+(Envelope>0?"MAX "+Distance(Envelope):"AIR DEFENCE");
                else if(gun&&!ArtilleryDesk&&systems.Seats==0)
                    info=(mine.Input.AutoGun?"AI GUNNER":"MANUAL")+"     /     "+(Envelope>0?"MAX "+Distance(Envelope):DeskLabel);
            }
            TypeAt(x+16,y+92,width-30,Fit(info,overlayPointer?34:29),subtle,12,TextAnchor.MiddleLeft,true);
            if(height>104)
            {
                Tile(x+16,y+103,width-32,1,dimLine);
                if(gun&&(mine.Order!=null||volleyActive))
                {
                    string mode=volleyActive?"RIPPLE   "+VolleyLeft+" LEFT":SelectionCount>0?SelectionCount+" SELECTED":
                        mine.Order?.Lost==true?"LOST":"POINT";
                    TypeAt(x+16,y+115,width-104,mode,deckGrey,11,TextAnchor.MiddleLeft,true);
                    TypeAt(x+width-99,y+115,84,mine.Input.AutoGun?"AUTO":"MANUAL",aqua,11,TextAnchor.MiddleRight,true);
                }
                else if(many)
                {
                    int columns=Mathf.Min(2,stores-1);
                    float col=(width-22)/columns;
                    for(int i=0;i<columns;i++)
                    {
                        int n=stores>3?(mine.Input.Weapon+1+i)%stores:i<mine.Input.Weapon?i:i+1;
                        float dx=x+15+i*col;
                        Tile(dx,y+108,15,14,dimLine);
                        CenterAt(dx+7.5f,y+115,15,(n==9?0:n+1).ToString(),aqua,11);
                        TypeAt(dx+20,y+115,col-24,columns==1?Fit(mine.Mounts[n].Label,21):BackupName(mine.Mounts[n].Label),deckGrey,11,TextAnchor.MiddleLeft,true);
                    }
                }
                else
                {
                    TypeAt(x+16,y+115,width-31,gun?AirDesk?"AIR DEFENCE":ArtilleryDesk?DeskLabel:"FIRE CONTROL":"SYSTEMS",deckGrey,11,TextAnchor.MiddleLeft,true);
                    TypeAt(x+width-100,y+115,85,gun?(mine.Input.AutoGun?"AUTO":"MANUAL"):systems.Role,aqua,11,TextAnchor.MiddleRight,true);
                }
            }
        }
        static void DrawFieldHud(float w,float h)
        {
            if(!VcsView.Camera||!mine.Ground)return;
            BuildVisor();systems.Sample(mine);
            if(overlayPointer&&ShowRear)
            {
                UseCabCamera(VcsView.Camera);
                UpdateReverseVideo(true);
            }
            var lockOn=ConfirmedTrack();
            VcsDatalink.DrawVehicle(mine.Unit,lockOn?lockOn:ViewTarget,OpticActive,!OpticActive,AirDesk);
            if(OpticActive){OpticalReadout(w,h,lockOn);return;}
            if(TargetActive)TrackGate(w,h);
            if(OutsideSensor&&(OpticZoom>1||OpticThermal))
            {
                string band=OpticThermal&&VcsThermal.Available?OpticWhite?"WHOT":"BHOT":"DAY";
                Tile(w-ledge-122,47,122,25,fieldBack);
                CenterAt(w-ledge-61,59,118,band+"   "+(int)OpticZoom+"x",ice,15);
            }
            var map=FieldMap(w,h);
            FieldChart(map);DriveStrip(map);StoreStrip(w,h);
            HintLine(w,h);
            if(overlayPointer)DrawKeys(w,h);
            if(Time.unscaledTime<Vcs.Until&&!string.IsNullOrEmpty(Vcs.Notice))
            {
                float width=Mathf.Min(440,w*.31f),y=h-(overlayPointer?180:91);
                Tile((w-width)*.5f,y,width,26,fieldBack);
                CenterAt(w*.5f,y+13,width-10,Fit(Vcs.Notice,(int)(width/7.6f)),deckWhite,13);
            }
        }
    }
}

