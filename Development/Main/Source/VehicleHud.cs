using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // The field glass has a fixed palette. Restrict it to the immediate
        // overlay pass so the physical monitors retain their own phosphor.
        internal static bool DrawingField{get;private set;}
        static Color32 deckInk=>DrawingField?new Color32(8,21,30,244):new Color32(7,13,8,244);
        static Color32 deckGrey=>DrawingField?new Color32(178,202,211,255):new Color32(185,205,172,255);
        static Color32 deckWhite=>DrawingField?new Color32(233,245,245,255):new Color32(236,245,226,255);
        static Color32 deckGreen=>DrawingField?new Color32(128,238,211,255):new Color32(170,246,147,255);
        static readonly Color32 deckFrame=new(48,68,46,246),deckTile=new(24,38,24,249),
            deckOrange=new(255,199,112,255),deckRed=new(255,111,85,255);
        static GUIStyle stencil;
        static void Tile(float x,float y,float width,float height,Color color)
        {
            if(painting){ink.RectAt(x,y,width,height,color);return;}
            GUI.color=color;
            GUI.DrawTexture(new Rect(x,y,width,height),Texture2D.whiteTexture);
        }
        static void TypeAt(float x,float y,float width,string text,Color color,int size=14,
            TextAnchor align=TextAnchor.MiddleLeft,bool bold=false)
        {
            if(painting){Legends(x,y,width,text,color,size,align,bold);return;}
            stencil.fontSize=size;stencil.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            stencil.normal.textColor=color;stencil.alignment=align;
            GUI.color=Color.white;
            GUI.Label(new Rect(x,y-size*.5f-3,width,size+6),text,stencil);
        }
        static void CenterAt(float x,float y,float width,string text,Color tint,int size=14)
            =>TypeAt(x-width*.5f,y,width,text,tint,size,TextAnchor.MiddleCenter,true);
        static void Needle(Vector2 origin,float yaw,float length,float width,Color tint)
        {
            float a=yaw*Mathf.Deg2Rad;
            ink.Stroke(origin,origin+new Vector2(Mathf.Sin(a),-Mathf.Cos(a))*length,width,tint);
        }
        static string Indicator(Station l)=>l.Signal switch
        {
            VehicleSignal.Ready=>l.Selected?.Missile==true?"LOCK":"READY",
            VehicleSignal.Lost=>"TRACK LOST",VehicleSignal.TooNear=>"TOO CLOSE",
            VehicleSignal.TooFar=>"OUT OF RANGE",VehicleSignal.Outside=>"AIM LIMIT",
            VehicleSignal.NoSolution=>"NO SOLUTION",VehicleSignal.Release=>"RELEASE",
            VehicleSignal.Below=>"ALT LOW",VehicleSignal.Above=>"ALT HIGH",
            VehicleSignal.Cold=>"NO IR",VehicleSignal.Silent=>"NO EMITTER",VehicleSignal.RadarJam=>"JAMMED",
            VehicleSignal.RadarOff=>"NO RADAR",VehicleSignal.RadarLost=>"NO RETURN",
            VehicleSignal.Masked=>"ARC BLOCK",VehicleSignal.AzLimit=>"AZ LIMIT",VehicleSignal.ElLimit=>"EL LIMIT",
            VehicleSignal.Halt=>"STOP VEHICLE",VehicleSignal.Deploying=>"DEPLOYING",VehicleSignal.Sensor=>"SENSOR HOLD",
            VehicleSignal.Aligning=>"TRAVERSING",VehicleSignal.Limit=>"ALIGNING",
            VehicleSignal.Driver=>"DRIVER",VehicleSignal.Empty=>"EMPTY",
            VehicleSignal.Reload=>"RELOADING",VehicleSignal.Tracking=>"TRACKING",
            VehicleSignal.Looking=>"SEEKING",VehicleSignal.Opening=>"OPENING",
            VehicleSignal.Friendly=>"FRIENDLY NEAR",VehicleSignal.Auto=>"AI GUNNER",
            VehicleSignal.Blocked=>l.Door&&l.Passenger&&l.Passenger.HoldFire?"HOLD FIRE":"OBSTRUCTED",
            VehicleSignal.Crew=>"CREW",VehicleSignal.Parked=>"RAMP LOCK",
            _=>"STANDBY"
        };
        static Color Status(Station l)=>l.Signal==VehicleSignal.Ready?deckGreen:
            l.Signal==VehicleSignal.Friendly||l.Signal==VehicleSignal.Empty||l.Signal==VehicleSignal.Blocked||
            l.Signal==VehicleSignal.Lost||l.Signal==VehicleSignal.NoSolution?
            deckRed:l.Signal==VehicleSignal.Driver||l.Signal==VehicleSignal.Auto?deckGrey:deckOrange;
        static float Heading(Vector3 axis)=>Mathf.Repeat(Mathf.Atan2(axis.x,axis.z)*Mathf.Rad2Deg,360);
        static string Bearing(float angle)=>(Mathf.RoundToInt(Mathf.Repeat(angle,360))%360).ToString("000")+"°";
        static string Driver(Station l)=>l.ParkBrake?"BRAKE HELD":!l.Helm?
            l==mine?PowerLabel():"CREW DRIVE":l.Input.AutoDrive?"AI DRIVE":l.Input.Brake?"BRAKE":"MANUAL";
        static float Speed(Station l)=>l.Unit.rb?Vector3.Dot(l.Unit.rb.linearVelocity,l.Unit.transform.forward)*3.6f:l.Unit.speed*3.6f;
        static string Armament(Station l)=>l.Ground&&l.Unit.definition&&l.Unit.definition.jsonKey=="Truck2-MLRS"&&
            l.Selected?.Missile==true?"MLRS ROCKET":l.Selected?.Label??"UNARMED";
        // Preview the nearest selectable icon in the existing chart footer.
        // Reuse the plotted contacts and validate again on click. No second
        // database sweep during display updates, no nudging the plot symbols.
        static bool previewPick;
        static Unit previewTarget;
        static Vector2 previewCursor;
        static float previewDistance;
        const int PickPixels=13;
        static void Preview(Unit u,Vector2 pixel)
        {
            float square=(pixel-previewCursor).sqrMagnitude;
            if(square>=previewDistance||!u||!Report(mine,u,out _))return;
            previewDistance=square;previewTarget=u;
        }
        static void Plot(in VcsDatalink.Contact report,in ChartProjection projection)
        {
            var u=report.Unit;
            if(!report.Air&&!(u is GroundVehicle||u is Ship||u is Building||u is PilotDismounted))return;
            bool friendly=report.Friendly;
            var point=report.Point;
            if(operatorPage&&SurfaceDesk&&!friendly&&!SurfaceShown(u))return;
            if(operatorPage&&AirDesk)
            {
                if(missilePicture&&!report.Missile||filterTracks&&!localPicture&&!missilePicture&&!(u is Aircraft))return;
                if(localPicture&&!friendly&&(report.LastKnown||!Detected(mine,CurrentMount,u)))return;
                // The intercept layer paints live compatible threats with its
                // own closure and direct-warning symbols after the base map.
                if(report.Missile&&!friendly&&!report.LastKnown&&MissileScope&&Report(mine,u,out _))return;
            }
            var at=projection.Pixel(point);
            if(at.x<chart.x+6||at.y<chart.y+6||at.x>chart.xMax-6||at.y>chart.yMax-6)return;
            if(previewPick&&!friendly&&!report.LastKnown)Preview(u,at);
            Color color=report.LastKnown?deckGrey:friendly?deckGreen:report.Urgent?deckOrange:deckRed;
            float size=report.Missile?13:report.Air?20:15;
            if(painting?ink.Symbol(u,at,size,color,friendly,report.LastKnown,0):
                MapSymbols.Draw(u,friendly,report.LastKnown,at,chart,size,0,color))return;
            if(report.Missile)
            {
                for(int i=-2;i<=2;i++)
                {
                    float d=4-Mathf.Abs(i)*2;
                    Tile(at.x-d-1,at.y+2*i-1,2.4f,2.4f,color);
                    Tile(at.x+d-1,at.y+2*i-1,2.4f,2.4f,color);
                }
                return;
            }
            Tile(at.x-5,at.y-5,10,10,deckInk);
            if(u is Aircraft)
            {
                Tile(at.x-1,at.y-4,2,8,color);Tile(at.x-4,at.y-1,8,2,color);
            }
            else
            {
                Tile(at.x-3,at.y-3,6,6,color);
                if(friendly||report.LastKnown)Tile(at.x-1.5f,at.y-1.5f,3,3,deckInk);
            }
        }
        static void Chart(Vector2 cursor)
        {
            previewPick=operatorPage&&!mapDragging&&!volleyActive&&mine.Order?.Salvo?.Running!=true&&
                chart.Contains(cursor)&&(filterTracks||!FreePick);
            previewTarget=null;previewCursor=cursor;previewDistance=PickPixels*PickPixels;
            ProjectTerrain(chart,MapOrigin,span);
            var mid=ToChart(mine.Unit.transform.position);
            // Keep the original relief visible. The drive/FCS pages use the
            // same projection, so symbols stay fixed when the page changes.
            Tile(chart.x,chart.y,chart.width,chart.height,new Color32(44,65,41,(byte)(AirDesk&&operatorPage?96:62)));
            VcsHud.CabRoadPlot(ink,chart,MapOrigin,span);
            if(operatorPage)
            {
                Ring(chart,mid,Envelope*chart.width/span);
                float inner=CurrentMount?.Weapon&&CurrentMount.Weapon.info?
                    CurrentMount.Weapon.info.targetRequirements.minRange*chart.width/span:0;
                if(inner>=6)Ring(chart,mid,inner,true);
                else if(AirDesk)Ring(chart,mid,Envelope*.5f*chart.width/span);
            }
            for(int i=1;i<6;i++)
            {
                Color line=new Color32(188,214,171,88);
                Tile(chart.x+chart.width*i/6,chart.y,1.3f,chart.height,line);
                Tile(chart.x,chart.y+chart.height*i/6,chart.width,1.3f,line);
            }
            // Bearings sit beneath the contacts. A turret pointing straight
            // at a nearby aircraft should not paint over its silhouette.
            bool showHull=HullOnMap(chart,mid,false);
            if(showHull)
            {
                float chassis=Heading(mine.Unit.transform.forward),axis=RingBearing(FeedSeat(mine));
                var length=ChartLength(chart,mid,CompassAxis(chassis),30);
                Needle(mid,chassis,length,6,deckInk);Needle(mid,chassis,Mathf.Min(length,28),3,deckWhite);
                Needle(mid,axis,ChartLength(chart,mid,CompassAxis(axis),53),2,deckGreen);
            }
            var hq=mine.Unit.NetworkHQ;
            if(hq)
            {
                var projection=new ChartProjection(chart,0);
                var reports=PlotReports();
                // Friendly symbols first so an overlapping hostile is pickable.
                for(int i=reports.Count-1;i>=0;i--)Plot(reports[i],projection);
                if(MissileScope)PlotMissiles();
            }
            if(showHull)
            {
                Tile(mid.x-5,mid.y-5,10,10,deckInk);Tile(mid.x-3,mid.y-3,6,6,deckWhite);
            }
            DrawDriverMark(chart,0);
            if(operatorPage)PlotMark();
            Tile(chart.x+7,chart.y+7,65,25,deckInk);
            CenterAt(chart.x+39,chart.y+20,62,"N UP",deckWhite,15);
            DrawHome(chart,false);
            if(chart.Contains(cursor)&&!(mapPinned&&HomeKey(chart,false).Contains(cursor)))
            {
                Tile(cursor.x-.7f,chart.y,1.4f,chart.height,deckOrange);
                Tile(chart.x,cursor.y-.7f,chart.width,1.4f,deckOrange);
                var d=FlipNorth(MapOffset(cursor));
                Tile(chart.x+7,chart.yMax-32,153,25,deckInk);
                if(previewTarget)
                {
                    bool picked=SelectedTrack(previewTarget);
                    string task=picked?"DROP TRACK":targets.Count>0?"ADD TRACK":"MARK TRACK";
                    Tile(chart.xMax-148,chart.yMax-32,141,25,deckInk);
                    CenterAt(chart.xMax-77,chart.yMax-19,138,task,picked?deckOrange:phosphor,13);
                }
                else if(!stickPointer)
                {
                    Tile(chart.xMax-148,chart.yMax-32,141,25,deckInk);
                    CenterAt(chart.xMax-77,chart.yMax-19,138,mapDragging?"PANNING":"DRAG TO PAN",deckGrey,12);
                }
                TypeAt(chart.x+16,chart.yMax-19,143,Bearing(Mathf.Atan2(d.x,-d.y)*Mathf.Rad2Deg)+"   /   "+d.magnitude.ToString("0")+" M",deckOrange,13);
            }
        }
        static readonly RaycastHit[] rangeHits=new RaycastHit[24];
        static float SightRange()
        {
            if(Time.time>=rangeAt)
            {
                rangeAt=Time.time+.17f;
                var c=VcsView.Camera;
                lastRange=c&&mine?.Unit?SurfaceRange(c.transform.position,c.transform.forward,1f,
                    OpticActive||VcsKit.DoorScope):0;
            }
            return lastRange;
        }
        static void Scope(float width,float height)
        {
            if(!mine.Door||!mine.Weapons||mine.Input.AutoGun||VcsHands.Reloading)return;
            float cx=width*.5f,cy=height*.5f;
            if(Vcs.Aim>.8f&&(VcsVisualMotion.Iron(mine.Soldier)||
                VcsHologram.Draw(mine.Soldier,cx,cy,height)))return;
            VcsReticle.Point(cx,cy,height,Vcs.Aim>.8f);
        }
        // The door has no instrument panel. Keep the rifle, handoff and
        // journey information in view on both sides of the aircraft.
        static void DoorStatus(float width,float height)
        {
            var c=VcsView.Camera;
            if(c&&mine.Passenger&&!VcsKit.DoorScope)
            {
                var old=GUI.matrix;
                GUI.matrix=Matrix4x4.identity;
                try
                {
                    VcsBearing.Begin(c,mine.Passenger,VcsDismount.Scale);
                    VcsBearing.Draw(c);
                }
                finally{GUI.matrix=old;}
            }
            BuildUnderlay();
            bool scoped=VcsKit.DoorScope,entering=Time.unscaledTime-lastSeat<3.6f;
            bool detail=!scoped&&(!VcsInterface.Quiet||entering);
            bool tracking=VcsJourney.Tracking,alert=tracking&&VcsJourney.Alert;
            float edge=Mathf.Clamp(width*.015f,15,28),y=height-edge-15;
            float room=Mathf.Min(285,width*.46f-edge);

            // Keep the side and onward route visible even behind a magnifier.
            // A blocked pickup or a ready exit takes priority over the airframe.
            string seat=Title(Seat);
            string craft=alert||VcsJourney.Ready?VcsJourney.Phase:
                detail?Fit(mine.Unit.definition.unitName.ToUpperInvariant(),17):null;
            string trip=tracking?VcsJourney.Relative():detail&&mine.Passenger?mine.Passenger.Spec.Name:null;
            float side=LegendWidth(seat,14);
            float left=side;
            if(!string.IsNullOrEmpty(craft))left+=12+LegendWidth(craft,12);
            float line=string.IsNullOrEmpty(trip)?y:y-21;
            if(line<y)left=Mathf.Max(left,LegendWidth(trip,14));
            left=Mathf.Min(room,left);
            UnderText(edge-3,line-11,left+7,y-line+24,.53f);
            FrameText(edge,line,side,seat,VcsInterface.P.Key,14);
            if(!string.IsNullOrEmpty(craft)&&left>side+16)
                FrameText(edge+side+10,line,left-side-10,craft,alert?VcsInterface.P.Signal:VcsInterface.P.Dim,12);
            if(line<y)FrameText(edge,y,left,trip,tracking?VcsInterface.P.Text:VcsInterface.P.Dim,14);

            // The door weapon uses the passenger's own magazine. There is no
            // vehicle store or shared turret reload timer at this station.
            bool ready=mine.Signal==VehicleSignal.Ready,reload=VcsHands.Reloading;
            string state=reload?"RELOADING":ready&&!VcsInterface.Section?null:Indicator(mine);
            string gun=detail?Fit(Armament(mine),24):null,amount=StoreState();
            float end=width-edge,ammo=LegendWidth(amount,20);
            float right=ammo+(state==null?0:LegendWidth(state,12)+12);
            if(gun!=null)right=Mathf.Max(right,LegendWidth(gun,14));
            right=Mathf.Min(room,right);
            UnderText(end-right-4,y-(gun==null?14:35),right+8,gun==null?29:50,.55f);
            if(gun!=null)FrameText(end-right,y-24,right,gun,VcsInterface.P.Dim,14,TextAnchor.MiddleRight);
            if(state!=null&&right>ammo+12)
                FrameText(end-right,y+1,right-ammo-10,state,reload?VcsInterface.P.Signal:ready?VcsInterface.P.Key:Status(mine),
                    12,TextAnchor.MiddleRight);
            FrameText(end-ammo,y,ammo,amount,mine.Loaded==0?VcsInterface.P.Signal:VcsInterface.P.Text,20,TextAnchor.MiddleRight);

            if(!entering||!VcsInterface.Tips||scoped)return;
            string controls=VcsPad.Last?"B  Bench     Y  Seat     D-pad up  LZ":
                "E  Bench     "+VcsSettings.SeatLabel+"  Seat     "+VcsInterface.KeyText+"  Commands";
            float label=LegendWidth(controls,12)+10;
            if(!VcsInterface.LiveControls&&label<width-2*(Mathf.Max(left,right)+edge+42))
            {
                UnderText((width-label)*.5f,y-11,label,22,.48f);
                FrameText((width-label)*.5f,y,label,controls,VcsInterface.P.Dim,12,TextAnchor.MiddleCenter);
            }
        }
        internal static void Draw()
        {
            if(Event.current.type!=EventType.Repaint||GameManager.IsHeadless||VcsDeployment.Open||VcsView.InMenu||!Ready)return;
            bool map=DynamicMap.mapMaximized;
            if(!map&&(!Active||!VcsView.Active))return;
            var old=GUI.matrix;var color=GUI.color;int depth=GUI.depth;
            float scale=VcsDismount.Scale;
            if(stencil==null)stencil=new GUIStyle(GUI.skin.label)
                {padding=new RectOffset(),clipping=TextClipping.Clip,wordWrap=false,richText=false};
            try
            {
                stencil.font=(map||mine.Door)&&VcsInterface.Slate?VcsInterface.Family:null;
                GUI.depth=-24;
                GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
                float width=Screen.width/scale,height=Screen.height/scale;
                if(map)
                {
                    var vehicle=Selected();
                    if(vehicle&&!Vcs.Roster&&!VcsCommand.Marking)
                    {
                        BuildUnderlay();
                        string action=(VcsPad.Last?"Y":"J")+"   Operate   /   "+Fit(vehicle.definition.unitName,35);
                        float bar=Mathf.Min(width-38,LegendWidth(action,14)+18);
                        UnderText((width-bar)*.5f,height-174,bar,26,.66f);
                        FrameText((width-bar)*.5f,height-161,bar,action,VcsInterface.P.Key,14,TextAnchor.MiddleCenter);
                    }
                    return;
                }
                if(mine.Door)
                {
                    VcsDatalink.DrawVehicle(mine.Unit,null,VcsKit.DoorScope,false);
                    if(VcsKit.DoorScope)VcsHud.DoorOptic(width,height,SightRange());
                    else Scope(width,height);
                    DoorStatus(width,height);
                    return;
                }
                if(seatVisible||transition>.002f||console||systems==null)return;
                DrawingField=true;
                DrawFieldHud(width,height);
            }
            finally{DrawingField=false;GUI.matrix=old;GUI.color=color;GUI.depth=depth;}
        }
    }
}
