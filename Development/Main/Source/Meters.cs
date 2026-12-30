using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        // One tint for stock and one for the loaded fraction. Draw at
        // most two quads, independent of ammunition capacity.
        static readonly Texture2D[] meters=new Texture2D[31];
        static void DropMeters()
        {
            for(int i=2;i<meters.Length;i++)
            {
                if(meters[i])Object.Destroy(meters[i]);
                meters[i]=null;
            }
        }
        static Texture2D Meter(int count)
        {
            if(count<=1)return Texture2D.whiteTexture;
            if(meters[count])return meters[count];
            const int w=896;
            var data=new Color32[w];
            float gap=count==16?1.55f:1f;
            for(int x=0;x<w;x++)
            {
                float n=(x+.5f)*count/w;
                float d=n<.5f||n>=count-.5f?10f:Mathf.Abs(n-Mathf.Round(n))*224/count;
                data[x]=new Color32(255,255,255,(byte)(255*Mathf.Clamp01((d-gap*.5f)*2+.5f)));
            }
            var tex=new Texture2D(w,1,TextureFormat.RGBA32,true){
                name="VCS / charge segments",wrapMode=TextureWrapMode.Clamp,
                filterMode=FilterMode.Trilinear,hideFlags=HideFlags.DontSave};
            tex.SetPixels32(data);tex.Apply(true,true);meters[count]=tex;
            return tex;
        }
        internal static void Segments(Rect rect,float fraction,int capacity,Color rest,Color filled)
        {
            float portion=Mathf.Clamp01(fraction);
            var tex=Meter(Mathf.Clamp(capacity,1,30));
            if(portion<1f){GUI.color=rest;GUI.DrawTexture(rect,tex);}
            if(portion<=0f)return;
            GUI.color=filled;
            rect.width*=portion;
            GUI.DrawTextureWithTexCoords(rect,tex,new Rect(0,0,portion,1));
        }
    }
}
