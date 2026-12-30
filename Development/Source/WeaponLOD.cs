using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class FieldWeapons
    {
        // Resolve once when the rig is bound. Both meshes use the same weapon,
        // moving action, magazine and sling joints, and the same atlas slot.
        // No second renderer, material instance or per-frame mesh generation.
        static readonly Dictionary<Mesh,(Mesh close,Mesh medium)> details=new();
        internal static bool Pair(Mesh current,out Mesh close,out Mesh medium)
        {
            if(current&&details.TryGetValue(current,out var pair)&&pair.close&&pair.medium)
            {
                close=pair.close;
                medium=pair.medium;
                return true;
            }
            close=medium=null;
            return false;
        }

        static bool warnedDetail;
        static void BindMedium(Mesh close,Body style,float length,Matrix4x4 basis,Matrix4x4[] bind,
            int wi,int mi,int ai,int sling)
        {
            try
            {
                var b=new MeshBuild();
                MidReceiver(b,style,length);
                int moving=b.VertexCount;
                MidAction(b,style);
                int magazine=b.VertexCount;
                MidFeed(b,style);
                var mesh=Skin(b,basis,bind,wi,mi,ai,sling,moving,magazine,close.name);
                var bounds=close.bounds;
                bounds.Encapsulate(mesh.bounds);
                close.bounds=mesh.bounds=bounds;
                details[close]=details[mesh]=(close,mesh);
            }
            catch(System.Exception ex)
            {
                // A failed optional reduction must leave the working close
                // skin and the original distant-body LOD intact.
                if(!warnedDetail)Plugin.Log.LogWarning("Kept close weapon mesh: "+ex.Message);
                warnedDetail=true;
            }
        }

        // At the swap distance a rifle covers about 56 px at 1080p. Keep
        // changes in section, through holes, receiver seams and contrasting
        // materials. Replace the sub-pixel screws, grooves and fasteners.
        static void MidReceiver(MeshBuild b,Body style,float length)
        {
            bool heavy=style==Body.Heavy,marks=heavy||style==Body.Marksman;
            bool mg=style==Body.Belt||style==Body.Light,patrol=style==Body.Patrol;
            int panel=heavy||patrol?5:mg||marks?0:style==Body.Carbine?Steel:Case;
            float w=heavy?.050f:.041f;
            Profile(b,P(0,-.027f,.001f),P(0,-.024f,.024f),w,.112f,w+.004f,.123f,.009f,Black);
            Profile(b,P(0,-.002f,.021f),P(0,-.003f,.114f),w+.003f,.055f,.041f,.043f,.009f,panel,Case);
            Profile(b,P(0,.022f,.016f),P(0,.021f,.112f),w,.021f,.039f,.014f,.005f,Black);
            b.Cylinder(P(0,-.003f,.105f),P(0,-.003f,.171f),.0175f,Steel,8);
            b.Cylinder(P(0,-.003f,.149f),P(0,-.003f,.162f),.021f,Black,8);
            b.Box(P(0,-.028f,.105f),P(.026f,.010f,.042f),Black,Quaternion.Euler(-14,0,0));
            float drop=patrol||style==Body.Carbine?.067f:.073f;
            for(int s=-1;s<=1;s+=2)
            {
                float x=.012f*s;
                b.Beam(P(x,-drop,.019f),P(x,-.018f,.114f),.011f,panel);
                b.Beam(P(x,-.026f,.027f),P(x,-.057f,.042f),.009f,Case);
            }
            if(heavy)b.Cylinder(P(0,-.032f,.037f),P(0,-.032f,.140f),.009f,Steel,6);
            float width=mg?.073f:heavy?.067f:.059f;
            Profile(b,P(0,.001f,.143f),P(0,.001f,.181f),width-.013f,.056f,width,.071f,.007f,Black,Case);
            Profile(b,P(0,.027f,.177f),P(0,.027f,.341f),width,.019f,width,.019f,.004f,Black,Case);
            Profile(b,P(0,-.024f,.177f),P(0,-.024f,.343f),width,.044f,width,.044f,.004f,Black,Case);
            Profile(b,P(0,.001f,.341f),P(0,.001f,.363f),width,.071f,.054f,.059f,.007f,panel,Case);
            b.Box(P(0,.008f,.254f),P(width-.019f,.023f,.164f),Inset);
            b.Box(P(0,.008f,.189f),P(width,.025f,.023f),panel);
            b.Box(P(0,.008f,.319f),P(width,.026f,.046f),panel);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*width*.5f;
                b.Box(P(x,.021f,.25f),P(.005f,.005f,.101f),Steel);
                b.Box(P(x,-.023f,.204f),P(.009f,.009f,.028f),Case);
                b.Box(P(x,-.028f,.285f),P(.003f,.013f,.098f),panel);
            }
            Profile(b,P(0,-.036f,.200f),P(0,-.136f,.177f),.041f,.049f,.038f,.045f,.008f,Black,Case,true);
            b.Beam(P(0,-.065f,.207f),P(0,-.073f,.237f),.006f,Case);
            b.Beam(P(0,-.073f,.237f),P(0,-.044f,.261f),.006f,Case);
            b.Beam(P(0,-.043f,.229f),P(0,-.065f,.231f),.005f,Steel);
            float mw=mg?.064f:heavy?.059f:.052f,md=mg||heavy?.102f:.085f;
            Profile(b,P(0,-.035f,.303f),P(0,-.068f,.303f),mw+.003f,md+.004f,mw,md,.006f,panel,Case,true);
            Profile(b,P(0,-.060f,.303f),P(0,-.070f,.303f),mw,md,mw+.007f,md+.008f,.006f,Black,Case,true);
            for(int s=-1;s<=1;s+=2)
            {
                b.Box(P(s*(mw*.5f+.00035f),-.045f,.311f),P(.002f,.018f,md*.53f),Black);
                b.Cylinder(P(s*.025f,-.027f,.211f),P(s*(width*.5f+.004f),-.027f,.211f),.008f,Black,7);
            }

            float end=HandguardLength(style,length);
            b.Cylinder(P(0,0,.346f),P(0,0,end+.009f),heavy?.019f:.0138f,Black,8);
            Profile(b,P(0,.021f,.350f),P(0,.020f,end),.053f,.023f,.049f,.021f,.006f,panel,Case);
            Profile(b,P(0,-.019f,.352f),P(0,-.016f,end),.053f,.024f,.049f,.023f,.005f,panel,Case);
            int slots=Mathf.Max(1,Mathf.RoundToInt((end-.371f)/.033f));
            for(int s=-1;s<=1;s+=2)
                for(int j=0;j<=slots;j++)
                {
                    float t=j/(float)slots;
                    b.Box(P(s*(.024f-.002f*t),0,.358f+t*(end-.364f)),P(.005f,.024f,.010f),panel);
                }
            b.Box(P(0,.037f,(end+.154f)*.5f),P(.033f,.016f,end-.154f),Black);
            for(float z=.169f;z<end-.005f;z+=.032f)b.Box(P(0,.045f,z),P(.035f,.002f,.010f),Steel);
            float stop=Mathf.Min(end-.014f,.459f);
            b.Box(P(0,-.030f,(.352f+stop)*.5f),P(.034f,.009f,stop-.352f),Black);
            b.Box(P(0,-.040f,.359f),P(.037f,.026f,.014f),Case);

            float cap=length-(heavy?.089f:patrol?.124f:mg?.047f:.051f);
            if(cap>end-.006f)b.Cylinder(P(0,0,end-.007f),P(0,0,cap+.002f),mg?.0154f:heavy?.018f:.011f,Black,8);
            b.Cylinder(P(0,0,end-.006f),P(0,0,end+.010f),.026f,Steel,8);
            if(heavy)
            {
                if(cap>.67f)b.Cylinder(P(0,0,.645f),P(0,0,cap),.025f,Case,8);
                b.Cylinder(P(0,0,cap),P(0,0,length-.006f),.019f,Black,8);
                for(int j=0;j<3;j++)
                    b.Box(P(0,0,cap+.005f+.029f*j),P(.078f,.057f,.011f),Black);
                for(int s=-1;s<=1;s+=2)
                    b.Box(P(0,.026f*s,cap+.035f),P(.043f,.007f,.074f),Case);
            }
            else b.Cylinder(P(0,0,cap),P(0,0,length-.005f),patrol?.0245f:mg?.0187f:.015f,Black,8);
            b.Cylinder(P(0,0,length-.013f),P(0,0,length),patrol?.025f:heavy?.022f:.019f,Steel,8);
            b.Cylinder(P(0,0,length),P(0,0,length+.0007f),heavy?.011f:mg?.0075f:.0054f,Inset,6);
            if((style==Body.Rifle||patrol)&&length>=.575f)
            {
                b.Box(P(-.029f,.011f,.471f),P(.013f,.026f,.066f),Steel);
                b.Cylinder(P(-.048f,.021f,.440f),P(-.048f,.021f,.53f),.014f,Black,7);
                b.Cylinder(P(-.048f,.021f,.522f),P(-.048f,.021f,.551f),.0176f,Case,7);
            }
            if(mg||heavy)
            {
                float pivot=end-.014f;
                b.Cylinder(P(0,0,pivot-.011f),P(0,0,pivot+.01f),.038f,Black,8);
                for(int s=-1;s<=1;s+=2)
                {
                    var q=P(s*.048f,-.038f,Mathf.Min(length-.055f,pivot+.18f));
                    b.Beam(P(s*.032f,-.018f,pivot),q,.019f,Steel);
                    b.Box(q,P(.028f,.037f,.014f),Black);
                }
                if(mg)b.Box(P(-.046f,-.01f,.295f),P(.028f,.017f,.087f),Case);
            }
            MidSight(b,marks,heavy);
        }

        static void MidSight(MeshBuild b,bool marks,bool heavy)
        {
            // The through-window and its rounded outer edges remain legible
            // against the sky even at this size. Reuse the complete contour.
            if(!marks){ReflexWindow(b);return;}
            float front=heavy?.437f:.392f;
            void Scope(float a,float c,float r,int swatch)=>
                b.Cylinder(P(0,.087f,a),P(0,.087f,c),r,swatch,8);
            Scope(.13f,front-.071f,.019f,Black);
            Scope(.114f,.172f,.027f,Steel);
            Scope(.113f,.116f,.021f,4);
            b.Frustum(P(0,.087f,front-.078f),P(0,.087f,front-.042f),.019f,.033f,Case,8);
            Scope(front-.043f,front,.033f,Case);
            Scope(front,front+.001f,.028f,4);
            for(int j=0;j<2;j++)
            {
                float z=.208f+j*.096f;
                Scope(z-.008f,z+.008f,.025f,Steel);
                b.Box(P(0,.058f,z),P(.038f,.032f,.024f),Black);
            }
            b.Cylinder(P(0,.102f,.254f),P(0,.128f,.254f),.017f,Black,7);
            b.Cylinder(P(0,.087f,.254f),P(.038f,.087f,.254f),.015f,Steel,7);
        }

        static void MidAction(MeshBuild b,Body style)
        {
            float x=style==Body.Belt||style==Body.Light?.0365f:style==Body.Heavy?.0335f:.0295f;
            b.Box(P(0,.008f,.257f),P((x-.0025f)*2,.014f,.073f),Steel);
            b.Box(P(0,.008f,.244f),P((x-.0005f)*2,.014f,.008f),Bright);
            var shaft=P(x+.017f,.006f,.224f);
            b.Beam(P(x,.009f,.241f),shaft,.011f,Steel);
            b.Frustum(shaft,shaft+Vector3.right*.017f,.008f,.011f,Black,7);
            b.Cylinder(shaft+Vector3.right*.016f,shaft+Vector3.right*.0175f,.009f,Steel,7);
        }

        static void MidFeed(MeshBuild b,Body style)
        {
            if(style==Body.Light||style==Body.Belt)
            {
                float w=style==Body.Light?.095f:.122f;
                b.Box(P(0,-.119f,.304f),P(w,.112f,.102f),3);
                b.Box(P(0,-.078f,.304f),P(w+.008f,.02f,.106f),Case);
                b.Box(P(0,-.169f,.304f),P(w+.003f,.012f,.103f),11);
                for(int j=0;j<5;j++)
                {
                    float x=-(w*.5f+.006f)+Mathf.Max(0,2-j)*.011f,y=-.025f-j*.013f;
                    b.Cylinder(P(x,y,.268f),P(x,y,.328f),.006f,8,5);
                    b.Box(P(x,y,.290f),P(.014f,.014f,.01f),Black);
                }
                return;
            }
            bool heavy=style==Body.Heavy,wide=heavy||style==Body.Marksman;
            float width=heavy?.044f:wide?.041f:.032f,depth=wide?.086f:.069f;
            int n=heavy?3:wide?4:5;
            Vector3 Neck(int i)=>P(0,-.052f-i*(heavy?.0365f:.026f),.303f+(wide?.00022f:.00082f)*i*i);
            int mid=(n+1)/2;
            Profile(b,Neck(0),Neck(mid),width,depth,width,depth,.0056f,Black,Case,true);
            Profile(b,Neck(mid),Neck(n),width,depth,width,depth,.0056f,Black,Case,true);
            b.Box(Neck(n)-P(0,.0045f,0),P(width+.005f,.009f,depth+.005f),Case);
            for(int s=-1;s<=1;s+=2)
            {
                var p=P(s*width*.5f,0,depth*.265f);
                b.Beam(Neck(0)+p,Neck(mid)+p,.003f,Steel);
                b.Beam(Neck(mid)+p,Neck(n)+p,.003f,Steel);
            }
        }
    }
}
