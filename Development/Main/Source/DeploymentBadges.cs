using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        // A separate transparent sprite for each role works with both uGUI
        // and the tactical map's immediate-mode renderer. The latter cannot
        // recover a native material's cutout from its raw atlas texture.
        static Color32[] BadgePixels(string code)
        {
            const int n=72;
            var alpha=new float[n*n];
            void Stroke(float x,float y,float a,float b,float r=2.3f)
            {
                float dx=a-x,dy=b-y,den=Mathf.Max(.001f,dx*dx+dy*dy);
                int y0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(y,b)-r-1));
                int y1=Mathf.Min(n,Mathf.CeilToInt(Mathf.Max(y,b)+r+1));
                int x0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(x,a)-r-1));
                int x1=Mathf.Min(n,Mathf.CeilToInt(Mathf.Max(x,a)+r+1));
                for(int j=y0;j<y1;j++)for(int i=x0;i<x1;i++)
                {
                    float u=i+.5f-x,v=j+.5f-y,t=Mathf.Clamp01((u*dx+v*dy)/den);
                    u-=dx*t;v-=dy*t;
                    int at=(n-1-j)*n+i;
                    alpha[at]=Mathf.Max(alpha[at],Mathf.Clamp01(.5f+r-Mathf.Sqrt(u*u+v*v)));
                }
            }
            void Arc(float x,float y,float r,float a,float b)
            {
                float x0=x+r*Mathf.Cos(a),y0=y+r*Mathf.Sin(a);
                for(int j=1;j<=16;j++)
                {
                    float t=Mathf.Lerp(a,b,j/16f),x1=x+r*Mathf.Cos(t),y1=y+r*Mathf.Sin(t);
                    Stroke(x0,y0,x1,y1);x0=x1;y0=y1;
                }
            }
            void Track()
            {
                Stroke(21,27,51,27);Stroke(21,45,51,45);
                Arc(21,36,9,Mathf.PI*.5f,Mathf.PI*1.5f);
                Arc(51,36,9,-Mathf.PI*.5f,Mathf.PI*.5f);
            }
            Stroke(4,14,68,14);Stroke(68,14,68,58);
            Stroke(68,58,4,58);Stroke(4,58,4,14);
            if(code=="MBT")Track();
            if(code=="IFV"||code=="APC")
            {
                Stroke(5,15,67,57);Stroke(5,57,67,15);
                if(code=="IFV")Track();
            }
            if(code=="ART")Stroke(36,36,36,36,9);
            if(code=="AA"||code=="SAM")
            {
                Arc(36,55,26,Mathf.PI,2*Mathf.PI);
                if(code=="SAM")
                {
                    Stroke(36,48,36,22);Stroke(36,22,28,30);Stroke(36,22,44,30);
                }
            }
            if(code=="RDR")
            {
                Stroke(36,47,36,47,4);
                Arc(36,47,12,-2.61f,-.53f);Arc(36,47,23,-2.61f,-.53f);
            }
            if(code=="SVC")
            {
                Stroke(15,35,57,35);Stroke(15,35,15,46);Stroke(57,35,57,46);
                Stroke(36,24,36,35);Stroke(15,46,57,46);
            }
            if(code=="LCV")Stroke(4,58,68,14);
            var pixels=new Color32[n*n];
            for(int i=0;i<alpha.Length;i++)pixels[i]=new Color32(255,255,255,(byte)(alpha[i]*255));
            return pixels;
        }
        static Sprite VehicleBadge(VehicleGroup group)
        {
            if(group.Icon)return group.Icon;
            const int n=72;
            var pixels=BadgePixels(group.Code);
            var texture=new Texture2D(n,n,TextureFormat.RGBA32,true){
                name="VCS / "+group.Code,wrapMode=TextureWrapMode.Clamp,
                filterMode=FilterMode.Trilinear,hideFlags=HideFlags.DontSave};
            texture.SetPixels32(pixels);texture.Apply(true,true);
            group.Icon=Sprite.Create(texture,new Rect(0,0,n,n),new Vector2(.5f,.5f),n,0,SpriteMeshType.FullRect);
            group.Icon.hideFlags=HideFlags.DontSave;
            return group.Icon;
        }
        static void ReleaseBadges()
        {
            foreach(var row in pool)
            {
                var icon=row.Group.Icon;
                if(!icon)continue;
                var texture=icon.texture;
                row.Group.Icon=null;
                Object.Destroy(icon);
                if(texture)Object.Destroy(texture);
            }
        }
    }
}
