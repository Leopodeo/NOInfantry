using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        // A single GPU-deformed belt advances one pitch with the bolt. The
        // endpoints are inside the can and feed cover. After travel the links
        // line up with the next cartridge, so the mesh can loop without a jump.
        internal static void MovingBelt(Mesh mesh)
        {
            var next=new MeshBuild();
            StationFeed(next,1);
            var positions=mesh.vertices;
            if(positions.Length!=next.vertices.Count)return;
            var weights=new BoneWeight[positions.Length];
            for(int j=0;j<positions.Length;j++)
            {
                positions[j]=next.vertices[j]-positions[j];
                weights[j].weight0=1;
            }
            mesh.bindposes=new[]{Matrix4x4.identity};
            mesh.boneWeights=weights;
            mesh.AddBlendShapeFrame("Belt advance",100,positions,null,null);
        }
    }

    internal static partial class VcsVisualMotion
    {
        internal static float BeltAdvance(Member m)
        {
            if(subject!=m)return 0;
            float age=Time.time-lastShot;
            if(age<0||age>=.099f)return 0;
            return Mathf.SmoothStep(0,1,Mathf.InverseLerp(.006f,.090f,age));
        }
    }
}
