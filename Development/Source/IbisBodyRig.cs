using System;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class IbisBodyRig
    {
        private static readonly string[] RigNames =
        {
            "Pelvis","Spine","Arm_L","Forearm_L","Arm_R","Forearm_R",
            "Thigh_L","Shin_L","Foot_L","Thigh_R","Shin_R","Foot_R"
        };
        private static Mesh riggedBody,legacyBody;

        internal static bool TryAttach(GameObject visual,Mesh weapons,Mesh equipment,Mesh trim,Role role,bool dmr)
        {
            if(weapons==null||!IbisHeadAssets.TryGetSeatedBody(out var source,out var material))return false;
            var authored=visual.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if(authored==null||authored.sharedMesh==null)return false;
            var allBones=authored.bones;
            var bones=RigNames.Select(name=>FindBone(allBones,name)).ToArray();
            if(bones.Any(bone=>bone==null))return false;

            bool dressed=trim!=null&&trim.bindposeCount==allBones.Length&&FindBone(allBones,"RigTrim_Forearm_L")!=null;
            var fitted=dressed?riggedBody:legacyBody;
            if(fitted==null)
            {
                try
                {
                    fitted=Fit(source,visual.transform,authored,bones,dressed);
                    if(dressed)riggedBody=fitted;else legacyBody=fitted;
                }
                catch(Exception error)
                {
                    Plugin.Log.LogWarning("Ibis body rig unavailable: "+error.Message);
                    return false;
                }
            }

            // Commit the body and gear swap together. The original skin stays intact
            // when either native geometry or the authored weapon variant is missing.
            // Keep the alternate helmet's authored fit. The Ibis mask has a
            // deeper jaw and a taller shell, including its own ear protection.
            bool nativeHead=Plugin.IbisHeadModels?.Value==true;
            if(!IbisHeadAssets.TryAttach(visual,weapons,-.007f,nativeHead?.90f:.94f))return false;
            var body=new GameObject("Ibis animated native body");
            body.layer=authored.gameObject.layer;
            body.transform.SetParent(visual.transform,false);
            var view=body.AddComponent<SkinnedMeshRenderer>();
            view.bones=bones;
            // The authored armature uses centimetres. Unity evaluates localBounds
            // in the root bone's frame. A 2.4m volume on that joint incorrectly
            // kept a 240m renderer and its entire LOD group on screen.
            view.rootBone=visual.transform;
            view.sharedMesh=fitted;
            view.sharedMaterial=material;
            view.localBounds=new Bounds(new Vector3(0,.82f,0),new Vector3(2.4f,2.4f,2.4f));
            // The native uniform is fitted at run time. Accessories follow individual joints
            // and remain visible when the primary weapon is holstered or hidden.
            if(trim!=null && trim.bindposeCount==allBones.Length)
            {
                var detail=new GameObject("Ibis fitted equipment");
                detail.layer=authored.gameObject.layer;
                detail.transform.SetParent(authored.transform,false);
                var skin=detail.AddComponent<SkinnedMeshRenderer>();
                skin.bones=allBones;
                skin.rootBone=authored.rootBone;
                skin.sharedMesh=trim;
                skin.sharedMaterial=authored.sharedMaterial;
                skin.localBounds=authored.localBounds;
            }
            if(dressed)GloveFit.Attach(visual,bones,allBones);
            var kitBone=FindBone(allBones,"Kit");
            if(equipment!=null&&kitBone!=null)
            {
                var kit=new GameObject("Ibis role equipment");
                kit.layer=authored.gameObject.layer;
                kit.transform.SetParent(kitBone,false);
                kit.AddComponent<MeshFilter>().sharedMesh=equipment;
                kit.AddComponent<MeshRenderer>().sharedMaterial=authored.sharedMaterial;
            }
            // The kit UVs belong to the clothing atlas. Only after clothing
            // and trim have borrowed that atlas may the gun change material.
            FieldWeapons.Fit(authored,allBones,role,dmr);
            return true;
        }

        private static Transform FindBone(Transform[] bones,string name) =>
            bones.FirstOrDefault(bone=>bone!=null&&bone.name==name);

        private readonly struct Limb
        {
            private readonly Vector3 start,axis,target,targetAxis;
            private readonly float stretch;
            private readonly Quaternion rotation;

            internal Limb(Vector3 from,Vector3 to,Vector3 fitFrom,Vector3 fitTo)
            {
                start=from;target=fitFrom;
                Vector3 span=to-from, fitSpan=fitTo-fitFrom;
                float length=span.magnitude;
                axis=span/length;
                targetAxis=fitSpan.normalized;
                stretch=fitSpan.magnitude/length;
                rotation=Quaternion.FromToRotation(axis,targetAxis);
            }

            internal Vector3 Position(Vector3 point)
            {
                var offset=point-start;
                float axial=Vector3.Dot(offset,axis);
                return target+rotation*offset+targetAxis*(axial*(stretch-1f));
            }
            internal Quaternion Rotation=>rotation;
            internal Vector3 Project(Vector3 point)=>start+axis*Vector3.Dot(point-start,axis);

        }

        private static Mesh Fit(Mesh source,Transform visual,SkinnedMeshRenderer authored,Transform[] bones,bool dressed)
        {
            var rest=authored.sharedMesh.bindposes;
            var allBones=authored.bones;
            var meshToVisual=visual.worldToLocalMatrix*authored.transform.localToWorldMatrix;
            Matrix4x4 Bind(Transform bone)
            {
                int index=Array.IndexOf(allBones,bone);
                if(index<0||index>=rest.Length)throw new InvalidOperationException("Incomplete authored bind pose.");
                return meshToVisual*rest[index].inverse;
            }

            var matrices=bones.Select(Bind).ToArray();
            Vector3 Joint(int index)=>matrices[index].MultiplyPoint3x4(Vector3.zero);
            Vector3 Palm(string side)=>Bind(FindBone(allBones,"Palm_"+side)).MultiplyPoint3x4(Vector3.zero);

            var limbs=new Limb[RigNames.Length];
            Vector3 hip=new Vector3(0,.608f,-.175f);
            Vector3 waist=new Vector3(0,.780f,-.155f);
            Vector3 neck=new Vector3(0,1.235f,-.124f);
            limbs[0]=new Limb(hip,waist,Joint(0),Joint(1));
            limbs[1]=new Limb(waist,neck,Joint(1),Bind(FindBone(allBones,"Head")).MultiplyPoint3x4(Vector3.zero));

            for(int side=0;side<2;side++)
            {
                float sign=side==0?-1f:1f;
                int arm=2+side*2, leg=6+side*3;
                var shoulder=new Vector3(sign*.192f,1.107f,-.145f);
                var elbow=new Vector3(sign*.220f,.891f,-.109f);
                var palm=new Vector3(sign*.143f,side==0?.686f:.738f,side==0?.231f:.204f);
                limbs[arm]=new Limb(shoulder,elbow,Joint(arm),Joint(arm+1));
                limbs[arm+1]=new Limb(elbow,palm,Joint(arm+1),Palm(side==0?"L":"R"));

                var upperLeg=new Vector3(sign*.117f,.597f,-.179f);
                var knee=new Vector3(sign*.161f,.583f,.218f);
                var ankle=new Vector3(sign*.164f,.200f,.110f);
                var toe=new Vector3(sign*.164f,.147f,.292f);
                limbs[leg]=new Limb(upperLeg,knee,Joint(leg),Joint(leg+1));
                limbs[leg+1]=new Limb(knee,ankle,Joint(leg+1),Joint(leg+2));
                limbs[leg+2]=new Limb(ankle,toe,Joint(leg+2),Joint(leg+2)+new Vector3(0,-.045f,.17f));
            }

            var original=source.vertices;
            var points=(Vector3[])original.Clone();
            var normals=source.normals;
            var tangents=source.tangents;
            var triangles=source.triangles;
            var orientations=new Quaternion[points.Length];
            var weights=IbisSurfaceWeights.Build(original,triangles,IbisHeadAssets.SeatedBodySurfaceVertices);
            for(int vertex=0;vertex<points.Length;vertex++)
            {
                var point=points[vertex];
                var w=weights[vertex];
                var primary=limbs[w.boneIndex0];
                var reference=primary.Rotation;
                Vector3 from=Vector3.zero,to=Vector3.zero;
                Vector4 orientation=Vector4.zero;

                void Accumulate(int index,float weight)
                {
                    if(weight<=0f)return;
                    var limb=limbs[index];
                    var onAxis=limb.Project(point);
                    from+=onAxis*weight;
                    to+=limb.Position(onAxis)*weight;
                    var rotation=limb.Rotation;
                    if(Quaternion.Dot(reference,rotation)<0f) weight=-weight;
                    orientation+=new Vector4(rotation.x,rotation.y,rotation.z,rotation.w)*weight;
                }

                Accumulate(w.boneIndex0,w.weight0);
                Accumulate(w.boneIndex1,w.weight1);
                Accumulate(w.boneIndex2,w.weight2);
                Accumulate(w.boneIndex3,w.weight3);
                var blended=orientation.normalized;
                var fit=new Quaternion(blended.x,blended.y,blended.z,blended.w);
                orientations[vertex]=fit;
                // Bend a blended centerline first, then rotate the fabric around it.
                // Linear interpolation of already-rotated vertices pinches wide joints.
                points[vertex]=to+fit*(point-from);
            }

            IbisBodySurface.FitFabric(original,points,orientations,triangles,normals,tangents);
            var mesh=UnityEngine.Object.Instantiate(source);
            mesh.name="Ibis native body skinned to infantry rig";
            if(dressed)UniformCut.Tailor(mesh,points,normals,tangents,weights,triangles);
            else
            {
                mesh.vertices=points;mesh.normals=normals;mesh.tangents=tangents;mesh.boneWeights=weights;
            }
            mesh.bindposes=matrices.Select(matrix=>matrix.inverse).ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }

    }
}
