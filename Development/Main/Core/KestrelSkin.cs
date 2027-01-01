using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    // This palette is local to the fixed-wing model. The recon aircraft,
    // quadcopter and infantry keep their own surface response.
    internal sealed partial class FpvWingArt
    {
        static Material skin;
        static Transform Part(string name,Transform parent,Vector3 position,string key,Action<MeshBuild> build)
        {
            var renderer=ModelAssets.MeshObject(name,parent,position,ModelAssets.Get("UAV "+key,build));
            if(!skin)skin=Composite();
            renderer.sharedMaterial=skin;
            return renderer.transform;
        }

        static Material Composite()
        {
            // EquipmentFinish.UV addresses sixteen horizontal swatches. Stop
            // the mip chain at one texel per swatch to keep distant panels
            // from picking up the colour of the neighbouring graphite parts.
            const int size=128, count=16;
            var tint=new Color32[count];
            for(int i=0;i<count;i++)tint[i]=new Color32(182,183,179,255);
            tint[Upper]=new Color32(189,191,188,255);
            tint[Belly]=new Color32(177,180,178,255);
            tint[Face]=new Color32(166,169,167,255);
            tint[Edge]=new Color32(196,197,192,255);
            tint[Joint]=new Color32(117,121,119,255);
            tint[Metal]=new Color32(102,106,108,255);
            tint[Seal]=new Color32(73,76,75,255);
            tint[Dark]=new Color32(48,50,51,255);
            tint[Black]=new Color32(20,21,23,255);
            tint[Glass]=new Color32(34,42,49,255);
            tint[Glint]=new Color32(125,132,134,255);
            var pixels=new Color32[count*size*size];
            // A shallow, uneven resin grain with occasional fine rub marks.
            // Compute once per texel and offset the field across materials.
            // The profile is intentionally quiet even in the closest preview.
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                float fleck=EquipmentFinish.Noise(x,y,31);
                float resin=Mathf.PerlinNoise(x*.065f+12.3f,y*.085f+.7f)-.5f;
                float stain=Mathf.PerlinNoise(x*.026f+3.1f,y*.044f+11.1f)-.5f;
                float rub=EquipmentFinish.Noise((x+y/7)>>3,y,13);
                int shade=Mathf.RoundToInt(fleck*10+resin*13+stain*17+
                    (rub>.485f&&fleck>-.3f?6:0)-(fleck<-.485f&&stain<-.08f?9:0));
                for(int i=0;i<count;i++)
                {
                    var c=tint[i];
                    int delta=i==Glass||i==Black?0:i==Dark||i==Seal?shade/3:shade;
                    int u=(x+i*39)&(size-1),v=(y+i*61)&(size-1);
                    pixels[(v*count+i)*size+u]=new Color32((byte)(c.r+delta),
                        (byte)(c.g+delta),(byte)(c.b+delta),255);
                }
            }
            var atlas=new Texture2D(count*size,size,TextureFormat.RGBA32,8,false){
                name="Kestrel / gray composite",wrapMode=TextureWrapMode.Clamp,
                filterMode=FilterMode.Trilinear,anisoLevel=4};
            atlas.SetPixels32(pixels);atlas.Apply(true,true);
            // Reuse the stock normal and roughness atlases already bound to
            // the source material. Their optical cells remain on the lenses.
            var mat=new Material(ModelAssets.Material){name="Kestrel / matte shell",mainTexture=atlas};
            if(mat.HasProperty("_BaseMap"))mat.SetTexture("_BaseMap",atlas);
            ArtSurface.Smoothness(mat,mat.HasProperty("_MetallicGlossMap")?.27f:.065f);
            if(mat.HasProperty("_GlossMapScale"))mat.SetFloat("_GlossMapScale",.27f);
            if(mat.HasProperty("_BumpScale"))mat.SetFloat("_BumpScale",.18f);
            return mat;
        }
    }
}
