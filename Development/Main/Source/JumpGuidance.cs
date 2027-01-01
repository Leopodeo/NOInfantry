using UnityEngine;

namespace NOInfantry.Squads
{
    // Presentation only. Never construct an order or modify the flight on a
    // client. The pilot/squad mark is replicated as part of the native AirDrop.
    internal static class VcsDropEstimate
    {
        static uint source;
        static int member;
        static float nextFloor,ground;
        internal static float Clearance(Squad s,int index,Vector3 foot)
        {
            float now=Time.time;
            var id=s.Vehicle.persistentID.Id;
            if(source!=id||index!=member||now>=nextFloor||nextFloor-now>.16f)
            {
                source=id;member=index;nextFloor=now+.10f;
                Aircraft carrier=null;
                if(s.CarrierId!=0&&new PersistentID{Id=s.CarrierId}.TryGetUnit(out var unit))carrier=unit as Aircraft;
                ground=foot.ToGlobalPosition().y-ParaFlight.Height(foot,s.Vehicle,carrier);
            }
            return Mathf.Max(0,foot.ToGlobalPosition().y-ground);
        }

        // Match the native mode rules, including the minimum clearance interval
        // and the reduced opening delay on a low HAHO exit.
        internal static float UntilOpen(byte mode,float age,float height,float down)
        {
            float minimum=Mathf.Max(0,.75f-age);
            if(mode==0)return minimum;
            float fall=Mathf.Max(0,height-(mode==1?180f:65f));
            float acceleration=mode==1?9.81f:7.7f;
            float terminal=mode==1?55f:32f;
            float accelerationTime=Mathf.Max(0,(terminal-down)/acceleration);
            float run=(down+.5f*acceleration*accelerationTime)*accelerationTime;
            float crossing=fall<=0?0:fall>=run?accelerationTime+(fall-run)/terminal:
                (Mathf.Sqrt(down*down+2*acceleration*fall)-down)/acceleration;
            if(mode==2)crossing=Mathf.Min(crossing,ParaFlight.HahoBodyTime-age);
            return Mathf.Max(minimum,crossing);
        }

        internal static float TimeDown(AirDrop flight,FlightMember m,Vector3 velocity,float agl,float height,float distance)
        {
            bool body=m.Phase==FlightPhase.Falling;
            float down=-velocity.y;
            float wait=body?UntilOpen(flight.JumpMode,m.Age,agl,down):0;
            if(flight.JumpMode==0||flight.VerticalSpawnDescent)
            {
                // In a round chute vertical acceleration continues to the
                // configured terminal speed. Forward velocity decays separately.
                float cap=Mathf.Max(1f,TransportPolicy.ChuteSpeed);
                float left=agl-down*wait-4.905f*wait*wait;
                down=Mathf.Min(cap,down+9.81f*wait);
                float slow=Mathf.Max(0,(cap-down)/9.81f);
                float run=(down+cap)*slow*.5f;
                float fall=left<=0?0:left>run?slow+(left-run)/cap:
                    (Mathf.Sqrt(down*down+19.62f*left)-down)/9.81f;
                return wait+fall;
            }
            bool halo=flight.JumpMode==1;
            float sink=halo?Mathf.Lerp(62,36,Mathf.InverseLerp(.6f,2.2f,distance/Mathf.Max(30,agl))):32;
            float accel=halo?9.81f:7.7f;
            float ramp=Mathf.Min(wait,Mathf.Max(0,(sink-down)/accel));
            float loss=(down+.5f*accel*ramp)*ramp+(wait-ramp)*sink;
            float high=body&&halo&&agl>180f?agl-180:loss;
            // Adjust long free fall for the current descent rate and horizontal glide.
            if(halo&&body&&high>20f&&wait>1.5f)
                wait=ramp+Mathf.Max(0,high-(down+.5f*accel*ramp)*ramp)/sink;
            float remaining=Mathf.Max(0,height-high);
            float speed=ParaFlight.Horizontal(velocity).magnitude;
            float range=Mathf.Max(0,distance-speed*wait);
            float descent=body?Mathf.Min(sink,down+accel*ramp):down;
            float age=body?0:m.Age;
            // Cruise changes continuously as the final slow approach becomes
            // a larger fraction of the remaining glide. Using today's sink
            // rate for the whole descent was ~11 s early on a 3.2 km pass.
            // Predict the clear path without mutating Glide, raycasting or
            // touching the server's slot reservations. Refreshed at HUD rate.
            for(int i=0;i<160&&remaining>.01f;i++)
            {
                float cruise=Mathf.Clamp(ParaFlight.CruiseSpeed/Mathf.Max(.7f,range/Mathf.Max(1,remaining)),3,halo?20:18);
                float flare=Mathf.SmoothStep(0,1,Mathf.Clamp01(remaining/(halo?14f:10f)));
                float goal=Mathf.Min(ParaFlight.SafeSink(remaining),Mathf.Lerp(2.35f,cruise,flare));
                float runway=Mathf.Max(remaining-18,0)/cruise+Mathf.Min(remaining,18)/3.1f;
                float forward=range<3?0:Mathf.Min(ParaFlight.CruiseSpeed,range/Mathf.Max(.35f,runway));
                float step=age<1.8f||remaining<20?.12f:remaining<60?.24f:Mathf.Max(.5f,remaining/cruise/16f);
                float drop=Advance(ref descent,goal,age<1.8f?(halo?39:31):10,step);
                if(drop>=remaining)return wait+step*remaining/drop;
                float travel=Advance(ref speed,forward,forward>speed?8:age<1.8f?45:18,step);
                range=Mathf.Max(0,range-travel);
                remaining-=drop;
                wait+=step;
                age+=step;
            }
            return wait+remaining/Mathf.Max(2.35f,descent);
        }
        static float Advance(ref float speed,float target,float acceleration,float dt)
        {
            float ramp=Mathf.Min(dt,Mathf.Abs(speed-target)/acceleration);
            float old=speed;
            speed=Mathf.MoveTowards(old,target,acceleration*dt);
            return (old+speed)*(.5f*ramp)+(dt-ramp)*target;
        }
    }

