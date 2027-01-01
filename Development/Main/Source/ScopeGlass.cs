using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        const float Ocular=1.118f;
        static Texture2D glints;
        static readonly Color32 Etching=new(7,14,16,249),Trace=new(231,241,222,150),RangeOutline=new(249,249,230,202);
        static Texture2D LensTexture(string label,int width,Color32[] data)
        {
            var t=new Texture2D(width,width,TextureFormat.RGBA32,true)
            {
                name="VCS / "+label,filterMode=FilterMode.Trilinear,
                wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave
            };
            t.SetPixels32(data);t.Apply(true,true);return t;
        }

        // A clear exit pupil, progressively shaded field, thin coated edge,
        // concentric retaining grooves and a ribbed outer eyecup. The symmetric
        // part is evaluated over one octant, once for all circular optics.
        static void BuildOcular()
        {
            if(lens)return;
            const int n=1024;
            lens=LensTexture("scope body",n,SymmetricPixels.Bake(n,(i,j)=>{
                float u=((i+.5f)*2/n-1)*Ocular,v=((j+.5f)*2/n-1)*Ocular;
                float r=Mathf.Sqrt(u*u+v*v);
                if(r<.38f)return default;
                if(r<.998f)
                {
                    float t=(r-.38f)/.618f;
                    float t2=t*t,t4=t2*t2;
                    float shade=Mathf.Clamp01(1.05f*t4+.19f*t2);
                    // Subtle cool transmission in the mid-field, close to black at the stop.
                    return new Color32((byte)(5+17*(1-shade)),(byte)(10+67*(1-shade)),
                        (byte)(13+83*(1-shade)),(byte)(20*t2+158*t4*t2+46*t4*t4));
                }
                if(r<1.002f)return new Color32(55,101,110,255);
                if(r<1.008f)return new Color32(18,30,44,255);
                if(r<1.018f)return new Color32(3,6,9,255);
                if(r<1.022f)return new Color32(49,59,61,255);
                if(r<1.036f)return new Color32(16,21,24,255);
                if(r<1.04f)return new Color32(6,9,12,255);
                if(r<1.076f)
                {
                    float fluting=Mathf.Cos(Mathf.Atan2(v,u)*168);
                    float roll=Mathf.Max(0,1-Mathf.Abs(r-1.052f)*45);
                    byte value=(byte)(11+(8+fluting*5)*roll);
                    return new Color32(value,(byte)(value+4),(byte)(value+6),255);
                }
                if(r<1.081f)return new Color32(33,38,40,255);
                if(r<1.086f)return new Color32(6,9,12,255);
                if(r<1.105f)return new Color32(14,18,22,255);
                return Shade;
            }));
        }

        static float Lobe(float value)
        {
            float strength=Mathf.Max(0,1-Mathf.Abs(value));
            return strength*strength;
        }
        // The two surfaces reflect at slightly different radii. Keep their
        // broad reflections off the point of aim and the range numerals.
        static void BuildGlints()
        {
            if(glints)return;
            const int n=512;
            var data=new Color32[n*n];
            for(int j=0;j<n;j++)
            for(int i=0;i<n;i++)
            {
                float u=((i+.5f)*2/n-1)*Ocular,v=((j+.5f)*2/n-1)*Ocular;
                float r=Mathf.Sqrt(u*u+v*v);
                if(r<.45f||r>1.10f)continue;
                float light=(-u*.54f+v*.842f)/r;
                float sky=Mathf.Max(0,light),land=Mathf.Max(0,-light);
                float soft=sky*sky,hard=soft*soft*soft;
                float violet=land*land*land;
                float alpha;
                if(r>=1)
                {
                    float sheen=Lobe((r-1.02f)*70)+.37f*Lobe((r-1.066f)*31);
                    alpha=(.21f*soft+.49f*hard+.17f*violet)*sheen;
                }
                else
                {
                    float broad=Lobe((r-.876f)*2.25f);
                    float first=Lobe((r-.798f-.106f*light)*12);
                    float rear=Lobe((r-.959f+.042f*light)*41);
                    float rim=Lobe((r-.99f)*82);
                    float reflection=v-.24f*u+.27f*r*r;
                    float sweep=Lobe((reflection-.803f)*5.8f)*Mathf.Clamp01((r-.45f)*2.75f);
                    alpha=(.21f*soft+.16f*violet)*broad+
                        (.28f*hard+.15f*violet)*first+(.48f*hard+.32f*violet)*rear+
                        (.23f+.41f*soft+.24f*violet)*rim+.17f*sweep;
                }
                byte a=(byte)(255*Mathf.Clamp01(alpha));
                data[j*n+i]=light<0?new Color32(199,148,245,a):
                    new Color32((byte)(77+119*hard),235,249,a);
            }
            glints=LensTexture("coating reflections",n,data);
        }
        static void Coating(float x,float y,float radius)
        {
            BuildGlints();
            var camera=VcsView.Camera;
            float rotation=0,intensity=.72f;
            var sun=RenderSettings.sun;
            if(camera&&sun&&sun.enabled)
            {
                var l=camera.transform.InverseTransformDirection(-sun.transform.forward);
                rotation=Mathf.Atan2(l.x,l.y)*Mathf.Rad2Deg+33f;
                intensity=Mathf.Lerp(.51f,.98f,Mathf.Clamp01(sun.intensity)*(.72f+.28f*l.z));
            }
            var matrix=GUI.matrix;
            try
            {
                Rotate(rotation,new Vector2(x,y));
                GUI.color=new Color(1,1,1,intensity);
                float edge=radius*Ocular;
                GUI.DrawTexture(new Rect(x-edge,y-edge,2*edge,2*edge),glints);
            }
            finally{GUI.matrix=matrix;GUI.color=Color.white;}
        }
        static void GlassField(float x,float y,float radius)
        {
            BuildOcular();
            float edge=radius*Ocular;
            if(x>edge)
            {
                Box(0,0,x-edge+1,h,Shade);Box(x+edge-1,0,x-edge+1,h,Shade);
            }
            Box(x-edge,0,edge*2,y-edge+1,Shade);Box(x-edge,y+edge-1,edge*2,y-edge+1,Shade);
            GUI.color=Color.white;GUI.DrawTexture(new Rect(x-edge,y-edge,edge*2,edge*2),lens);
            Coating(x,y,radius);
        }

        static void Etch(float x,float y,float width,float height)
        {
            Box(x+.77f,y+.77f,width,height,Trace);
            Box(x,y,width,height,Etching);
        }
        static void EtchText(float x,float y,string value,int size=13)
        {
            // A fine unbroken light keyline keeps range figures visible against foliage and hulls.
            if(size>=14)
            {
                Text(x-41,y,80,value,RangeOutline,size,TextAnchor.MiddleCenter,true);
                Text(x-39,y,80,value,RangeOutline,size,TextAnchor.MiddleCenter,true);
                Text(x-40,y-1,80,value,RangeOutline,size,TextAnchor.MiddleCenter,true);
                Text(x-40,y+1,80,value,RangeOutline,size,TextAnchor.MiddleCenter,true);
            }
            else
            {
                Text(x-40.8f,y-.7f,80,value,Trace,size,TextAnchor.MiddleCenter,true);
                Text(x-39.2f,y+.8f,80,value,Trace,size,TextAnchor.MiddleCenter,true);
            }
            Text(x-40,y,80,value,Etching,size,TextAnchor.MiddleCenter,true);
        }
        static void Angles(float x,float y,float r,float focal,bool observing)
        {
            float mil=focal*.001f;
            int major=VcsRangeScale.MajorMil(mil),minor=Mathf.Max(1,major/5);
            for(int sign=-1;sign<=1;sign+=2)
            {
                Etch(sign<0?x-r*.84f:x+5,y-.56f,r*.84f-5,1.12f);
                Etch(sign<0?x-r*.90f:x+r*.768f,y-2.1f,r*.132f,4.2f);
                if(!observing||sign>0)
                    Etch(x-.56f,sign<0?y-r*.84f:y+5,1.12f,r*(sign<0?.84f:.636f)-5);
                if(!observing&&sign<0)Etch(x-2.1f,y-r*.90f,4.2f,r*.132f);
                for(int m=minor;m<=400;m+=minor)
                {
                    float d=VcsOpticalGlass.Offset(focal*Mathf.Tan(m*.001f),r);
                    if(d>r*.735f)break;
                    if(d<5)continue;
                    bool bold=m%major==0;
                    float tick=bold?6.7f:m%2==0?4f:2.5f;
                    Etch(x+d*sign-.55f,y-tick,1.1f,tick+(observing?tick:1.75f));
                    if(bold&&d<r*.71f)EtchText(x+d*sign,y-16,m.ToString(),12);
                    // Positive elevation and observational graduations stay
                    // angular. The lower rifle stadia are reserved for metres.
                    if(!observing&&sign<0||observing&&sign>0&&d<r*.61f)
                        Etch(x-tick,y+d*sign-.55f,2*tick,1.1f);
                }
            }
            EtchText(x+r*.815f,y-16,"MRAD",11);
        }

        static void Graduations(float x,float y,float r,float focal,int n)
        {
            float reach=n==25&&VcsRangeScale.Marks[n-1].Metres==2500?.84f:.62f;
            int visible=VcsRangeScale.Layout(n,focal,r*reach,r*.48f,r);
            for(int i=0;i<visible;i++)
            {
                var tick=VcsRangeScale.Ticks[i];
                float px=x+tick.Delta.x,py=y+tick.Delta.y;
                float half=tick.Label==null?4f:11f;
                Etch(px-half,py-.61f,2*half,1.22f);
                if(tick.Label==null)continue;
                Etch(px-.6f,py-2.25f,1.2f,4.5f);
                EtchText(px+tick.Side*47,py,tick.Label,14);
            }
        }

        // Fit a known 1.8 m silhouette between the baseline and a short bar.
        // Adjust the values themselves when the spotting scope changes power.
        static void Stadiameter(float x,float y,float r,float focal)
        {
            float left=x-r*.574f,baseY=y+r*.423f,gap=r*.13f;
            int step=Mathf.Max(1,Mathf.CeilToInt(focal*1.8f/(r*15)))*100;
            Etch(left-9,baseY,3*gap+18,1.2f);
            for(int i=1;i<=4;i++)
            {
                int metres=step*i;
                float px=left+(i-1)*gap,top=baseY-focal*1.8f/metres;
                Etch(px-8,top,16,1.3f);
                Etch(px-.57f,top-3,1.14f,3.8f);
                EtchText(px,baseY+12,metres.ToString(),12);
            }
            EtchText(left+gap*1.5f,baseY-.19f*r,"1.8 m",12);
        }

        static void GlassNumbers(float x,float y,string distance)
        {
            // Pair the digital return and optical power. The range is always
            // the actual centre ray, independent of any nearby report.
            ShadeUnder(x-85,y-15,170,30,.76f);
            Text(x-72,y,47,$"{VcsKit.Magnification:0}×",new Color32(226,234,201,255),15,TextAnchor.MiddleCenter,true);
            Box(x-19,y-6,1,13,new Color32(199,216,184,158));
            Text(x-13,y,79,distance,new Color32(249,250,242,255),16,TextAnchor.MiddleCenter,true);
        }
        static void Scope(string measuredRange=null)
        {
            float x=w*.5f,y=h*.5f,r=h*VcsOpticalGlass.Radius;
            var camera=VcsView.Camera;
            float focal=VcsRangeScale.Focal(camera,h);
            GlassField(x,y,r);
            int marks=VcsRangeScale.Personal(camera);
            Angles(x,y,r,focal,marks==0);
            if(marks>0)Graduations(x,y,r,focal,marks);
            else if(VcsKit.Optical)Stadiameter(x,y,r,focal);
            VcsReticle.ScopeCentre(x,y,h,VcsKit.Optical);
            if(!VcsKit.Tube||VcsVehicle.Active)GlassNumbers(x,y+r*.748f,measuredRange??RangeLabel());
            else
            {
                // A stripped shader may force the full-field fallback. Keep
                // its backup range readout outside the reticle as well.
                float left=Mathf.Min(w-87,x+r+8);
                Box(left,y-31,82,28,new Color32(9,18,14,255));
                Text(left+3,y-17,76,RangeLabel(),new Color32(196,244,154,255),16,TextAnchor.MiddleCenter,true);
            }
        }
    }
}
