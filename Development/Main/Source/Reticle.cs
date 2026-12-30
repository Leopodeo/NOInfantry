using UnityEngine;

namespace NOInfantry.Squads
{
    // One small atlas for the unzoomed aim marks. Space between the posts
    // opens with movement independently of the centre, sight and lead cue.
    internal static class VcsReticle
    {
        enum Glyph { Point,Diode,Lead,Left,Right,Low }
        const int Size=64;
        static Texture2D sheet;
        internal static void Clear()
        {
            if(sheet)Object.Destroy(sheet);
            sheet=null;
        }

        static Color32 Ink(Glyph shape,float x,float y)
        {
            float r=Mathf.Sqrt(x*x+y*y),edge;
            Color32 lit;
            switch(shape)
            {
                case Glyph.Lead:
                    // Fine green annulus, very small centre. Leave the space
                    // between bright so the red aiming diode remains distinct.
                    edge=Mathf.Min(Mathf.Abs(r-3.28f)-.59f,r-.64f);
                    lit=new Color32(82,255,177,255);
                    break;
                case Glyph.Point:
                case Glyph.Diode:
                    edge=r-(shape==Glyph.Point?1.06f:1.28f);
                    lit=shape==Glyph.Point?new Color32(206,255,249,255):new Color32(255,83,42,255);
                    break;
                default:
                    // A narrow inner tip and a softly squared heel.
                    float u=shape==Glyph.Low?-y:shape==Glyph.Left?-x:x;
                    float v=Mathf.Abs(shape==Glyph.Low?x:y);
                    float dx=Mathf.Abs(u)-2.57f;
                    float dy=v-(.48f+Mathf.Clamp01((u+2.6f)/5.2f)*.39f);
                    edge=Mathf.Min(Mathf.Max(dx,dy),0)+
                        Mathf.Sqrt(Mathf.Pow(Mathf.Max(0,dx),2)+Mathf.Pow(Mathf.Max(0,dy),2))-.16f;
                    lit=new Color32(239,251,255,248);break;
            }
            float core=1-Mathf.SmoothStep(0,1,(edge+.12f)/.24f);
            Color c=Color.Lerp(new Color(.014f,.04f,.05f,.91f),lit,core);
            c.a*=1-Mathf.SmoothStep(0,1,(edge-.54f)/.64f);
            if(shape==Glyph.Diode&&r>1.3f)
            {
                // Leave a clear gutter between atlas tiles at bilinear and
                // mipmapped scales. Even one alpha step leaks at the edge.
                float halo=.45f*Mathf.Exp(-.24f*(r-1.3f)*(r-1.3f))*
                    (1-Mathf.SmoothStep(0,1,(r-4.1f)/1.15f));
                if(c.a<halo)c=new Color(1f,.144f,.046f,halo);
            }
            return c;
        }
        static void Build()
        {
            sheet=new Texture2D(3*Size,2*Size,TextureFormat.RGBA32,true){
                name="VCS / aiming marks",hideFlags=HideFlags.DontSave,
                wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            var pixels=new Color32[6*Size*Size];
            for(int i=0;i<6;i++)for(int y=0;y<Size;y++)for(int x=0;x<Size;x++)
            {
                // All six glyphs share the same 12 x 12 design grid.
                pixels[(i/3*Size+y)*3*Size+i%3*Size+x]=Ink((Glyph)i,
                    ((x+.5f)/Size-.5f)*12,((y+.5f)/Size-.5f)*12);
            }
            sheet.SetPixels32(pixels);sheet.Apply(true,true);
        }
        static void Draw(Glyph shape,float x,float y,float unit)
        {
            if(!sheet)Build();
            int i=(int)shape;
            GUI.DrawTextureWithTexCoords(new Rect(x-unit*6,y-unit*6,unit*12,unit*12),sheet,
                new Rect(i%3/3f,i/3*.5f,1f/3,.5f),true);
        }

        // Draw in physical pixels so a fractional projected lead never jumps
        // to an integer, even at the edge of a highly magnified lens.
        internal static void Lead(Vector2 p,float scale,float alpha)
        {
            GUI.color=new Color(1,1,1,alpha);
            Draw(Glyph.Lead,p.x,p.y,Mathf.Max(.94f,scale));
        }
        internal static void ScopeCentre(float x,float y,float guiHeight,bool glass)
        {
            GUI.color=Color.white;
            Draw(glass?Glyph.Point:Glyph.Diode,x,y,Mathf.Max(.82f,.83f*guiHeight/Mathf.Max(1,Screen.height)));
        }
        internal static void Point(float x,float y,float guiHeight,bool diode=false)
        {
            float unit=Mathf.Max(1f,.91f*guiHeight/Mathf.Max(1,Screen.height));
            GUI.color=Color.white;
            if(diode){Draw(Glyph.Diode,x,y,unit*(VcsHands.DotAligned?1.44f:1f));return;}
            float fade=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.2f,.8f,Vcs.Aim));
            float gap=(9+5*Mathf.Clamp01(Vcs.Travel)+9*Mathf.Clamp01(Vcs.Kick)-2.5f*fade)*unit;
            if(fade<1)
            {
                GUI.color=new Color(1,1,1,1-fade);
                Draw(Glyph.Left,x-gap,y,unit);
                Draw(Glyph.Right,x+gap,y,unit);
                Draw(Glyph.Low,x,y+gap,unit);
            }
            GUI.color=Color.white;
            Draw(Glyph.Point,x,y,unit);
        }
    }
}
