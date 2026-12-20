using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class DroneModel
    {
        private const int Top=0, Side=1, Belly=2, Panel=3, Black=4, Alloy=5, Amber=6, Glass=7,
            Highlight=8, Pale=9, Charcoal=10, CoolGray=11, Lens=12, Gas=13, Flare=14, Red=15;
        private static Material finish,boosterMaterial;

        internal static Transform Part(string name, Transform parent, Vector3 position, string key, Action<MeshBuild> make)
        {
            var mesh=ModelAssets.Get("UAV "+key,make);
            var view=ModelAssets.MeshObject(name,parent,position,mesh);
            view.sharedMaterial=Finish();
            return view.transform;
        }

        private static Material Finish()
        {
            if(finish!=null)return finish;
            Color32[] swatches={
                new Color32(96,112,109,255), new Color32(116,132,130,255), new Color32(68,82,84,255),
                new Color32(82,99,94,255), new Color32(25,33,37,255), new Color32(158,174,176,255),
                new Color32(231,136,51,255), new Color32(40,106,111,255), new Color32(126,216,193,255),
                new Color32(126,148,138,255), new Color32(47,60,65,255), new Color32(88,108,119,255),
                new Color32(32,73,87,255), new Color32(246,151,59,255), new Color32(251,224,151,255),
                new Color32(189,41,36,255)
            };
            var palette=Array.ConvertAll(swatches,c=>(Color)c);
            var texture=EquipmentFinish.Build(palette,true);
            texture.name="Recon composite and brushed metal";
            finish=new Material(ModelAssets.Material){name="Recon drone paint",mainTexture=texture};
            if(finish.HasProperty("_BaseMap"))finish.SetTexture("_BaseMap",texture);
            return finish;
        }

        internal static Material BoosterMaterial()
        {
            if(boosterMaterial!=null)return boosterMaterial;
            var shader=Shader.Find("Universal Render Pipeline/Unlit");
            if(shader==null)return Finish();
            boosterMaterial=new Material(shader){name="Luminous drone booster"};
            boosterMaterial.SetTexture("_BaseMap",Finish().mainTexture);
            boosterMaterial.SetColor("_BaseColor",new Color(2.35f,2.12f,1.78f));
            return boosterMaterial;
        }

        private static Vector3 HullPoint(Vector4 section,float angle)
        {
            float x=Mathf.Cos(angle)*section.y, y=Mathf.Sin(angle);
            return new Vector3(x,section.w+y*section.z*(y>=0?1f:.83f),section.x);
        }

        internal static void Hull(MeshBuild mesh)
        {
            var rings=new[]{
                new Vector4(-.72f,.044f,.045f,.002f),new Vector4(-.63f,.070f,.058f,.008f),
                new Vector4(-.57f,.091f,.069f,.012f),new Vector4(-.39f,.125f,.085f,.012f),
                new Vector4(-.22f,.163f,.110f,.005f),new Vector4(.12f,.164f,.116f,.003f),
                new Vector4(.36f,.147f,.104f,0),new Vector4(.53f,.115f,.085f,-.005f),
                new Vector4(.63f,.089f,.064f,-.008f),new Vector4(.70f,.052f,.046f,-.009f),
                new Vector4(.735f,0,0,-.009f)
            };
            const int resolution=24;
            for(int z=0;z<rings.Length-1;z++)
            for(int i=0;i<resolution;i++)
            {
                float a=i*2f*Mathf.PI/resolution,b=(i+1)*2f*Mathf.PI/resolution;
                float mid=Mathf.Sin((a+b)*.5f);
                int paint=z==0?Charcoal:z==8?(mid<-.25f?Side:Pale):mid>.37f?Top:mid<-.36f?Belly:Side;
                mesh.Quad(HullPoint(rings[z],a),HullPoint(rings[z],b),
                    HullPoint(rings[z+1],b),HullPoint(rings[z+1],a),paint);
            }
            mesh.Cylinder(new Vector3(0,.002f,-.675f),new Vector3(0,.002f,-.745f),.046f,Black,16);
            mesh.Cylinder(new Vector3(0,.002f,-.736f),new Vector3(0,.002f,-.754f),.048f,Alloy,16);
            AirframeDetail.DroneHull(mesh);
            // Dorsal service cover, cooling slots and a low antenna blade.
            mesh.Ellipsoid(new Vector3(0,.103f,-.038f),new Vector3(.110f,.025f,.218f),Panel,20,6);
            mesh.Box(new Vector3(0,.123f,-.012f),new Vector3(.064f,.008f,.129f),Pale);
            mesh.Box(new Vector3(0,.141f,-.19f),new Vector3(.018f,.061f,.053f),Black,Quaternion.Euler(26f,0,0));
            for(int i=0;i<5;i++)
            {
                float z=-.30f+i*.027f;
                foreach(float side in new[]{-1f,1f})
                    mesh.Box(new Vector3(side*.092f,.091f,z),new Vector3(.050f,.007f,.009f),Charcoal,Quaternion.Euler(0,10f*side,-25f*side));
            }
            foreach(float side in new[]{-1f,1f})
            {
                mesh.Cylinder(new Vector3(side*.128f,.013f,.126f),new Vector3(side*.133f,.013f,.272f),.027f,Panel,12);
                mesh.Cylinder(new Vector3(side*.130f,.013f,.24f),new Vector3(side*.134f,.013f,.273f),.028f,Alloy,12);
            }
            mesh.Ellipsoid(new Vector3(0,-.085f,.43f),new Vector3(.091f,.054f,.109f),Belly,20,7);
        }

        internal static void Optics(MeshBuild mesh)
        {
            mesh.Ellipsoid(Vector3.zero,new Vector3(.075f,.072f,.081f),Charcoal,24,10);
            var sight=new Vector3(0,-.34f,.94f).normalized;
            LensFace(mesh,new Vector3(-.022f,-.004f,.008f),sight,.033f,Glass);
            LensFace(mesh,new Vector3(.037f,.011f,0),sight,.019f,Lens);
            mesh.Box(new Vector3(.042f,-.044f,.054f),new Vector3(.024f,.010f,.018f),Alloy);
        }

        private static void LensFace(MeshBuild mesh,Vector3 center,Vector3 sight,float radius,int glass)
        {
            mesh.Cylinder(center+sight*.028f,center+sight*.077f,radius,Black,18);
            mesh.Cylinder(center+sight*.076f,center+sight*.080f,radius*.90f,Alloy,18);
            mesh.Cylinder(center+sight*.079f,center+sight*.082f,radius*.73f,glass,18);
            mesh.Cylinder(center+sight*.083f+Vector3.up*radius*.20f,
                center+sight*.084f+Vector3.up*radius*.20f,radius*.21f,Highlight,10);
        }

        // Airfoil cross-sections along X: span, leading edge, trailing edge and thickness.
        private static readonly Vector2[] airfoil={
            new Vector2(0,0),new Vector2(.08f,.35f),new Vector2(.29f,.57f),
            new Vector2(.56f,.44f),new Vector2(.86f,.15f),new Vector2(1,0),
            new Vector2(.60f,-.31f),new Vector2(.25f,-.36f),new Vector2(.07f,-.20f)
        };
        private static Vector3 SectionPoint(Vector4 station,int i,int side)
        {
            var sample=airfoil[i];
            return new Vector3(side*station.x,station.x*.052f+sample.y*station.w,Mathf.Lerp(station.y,station.z,sample.x));
        }

        private static void Airfoil(MeshBuild mesh,Vector4[] stations,int side,bool markings)
        {
            for(int span=0;span<stations.Length-1;span++)
            for(int i=0;i<airfoil.Length;i++)
            {
                int j=(i+1)%airfoil.Length;
                var a=SectionPoint(stations[span],i,side);
                var b=SectionPoint(stations[span+1],i,side);
                var c=SectionPoint(stations[span+1],j,side);
                var d=SectionPoint(stations[span],j,side);
                int paint=markings&&span==stations.Length-3?Amber:i>=5?Belly:i==4?Panel:Top;
                if(side>0)mesh.Quad(a,b,c,d,paint);else mesh.Quad(a,d,c,b,paint);
            }
            var last=stations[stations.Length-1];
            var first=SectionPoint(last,0,side);
            for(int i=1;i<airfoil.Length-1;i++)
            {
                var a=SectionPoint(last,i,side);
                var b=SectionPoint(last,i+1,side);
                if(side>0)mesh.Tri(first,b,a,Charcoal);else mesh.Tri(first,a,b,Charcoal);
            }
        }

        internal static void Wing(MeshBuild mesh,int side)
        {
            var stations=new[]{
                new Vector4(0,.148f,-.30f,.079f),new Vector4(.22f,.107f,-.272f,.066f),
                new Vector4(.53f,.037f,-.228f,.047f),new Vector4(.61f,.019f,-.214f,.039f),
                new Vector4(.69f,.001f,-.20f,.032f),new Vector4(.715f,-.028f,-.176f,.025f)
            };
            Airfoil(mesh,stations,side,true);
            var hinge=new Vector3(side*.048f,.029f,.045f);
            mesh.Cylinder(hinge,hinge+Vector3.up*.015f,.042f,Charcoal,14);
            mesh.Cylinder(hinge+Vector3.up*.014f,hinge+Vector3.up*.021f,.029f,Alloy,12);
            mesh.Cylinder(hinge+Vector3.up*.020f,hinge+Vector3.up*.023f,.015f,Black,6);
            mesh.Box(new Vector3(.191f*side,.043f,-.020f),new Vector3(.008f,.005f,.129f),Pale);
            mesh.Box(new Vector3(.210f*side,.044f,.017f),new Vector3(.014f,.004f,.055f),Charcoal);
            var tip=new Vector3(side*.695f,.040f,-.103f);
            mesh.Ellipsoid(tip,new Vector3(.021f,.022f,.062f),Black,12,6);
            mesh.Ellipsoid(tip+Vector3.up*.013f,new Vector3(.012f,.013f,.028f),side<0?Red:Highlight,12,6);
            mesh.Beam(new Vector3(side*.25f,.042f,-.238f),new Vector3(side*.59f,.038f,-.194f),.005f,Charcoal);
        }

        internal static void Tail(MeshBuild mesh,int side)
        {
            Airfoil(mesh,new[]{
                new Vector4(0,.10f,-.127f,.033f),new Vector4(.15f,.029f,-.119f,.022f),
                new Vector4(.228f,-.005f,-.100f,.014f)
            },side,false);
            mesh.Beam(new Vector3(side*.203f,.016f,-.036f),new Vector3(side*.226f,.016f,-.090f),.012f,Pale);
        }

        internal static void Blade(MeshBuild mesh,int side)
        {
            var stations=new[]{ new Vector4(0,.021f,-.025f,.024f),new Vector4(.082f,.017f,-.036f,.020f),
                new Vector4(.171f,.006f,-.030f,.016f),new Vector4(.205f,-.004f,-.025f,.013f),
                new Vector4(.235f,-.022f,-.029f,.006f) };
            Airfoil(mesh,stations,side,true);
        }

        internal static void Rack(MeshBuild mesh)
        {
            mesh.Box(new Vector3(0,-.04f,-.04f),new Vector3(.43f,.115f,.78f),Charcoal);
            mesh.Box(new Vector3(0,.02f,-.03f),new Vector3(.22f,.036f,.62f),Panel);
            mesh.Box(new Vector3(0,-.318f,-.025f),new Vector3(.26f,.103f,.73f),CoolGray);
            for(int i=0;i<3;i++)
            {
                var at=DronePresentation.TubeOffset(i);
                Tube(mesh,at,-.57f,.615f,.155f,.121f,i==1?Side:CoolGray,Black);
                Tube(mesh,at,-.605f,-.535f,.166f,.116f,Charcoal,Black);
                Tube(mesh,at,.56f,.65f,.165f,.122f,Alloy,Charcoal);
                Tube(mesh,at,.489f,.510f,.158f,.121f,Amber,Black);
                Tube(mesh,at,-.216f,-.177f,.164f,.121f,Panel,Black);
                Tube(mesh,at,.263f,.307f,.164f,.121f,Panel,Black);
                // Rear closure, recessed ahead of the aft collar.
                mesh.Cylinder(at+Vector3.back*.558f,at+Vector3.back*.547f,.119f,Black,20);
            }
        }

        private static void Tube(MeshBuild mesh,Vector3 center,float back,float front,float outer,float inner,int outside,int inside)
        {
            const int segments=24;
            for(int i=0;i<segments;i++)
            {
                float a=i*2f*Mathf.PI/segments,b=(i+1)*2f*Mathf.PI/segments;
                var u=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                var v=new Vector3(Mathf.Cos(b),Mathf.Sin(b),0);
                var t=center+Vector3.forward*front;
                var r=center+Vector3.forward*back;
                mesh.Quad(r+u*outer,r+v*outer,t+v*outer,t+u*outer,outside);
                mesh.Quad(r+v*inner,r+u*inner,t+u*inner,t+v*inner,inside);
                mesh.Quad(t+u*inner,t+u*outer,t+v*outer,t+v*inner,outside);
                mesh.Quad(r+u*outer,r+u*inner,r+v*inner,r+v*outer,outside);
            }
        }

        internal static void TubeInsert(MeshBuild mesh)
        {
            mesh.Frustum(Vector3.forward*.49f,Vector3.forward*.59f,.113f,.072f,Panel,20);
            mesh.Ellipsoid(Vector3.forward*.563f,new Vector3(.074f,.074f,.039f),Pale,20,8);
            mesh.Cylinder(Vector3.forward*.596f,Vector3.forward*.608f,.033f,Charcoal,16);
        }

        internal static void BayCradle(MeshBuild mesh)
        {
            mesh.Box(new Vector3(0,.105f,0),new Vector3(.24f,.075f,1.08f),Charcoal);
            mesh.Frustum(Vector3.back*.55f,Vector3.back*.38f,.078f,.126f,Side,16);
            mesh.Cylinder(Vector3.back*.39f,Vector3.forward*.35f,.124f,Side,20);
            mesh.Frustum(Vector3.forward*.34f,Vector3.forward*.58f,.123f,.043f,Panel,16);
            foreach(float z in new[]{-.30f,.29f})
                Tube(mesh,Vector3.zero,z,z+.042f,.128f,.12f,Alloy,Black);
        }

        internal static void Pallet(MeshBuild mesh)
        {
            mesh.Box(new Vector3(0,.10f,0),new Vector3(2.10f,.20f,2.38f),Charcoal);
            foreach(float x in new[]{-.88f,0,.88f})
            {
                mesh.Box(new Vector3(x,.035f,0),new Vector3(.17f,.12f,2.44f),CoolGray);
                mesh.Box(new Vector3(x,.155f,0),new Vector3(.125f,.06f,2.42f),Alloy);
            }
            foreach(float z in new[]{-1.02f,1.02f})
            {
                mesh.Box(new Vector3(0,.24f,z),new Vector3(2.12f,.14f,.14f),Panel);
                mesh.Box(new Vector3(0,1.57f,z),new Vector3(2.09f,.12f,.14f),CoolGray);
            }
            foreach(float side in new[]{-1f,1f})
            {
                float x=side*.997f;
                mesh.Box(new Vector3(x,1.54f,0),new Vector3(.13f,.11f,2.17f),Panel);
                mesh.Box(new Vector3(x,.88f,0),new Vector3(.08f,.65f,1.63f),Side);
                mesh.Box(new Vector3(x+side*.045f,.90f,0),new Vector3(.02f,.20f,.70f),Pale);
                mesh.Box(new Vector3(x+side*.058f,.90f,0),new Vector3(.018f,.053f,.55f),Charcoal);
                for(int i=0;i<4;i++)
                    mesh.Box(new Vector3(x+side*.054f,.90f,-.20f+.133f*i),new Vector3(.019f,.11f,.045f),Amber);
                foreach(float z in new[]{-1.02f,1.02f})
                {
                    mesh.Box(new Vector3(x,.89f,z),new Vector3(.14f,1.47f,.16f),Amber);
                    mesh.Box(new Vector3(x,1.66f,z),new Vector3(.16f,.08f,.18f),Alloy);
                    mesh.Beam(new Vector3(x,.31f,z),new Vector3(x,1.52f,-z),.078f,CoolGray);
                }
            }
            for(int i=0;i<DronePallet.Capacity;i++)
            {
                var center=DronePallet.Cell(i);
                mesh.Box(center+Vector3.down*.178f,new Vector3(.46f,.07f,2.01f),CoolGray);
                mesh.Box(center+Vector3.right*.229f,new Vector3(.037f,.36f,2.01f),Panel);
                mesh.Box(center+Vector3.forward*.945f,new Vector3(.421f,.34f,.05f),Charcoal);
                foreach(float side in new[]{-1f,1f})
                {
                    var edge=center+Vector3.right*(side*.215f)+Vector3.back*1.03f;
                    mesh.Box(edge,new Vector3(.037f,.37f,.17f),Alloy);
                    mesh.Box(edge+Vector3.down*.183f,new Vector3(.089f,.040f,.15f),Amber);
                }
                mesh.Box(center+Vector3.up*.180f+Vector3.back*1.04f,new Vector3(.46f,.06f,.14f),Panel);
            }
        }

        internal static void PackedPalletDrone(MeshBuild mesh)
        {
            Hull(mesh);
            foreach(float side in new[]{-1f,1f})
            {
                var front=new Vector3(side*.132f,.027f,.19f);
                var back=new Vector3(side*.169f,.073f,-.56f);
                mesh.Beam(front,back,.062f,Side);
                mesh.Box(back,new Vector3(.065f,.057f,.18f),CoolGray);
            }
        }

        internal static void LaunchCore(MeshBuild mesh)
        {
            mesh.Frustum(Vector3.zero,Vector3.back*.41f,.065f,.084f,Flare,20);
            mesh.Frustum(Vector3.back*.41f,Vector3.back*1.16f,.085f,.013f,Gas,20);
            mesh.Ellipsoid(Vector3.back*.19f,new Vector3(.072f,.072f,.23f),Flare,20,9);
            mesh.Frustum(Vector3.back*.34f,Vector3.back*.89f,.056f,.012f,Flare,16);
        }
    }
}
