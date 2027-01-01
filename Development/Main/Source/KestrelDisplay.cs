using UnityEngine;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    internal static partial class VcsDatalink
    {
        // Use the current drone projection, after DrawVehicle. Never search the scene,
        // select a gameplay target or query unreported transforms from this display.
        internal static bool KestrelReport(Unit own,uint prior,out Unit unit,out Vector2 pixel,out float metres)
        {
            unit=null;pixel=default;metres=0;
            var camera=VcsView.Camera;
            if(!own||owner!=own||!camera||!faction||shownFrame!=Time.frameCount)return false;
            var mid=new Vector2(Screen.width*.5f,Screen.height*.5f);
            float capture=Mathf.Min(Screen.width,Screen.height)*.082f;
            float best=capture*capture;
            Track selected=default;
            foreach(var icon in symbols)
            {
                if(icon.Friendly||icon.Missile||icon.Source.LastKnown||ReconDroneAirframe.IsFpv(icon.Source.Unit))continue;
                float score=(icon.Point-mid).sqrMagnitude;
                // Keep a contact steady through small involuntary banks. A closer
                // mark at the optical axis still takes over without a manual unlock.
                if(icon.Id==prior&&prior!=0)score*=.36f;
                if(score>=best)continue;
                best=score;selected=icon.Source;pixel=icon.Point;
            }
            if(!selected.Unit||!ReadTrack(faction,selected,camera.transform.position,out _,out metres,out _))return false;
            unit=selected.Unit;return true;
        }
    }

    internal static partial class VcsHud
    {
        // A 4:3 instrument area inside the full video frame. The wide outer
        // image stays visible and useful on ultrawide monitors. All geometry
        // here is in HUD units, except contact points returned in scene pixels.
        static uint kestrelContact,kestrelSerial,kestrelNet;
        static int highlightedFrame=-50;
        // Input precedes rendering. Use the actual brackets shown by the last
        // completed frame, never a new search at a different camera angle.
        internal static bool Highlighted(VcsFpv.Flight f,out VcsFpv.Controls c)
        {
            c=default;
            if(f==null||!f.Wing||!f.Active||f.FlightId!=kestrelSerial||kestrelContact==0||
               Time.frameCount-highlightedFrame>2)return false;
            c.Track=kestrelContact;c.TrackNet=kestrelNet;return true;
        }
        static float kestrelSample;
        static string ksUnit,ksChannel,ksSpeed,ksHeight,ksClimb,ksEnergy,ksMotor,ksQuality,ksHome,ksReport;
        static readonly string[] ksMarks=KestrelMarkNames();

        static string[] KestrelMarkNames()
        {
            var names=new string[360];
            for(int i=0;i<360;i++)names[i]=i.ToString("000");
            return names;
        }
        static void ResetKestrel()
        {
            kestrelSerial=kestrelContact=kestrelNet=0;highlightedFrame=-50;kestrelSample=0;
            ksChannel=ksReport=null;
        }
        static string KestrelDistance(float metres)=>metres<1000?
            Mathf.RoundToInt(metres)+" M":(metres*.001f).ToString("0.00")+" KM";

        static void KestrelLabels(VcsFpv.Flight f,float home,Unit report,float metres)
        {
            uint id=report?report.persistentID.Id:0;
            string channel=VcsScout.Infrared?"IR   WHOT":"EO   DAY";
            if(kestrelSerial==f.FlightId&&kestrelContact==id&&channel==ksChannel&&Time.unscaledTime<kestrelSample)return;
            kestrelSample=Time.unscaledTime+.10f;
            kestrelSerial=f.FlightId;kestrelContact=id;
            ksChannel=channel;
            ksUnit="KESTREL  "+f.FlightId.ToString("00");
            ksSpeed=(f.Velocity.magnitude*3.6f).ToString("0")+" KM/H";
            ksHeight="AGL "+Mathf.RoundToInt(Mathf.Max(0,f.Altitude))+" M";
            ksClimb=f.Velocity.y.ToString("+0.0;-0.0;0.0")+" M/S";
            int seconds=Mathf.Max(0,Mathf.CeilToInt(FpvSquad.Endurance-f.Age));
            ksEnergy=Mathf.CeilToInt(f.Battery*100)+"%   "+(seconds/60).ToString("00")+":"+(seconds%60).ToString("00");
            ksQuality="LQ "+Mathf.RoundToInt(f.Signal*100);
            ksMotor=f.Motor<.5f?"GLIDE":"PWR "+Mathf.RoundToInt(Mathf.Clamp01(f.Motor/32)*100)+"%";
            ksHome="HOME  "+KestrelDistance(home);
            ksReport=report?VcsDatalink.Identifier(report)+"   /   "+KestrelDistance(metres):null;
        }

        static void KestrelCorners(float x,float y,float a,float b,float length,float width)
        {
            for(int i=-1;i<=1;i+=2)
            for(int j=-1;j<=1;j+=2)
            {
                float px=Mathf.Round(x+i*a),py=Mathf.Round(y+j*b);
                Stroke(px-(i>0?length:0),py,length+width,width);
                Stroke(px,py-(j>0?length:0),width,length+width);
            }
        }

        static void KestrelBearing(float x,float y,float heading)
        {
            int anchor=Mathf.RoundToInt(heading/5);
            for(int i=anchor-6;i<=anchor+6;i++)
            {
                float dx=(i*5-heading)*5.5f;
                if(Mathf.Abs(dx)<31||Mathf.Abs(dx)>157)continue;
                bool major=(i&1)==0;
                Stroke(Mathf.Round(x+dx),y+9,1.35f,major?9:5);
                if(major)
                {
                    int bearing=((i+72)%72)*5;
                    Osd(x+dx,y-3,bearing switch{0=>"N",90=>"E",180=>"S",270=>"W",_=>ksMarks[bearing]},14);
                }
            }
            Osd(x,y,ksMarks[Mathf.RoundToInt(Mathf.Repeat(heading,360f))%360],21);
            Stroke(x-17,y+14,34,1.6f);Stroke(x-1,y+15,2,6);
        }

        static void KestrelReference(VcsFpv.Flight f,Quaternion lens,float x,float y,float focal)
        {
            // Fixed boresight, moving roll reference and independent velocity
            // pip. Keep the centre open over the vehicle or terrain in view.
            Stroke(x-1,y-1,2,2);
            for(int i=-1;i<=1;i+=2)
            {
                Stroke(x+i*29-13,y,26,1.5f);
                Stroke(x+i*28,y-3,1.5f,7);
                Stroke(x,y+i*20-6,1.5f,12);
            }
            var inverse=Quaternion.Inverse(lens);
            var up=inverse*Vector3.up;
            float vertical=Mathf.Sqrt(up.x*up.x+up.y*up.y);
            // Do not pin a fake horizon to the edge of a steep dive.
            if(vertical>.015f&&Mathf.Abs(up.z*focal)<vertical*h*.265f)
            {
                var old=GUI.matrix;
                Rotate(Mathf.Atan2(up.x,up.y)*Mathf.Rad2Deg,new Vector2(x,y));
                float line=y+up.z*focal/vertical;
                for(int i=-1;i<=1;i+=2)
                {
                    Stroke(x+i*142-23,line,46,1.25f);
                    Stroke(x+i*165,line-5,1.25f,6);
                    Stroke(x+i*104-5,line,10,1.25f);
                }
                GUI.matrix=old;
            }
            FlightPath(inverse*f.Velocity,x,y,focal);
        }

        static void KestrelHome(Vector2 mid,float offset)
        {
            var old=GUI.matrix;
            Rotate(offset,mid);
            Stroke(mid.x-1,mid.y-8,2,18);
            var tip=mid+Vector2.down*8;
            Rotate(38,tip);Stroke(mid.x-1,mid.y-8,2,10);
            Rotate(-76,tip);Stroke(mid.x-1,mid.y-8,2,10);
            GUI.matrix=old;
        }

        static void KestrelDisplay(VcsFpv.Flight f,bool pad)
        {
            float x=w*.5f,y=h*.5f;
            float b=Mathf.Min(h*.418f,w*.33f),a=b*4f/3;
            float l=x-a+16,r=x+a-16,top=y-b+17,lower=y+b-18;
            // Match camera interpolation on the host as well as local prediction.
            var camera=VcsView.Camera;
            Quaternion lens=camera?camera.transform.rotation:f.Lens;
            float heading=lens.eulerAngles.y;
            float focal=y/Mathf.Tan(Mathf.Clamp(camera?camera.fieldOfView:f.CameraFov,20,150)*.5f*Mathf.Deg2Rad);
            var home=VcsLink.Feet-f.Position.ToLocalPosition();
            bool acquired=VcsDatalink.KestrelReport(f.Owner.Vehicle,kestrelSerial==f.FlightId?kestrelContact:0,
                out var report,out var pixel,out float metres);
            if(f.Track!=0)
            {
                acquired=false;report=null;
                if(new PersistentID{Id=f.Track}.TryGetUnit(out var locked)&&locked&&locked.NetId==f.TrackNet)
                {
                    report=locked;metres=(f.TrackFix-f.Position).magnitude;
                    var point=camera?camera.WorldToScreenPoint(f.TrackFix.ToLocalPosition()):Vector3.zero;
                    acquired=point.z>0&&point.x>=0&&point.x<Screen.width&&point.y>=0&&point.y<Screen.height;
                    pixel=new Vector2(point.x,Screen.height-point.y);
                }
            }
            KestrelLabels(f,home.magnitude,report,metres);
            highlightedFrame=acquired&&f.Track==0?Time.frameCount:-50;
            kestrelNet=report?report.NetId:0;

            KestrelCorners(x,y,a,b,24,1.5f);
            Osd(l,top,ksUnit,18,-1);
            Osd(l,top+21,ksChannel,15,-1);
            KestrelBearing(x,top,heading);
            for(int i=0;i<5;i++)
            {
                int n=4+i*3;
                float px=r-110+i*6;
                Box(px-1,top+6-n,6,n+2,Color.black);
                if(f.Signal>i*.2f)Box(px,top+7-n,4,n,phosphor);
            }
            Osd(r,top,ksQuality,18,1,f.Signal<=.18f);
            Osd(r,top+21,ksEnergy,15,1,f.Battery<=.15f);
            KestrelReference(f,lens,x,y,focal);
            if(acquired)
            {
                // Double corners indicate a host-confirmed track.
                float half=Mathf.Clamp(focal*Mathf.Min(report.maxRadius,24f)/Mathf.Max(1f,metres),17,52);
                KestrelCorners(pixel.x*w/Screen.width,pixel.y*h/Screen.height,half,Mathf.Max(15,half*.74f),
                    Mathf.Round(half*.43f),1.6f);
                if(f.Track!=0)KestrelCorners(pixel.x*w/Screen.width,pixel.y*h/Screen.height,
                    half+4,Mathf.Max(15,half*.74f)+4,Mathf.Round(half*.43f),1.1f);
                Osd(x,y+h*.205f,ksReport,16);
            }
            if(f.Track!=0||acquired)Osd(x,y+h*.23f,f.Track!=0?"LOCKED    /    E  RELEASE":"E  LOCK",15);
            Osd(l,lower-24,ksSpeed,21,-1);
            Osd(l+78,lower,ksMotor,15,-1);
            float power=Mathf.Clamp01(f.Motor/32f);
            Box(l-1,lower-4,69,9,Color.black);
            if(power>0)Box(l+1,lower-2,65*power,5,phosphor);
            for(int k=0;k<=4;k++)Stroke(l+16.5f*k,lower+4,1,3);
            Osd(r,lower-24,ksHeight,21,1);
            Osd(r,lower,ksClimb,16,1);
            if(home.sqrMagnitude>4f)
                KestrelHome(new Vector2(x,lower-25),Mathf.DeltaAngle(heading,Mathf.Atan2(home.x,home.z)*Mathf.Rad2Deg));
            Osd(x,lower,ksHome,16);

            string alert=VcsFpv.Cut>0?"DISCARD   "+Mathf.RoundToInt(100*VcsFpv.Cut)+"%":
                f.Battery<=.15f?"LOW BATTERY":f.Signal<=.18f?"LOW SIGNAL":
                f.Age>1.3f&&f.ForwardSpeed<16?"LOW AIRSPEED":
                f.Age>1.3f&&f.Range<32&&f.Velocity.y< -1.5f?"CLOSE TO TEAM":null;
            float status=y+h*.277f;
            if(alert!=null)Osd(x,status,alert,18,0,true);
            else if(!VcsInterface.LiveControls&&f.Age<4.2f)
                Osd(x,status,pad?"Y  IR    RT  POWER    RS  LEAVE    HOLD RB  DISCARD":
                    "N  IR    W  POWER    "+VcsKit.DroneKey+"  LEAVE    HOLD X  DISCARD",14);
        }
    }
}