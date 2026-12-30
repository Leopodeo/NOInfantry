using UnityEngine;

namespace NOInfantry.Squads
{
    // Distances on the moving tape are linear in degrees. Bearings outside
    // the forward arc collapse to a single cue at the appropriate edge.
    internal static class VcsBearing
    {
        static readonly string[] labels={"N","015","030","NE","060","075","E","105","120","SE","150","165","S","195","210","SW","240","255","W","285","300","NW","330","345"};
        // Group by compass bearing, not by the player's current view.
        // A report then slides with its actual bearing during a turn.
        static readonly byte[] bins=new byte[120];
        static readonly float[] bearings=new float[120];
        static Color Ink=>VcsVehicle.DrawingField?new Color32(7,17,26,183):VcsInterface.P.Ink;
        static Color Mint=>VcsVehicle.DrawingField?new Color32(123,239,217,255):VcsInterface.P.Key;
        static Color White=>VcsVehicle.DrawingField?new Color32(235,246,247,247):VcsInterface.P.Text;
        static Color Tick=>VcsVehicle.DrawingField?new Color32(189,220,231,210):VcsInterface.P.Dim;
        static readonly Color Enemy=new Color32(255,73,62,255),Black=new Color32(2,7,10,218);
        static GUIStyle style,majorLabel,minorLabel,headingLabel;
        static float typeScale;
        static float scale,heading,best,route,lockBearing;
        static Gun gun;
        // The aircraft silhouette only starts a track. Once the shooter has
        // reached the solution, keep measuring from the *current* solution.
        static Unit selected,previous,continued;
        static GlobalPosition mark,continuedMark;
        static Vector2 continuedOffset;
        static int drawnFrame=-1;
        static float outsideSince=-1;
        static bool settled;
        internal static Unit Tracked=>LeadVisible?selected:null;
        internal static Vector2 LeadPoint{get;private set;}
        internal static bool Following(Unit target)=>gun&&previous&&previous==target;
        static int value=-1;
        static string readout;
        internal static bool LeadVisible=>drawnFrame>=0&&Time.frameCount-drawnFrame<=1&&selected&&Vcs.Current.Aim;
        internal static int Bin(int i,out float azimuth)
        {
            azimuth=bearings[i];
            return bins[i];
        }
        internal static int EnemyBearings{get;private set;}

        internal static void ResetTracks()
        {
            selected=previous=continued=null;gun=null;
            drawnFrame=-1;LeadPoint=default;outsideSince=-1;settled=false;
            EnemyBearings=0;
        }

        internal static void Clear()
        {
            ResetTracks();
            style=majorLabel=minorLabel=headingLabel=null;
            if(graduations)Object.Destroy(graduations);graduations=null;
            if(tape)Object.Destroy(tape);tape=null;
            if(crewTape)Object.Destroy(crewTape);crewTape=null;
            if(wedge)Object.Destroy(wedge);wedge=null;
            VcsReticle.Clear();
        }

        internal static void Begin(Camera cam,Squad squad,float uiScale)
        {
            scale=uiScale;
            var forward=cam.transform.forward;
            heading=Mathf.Repeat(Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg,360f);
            System.Array.Clear(bins,0,bins.Length);
            EnemyBearings=0;
            var priorGun=gun;
            previous=LeadVisible?selected:null;
            selected=continued=null;gun=null;
            drawnFrame=-1;LeadPoint=default;
            best=1f;
            lockBearing=route=999f;
            if(!squad)return;
            if(squad.Mode==SquadMode.Ground)
            {
                var orders=VcsOrders.DisplayRoute(squad);
                if(orders.Length!=0||squad.Server&&squad.HasDestination)
                {
                    var goal=orders.Length!=0?orders[0]:squad.Destination;
                    var d=goal.ToLocalPosition()-cam.transform.position;
                    if(d.x*d.x+d.z*d.z>4)route=Mathf.DeltaAngle(heading,Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg);
                }
            }
            // Read the held input, not the smoothed sight animation. Releasing
            // RMB immediately removes the cue, even part way out of ADS.
            if(!Vcs.Current.Aim||VcsLink.Reloading||VcsKit.DrawTime>0||
                (uint)VcsLink.Index>=squad.Members.Length)return;
            var member=squad.Members[VcsLink.Index];
            if(VcsKit.Primary)gun=member.Weapon as Gun;
            else if(VcsKit.Secondary)gun=member.Secondary as Gun;
            else if(VcsKit.Slot==2)
            {
                var field=FieldOperators.For(member)?.Field;
                if(field)
                {
                    if(field.Kind==0||field.Kind==1)gun=field.Gun;
                }
                else if(!VcsKit.Indirect(member)||CannonRules.IsGun(member.Weapon))
                    gun=member.Weapon as Gun;
            }
            if(!gun||gun!=priorGun)previous=null;
        }

