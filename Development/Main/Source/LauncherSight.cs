using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsLauncher
    {
        static readonly Color ReadyColor=new Color32(128,255,209,255);
        static readonly Color ScanColor=new Color32(237,246,251,247);
        static readonly Color Caution=new Color32(255,200,107,255);
        static readonly Color NoFire=new Color32(255,132,105,255);
        static readonly Color Glass=new Color32(9,18,23,211);
        static GUIStyle lettering;
        static readonly string[] labels={
            "", "HOLD RMB   /   SEEK", "SEARCHING", "ACQUIRING", "LOCK   /   FIRE",
            "OUT OF RANGE", "BLOCKED", "FRIENDLY NEAR IMPACT", "EMPTY", "CYCLING",
            "", "READY", "TOO CLOSE", "SHOT UNAVAILABLE", "AWAY", "DEPLOY FIRST"
        };
        static void Bar(float x,float y,float width,float height,Color c)
        {
            GUI.color=c;
            GUI.DrawTexture(new Rect(Mathf.Round(x),Mathf.Round(y),
                Mathf.Max(1f,Mathf.Round(width)),Mathf.Max(1f,Mathf.Round(height))),Texture2D.whiteTexture);
        }
        static void Caption(Rect bounds,string text,Color color,int size)
        {
            if(lettering==null)lettering=new GUIStyle(GUI.skin.label)
                {alignment=TextAnchor.MiddleCenter,padding=new RectOffset(),wordWrap=false,fontStyle=FontStyle.Bold,
                    richText=false,clipping=TextClipping.Clip};
            lettering.fontSize=size;
            GUI.color=Color.white;
            lettering.normal.textColor=color;
            GUI.Label(bounds,text,lettering);
        }
        static void Corners(float x,float y,float r,float s,Color color)
        {
            for(int i=0;i<4;i++)
            {
                float a=i<2?x-r:x+r,b=i%2==0?y-r:y+r;
                float ux=i<2?a:a-7*s,uy=i%2==0?b:b-7*s;
                Bar(ux-1,b-1,s*9+2,s*2+2,Glass);Bar(a-1,uy-1,s*2+2,s*9+2,Glass);
                Bar(ux,b,s*9,s*2,color);Bar(a,uy,s*2,s*9,color);
            }
        }
        // Project the same unguided arc as CheckArc, including the offset
        // used by TubeEmission. Intersect the actual slant range, so aiming
        // downhill changes the scale as well as changing the view.
        static void ScaleMarks(Weapon weapon,Camera cam,float cx,float cy,float scale)
        {
            var info=weapon.info;
            if(!info||!(info.muzzleVelocity>0&&info.gravMult>0))return;
            var velocity=Vector3.forward*info.muzzleVelocity;
            var gravity=cam.transform.InverseTransformDirection(Physics.gravity)*info.gravMult;
            var muzzle=new Vector3(.045f,-.062f,.37f);
            float focal=VcsRangeScale.Focal(cam,Screen.height);
            int step=info.muzzleVelocity<160f?50:100;
            float previous=cy;
            for(int distance=step;distance<=Mathf.Min(1400,info.targetRequirements.maxRange);distance+=step)
            {
                if(distance<info.targetRequirements.minRange)continue;
                float t=distance/info.muzzleVelocity;
                for(int iteration=0;iteration<3;iteration++)
                {
                    var p=muzzle+velocity*t+gravity*(.5f*t*t);
                    float rate=Vector3.Dot(p,velocity+gravity*t);
                    if(!(rate>0))return;
                    t-=(p.sqrMagnitude-distance*distance)/(2*rate);
                }
                var hit=muzzle+velocity*t+gravity*(.5f*t*t);
                if(!(hit.z>0&&Mathf.Abs(hit.magnitude-distance)<.25f))break;
                float x=cx+focal*hit.x/hit.z,y=cy-focal*hit.y/hit.z;
                if(y>cy+Screen.height*.17f)break;
                if(y-previous<scale*16)continue;
                Bar(x-6*scale,y-1,12*scale,3,Glass);
                Bar(x-6*scale,y,12*scale,1,ScanColor);
                var rect=new Rect(x+10*scale,y-8*scale,48*scale,16*scale);
                Bar(rect.x,rect.y,rect.width,rect.height,Glass);
                Caption(rect,distance+" m",ScanColor,Mathf.RoundToInt(scale*12));
                previous=y;
            }
        }
        // A seeker can retain another aircraft while the crosshair passes
        // over a closer report. Read the host's track ID, never the hover.
        static Unit Reported(Squad s,Sight sight,out GlobalPosition known)
        {
            known=default;
            var hq=s.Vehicle?s.Vehicle.NetworkHQ:null;
            if(!hq||sight.Id==0||!VcsView.Camera||
               !new PersistentID{Id=sight.Id}.TryGetUnit(out var unit)||!unit||
               !NativeContacts.KnownEnemy(hq,unit)||!hq.TryGetKnownPosition(unit,out known)||
               VcsGrenades.HasSmoke&&VcsGrenades.Blocked(VcsView.Camera.transform.position,known.ToLocalPosition()))return null;
            return unit;
        }
        internal static Unit Reported(Squad s)
        {
            if(!s||(uint)VcsLink.Index>=s.Members.Length||
                !sights.TryGetValue(s.Members[VcsLink.Index],out var sight))return null;
            return Reported(s,sight,out _);
        }

        internal static void Draw(Squad s,int index)
        {
            if(!s||!VcsTransit.OnFoot(s,index)||(uint)index>=s.Members.Length||Vcs.Roster||
                VcsView.Blocked||!VcsView.Camera)return;
            var m=s.Members[index];
            if(!sights.TryGetValue(m,out var sight))return;
            var phase=Visible(sight);
            if(phase==Phase.None||phase==Phase.Moving)return;
            var old=GUI.color;
            try
            {
                float cx=Screen.width*.5f,cy=Screen.height*.5f;
                float scale=Mathf.Clamp(Screen.height/820f,.88f,2.1f);
                var camera=VcsView.Camera;
                var unit=Reported(s,sight,out var known);
                bool visible=unit;
                if(!visible&&(phase==Phase.Acquire||phase==Phase.Locked))phase=Phase.Scan;
                Color ink=phase==Phase.Locked||phase==Phase.Ready?ReadyColor:
                    phase==Phase.Acquire?Caution:phase==Phase.Unsafe||phase==Phase.TooClose||
                    phase==Phase.Empty||phase==Phase.Obstructed?NoFire:ScanColor;
                if(phase==Phase.Ready&&!Vcs.Current.Aim)return;
                float y=cy+Screen.height*.195f;
                if(Vcs.Current.Aim&&phase==Phase.Ready&&m.Secondary is Gun gun)
                    ScaleMarks(gun,camera,cx,cy,scale);
                if(Vcs.Current.Aim&&(phase==Phase.Scan||phase==Phase.Acquire||phase==Phase.Locked))
                {
                    float radius=cy*Mathf.Tan(4f*Mathf.Deg2Rad)/Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad);
                    if(phase==Phase.Scan)Corners(cx,cy,Mathf.Min(radius,cy*.33f),scale,ScanColor);
                    Bar(cx-1,cy-1,3,3,ink);
                }
                string title=labels[(int)phase];
                if(phase==Phase.Cycling&&(VcsDirect.For(m)?.Recovery>0||VcsCannon.For(m)?.Recovery>0))
                    title="LOADED";
                // Avoid showing stale or unreported targets between pose packets.
                string targetName=null;
                if(visible)
                {
                    var point=known.ToLocalPosition();
                    var pixel=camera.WorldToScreenPoint(point);
                    float dist=Vector3.Distance(point,camera.transform.position);
                    title+="    TRK  "+dist.ToString("0")+" m";
                    targetName=VcsDatalink.Identifier(unit);
                    if(pixel.z>0&&pixel.x>24&&pixel.x<Screen.width-24&&pixel.y>cy*.45f&&pixel.y<cy*1.65f)
                    {
                        float r=Mathf.Lerp(29,17,sight.Progress)*scale;
                        Corners(pixel.x,Screen.height-pixel.y,r,scale,ink);
                    }
                }
                else if(Vcs.Current.Aim)title+="    RNG  "+VcsHud.RangeLabel();
                float width=scale*(visible||Vcs.Current.Aim?285:title.Length<15?134:208);
                float left=cx-width*.5f;
                float high=(visible?43:24)*scale;
                Bar(left,y,width,high,Glass);
                Bar(left,y,2*scale,high,ink);
                Caption(new Rect(left,y,width,24*scale),title,ink,Mathf.RoundToInt(12*scale));
                if(visible)Caption(new Rect(left,y+21*scale,width,19*scale),targetName,ScanColor,Mathf.RoundToInt(12*scale));
                if(phase==Phase.Acquire||phase==Phase.Locked)
                    Bar(left,y+high-2*scale,width*sight.Progress,2*scale,ink);
            }
            finally{GUI.color=old;}
        }
    }
}
