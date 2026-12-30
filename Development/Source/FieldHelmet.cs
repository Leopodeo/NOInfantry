using System;
using UnityEngine;
using static NOInfantry.Squads.FieldSculpt;
using static NOInfantry.Squads.FieldHeadFinish;

namespace NOInfantry.Squads
{
    internal static partial class FieldHelmet
    {
        static Mesh shared;
        static bool failed;
        internal static bool Colour(Renderer renderer,InfantryFactionLook look,bool special)
        {
            if(!shared||!(renderer is MeshRenderer)||!renderer.TryGetComponent<MeshFilter>(out var filter)||
                filter.sharedMesh!=shared&&filter.sharedMesh!=reduced)return false;
            var materials=For(look,special);
            if(materials==null)return false;
            renderer.sharedMaterials=materials;
            return true;
        }

        // Preserve the animated joint, its parent scale, the native-head option,
        // renderer identity, visibility controls and ragdoll behaviour.
        internal static bool Fit(GameObject visual)
        {
            if(failed||Plugin.IbisHeadModels?.Value==true)return false;
            var head=Array.Find(visual.GetComponentsInChildren<MeshFilter>(true),f=>f&&f.name=="Ibis soldier head");
            if(!head||!head.TryGetComponent<MeshRenderer>(out var renderer))return false;
            if(shared&&(head.sharedMesh==shared||reduced&&head.sharedMesh==reduced))return true;
            try
            {
                var materials=For(InfantryFactionLook.Unknown,false);
                if(materials==null)return false;
                if(!shared)
                {
                    var g=new FieldSculpt(4,6,true);
                    Mask(g);NightVision(g,false);ShellCover(g);Headset(g);
                    shared=FitProfile(g,"");
                    shared.UploadMeshData(false);
                    reduced=Silhouette();
                }
                head.sharedMesh=shared;renderer.sharedMaterials=materials;
                return true;
            }
            catch(Exception e)
            {
                failed=true;
                Plugin.Log.LogWarning("Retaining native head. Helmet unavailable: "+e.Message);
                return false;
            }
        }

        static Mesh FitProfile(FieldSculpt g,string suffix)
        {
            // Keep the entire visor, shell and suspension in the same frame.
            // Compress only the forward projection beyond the shroud.
            for(int i=0;i<g.Vertices.Count;i++)
            {
                var p=g.Vertices[i];
                p.x*=1.012f;p.y*=1.018f;
                if(p.z>125)p.z=125+(p.z-125)*.76f;
                g.Vertices[i]=p;
            }
            return g.Finish("NOInfantry / fitted helmet / lowered NVG"+suffix,.001f);
        }

        static float Bell(float t,float span)=>Mathf.Exp(-t*t/(span*span));
        // The knit runs continuously from inside the shoulder lining to the
        // covered brow. The chin turns forward below the lips, well in front
        // of a narrower throat. Both LODs sample this same surface.
        static Vector3 Face(float a,float y)
        {
            float c=Mathf.Cos(a),side=Mathf.Sin(a),front=Mathf.Max(0,c);
            float cheek=Bell(Mathf.Abs(a)-.64f,.39f)*Bell(y-122,24);
            float jaw=Mathf.SmoothStep(0,1,Mathf.InverseLerp(51,106,y));
            float under=Mathf.SmoothStep(0,1,Mathf.InverseLerp(36+23*(1-front),69+24*(1-front),y));
            float rx=57+18*jaw+5*Bell(y+20,39)+3*Bell(y-117,23);
            float chin=43*under+6*Bell(y-69,12)+3*Bell(y-93,9);
            float nose=Bell(a,.237f)*(21*Bell(y-122,16)+7*Bell(y-144,21));
            float fold=(1-front*.79f)*(1.8f*Bell(y-73+12*c,6)-1.4f*Bell(y-83+13*c,6)
                +1.4f*Mathf.Sin(.183f*y+3*side-4*c)*Bell(y-62,46));
            float z=-11+c*((c>0?69:66+21*jaw)+fold)+front*chin+nose+cheek*4;
            return P(side*(rx+2*cheek+fold),y,z);
        }

        static void Hood(FieldSculpt g,bool small)
        {
            g.Solid(P(0,179,-10),P(90,91,101),Knit,small?10:12,small?5:6,.95f);
            g.Grid(small?16:32,small?12:20,Knit,(u,v)=>{
                // Concentrate rows along the undercut of the jaw and nose.
                float y=v<.2f?-62+480*v:34+(v-.2f)*156.25f;
                float t=2*u-1;
                return Face(t*Mathf.PI*(.73f+.27f*Mathf.Abs(t)),y);
            },true);
            if(small)return;
            // Throat protector tucked inside the existing rigid vest collar.
            g.Grid(20,4,Web,(u,v)=>{
                float a=(u-.5f)*Tau,c=Mathf.Cos(a),s=Mathf.Sin(a);
                float y=-48+v*80+4*s-4*c;
                float r=71-7*v+2*Mathf.Sin(12*v+3*s);
                return P(s*r,y,-9+c*(r+7));
            },true);
            for(int s=-1;s<=1;s+=2)
            {
                var seam=new Vector3[12];
                for(int j=0;j<seam.Length;j++)
                {
                    float t=j/(seam.Length-1f),a=s*(.25f+.53f*t+.062f*Mathf.Sin(t*Mathf.PI));
                    seam[j]=Face(a,141-99*t)+P(.65f*Mathf.Sin(a),0,.65f*Mathf.Cos(a));
                }
                g.Cord(Loop,.84f,4,seam);
            }
        }

        static void Mask(FieldSculpt g)=>Hood(g,false);
    }
}