        internal static void Hostile(Vector3 offset,bool active=false,bool inboundWeapon=false)
        {
            if(offset.x*offset.x+offset.z*offset.z<.01f)return;
            float az=Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg;
            float delta=Mathf.DeltaAngle(heading,az);
            if(active)lockBearing=delta;
            int index=Mathf.RoundToInt(az/3f);
            int i=index<0?index+120:index;
            if(bins[i]==0)EnemyBearings++;
            byte priority=(byte)(inboundWeapon?3:active?2:1);
            // A stable tie-break at crowded bearings. Never push a lock to
            // the middle of a sector when a more exact direction is known.
            if(priority<bins[i]||priority==bins[i]&&
                Mathf.Abs(az-index*3)>=Mathf.Abs(Mathf.DeltaAngle(bearings[i],index*3)))return;
            bins[i]=priority;bearings[i]=az;
        }

        internal static void Consider(Unit target,GlobalPosition point,float metres,Vector2 fromAim)
        {
            if(!gun||!target||target.disabled||metres<4f||gun.info.muzzleVelocity<=0f)return;
            float max=gun.info.targetRequirements.maxRange;
            if(max>0&&metres>max)return;
            if(previous==target)
            {
                continued=target;continuedMark=point;continuedOffset=fromAim;
                return;
            }
            float radius=Screen.height*.105f;
            float cost=fromAim.sqrMagnitude/(radius*radius);
            if(cost>=best)return;
            best=cost;selected=target;mark=point;
        }

