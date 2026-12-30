using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One visual skin and material per gun. The optional native body replaces
    // the whole character mesh with independent uniform, kit and gun skins.
    // Swap only the last of those, never the gameplay Gun or its transforms.
    internal static partial class FieldWeapons
    {
        private enum Body { Carbine, Rifle, Patrol, Marksman, Belt, Light, Heavy }
        private static readonly Dictionary<(Mesh,Body),Mesh> skins=new Dictionary<(Mesh,Body),Mesh>();
        private static Material coating;
        private static bool warned;
        internal static bool IsFinish(Material m)=>m&&m==coating;

        // A single, shared, UV-mapped atlas. Lenses, anodised edges, polymer,
        // fabric and painted parts deliberately have different surface responses.
        private static Material Finish
        {
            get
            {
                if(coating)return coating;
                Color C(int r,int g,int b)=>new Color32((byte)r,(byte)g,(byte)b,255);
                var swatches=new[]{C(118,121,91),C(67,74,67),C(32,38,40),C(99,101,77),
                    C(37,84,94),C(159,141,104),C(135,143,144),C(99,154,158),
                    C(202,160,91),C(187,68,35),C(82,90,92),C(71,73,63),
                    C(173,164,132),C(130,113,91),C(225,219,179),C(12,17,19)};
                ModelAssets.Init();
                var finish=EquipmentFinish.Build(swatches,true);
                finish.name="NO Infantry worn receiver surfaces";
                coating=new Material(ModelAssets.Material){name="NO Infantry hand-held equipment",mainTexture=finish};
                if(coating.HasProperty("_BaseMap"))coating.SetTexture("_BaseMap",finish);
                ArtSurface.Equipment(coating);
                return coating;
            }
        }

        internal static bool Fit(SkinnedMeshRenderer skin,Transform[] bones,Role role,bool dmr=false)
        {
            if(!skin||!skin.sharedMesh||!skin.sharedMesh.name.EndsWith("_IbisWeapons",StringComparison.Ordinal))return false;
            Body style=dmr?Body.Marksman:
                role==Role.Sniper?Body.Heavy:role==Role.LightMachineGun?Body.Light:
                role==Role.MachineGun?Body.Belt:role==Role.Rifle?Body.Rifle:
                role==Role.Recon?Body.Patrol:Body.Carbine;
            if(IsFinish(skin.sharedMaterial)&&(!dmr||skin.sharedMesh.name=="Field_Marksman_IbisWeapons"))return true;
            var original=skin.sharedMesh;
            var key=(original,style);
            try
            {
                int Index(string name)=>Array.FindIndex(bones,b=>b&&b.name==name);
                int wi=Index("Weapon"),ai=Index("ReceiverMotion");
                if(wi<0)return false;
                bool addBone=ai<0;
                if(addBone)ai=bones.Length;
                if(!skins.TryGetValue(key,out var built)||!built)
                {
                    int mi=Index("Magazine"),ri=Index("BoreRear");
                    int fi=Index("MuzzleVisual"),si=Index("ButtStock");
                    if(wi<0||mi<0||ri<0||fi<0||si<0||original.bindposeCount!=bones.Length)return false;
                    // Work from the bind pose, not whichever animation happens to
                    // be on screen the first time a role is seen.
                    var binds=original.bindposes;
                    var rear=binds[ri].inverse.MultiplyPoint3x4(Vector3.zero);
                    var bore=binds[fi].inverse.MultiplyPoint3x4(Vector3.zero)-rear;
                    var up=rear-binds[si].inverse.MultiplyPoint3x4(Vector3.zero);
                    if(bore.sqrMagnitude<1e-10f||Vector3.Cross(bore.normalized,up).sqrMagnitude<1e-12f)return false;
                    var view=skin.transform;
                    float length=view.TransformVector(bore).magnitude;
                    if(length<.35f||length>1.5f)return false;
                    var transform=Matrix4x4.TRS(rear,Quaternion.LookRotation(bore,up),Vector3.one*(bore.magnitude/length));
                    var builder=new MeshBuild();
                    Model(builder,style,length);
                    WeaponDressing.Primary(builder,length,style==Body.Heavy,style==Body.Belt||style==Body.Light,style==Body.Marksman);
                    if(style==Body.Rifle||style==Body.Patrol)WeaponDressing.RailLight(builder,length);
                    int moving=builder.VertexCount;
                    Slide(builder,style);
                    if(addBone)
                    {
                        Array.Resize(ref binds,ai+1);
                        binds[ai]=binds[wi];
                    }
                    int magazine=builder.VertexCount;
                    Feed(builder,style);
                    int sling=Index("Sling");
                    built=Skin(builder,transform,binds,wi,mi,ai,sling,moving,magazine,"Field_"+style+"_IbisWeapons");
                    BindMedium(built,style,length,transform,binds,wi,mi,ai,sling);
                    skins[key]=built;
                }
                var material=Finish;
                // Reuse the gun's draw call for the animated action. Its
                // child never changes a sight, grip or native muzzle bone.
                if(addBone)
                {
                    var attached=new Transform[ai+1];
                    Array.Copy(bones,attached,bones.Length);
                    var slide=new GameObject("ReceiverMotion");
                    slide.transform.SetParent(bones[wi],false);
                    attached[ai]=slide.transform;
                    skin.bones=attached;
                }
                skin.sharedMesh=built;skin.sharedMaterial=material;
                return true;
            }
            catch(Exception e)
            {
                if(!warned)Plugin.Log.LogWarning("Kept bundled primary weapon on an unfamiliar skin: "+e.Message);
                warned=true;
                return false;
            }
        }

        // Weld matching corners once, retaining hard edges, UV seams and the
        // detachable magazine bone. GPU skinning cost scales with unique corners.
        private static Mesh Skin(MeshBuild b,Matrix4x4 basis,Matrix4x4[] bind,int wi,int mi,int ai,int sling,int moving,int magazine,string name)
        {
            var temp=b.Finish("weapon authoring");
            try
            {
                var old=temp.vertices;var normal=temp.normals;var uv=temp.uv;
                var ix=temp.triangles;
                var map=new Dictionary<(Vector3,Vector3,Vector2,int),int>();
                var positions=new List<Vector3>();var normals=new List<Vector3>();
                var uvs=new List<Vector2>();var weights=new List<BoneWeight>();
                for(int n=0;n<ix.Length;n++)
                {
                    int j=ix[n];
                    int group=j>=magazine?mi:j>=moving?ai:wi;
                    var key=(old[j],normal[j],uv[j],group);
                    if(!map.TryGetValue(key,out int k))
                    {
                        k=positions.Count;map.Add(key,k);
                        positions.Add(basis.MultiplyPoint3x4(old[j]));
                        normals.Add(basis.MultiplyVector(normal[j]).normalized);uvs.Add(uv[j]);
                        weights.Add(new BoneWeight{boneIndex0=group,weight0=1f});
                    }
                    ix[n]=k;
                }
                if(sling>=0)
                    Webbing(basis,bind[sling],wi,sling,positions,normals,uvs,weights,ref ix);
                var mesh=new Mesh{name=name,hideFlags=HideFlags.DontSave};
                mesh.SetVertices(positions);mesh.SetNormals(normals);mesh.SetUVs(0,uvs);
                mesh.SetTriangles(ix,0);mesh.bindposes=bind;mesh.boneWeights=weights.ToArray();
                mesh.RecalculateBounds();mesh.RecalculateTangents();
                return mesh;
            }
            finally{UnityEngine.Object.Destroy(temp);}
        }

        // A cloth keeper runs between the existing vest ring and the butt.
        // Each end follows the rig that owns it. Same weapon skin, no line
        // renderer, cloth solver, extra bone or per-frame CPU vertex updates.
        private static void Webbing(Matrix4x4 basis,Matrix4x4 anchor,int weapon,int sling,
            List<Vector3> pos,List<Vector3> normal,List<Vector2> uv,List<BoneWeight> weight,ref int[] triangles)
        {
            var end=basis.MultiplyPoint3x4(P(-.032f,-.010f,.102f));
            var vest=anchor.inverse.MultiplyPoint3x4(Vector3.zero);
            float unit=basis.MultiplyVector(Vector3.up).magnitude;
            if((end-vest).magnitude>unit*1.35f)return;
            var up=basis.MultiplyVector(Vector3.up).normalized;
            var ahead=basis.MultiplyVector(Vector3.forward).normalized;
            var tilt=(end-vest).normalized;
            var outer=Vector3.Cross(tilt,up);
            outer=outer.sqrMagnitude>.0001f?outer.normalized:ahead;
            // Keep the strap clear of the receiver's left face. The narrow
            // outside stripes use the second webbing swatch in the same atlas.
            var origin=vest+ahead*(unit*.006f);
            int k=triangles.Length;
            Array.Resize(ref triangles,k+36);
            void Point(Vector3 at,int joint,float height,float along,int swatch)
            {
                pos.Add(at+up*(unit*height));
                normal.Add(outer);
                uv.Add(new Vector2((swatch+.5f+height*23)/16,.08f+along*.84f));
                weight.Add(new BoneWeight{boneIndex0=joint,weight0=1f});
            }
            for(int j=0;j<3;j++)
            {
                float h=j==0?-.012f:j==1?-.009f:.009f;
                float high=j==0?-.009f:j==1?.009f:.012f;
                int swatch=j==1?11:3;
                int at=pos.Count;
                Point(origin,sling,h,0,swatch);Point(end,weapon,h,1,swatch);
                Point(end,weapon,high,1,swatch);Point(origin,sling,high,0,swatch);
                foreach(int v in new[]{0,1,2,0,2,3,2,1,0,3,2,0})triangles[k++]=at+v;
            }
        }

        private static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
        private static void Model(MeshBuild b,Body style,float length)
        {
            bool marks=style==Body.Marksman||style==Body.Heavy;
            bool mg=style==Body.Belt||style==Body.Light;
            bool shortStock=style==Body.Carbine;
            bool heavy=style==Body.Heavy;
            int panel=style==Body.Patrol||heavy?5:mg||marks?0:shortStock?10:1;
            void B(float x,float y,float z,float w,float h,float l,int c)=>b.Box(P(x,y,z),P(w,h,l),c);
            void Tube(float y,float z0,float z1,float radius,int c,int sides=10)=>
                b.Cylinder(P(0,y,z0),P(0,y,z1),radius,c,sides);
            Furniture(b,style,panel);
            ActionHousing(b,style,panel);
            float end=Handguard(b,style,length,panel);
            BarrelFurniture(b,style,length,end);
            // Integrated sight or a long scope, with inset front and eye glass.
            if(marks)
            {
                float front=heavy?.437f:.392f;
                Tube(.087f,.13f,front-.071f,.019f,2,12);
                Tube(.087f,.114f,.172f,.027f,10,12);
                Tube(.087f,.113f,.116f,.021f,4,12);
                b.Frustum(P(0,.087f,front-.078f),P(0,.087f,front-.042f),.019f,.033f,1,12);
                Tube(.087f,front-.043f,front,.033f,1,12);
                Tube(.087f,front,front+.0005f,.028f,4,12);
                Tube(.087f,front+.0005f,front+.001f,.024f,7,12);
                foreach(float z in new[]{.208f,.304f})
                {
                    Tube(.087f,z-.008f,z+.008f,.025f,10,12);
                    B(0,.058f,z,.038f,.032f,.024f,2);
                }
                b.Cylinder(P(0,.102f,.254f),P(0,.126f,.254f),.015f,10,10);
                b.Cylinder(P(0,.087f,.254f),P(.038f,.087f,.254f),.015f,10,10);
            }
            else ReflexWindow(b);
            if(mg||heavy)
            {
                float pivot=end-.014f;
                Tube(0,pivot-.011f,pivot+.01f,.038f,2,10);
                for(int i=-1;i<=1;i+=2)
                {
                    float x=i*.032f;
                    var a=P(x,-.018f,pivot);var c=P(i*.048f,-.038f,Mathf.Min(length-.055f,pivot+.18f));
                    b.Cylinder(a,c,.0095f,10,7);
                    b.Cylinder(Vector3.Lerp(a,c,.63f),c,.012f,2,7);
                    B(c.x,c.y,c.z,.028f,.037f,.014f,2);
                }
                if(mg)
                {
                    // The cover stays on the gun when the box is withdrawn.
                    B(-.046f,-.01f,.295f,.028f,.017f,.087f,1);
                }
            }
        }

        private static void Slide(MeshBuild b,Body style)
        {
            float x=style==Body.Belt||style==Body.Light?.0365f:style==Body.Heavy?.0335f:.0295f;
            b.Box(P(0,.008f,.257f),P((x-.0025f)*2,.014f,.073f),10);
            for(int side=-1;side<=1;side+=2)
            {
                b.Box(P(side*(x-.002f),.008f,.244f),P(.003f,.014f,.008f),6);
                for(int j=0;j<5;j++)
                    b.Box(P(side*(x-.002f),.008f,.254f+j*.005f),P(.002f,.012f,.002f),2,Quaternion.Euler(12,0,0));
            }
            var shaft=P(x+.017f,.006f,.224f);
            b.Frustum(P(x,.009f,.241f),shaft,.0067f,.0047f,10,10);
            var grip=shaft+Vector3.right*.015f;
            b.Frustum(shaft,grip,.008f,.011f,2,16);
            for(int i=0;i<5;i++)
            {
                var gripRing=shaft+Vector3.right*(.002f+i*.0029f);
                b.Cylinder(gripRing,gripRing+Vector3.right*.0009f,.0089f+.00055f*i,1,16);
            }
            b.Frustum(grip,grip+Vector3.right*.002f,.011f,.009f,10,16);
            b.Cylinder(grip+Vector3.right*.002f,grip+Vector3.right*.0025f,.0045f,15,6);
        }

        private static void Feed(MeshBuild b,Body style)
        {
            if(style==Body.Light||style==Body.Belt)
            {
                float beltWidth=style==Body.Light?.095f:.122f;
                // Keep the exposed belt attached to the feed box during reload.
                for(int i=0;i<5;i++)
                {
                    float x=-(beltWidth*.5f+.006f)+Mathf.Max(0,2-i)*.011f,y=-.025f-i*.013f;
                    b.Cylinder(P(x,y,.268f),P(x,y,.314f),.006f,8,10);
                    b.Cylinder(P(x,y,.267f),P(x,y,.2685f),.0064f,8,10);
                    b.Cylinder(P(x,y,.2669f),P(x,y,.2672f),.0025f,6,8);
                    b.Frustum(P(x,y,.314f),P(x,y,.319f),.006f,.0048f,8,10);
                    b.Frustum(P(x,y,.319f),P(x,y,.333f),.0045f,.00064f,12,10);
                    b.Cylinder(P(x,y,.286f),P(x,y,.295f),.007f,2,10);
                    b.Cylinder(P(x,y,.305f),P(x,y,.309f),.007f,2,10);
                    b.Box(P(x,y-.0065f,.2905f),P(.008f,.005f,.008f),2);
                }
                b.BevelBox(P(0,-.119f,.304f),P(beltWidth,.112f,.102f),3,.009f);
                b.BevelBox(P(0,-.078f,.304f),P(beltWidth+.008f,.02f,.106f),1,.003f);
                b.Box(P(0,-.169f,.304f),P(beltWidth+.003f,.012f,.103f),11);
                for(int side=-1;side<=1;side+=2)
                {
                    b.Box(P(side*beltWidth*.50f,-.126f,.304f),P(.004f,.056f,.044f),11);
                    b.Box(P(side*beltWidth*.51f,-.118f,.304f),P(.006f,.016f,.021f),10);
                }
                return;
            }
            BoxFeed(b,style);
        }
    }
}
