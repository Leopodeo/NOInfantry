using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        static void ScoutLaunch(Squad s)
        {
            var rack=s.DroneTeam;
            bool spent=rack.Gone(0),working=rack.SettingUp,waiting=!spent&&(working||VcsScout.Waiting(s));
            bool pad=VcsPad.Last;
            float x=w*.5f-190,y=h-88;
            ShadeUnder(x-52,y-23,484,88,.76f);
            Text(x,y,172,"Recon drone",Bright,16,TextAnchor.MiddleLeft,true);
            // Follow the crew's actual rail and wing animation.
            string phase=rack.Elapsed switch
            {
                <2.7f=>"Taking stations",
                <5.3f=>"Deploying rail",
                <7.8f=>"Fitting fuselage",
                <10.5f=>"Attaching wings",
                _=>"Clearing the rail"
            };
            Text(x+174,y,206,spent?"Rail empty":working?phase:waiting?"Stopping":"Rail     1 / 1",
                spent?Amber:Mint,14,TextAnchor.MiddleRight,true);
            if(working)
            {
                float progress=Mathf.Clamp01(rack.Elapsed/rack.SetupTime);
                Box(x,y+21,314,4,Line);
                if(progress>0)Box(x,y+21,314*progress,4,Mint);
                Text(x+316,y+22,64,Mathf.Max(0,rack.SetupTime-rack.Elapsed).ToString("0.0")+" s",Bright,14,TextAnchor.MiddleRight,true);
            }
            else
            {
                string message=waiting?"Crew stopping for setup":spent?VcsScout.Empty?"Move near supplies to rearm.":"Waiting for a live drone link":
                    s.HoldFire?"Release hold fire on the command wheel":s.AliveCount<6?"Launch requires six crew members":
                    VcsMedical.Count(s)>0?"Treat the wounded crew before launch":VcsScout.Failed(s)?
                    "Setup stopped. Check slope, crew and launch clearance.":null;
                Text(x,y+23,380,message??"Clear 28 m ahead. The crew stops to set up the rail.",
                    message!=null&&!waiting&&(!spent||VcsScout.Empty)?Amber:Bright,13);
            }
            Box(x,y+36,380,1,VcsInterface.P.Rule);
            if(!spent)
                Text(x,y+49,285,waiting?pad?"X   Abort        LS click   Watch crew":"X   Abort        Home   Watch crew":
                    pad?"A   Prepare":"Enter   Prepare",Soft,13);
            Text(x+286,y+49,94,pad?"RS   Return":VcsKit.DroneKey+"   Return",Soft,13,TextAnchor.MiddleRight);
        }
        static void ScoutGauge(float x,float y,string title,string reading,string set,bool right)
        {
            var align=right?TextAnchor.MiddleRight:TextAnchor.MiddleLeft;
            ShadeUnder(x-17,y-36,130,76,.75f);
            Text(x,y-20,96,title,Soft,12,align);
            Text(x,y+1,96,reading,Bright,20,align,true);
            Text(x,y+23,96,set,Mint,13,align,true);
        }
        static void ScoutHud(Squad s)
        {
            if(VcsFpv.Team(s)){FpvHud(s);return;}
            if(!VcsScout.Team(s))return;
            if(!VcsScout.Video){ScoutLaunch(s);return;}
            var d=VcsScout.Channel;
            float cx=w*.5f,cy=h*.5f;
            VcsDatalink.DrawVehicle(s.Vehicle,VcsScout.Mark,true,false);
            // Endurance reflects the current throttle setting.
            int seconds=Mathf.CeilToInt(Mathf.Max(0,DroneFlight.Duration-d.Age)/DroneFlightProfile.FuelRate(d.CruiseSpeed));
            string time=(seconds/60).ToString("00")+":"+(seconds%60).ToString("00");
            string bearing(float degrees)=>TacticalRules.Bearing(degrees).ToString("000")+"°";
            const float top=26;
            const string aircraft="RECON UAS";
            float labelWidth=TypeWidth(aircraft,14)+16;
            ShadeUnder(Edge-31,top-16,labelWidth+150,34,.76f);
            Text(Edge,top,labelWidth,aircraft,Bright,14,TextAnchor.MiddleLeft,true);
            Text(Edge+labelWidth,top,88,(VcsScout.Infrared?"WHOT":"DAY")+"    "+VcsScout.Power+"×",Mint,14,TextAnchor.MiddleRight,true);
            ShadeUnder(cx-148,top-16,296,34,.76f);
            Text(cx-116,top,105,"HDG   "+bearing(d.Heading),Bright,14,TextAnchor.MiddleRight,true);
            Box(cx,top-6,1,13,VcsInterface.P.Rule);
            Text(cx+12,top,104,"Gimbal   "+bearing(VcsScout.Bearing),Bright,14,TextAnchor.MiddleLeft,true);
            ShadeUnder(w-Edge-227,top-16,256,34,.76f);
            Text(w-Edge-196,top,85,d.HealthLabel,d.Health<35?Amber:Bright,14,TextAnchor.MiddleLeft,true);
            Text(w-Edge-109,top,109,"End.  ~ "+time,seconds<180?Amber:Bright,14,TextAnchor.MiddleRight,true);

            void trace(float x,float y,float a,float b)
            {Box(x-1,y-1,a+2,b+2,Ink);Box(x,y,a,b,Mint);}
            for(int i=-1;i<=1;i+=2)
            {
                for(int j=-1;j<=1;j+=2)
                {
                    trace(cx+24*i-(i>0?10:0),cy+19*j,11,1.3f);
                    trace(cx+24*i,cy+19*j-(j>0?8:0),1.3f,9);
                }
            }
            trace(cx-1,cy-1,2.4f,2.4f);
            ScoutGauge(Edge,cy,"Airspeed",d.Speed.ToString("0")+" m/s","Set   "+d.CruiseSpeed+" m/s",false);
            ScoutGauge(w-Edge-96,cy,"AGL",Mathf.Max(0,VcsScout.Clearance).ToString("0")+" m","Set   "+d.CruiseHeight+" m",true);

            // Direction of travel relative to the independently slewed pod.
            var mat=GUI.matrix;var mid=new Vector2(Edge+40,h-78);
            ShadeUnder(mid.x-54,mid.y-58,108,116,.74f);
            Rotate(Mathf.DeltaAngle(VcsScout.Bearing,d.Heading),mid);
            trace(mid.x-1,mid.y-29,2.5f,51);
            trace(mid.x-21,mid.y-6,43,3);
            trace(mid.x-9,mid.y+20,18,2);
            GUI.matrix=mat;
            Text(mid.x-40,mid.y-40,80,"Nose",Soft,12,TextAnchor.MiddleCenter);
            Text(mid.x-40,mid.y+40,80,d.Loiter?"Orbit":"En route",Bright,13,TextAnchor.MiddleCenter,true);

            var home=s.transform.position-d.Position.ToLocalPosition();
            var leg=(d.Waypoint??d.Patrol).ToLocalPosition()-d.Position.ToLocalPosition();
            float Flat(Vector3 v)=>Mathf.Sqrt(v.x*v.x+v.z*v.z);
            string Direction(Vector3 v)=>Flat(v)<1?"—":bearing(Mathf.Atan2(v.x,v.z)*Mathf.Rad2Deg);
            string Km(Vector3 v)=>Flat(v)>=1000?(Flat(v)*.001f).ToString("0.0")+" km":Mathf.RoundToInt(Flat(v))+" m";
            float edge=w-Edge;
            ShadeUnder(edge-162,h-99,184,81,.75f);
            Text(edge-141,h-81,141,"Home    "+Direction(home),Soft,12,TextAnchor.MiddleRight);
            Text(edge-141,h-60,141,Km(home),Bright,19,TextAnchor.MiddleRight,true);
            Text(edge-141,h-37,141,"Leg   "+Direction(leg)+"     "+Km(leg),Mint,13,TextAnchor.MiddleRight,true);
            float range=VcsScout.GroundDistance;
            string aim=VcsScout.Mark?"Track    "+VcsDatalink.Identifier(VcsScout.Mark):
                "Depression   "+VcsScout.Depression.ToString("0.0")+"°       "+(range>0?range.ToString("0")+" m":"Horizon");
            float span=Mathf.Clamp(TypeWidth(aim,14)+6,142,Mathf.Min(540,w-392));
            ShadeUnder(cx-span*.65f,h-106,span*1.3f,33,.76f);
            Text(cx-span*.5f,h-90,span,aim,VcsScout.Mark?Mint:Bright,14,TextAnchor.MiddleCenter,true);

            // Give the controls their own compact backing away from the
            // compass and route data, including at a 4:3 aspect ratio.
            bool pad=VcsPad.Last;
            string flight=pad?"LS   Flight      RS   Camera      D-pad ↑ ↓   Zoom      ← →   Altitude      LT   Quick zoom      Y   Thermal      LB   Track":
                "A D   Turn      W S   Speed      ↑ ↓   Altitude      Mouse   Camera      Wheel / RMB   Zoom      N   Thermal";
            string tasks=pad?"RT   Orbit point      A   Circle here      X   Return home      LS click   Forward      B   Leave feed":
                "LMB   Orbit point      C   Circle here      R   Return home      E   Track      Home   Forward      "+VcsKit.DroneKey+"   Leave feed";
            float room=Mathf.Max(320,w-392);
            int size=13;
            float length=Mathf.Max(TypeWidth(flight,size,false),TypeWidth(tasks,size,false));
            if(length>room){size=12;length=room;}
            ShadeUnder(cx-length*.65f,h-68,length*1.3f,56,.76f);
            Text(cx-room*.5f,h-50,room,flight,Bright,size,TextAnchor.MiddleCenter);
            Text(cx-room*.5f,h-30,room,tasks,Soft,size,TextAnchor.MiddleCenter);
        }
    }
}