        static void Bar(float x,float y,float width,float height,Color color)
        {
            GUI.color=color;
            GUI.DrawTexture(new Rect(Mathf.Round(x),Mathf.Round(y),
                Mathf.Max(1f,Mathf.Round(width)),Mathf.Max(1f,Mathf.Round(height))),Texture2D.whiteTexture);
        }
        static Texture2D tape,crewTape,wedge;
        static int warning=-1;
        static string inbound;
        static Texture2D HostileSymbol()
        {
            if(wedge)return wedge;
            const int w=40,h=24;
            var data=new Color32[w*h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            {
                float dx=Mathf.Abs(x+.5f-w*.5f);
                float rise=h-y-.5f;
                bool body=rise>=3&&rise<=20&&dx<=(rise-2)*.82f;
                if(body||dx<=rise*.82f+2)data[y*w+x]=body?Enemy:Black;
            }
            wedge=new Texture2D(w,h,TextureFormat.RGBA32,true)
                {name="VCS / hostile bearing",hideFlags=HideFlags.DontSave,filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp};
            wedge.SetPixels32(data);wedge.Apply(true,true);return wedge;
        }
        // An unassigned closing round is a caution. A positive assignment
        // to us is a warning. A track assigned elsewhere is a normal symbol.
        static void Warning(float x,Camera cam)
        {
            if(!VcsDatalink.ClosestThreat||!cam)return;
            var d=VcsDatalink.ThreatPosition-cam.transform.position;
            int az=Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg,360f))%360;
            bool estimate=VcsDatalink.EstimatedThreat;
            int mode=estimate?az+360:az;
            if(warning!=mode){warning=mode;inbound=(estimate?"MSL?  ":"MSL   ")+az.ToString("000")+"°";}
            float w=91*scale,h=17*scale;
            x-=w;
            float y=34*scale;
            Bar(x,y,w,h,Ink);Bar(x,y,2*scale,h,estimate?new Color(1,.70f,.18f,1):Enemy);
            style.fontSize=Mathf.Max(10,Mathf.RoundToInt(12*scale));
            style.normal.textColor=estimate?new Color(1,.78f,.36f,1):new Color(1,.54f,.34f,1);
            GUI.color=Color.white;GUI.Label(new Rect(x+scale,y,w,h),inbound,style);
        }
        static void Ribbon(float cx,float span)
        {
            bool crew=VcsVehicle.DrawingField;
            var film=crew?crewTape:tape;
            if(!film)
            {
                const int w=256,h=40;
                var data=new Color32[w*h];
                for(int y=0;y<h;y++)for(int x=0;x<w;x++)
                {
                    float d=Mathf.Abs((x+.5f)*2/w-1f),v=y/(float)(h-1);
                    float a=Mathf.SmoothStep(0,1,(1-d)*(crew?4.5f:5.35f))*Mathf.SmoothStep(0,1,v*(crew?2.35f:2.88f));
                    data[x+y*w]=crew?new Color32(4,17,27,(byte)((144+50*(1-d))*a)):
                        new Color32(255,255,255,(byte)((198+44*(1-d))*a));
                }
                film=new Texture2D(w,h,TextureFormat.RGBA32,false)
                    {name="VCS / heading film",wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.DontSave};
                film.SetPixels32(data);film.Apply(false,true);
                if(crew)crewTape=film;else tape=film;
            }
            GUI.color=crew?Color.white:VcsInterface.Backing(.61f);
            GUI.DrawTexture(new Rect(cx-span*.54f,0,span*1.08f,39*scale),film);
        }
        static Texture2D graduations;
        // A period repeats every 45 degrees. Move the texture coordinates
        // continuously behind the fixed index, keeping a clear centre gap.
        static void TickFilm(float cx,float span)
        {
            if(!graduations)
            {
                const int width=900,height=26;
                var data=new Color32[width*height];
                for(int x=0;x<width;x++)
                {
                    float sample=x+.5f;
                    int tick=Mathf.RoundToInt(sample/100);
                    bool main=tick%9==0;
                    float dist=Mathf.Abs(sample-100*tick);
                    var ink=main?new Color32(235,246,247,247):new Color32(190,221,227,221);
                    int n=main?24:tick%3==0?16:10;
                    float a=ink.a*Mathf.Clamp01((main?4.7f:3.1f)-dist);
                    for(int j=0;j<height;j++)
                        data[x+j*width]=new Color32(ink.r,ink.g,ink.b,j<n?(byte)a:(byte)0);
                }
                graduations=new Texture2D(width,height,TextureFormat.RGBA32,true){
                    name="VCS / bearing ticks",hideFlags=HideFlags.DontSave,filterMode=FilterMode.Trilinear,
                    wrapModeU=TextureWrapMode.Repeat,wrapModeV=TextureWrapMode.Clamp};
                graduations.SetPixels32(data);graduations.Apply(true,true);
            }
            float half=span*.5f,gap=8*scale,period=span*.3f;
            float widthPx=half-gap;
            if(widthPx<=0)return;
            GUI.color=VcsVehicle.DrawingField?Color.white:VcsInterface.P.Text;
            for(int i=0;i<2;i++)
            {
                float offset=i==0?-half:gap;
                GUI.DrawTextureWithTexCoords(new Rect(cx+offset,18.5f*scale,widthPx,6.5f*scale),
                    graduations,new Rect(heading/45f+offset/period,0,widthPx/period,1));
            }
        }
        static GUIStyle Face(int size)
        {
            var face=new GUIStyle(style){fontSize=Mathf.Max(9,Mathf.RoundToInt(size*scale))};
            face.normal.textColor=Color.white;return face;
        }
        static void Label(float x,string text,Color color,GUIStyle face)
        {
            var r=new Rect(x-25*scale,5*scale+1,50*scale,17*scale);
            GUI.color=new Color(.01f,.03f,.05f,color.a*.84f);
            GUI.Label(r,text,face);
            r.y-=1;GUI.color=color;GUI.Label(r,text,face);
        }
        static void Pointer(float x,int direction,Color color)
        {
            for(int j=0;j<4;j++)
                Bar(x-(j+1)*scale*direction, (27-j)*scale,1.35f*scale,(1+2*j)*scale,color);
        }
        static void Compass()
        {
            if(style==null)style=new GUIStyle(GUI.skin.label){padding=new RectOffset(),
                alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold,wordWrap=false};
            bool crew=VcsVehicle.DrawingField,quiet=!crew&&VcsInterface.Quiet;
            var font=crew?GUI.skin.label.font:VcsInterface.Family;
            int width=crew?(VcsSettings.Compact?570:740):VcsSettings.Compact||quiet?414:VcsInterface.Section?695:575;
            float cx=Screen.width*.5f,span=Mathf.Min(Screen.width*.70f,width*scale);
            float left=cx-span*.5f,right=left+span;
            const float arc=150f;
            float unit=span/arc;
            if(!quiet){Ribbon(cx,span);TickFilm(cx,span);}
            if(typeScale!=scale||headingLabel==null||headingLabel.font!=font)
            {
                typeScale=scale;style.font=font;
                majorLabel=Face(14);minorLabel=Face(11);headingLabel=Face(16);
            }
            for(int deg=0;deg<360;deg+=quiet?45:15)
            {
                float dx=Mathf.DeltaAngle(heading,deg)*unit,edge=Mathf.Abs(dx);
                if(edge>span*.5f||edge<=39*scale)continue;
                bool major=deg%45==0;
                Color ink=major?White:crew?(Color)new Color32(190,221,227,221):Tick;
                ink.a*=Mathf.SmoothStep(0,1,(span*.5f-edge)/(span*.115f))*Mathf.SmoothStep(0,1,(edge/scale-39f)/18);
                Label(cx+dx,labels[deg/15],ink,major?majorLabel:minorLabel);
            }
            int current=Mathf.RoundToInt(heading)%360;
            if(current!=value){value=current;readout=current.ToString("000")+"°";}
            for(int side=-1;side<=1;side+=2)
            {
                float x=cx+side*28*scale;
                Bar(x,8*scale,1,11*scale,Tick);
                Bar(x-(side>0?4:0)*scale,8*scale,4*scale,1,Tick);
            }
            Label(cx,readout,Mint,headingLabel);
            for(int i=0;i<4;i++)Bar(cx-(4-i)*scale,(22+i)*scale,(8-i*2)*scale,1.25f*scale,Mint);
            bool moreLeft=false,moreRight=false;
            for(int i=0;i<bins.Length;i++)
            {
                if(bins[i]==0)continue;
                float bearing=Mathf.DeltaAngle(heading,bearings[i]);
                if(bearing<-arc*.5f){moreLeft=true;continue;}
                if(bearing>arc*.5f){moreRight=true;continue;}
                float x=cx+bearing*unit;
                float radius=(bins[i]==3?7:bins[i]==2?6:5)*scale;
                GUI.color=bins[i]==1&&bins[(i+119)%120]!=0&&bins[(i+1)%120]!=0?new Color(1,1,1,.76f):Color.white;
                GUI.DrawTexture(new Rect(x-radius,26*scale,radius*2,radius*1.2f),HostileSymbol());
            }
            if(moreLeft)Pointer(left-3*scale,-1,Enemy);
            if(moreRight)Pointer(right+3*scale,1,Enemy);
            if(lockBearing<500)
            {
                float x=cx+Mathf.Clamp(lockBearing,-arc*.5f,arc*.5f)*unit;
                if(Mathf.Abs(lockBearing)>arc*.5f)Pointer(x+Mathf.Sign(lockBearing)*3*scale,(int)Mathf.Sign(lockBearing),Mint);
                else
                {
                    Bar(x-7*scale,33*scale,14*scale,3*scale,Black);
                    Bar(x-6*scale,33*scale,12*scale,1.8f*scale,Mint);
                    Bar(x-scale,35*scale,2*scale,3*scale,Mint);
                }
            }
            if(VcsDatalink.ClosestThreat)Warning(right,VcsView.Camera);
            if(route<500)
            {
                float x=cx+Mathf.Clamp(route,-arc*.5f,arc*.5f)*unit;
                Bar(x-4*scale,33*scale,8*scale,3*scale,Black);
                Bar(x-3*scale,33*scale,6*scale,2*scale,Mint);
                Bar(x-scale,35*scale,2*scale,2*scale,Mint);
            }
        }
        // Match BulletSim's order of operations: gravity, speed-dependent
        // drag, then position. Interpolate the crossing inside the physics tick.
        internal static bool Predict(Vector3 offset,Vector3 velocity,float speed,float drag,
            float gravity,float step,out Vector3 aim)
        {
            aim=offset.normalized;
            if(!(speed>0&&step>0))return false;
            for(int pass=0;pass<2;pass++)
            {
                float forward=speed,down=0,travel=0,fall=0;
                float miss=offset.magnitude;
                bool found=false;
                for(int i=1;i<=1024&&i*step<=9f;i++)
                {
                    down+=9.81f*gravity*step;
                    float rate2=forward*forward+down*down-2*forward*down*aim.y;
                    float damping=1-Mathf.Sqrt(Mathf.Max(0,rate2))*drag*step/speed;
                    if(!(damping>0))return false;
                    forward*=damping;down*=damping;
                    travel+=forward*step;fall+=down*step;
                    var point=offset+velocity*(i*step)+Vector3.up*fall;
                    float next=point.magnitude-travel;
                    if(next<=0)
                    {
                        float remainder=-next/Mathf.Max(.000001f,miss-next);
                        aim=(point-(velocity+Vector3.up*down)*(step*remainder)).normalized;
                        found=true;break;
                    }
                    miss=next;
                }
                if(!found)return false;
            }
            return true;
        }
        static bool Solve(Camera cam,Unit target,GlobalPosition point,out Vector2 solution)
        {
            solution=default;
            var info=gun.info;
            var eye=cam.transform.position;
            var origin=eye;
            var correction=Quaternion.identity;
            var squad=VcsLink.Local;
            if(!squad||(uint)VcsLink.Index>=squad.Members.Length)return false;
            var m=squad.Members[VcsLink.Index];
            var d=VcsMotor.Driver(m);
            if(d?.Bore!=null&&d.Bore.Gun==gun&&
                VcsBore.Solution(m,VcsLink.Shots+1,out var tip,out var direct))
            {
                origin=tip;
                correction=Quaternion.FromToRotation(direct,cam.transform.forward);
            }
            else if(d!=null&&gun==m.Weapon)
            {
                VcsMotor.ShotLine(m,d,out origin,out var bore);
                correction=Quaternion.FromToRotation(bore,cam.transform.forward);
            }
            else if(d!=null&&gun==m.Secondary)
                origin=m.Part.transform.position+Vector3.up*(1.62f-.48f*d.Low)+
                    Quaternion.Euler(d.Input.Pitch,d.Input.Yaw,0)*new Vector3(.045f,-.062f,.37f);
            else if(FieldOperators.Detached(m))
            {
                var barrels=F.Get<Transform[]>(gun,"muzzles");
                if(barrels!=null&&barrels.Length>0&&barrels[0])origin=barrels[0].position;
            }
            var offset=point.ToLocalPosition()-origin;
            var velocity=target.rb?target.rb.linearVelocity:Vector3.zero;
            if(!Predict(offset,velocity,info.muzzleVelocity,info.dragCoef,info.gravMult,
                Time.fixedDeltaTime,out var aim))return false;
            var pixel=cam.WorldToScreenPoint(eye+(correction*aim)*100f);
            float x=pixel.x,y=Screen.height-pixel.y;
            if(!(pixel.z>0&&x>12&&x<Screen.width-12&&y>40*scale&&y<Screen.height-12))return false;
            solution=VcsOpticalGlass.Project(new Vector2(x,y),Screen.width,Screen.height);
            if(VcsRifleGlass.Active)
            {
                float radius=Mathf.Max(0,VcsRifleGlass.Radius-16);
                return (solution-VcsRifleGlass.Center).sqrMagnitude<=radius*radius;
            }
            return !VcsKit.Zoomed||(solution-new Vector2(Screen.width*.5f,Screen.height*.5f)).sqrMagnitude<=
                Screen.height*Screen.height*.395f*.395f;
        }

