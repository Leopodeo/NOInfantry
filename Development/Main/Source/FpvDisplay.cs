using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        static Texture2D fpvGlass;
        internal static void ReleaseFpv()
        {
            if(fpvGlass)Object.Destroy(fpvGlass);
            fpvGlass=null;
        }
        static readonly Color phosphor=new Color32(251,251,242,255);
        static void FpvGlass(float signal)
        {
            if(!fpvGlass)
            {
                const int size=512;
                var pixels=new Color32[size*size];
                for(int y=0;y<size;y++)for(int x=0;x<size;x++)
                {
                    float u=x/255.5f-1,v=y/255.5f-1,r=u*u+v*v;
                    pixels[x+y*size]=new Color32(2,5,11,(byte)(Mathf.Min(156,27*r*r)+((y&1)==0?9:0)));
                }
                fpvGlass=new Texture2D(size,size,TextureFormat.RGBA32,false){name="FPV / lens falloff",wrapMode=TextureWrapMode.Clamp};
                fpvGlass.SetPixels32(pixels);fpvGlass.Apply(false,true);
            }
            GUI.color=Color.white;GUI.DrawTexture(new Rect(0,0,w,h),fpvGlass);
            if(signal>=.48f)return;
            int k=(int)(Time.time*20);
            for(int i=1;i<=13;i++)
            {
                float y=h*Mathf.Repeat(i*.618034f+k*.172f,1);
                Box(w*Mathf.Repeat(i*.314f+k*.07f,1)-.14f*w,y,w*.34f,i%4==0?4:1,new Color(1,1,1,(.48f-signal)*.55f));
            }
        }
        // Thin black keyline keeps the OSD legible over both sky and white-hot imagery.
        static void Osd(float x,float y,string value,int size=20,int align=0,bool warn=false)
        {
            var a=align==0?TextAnchor.MiddleCenter:align>0?TextAnchor.MiddleRight:TextAnchor.MiddleLeft;
            float b=Mathf.Min(720,w);
            float left=x-(align==0?b*.5f:align>0?b:0);
            void Label(float dx,float dy,Color c)=>Text(left+dx,y+dy,b,value,c,size,a,true);
            Label(-1,0,Color.black);Label(1,0,Color.black);Label(0,-1,Color.black);Label(0,1.4f,Color.black);
            Label(0,0,warn?new Color32(255,189,74,255):phosphor);
        }
        static void Stroke(float x,float y,float a,float b)
        {
            Box(x-1,y-1,a+2,b+2,Color.black);Box(x,y,a,b,phosphor);
        }
        static void FpvHud(Squad s)
        {
            var f=VcsFpv.Find(s);
            float x=w*.5f,y=h*.5f;
            bool pad=VcsPad.Last;
            string optic=VcsScout.ThermalChannel?"WHOT":"DAY";
            if(f==null||!f.Active)
            {
                int left=VcsFpv.Stock(s);
                string msg=f!=null&&Time.unscaledTime<f.Pending?"Linking...":
                    f!=null&&Time.unscaledTime-f.LastChange<3.2f?f.Status switch{
                        VcsFpv.Event.Impact=>"Impact   /   video lost",VcsFpv.Event.Lost=>"Link lost",
                        VcsFpv.Event.Intercepted=>"Drone shot down",VcsFpv.Event.Battery=>"Battery depleted",VcsFpv.Event.Discarded=>"Airframe lost",
                        VcsFpv.Event.Blocked=>"Launch blocked. Move into the open.",
                        VcsFpv.Event.Unavailable=>"AGM-48 unavailable",VcsFpv.Event.Failed=>"Impact failed",_=>null}:null;
                float top=h-113;
                ShadeUnder(x-279,top-24,558,133,.96f);
                Text(x-220,top,280,"FPV    /    "+optic,Mint,17,TextAnchor.MiddleLeft,true);
                for(int i=0;i<4;i++)Box(x+85+19*i,top-4,15,8,i<left?Mint:Line);
                Text(x+166,top,55,left+" / 4",Bright,16,TextAnchor.MiddleRight,true);
                Text(x-220,top+25,440,msg??(left>0?"Hold throttle on launch   /   10 min   /   30 km":"No drones remaining"),msg!=null||left==0?Amber:Bright,14);
                Text(x-220,top+48,440,pad?"RT / LT  Thrust / reverse     RS  Steer     LS  Roll":
                    "W  Thrust    S  Reverse    Mouse  Pitch / roll    A / D  Yaw",Soft,13);
                Box(x-220,top+64,440,1,VcsInterface.P.Rule);
                Text(x-220,top+80,440,(left==0?"":pad?"A   Launch       ":"Enter   Launch       ")+(pad?"Y   Thermal        RS   Return":"N   Thermal        9   Return"),Bright,14);
                return;
            }
            style.font=VcsInterface.OsdFace;
            FpvGlass(f.Signal);
            VcsDatalink.DrawVehicle(s.Vehicle,fpv:true);
            float l=w*.062f,r=w-l,topEdge=h*.083f,bottom=h-topEdge;
            int seconds=(int)f.Age;
            int pct=Mathf.CeilToInt(f.Battery*100);
            int quality=Mathf.RoundToInt(f.Signal*100);
            for(int i=0;i<5;i++)
            {
                float a=4+i*3;
                Box(l+i*6-1,topEdge+8-a-1,6,a+2,Color.black);
                if(quality>i*20)Box(l+i*6,topEdge+8-a,4,a,phosphor);
            }
            Osd(l+40,topEdge,"LQ "+quality,19,-1,quality<=20);
            Osd(r,topEdge,"FLY "+(seconds/60).ToString("00")+":"+(seconds%60).ToString("00"),20,1);
            Osd(x,topEdge,"FPV-"+f.FlightId.ToString("00")+"   "+optic,17);
            Osd(l,bottom-27,(f.Velocity.magnitude*3.6f).ToString("0")+" KM/H",20,-1);
            Osd(r,bottom-27,"ALT "+f.Altitude.ToString("0")+" M",20,1);
            Stroke(l,bottom-7,35,2);Stroke(l,bottom+6,35,2);
            Stroke(l,bottom-6,2,12);Stroke(l+33,bottom-6,2,12);Stroke(l+36,bottom-3,3,6);
            Box(l+3,bottom-5,29,10,Color.black);
            Box(l+4,bottom-4,27*f.Battery,8,pct>20?phosphor:Amber);
            Osd(l+48,bottom,pct+"%",20,-1,pct<=20);
            Osd(r,bottom,"THR "+Mathf.RoundToInt(f.Motor/(f.Motor<0?22:32)*100)+"%",19,1);
            Osd(x,bottom,"H  "+Mathf.RoundToInt(f.Range)+" M",19);
            var m=GUI.matrix;
            var back=s.Vehicle.GlobalPosition()-f.Position;
            var home=new Vector2(x,bottom-36);
            Rotate(Mathf.DeltaAngle(f.Yaw,Mathf.Atan2(back.x,back.z)*Mathf.Rad2Deg),home);
            Stroke(x-1,home.y-8,2,19);
            Rotate(42,home+Vector2.up*8);Stroke(x-1,home.y-8,2,10);
            Rotate(-84,home+Vector2.up*8);Stroke(x-1,home.y-8,2,10);
            GUI.matrix=m;
            Stroke(x-14,y-1,9,2);Stroke(x+5,y-1,9,2);Stroke(x-1,y-1,2,2);Stroke(x-1,y+5,2,7);
            var lens=f.Rotation*Quaternion.Euler(-10,0,0);
            var vertical=Quaternion.Inverse(lens)*Vector3.up;
            Rotate(Mathf.Atan2(vertical.x,vertical.y)*Mathf.Rad2Deg,new Vector2(x,y));
            float horizon=y+Mathf.Clamp(vertical.z/Mathf.Max(.01f,new Vector2(vertical.x,vertical.y).magnitude)*h*.64f,-.32f*h,.32f*h);
            for(int side=-1;side<=1;side+=2)
                for(int i=0;i<3;i++)Stroke(x+side*(42+18*i)-6,horizon,12,2);
            GUI.matrix=m;
            if(VcsFpv.Cut>0)Osd(x,h*.67f,"DISCARD  "+Mathf.RoundToInt(100*VcsFpv.Cut)+"%",19,0,true);
            else if(pct<=15||quality<=18)Osd(x,h*.67f,pct<=15?"LOW BATTERY":"LOW SIGNAL",19,0,true);
            else if(f.Age>1.3f&&f.Range<32&&f.Velocity.y< -1.5f)Osd(x,h*.67f,"CLOSE TO TEAM",19,0,true);
            else if(f.Age<4.2f)Osd(x,h*.76f,pad?"Y  IR    RT  POWER    RS  LEAVE    HOLD RB  DISCARD":
                "N  IR    W  POWER    9  LEAVE    HOLD X  DISCARD",14);
            style.font=VcsInterface.ListFace;
        }
    }
}

