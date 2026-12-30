using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;
namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        internal static Mesh Grenade(bool smoke)
        {
            var b=new MeshBuild();
            void Band(float y,float height,float r,int mat)=>
                b.Cylinder(P(0,y,0),P(0,y+height,0),r,mat,24);
            if(smoke)
            {
                Band(-.068f,.134f,.032f,6);
                Band(-.069f,.005f,.034f,2);Band(.063f,.005f,.034f,2);
                Band(.026f,.024f,.0325f,14);
                Band(-.042f,.048f,.0325f,1);
                for(int j=0;j<4;j++)
                    b.Box(P(0,-.004f-.008f*j,-.0328f),P(.025f-.002f*j,.0025f,.001f),14);
                Band(.068f,.007f,.019f,1);
            }
            else
            {
                b.Ellipsoid(Vector3.zero,P(.037f,.047f,.037f),3,24,16);
                for(int j=-2;j<=2;j++)
                {
                    float y=j*.014f;
                    float r=.0365f*Mathf.Sqrt(1-y*y/.00221f);
                    Band(y-.005f,.01f,r,0);
                }
                Band(.025f,.004f,.0325f,8);
                Band(.04f,.008f,.018f,1);
            }
            float top=smoke?.074f:.048f;
            Band(top,.014f,.012f,2);
            b.BevelBox(P(.012f,top+.015f,0),P(.053f,.009f,.018f),10,.002f);
            b.BevelBox(P(.038f,top-.023f,0),P(.006f,.078f,.018f),2,.002f);
            b.Cylinder(P(-.009f,top+.01f,-.015f),P(-.009f,top+.01f,.018f),.0045f,6,12);
            Vector3 Loop(int i)=>P(-.025f+.016f*Mathf.Cos(i*Mathf.PI/10),top+.01f+.016f*Mathf.Sin(i*Mathf.PI/10),-.016f);
            for(int i=0;i<20;i++)b.Cylinder(Loop(i),Loop(i+1),.0014f,6,6);
            return CloseMesh(b,smoke?"Screening canister":"Fragmentation");
        }
    }

    internal static partial class VcsHands
    {
        static void ThrowPose(Member m)
        {
            float t=VcsGrenades.Thrown;
            float pull=VcsGrenades.Charging?Mathf.SmoothStep(0,1,VcsGrenades.Power*2.7f):0;
            float sweep=1-Mathf.SmoothStep(0,1,t*1.6f);
            float recover=Mathf.Sin(t*Mathf.PI);
            float swing=Mathf.Sin(Vcs.Stride)*Vcs.Travel;
            bool available=VcsGrenades.Count(m,slot)>0;
            root.transform.localRotation=Quaternion.Euler(-7+pull*14-sweep*28,-11-pull*16+12*sweep,8+14*pull-29*sweep);
            root.transform.localPosition=new Vector3(.138f+pull*.09f-.048f*sweep,
                -.093f+.065f*pull+.09f*sweep-.17f*recover-.23f*VcsKit.DrawTime+.006f*swing-(available?0f:.24f),
                .151f-.044f*pull+.19f*sweep);
            parts[0].localPosition=P(.002f,-.076f,.19f);
            parts[0].gameObject.SetActive(available&&t>.49f);
            parts[3].localPosition=P(-.06f,-.23f+.12f*pull-.13f*recover,-.05f);
        }
    }
}