        // Coordinates in fractions of viewport height. Permit a continuous
        // move from the acquired contact to a far-ahead pip. On arrival the
        // corridor retires, so the airframe can move far outside the cone.
        internal static bool Follow(Vector2 contact,Vector2 pip,float now,ref bool acquired,ref float leftAt)
        {
            float distance=pip.sqrMagnitude;
            if(distance<=.078f*.078f)acquired=true;
            if(!acquired)
            {
                var bridge=pip-contact;
                float t=Mathf.Clamp01(-Vector2.Dot(contact,bridge)/Mathf.Max(.000001f,bridge.sqrMagnitude));
                distance=(contact+t*bridge).sqrMagnitude;
            }
            if(distance<=.155f*.155f){leftAt=-1;return true;}
            // Brief grace for a step, a recoil impulse or an input correction.
            // A deliberate turn and a lost report drop the cue immediately.
            if(distance>.265f*.265f)return false;
            if(leftAt<0)leftAt=now;
            return now-leftAt<.28f;
        }
        static void Lead(Camera cam)
        {
            if(!gun)return;
            var center=new Vector2(Screen.width*.5f,Screen.height*.5f);
            float h=Mathf.Max(1,Screen.height);
            Vector2 point=default;
            bool retained=continued&&Solve(cam,continued,continuedMark,out point)&&
                Follow(continuedOffset/h,(point-center)/h,Time.unscaledTime,ref settled,ref outsideSince);
            if(retained)selected=continued;
            else
            {
                outsideSince=-1;
                if(!selected||!Solve(cam,selected,mark,out point))return;
                settled=(point-center).sqrMagnitude<=h*h*.078f*.078f;
            }
            LeadPoint=point;drawnFrame=Time.frameCount;
            float alpha=outsideSince<0?1:1-.52f*Mathf.SmoothStep(0,1,(Time.unscaledTime-outsideSince)/.28f);
            VcsReticle.Lead(point,scale,alpha);
        }
        internal static void Draw(Camera cam){Compass();Lead(cam);}
    }
}