    internal static partial class VcsHud
    {
        static GlobalPosition jumpPoint;
        static uint jumpId;
        static int jumpIndex;
        static FlightPhase jumpPhase;
        static float jumpNext;
        static bool realJumpPoint;
        static string jumpText;

        static void LandingZoneMarker(Squad s,int index)
        {
            if(Event.current.type!=EventType.Repaint||!s||!s.Vehicle||VcsDeath.Blocked||DynamicMap.mapMaximized)return;
            var camera=VcsView.Camera;
            if(!camera)return;
            var f=s.Mode==SquadMode.Paradropping?s.Flight:null;
            bool staging=f?.Members!=null&&!f.RopeMode&&(uint)index<f.Members.Length;
            var m=staging?f.Members[index]:null;
            bool falling=m!=null&&(m.Phase==FlightPhase.Falling||m.Phase==FlightPhase.Chute);
            if(!falling&&!VcsJourney.Tracking&&!(staging&&m!=null&&m.Phase==FlightPhase.Waiting&&f.HasLZ))return;
            var person=s.Members[index];
            if(person==null||!person.Part)return;
            bool assigned=staging?f.HasLZ:VcsJourney.Tracking;
            var point=staging?f.LZ:VcsJourney.Point;
            uint id=s.Vehicle.persistentID.Id;
            var phase=m?.Phase??FlightPhase.Waiting;
            float now=Time.unscaledTime;
            if(now>=jumpNext||jumpNext-now>.25f||jumpId!=id||jumpIndex!=index||jumpPhase!=phase||
                assigned!=realJumpPoint||assigned&&(point-jumpPoint).sqrMagnitude>.25f)
            {
                jumpNext=now+.18f;jumpPhase=phase;jumpId=id;jumpIndex=index;realJumpPoint=assigned;
                Vector3 foot=person.Part.transform.position;
                string tag="LZ";
                float eta=-1,range;
                jumpPoint=point;
                if(falling)
                {
                    var v=s.transform.TransformDirection(m.Velocity);
                    float height=VcsDropEstimate.Clearance(s,index,foot);
                    if(!assigned)
                    {
                        // A pilot can release without a marked LZ. Keep this
                        // predicted touchdown distinct from a commanded point.
                        tag="EST. DROP";
                        if(m.HasGlideAim&&s.Server)jumpPoint=m.GlideAim;
                        else
                        {
                            float until=m.Phase==FlightPhase.Falling?VcsDropEstimate.UntilOpen(f.JumpMode,m.Age,height,-v.y):0;
                            var flat=ParaFlight.Horizontal(v);
                            float fallTime=height/Mathf.Max(1,TransportPolicy.ChuteSpeed);
                            float coast=(1-Mathf.Exp(-.65f*Mathf.Max(0,fallTime-until)))/.65f;
                            var drift=flat*(until+coast);
                            if(f.JumpMode!=0&&!f.VerticalSpawnDescent)
                            {
                                var dir=flat.sqrMagnitude>1?flat.normalized:ParaFlight.Horizontal(person.Part.transform.forward).normalized;
                                float glideHeight=f.JumpMode==1?Mathf.Min(180,height):height;
                                drift=dir*(until*32f+2.8f*glideHeight);
                            }
                            var estimate=foot+drift+Vector3.up*1600f;
                            estimate.y-=ParaFlight.Height(estimate,s.Vehicle,null);
                            jumpPoint=estimate.ToGlobalPosition();
                        }
                    }
                    var to=jumpPoint.ToLocalPosition()-foot;
                    range=ParaFlight.Horizontal(to).magnitude;
                    eta=VcsDropEstimate.TimeDown(f,m,v,height,to.y<0?-to.y:height,range);
                }
                else
                {
                    Unit u=VcsJourney.Tracking?VcsJourney.Carrier:null;
                    if(!u&&s.CarrierId!=0)new PersistentID{Id=s.CarrierId}.TryGetUnit(out u);
                    var to=ParaFlight.Horizontal(jumpPoint.ToLocalPosition()-(u?u.transform.position:foot));
                    range=to.magnitude;
                    if(u is GroundVehicle)tag="STOP";
                    if(VcsJourney.Transit)tag="WP";
                    var rb=u is Aircraft a?a.rb:u is GroundVehicle g?g.rb:null;
                    if(rb)
                    {
                        float closing=Vector3.Dot(rb.linearVelocity,to.normalized);
                        if(range<8)eta=0;
                        else if(closing>1.5f)eta=range/closing;
                    }
                }
                int t=Mathf.Clamp(Mathf.CeilToInt(eta),0,5999);
                string distance=range>=1000?$"{range*.001f:0.0} km":$"{range:0} m";
                jumpText=tag+"   "+distance+(eta>=0?$"    ETA {t/60:00}:{t%60:00}":"    ETA —");
            }
            // Edge indication stays readable while checking behind the aircraft.
            var target=jumpPoint.ToLocalPosition();
            var pixel=camera.WorldToScreenPoint(target);
            float x=pixel.x/VcsDismount.Scale,y=h-pixel.y/VcsDismount.Scale;
            var origin=new Vector2(w*.5f,h*.5f);
            var d=new Vector2(x,y)-origin;
            bool behind=pixel.z<=.01f;
            if(behind)
            {
                var local=camera.transform.InverseTransformPoint(target);
                d=new Vector2(local.x,-local.y);
                if(d.sqrMagnitude<.0001f)d=Vector2.down;
            }
            float horizontal=origin.x-43,vertical=origin.y-118;
            bool edge=behind||Mathf.Abs(d.x)>horizontal||Mathf.Abs(d.y)>vertical;
            if(edge)
            {
                float bound=Mathf.Max(Mathf.Abs(d.x)/horizontal,Mathf.Abs(d.y)/vertical);
                d/=Mathf.Max(.00001f,bound);
            }
            var p=origin+d;
            Color color=realJumpPoint?Mint:Bright;
            var old=GUI.matrix;
            try
            {
                Rotate(edge?Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg+135:45,p);
                for(int pass=0;pass<2;pass++)
                {
                    var ink=pass==0?new Color(0,0,0,.72f):color;
                    float stroke=pass==0?4:2;
                    float a=pass==0?1:0;
                    Box(p.x-7-a,p.y-7-a,14+2*a,stroke,ink);
                    Box(p.x-7-a,p.y-7-a,stroke,14+2*a,ink);
                    if(!edge)
                    {
                        Box(p.x+5-a,p.y-7-a,stroke,14+2*a,ink);
                        Box(p.x-7-a,p.y+5-a,14+2*a,stroke,ink);
                    }
                }
            }
            finally{GUI.matrix=old;}
            float mid=Mathf.Clamp(p.x,102,w-102);
            float row=p.y+(p.y>h*.64f?-24:24);
            ShadeUnder(mid-107,row-12,214,25,.73f);
            RideCaption(mid-101,row,202,jumpText,color,13,TextAnchor.MiddleCenter);
        }
    }
}
