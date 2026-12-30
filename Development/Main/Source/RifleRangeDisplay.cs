using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // One small illuminated face fixed to the receiver. This is separate
    // from the second camera, so hip, dot and magnified views see the same unit.
    internal static class VcsRangeDisplay
    {
        const int W=240,H=80,Cell=36,Dash=10,Blank=11,UnitM=12;
        static readonly byte[] Bars={0x3f,0x06,0x5b,0x4f,0x66,0x6d,0x7d,0x07,0x7f,0x6f,0x40,0};
        static readonly Color32[] pixels=new Color32[W*H];
        static Color32[][] alphabet;
        static Mesh quad;
        static Material material;
        static Texture2D texture;
        static MeshRenderer screen;
        static int value=-3;

        static float Bar(float x,float y,float half)
        {
            x=Mathf.Abs(x);y=Mathf.Abs(y);
            // Mitred ends catch just a trace of bloom through the cover.
            return Mathf.Max(y-2.45f,x+y-half);
        }
        static float Letter(float x,float y)
        {
            float a=Mathf.Abs(Mathf.Abs(x)-10.5f);
            float run=Mathf.Max(Mathf.Min(Mathf.Abs(x),a)-2,Mathf.Abs(y+13)-10);
            float brow=Mathf.Max(Mathf.Abs(y+4)-2f,Mathf.Abs(x)-10);
            return Mathf.Min(run,brow);
        }
        static float Face(int flags,float x,float y)
        {
            float d=100;
            if((flags&1)!=0)d=Bar(x,y-24,10.8f);
            if((flags&2)!=0)d=Mathf.Min(d,Bar(y-12,x-11,11.4f));
            if((flags&4)!=0)d=Mathf.Min(d,Bar(y+12,x-11,11.4f));
            if((flags&8)!=0)d=Mathf.Min(d,Bar(x,y+24,10.8f));
            if((flags&16)!=0)d=Mathf.Min(d,Bar(y+12,x+11,11.4f));
            if((flags&32)!=0)d=Mathf.Min(d,Bar(y-12,x+11,11.4f));
            if((flags&64)!=0)d=Mathf.Min(d,Bar(x,y,10.8f));
            return d;
        }
        static void BuildCells()
        {
            if(alphabet!=null)return;
            alphabet=new Color32[UnitM+1][];
            for(int n=0;n<=UnitM;n++)
            {
                var cell=alphabet[n]=new Color32[Cell*H];
                for(int j=0;j<H;j++)
                for(int i=0;i<Cell;i++)
                {
                    float y=j+.5f-H*.5f,x=i+.5f-Cell*.5f-.048f*y;
                    float d=n==UnitM?Letter(x,y):Face(Bars[n],x,y);
                    float glow=.19f*Mathf.Clamp01(1-Mathf.Abs(d)/6);
                    float a=Mathf.Max(glow,Mathf.Clamp01(.60f-.79f*d));
                    int light=j*5/H;
                    cell[j*Cell+i]=new Color32((byte)(5+light+181*a),(byte)(13+light+235*a),(byte)(10+light+137*a),255);
                }
            }
        }
        static void Copy(int x,int code)
        {
            var glyph=alphabet[code];
            for(int j=0;j<H;j++)System.Array.Copy(glyph,j*Cell,pixels,j*W+x,Cell);
        }
        static void Present(int metres)
        {
            if(value==metres)return;
            value=metres;
            int n=metres, digits=n<0?3:n<10?1:n<100?2:n<1000?3:n<10000?4:5;
            for(int i=0;i<W-Cell;i+=Cell)Copy(i,Blank);
            Copy(W-Cell,Blank);
            int start=(W-(digits+1)*Cell-4)/2;
            for(int i=digits-1;i>=0;i--)
            {
                Copy(start+i*Cell,metres<0?Dash:n%10);
                n/=10;
            }
            Copy(start+digits*Cell+4,UnitM);
            texture.SetPixels32(pixels);texture.Apply(true,false);
        }
        internal static void Fit(Transform receiver,bool prism)
        {
            if(!receiver)return;
            if(!material)
            {
                material=VcsRifleGlass.CreateUnlit();
                if(!material)return;
                material.name="BattleSpace / range LCD";
                BuildCells();
                texture=new Texture2D(W,H,TextureFormat.RGBA32,true)
                {
                    name="BattleSpace / segmented return",wrapMode=TextureWrapMode.Clamp,
                    hideFlags=HideFlags.DontSave,filterMode=FilterMode.Trilinear
                };
                material.SetTexture(material.HasProperty("_BaseMap")?"_BaseMap":"_MainTex",texture);
                quad=new Mesh{name="BattleSpace / LCD face",hideFlags=HideFlags.DontSave};
                quad.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(-.5f,.5f,0),new Vector3(.5f,.5f,0),new Vector3(.5f,-.5f,0)};
                quad.uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right};
                quad.colors=new[]{Color.white,Color.white,Color.white,Color.white};
                quad.triangles=new[]{0,1,2,0,2,3};
                quad.RecalculateBounds();quad.UploadMeshData(true);
                value=-3;
            }
            var go=new GameObject("BattleSpace / range display"){hideFlags=HideFlags.DontSave,layer=receiver.gameObject.layer};
            var frame=go.transform;
            frame.SetParent(receiver,false);
            var size=VcsFieldWeapons.RangeSize(prism)*.97f;
            frame.localPosition=VcsFieldWeapons.RangeWindow(prism)-Vector3.forward*.00012f;
            frame.localScale=new Vector3(size.x,size.y,1);
            go.AddComponent<MeshFilter>().sharedMesh=quad;
            screen=go.AddComponent<MeshRenderer>();screen.sharedMaterial=material;
            screen.shadowCastingMode=ShadowCastingMode.Off;screen.receiveShadows=false;
            screen.lightProbeUsage=LightProbeUsage.Off;screen.reflectionProbeUsage=ReflectionProbeUsage.Off;
            screen.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            Present(-1);
        }
        internal static void Update(bool measuring)
        {
            if(!screen)return;
            if(measuring)VcsKit.ReadLens();
            Present(measuring&&VcsKit.Measured?Mathf.Clamp(Mathf.RoundToInt(VcsKit.Range),0,30000):-1);
        }
        internal static void Detach(){screen=null;}
        internal static void Clear()
        {
            Detach();
            if(material)Object.Destroy(material);
            if(texture)Object.Destroy(texture);
            if(quad)Object.Destroy(quad);
            material=null;texture=null;quad=null;value=-3;
        }
    }
}
