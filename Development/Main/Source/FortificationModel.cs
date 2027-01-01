using UnityEngine;

namespace NOInfantry.Squads
{
    // The gabion asset only has invisible weapon pivots under the embrasure.
    // These are renderer-only fittings behind each native muzzle. The pillbox
    // has complete guns on its left and right trunnions already.
    internal static class VcsPortModel
    {
        internal static MeshRenderer Fit(VcsFortification.Port port)
        {
            int rank=port.Rank;
            return ModelAssets.MeshObject("Port weapon",port.Muzzle,Vector3.zero,
                ModelAssets.Get("BattleSpace port "+rank,b=>
                {
                    void Plate(float x,float y,float z,float w,float h,float d,int c,float bevel=.005f)=>
                        b.BevelBox(new Vector3(x,y,z),new Vector3(w,h,d),c,bevel);
                    void Ring(float a,float e,float r,int c)=>b.Cylinder(new Vector3(0,0,a),new Vector3(0,0,e),r,c,20);
                    void Pin(float x,float y,float z,float radius,int c)=>
                        b.Cylinder(new Vector3(x,y,z),new Vector3(x,y,z-.006f),radius,c,10);
                    Plate(0,-.099f,-.243f,.18f,.035f,.184f,1);
                    Plate(0,-.164f,-.243f,.08f,.116f,.083f,2);
                    foreach(float side in new[]{-1f,1f})
                    {
                        Plate(side*.078f,-.035f,-.224f,.016f,.119f,.144f,1);
                        Plate(side*.081f,-.064f,-.359f,.038f,.032f,.13f,2);
                        b.Cylinder(new Vector3(side*.081f,-.115f,-.407f),new Vector3(side*.081f,.005f,-.407f),.018f,2);
                        Pin(side*.078f,-.026f,-.295f,.007f,10);
                    }
                    if(rank==2)
                    {
                        Ring(-.409f,-.012f,.056f,0);
                        Ring(-.41f,-.397f,.058f,2);Ring(-.416f,-.409f,.043f,15);
                        Ring(-.09f,-.075f,.058f,8);
                        foreach(float end in new[]{-.365f,-.236f,-.054f,-.026f})Ring(end-.009f,end,.06f,2);
                        Plate(.061f,.012f,-.257f,.031f,.044f,.15f,1);
                    }
                    else
                    {
                        bool gl=rank==1;
                        Plate(0,-.012f,-.271f,gl?.127f:.095f,.097f,.213f,2,.009f);
                        Plate(0,.043f,-.262f,gl?.122f:.091f,.016f,.205f,1);
                        Plate(0,.054f,-.261f,.023f,.009f,.148f,2);
                        for(int i=0;i<8;i++)Plate(0,.061f,-.313f+.015f*i,.026f,.006f,.009f,2,.001f);
                        Plate(-.117f,-.02f,-.208f,.092f,.129f,.091f,0);
                        Plate(-.117f,.045f,-.208f,.098f,.012f,.098f,1);
                        Plate(-.117f,-.006f,-.258f,.047f,.018f,.004f,5,.001f);
                        for(int i=0;i<4;i++)Pin(-.042f+i*.028f,-.028f,-.378f,.005f,10);
                        Ring(-.185f,-.008f,gl?.03f:.014f,2);
                        for(int i=1;i<=5;i++)Ring(-.026f*i-.009f,-.026f*i,gl?.033f:.021f,1);
                        Ring(-.041f,-.005f,gl?.034f:.024f,2);
                    }
                }));
        }
    }
}
