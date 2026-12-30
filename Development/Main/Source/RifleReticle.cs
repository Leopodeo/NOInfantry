using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        static Texture2D exitPupil,prismArc;
        static int shownSight,lastSight;
        static float sightTipEnd;
        static void ClearRifleSight()
        {
            if(exitPupil)Object.Destroy(exitPupil);
            if(prismArc)Object.Destroy(prismArc);
            exitPupil=prismArc=null;
        }
        // Just the coated glass. The receiver and the view outside the
        // physical tube remain in the player's normal camera.
        static void BuildPupil()
        {
            if(!exitPupil)
            {
                const int side=384;
                var field=new Color32[side*side];
                for(int j=0;j<side;j++)
                for(int i=0;i<side;i++)
                {
                    float x=(2*i+1f)/side-1,y=(2*j+1f)/side-1;
                    float t=x*x+y*y;
                    if(t>=1)continue;
                    float edge=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.48f,1,t));
                    float inner=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.82f,.995f,t));
                    float a=4+16*t*t+66*edge+97*inner;
                    field[i+j*side]=new Color32((byte)(30-26*edge),(byte)(48-39*edge),(byte)(67-54*edge),(byte)a);
                }
                exitPupil=LensTexture("Rifle / exit pupil",side,field);
            }
            if(!prismArc)
            {
                const int side=96;
                var arc=new Color32[side*side];
                for(int j=0;j<side;j++)
                for(int i=0;i<side;i++)
                {
                    float x=(2*i+1f)/side-1,y=(2*j+1f)/side-1;
                    float d=Mathf.Abs(Mathf.Sqrt(x*x+y*y)-.71f);
                    float mask=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.52f,-.41f,y));
                    float core=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.046f,.075f,d));
                    float halo=.31f*Mathf.Exp(-95*d*d);
                    arc[i+j*side]=new Color32((byte)(151+84*core),36,23,(byte)(mask*255*Mathf.Max(core,halo)));
                }
                prismArc=LensTexture("Rifle / illuminated arc",side,arc);
            }
        }
        static void PrismTree(float x,float y,float r,float focal)
        {
            float arcSize=Mathf.Clamp(.083f*r,12,22);
            // Both the arc and the stadia leave the centre clear. Break
            // the arc at six o'clock to expose the first drop graduations.
            for(int sign=-1;sign<=1;sign+=2)
            {
                float gap=arcSize+4;
                Etch(sign<0?x-r*.82f:x+gap,y-.52f,r*.82f-gap,1.04f);
                Etch(sign<0?x-r*.91f:x+r*.64f,y-1.6f,r*.27f,3.2f);
                int step=VcsRangeScale.MajorMil(focal*.001f);
                for(int m=step;m<=200;m+=step)
                {
                    float dx=VcsOpticalGlass.Offset(focal*Mathf.Tan(.001f*m),r);
                    if(dx>r*.62f)break;
                    if(dx>gap)Etch(x+sign*dx-.55f,y-3,1.1f,6);
                }
            }
            GUI.color=Color.white;
            GUI.DrawTexture(new Rect(x-arcSize,y-arcSize,arcSize*2,arcSize*2),prismArc);
        }
        static void RifleTip(int kind)
        {
            if(!VcsInterface.Tips)return;
            if((shownSight&kind)==0){shownSight|=kind;lastSight=kind;sightTipEnd=Time.unscaledTime+2.85f;}
            if(lastSight!=kind||Time.unscaledTime>=sightTipEnd)return;
            string tip=kind==4?"Wheel    Zoom":VcsInterface.SightLabel+(kind==2?"    Prism":"    Top dot       Wheel    Zoom");
            Prompt(tip,w*.5f,h*.89f,455,TipOpacity(sightTipEnd));
        }
        static void RifleReticle()
        {
            if(VcsKit.TopDot)
            {
                if(VcsHands.DotAligned)
                {
                    VcsReticle.Point(w*.5f,h*.5f,h,true);
                    RifleTip(2);
                }
                return;
            }
            if(!VcsRifleGlass.Active)
            {
                if(VcsRifleGlass.Unavailable&&VcsKit.Zoomed)Scope();
                return;
            }
            float k=h/Screen.height,r=VcsRifleGlass.Radius*k,focal=VcsRifleGlass.Focal*k;
            if(r<42)return;
            float x=VcsRifleGlass.Center.x*k,y=VcsRifleGlass.Center.y*k;
            BuildPupil();
            GUI.color=Color.white;
            GUI.DrawTexture(new Rect(x-r,y-r,2*r,2*r),exitPupil);
            Coating(x,y,r);
            if(VcsKit.Dual)PrismTree(x,y,r,focal);
            else Angles(x,y,r,focal,false);
            int n=VcsRangeScale.Personal(VcsView.Camera);
            if(n>0)Graduations(x,y,r,focal,n);
            VcsReticle.ScopeCentre(x,y,h,false);
            // Range is shown exclusively on the physical receiver display.
            RifleTip(VcsKit.Dual?1:4);
        }
    }
}
