using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    internal static class ModelAssets
    {
        private static Sprite strike;
        internal static Sprite StrikeIcon
        {
            get{if(strike!=null)return strike;var texture=new Texture2D(32,32,TextureFormat.RGBA32,false);var pixels=new Color[1024];for(int y=0;y<32;y++)for(int x=0;x<32;x++)pixels[y*32+x]=Mathf.Abs(x-y)<2||Mathf.Abs(x+y-31)<2?Color.white:Color.clear;texture.SetPixels(pixels);texture.Apply();strike=Sprite.Create(texture,new Rect(0,0,32,32),Vector2.one*.5f,32);return strike;}
        }
        internal static Material Material;private static Material clothMaterial;private static Color[] equipmentPalette;
        internal static Material FabricMaterial {get{Init();if(!clothMaterial){var tex=EquipmentFinish.Build(equipmentPalette,false,true);clothMaterial=new Material(Material){name="NOInfantry canopy woven cloth",mainTexture=tex};if(clothMaterial.HasProperty("_BaseMap"))clothMaterial.SetTexture("_BaseMap",tex);ArtSurface.Equipment(clothMaterial,true);}return clothMaterial;}}
        internal static Sprite Icon, CargoIcon;
        internal static Sprite[] CargoIcons=new Sprite[Catalog.Specs.Length];
        internal static Sprite CargoFor(int index){Init();return index>=0&&index<CargoIcons.Length?CargoIcons[index]:CargoIcon;}
        internal static Sprite[] SquadIcons=new Sprite[Catalog.Specs.Length];
        internal static Sprite IconFor(int index)
        {Init();return index>=0&&index<SquadIcons.Length&&SquadIcons[index]!=null?SquadIcons[index]:Icon;}
        private static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        internal static void Init()
        {
            if (Material != null) return;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Unlit/Texture");
            if (shader == null) throw new Exception("No infantry model shader found.");
            Color[] palette = { new Color(.28f,.34f,.25f), new Color(.18f,.23f,.18f), new Color(.08f,.10f,.11f), new Color(.63f,.46f,.34f), new Color(.1f,.22f,.27f), new Color(.38f,.43f,.32f), new Color(.65f,.7f,.61f), new Color(.25f,.38f,.49f), new Color(.8f,.65f,.3f), new Color(.92f,.8f,.38f), new Color(.52f,.55f,.45f), new Color(.26f,.19f,.15f), new Color(.46f,.33f,.23f), new Color(.76f,.62f,.49f), Color.white, Color.black };
            equipmentPalette=palette;var texture=EquipmentFinish.Build(palette);
            Material = new Material(shader) { name = "NO Infantry shared atlas", enableInstancing = true, mainTexture = texture, color = Color.white };
            if (Material.HasProperty("_BaseMap")) Material.SetTexture("_BaseMap", texture);
            if (Material.HasProperty("_BaseColor")) Material.SetColor("_BaseColor", Color.white);
            ArtSurface.Equipment(Material);
            var iconTexture = new Texture2D(64,64,TextureFormat.RGBA32,false); var pixels = new Color[4096];
            for (int y=0;y<64;y++) for(int x=0;x<64;x++)
            {
                bool helmet=(x-32)*(x-32)+(y-48)*(y-48)<70;
                bool shoulders=y>=21 && y<=40 && Mathf.Abs(x-32)<(41-y)*.6f+7;
                bool legs=y>=9 && y<22 && ((x>=22&&x<=29)||(x>=35&&x<=42));
                pixels[y*64+x]=helmet||shoulders||legs?Color.white:Color.clear;
            }
            iconTexture.SetPixels(pixels); iconTexture.Apply(); Icon=Sprite.Create(iconTexture,new Rect(0,0,64,64),new Vector2(.5f,.5f),64);
            for(int team=0;team<SquadIcons.Length;team++){SquadIcons[team]=CreateSquadIcon(team);CargoIcons[team]=CreateCargoIcon(team);}

            // The native HUD scales cargo weapon sprites into a compact rectangle.
            // Keep the three figures small, centred and generously padded so no
            // heads/shoulders or decorative strokes overlap the cell caption.
            var cargoTexture=new Texture2D(192,128,TextureFormat.RGBA32,false){name="Infantry cargo HUD icon",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            var cargoPixels=new Color[192*128];
            for(int y=0;y<128;y++)for(int x=0;x<192;x++)
            {
                int samples=0;
                for(int sy=0;sy<4;sy++)for(int sx=0;sx<4;sx++)
                {
                    float u=(x+(sx+.5f)/4-96f)/96f,v=(y+(sy+.5f)/4)/64f-1;
                    bool ink=CargoPerson(u,v,0,.14f,.62f)||
                        CargoPerson(u,v,-.43f,-.05f,.50f)||CargoPerson(u,v,.43f,-.05f,.50f);
                    if(ink)samples++;
                }
                cargoPixels[y*192+x]=new Color(1,1,1,samples/16f);
            }
            cargoTexture.SetPixels(cargoPixels);cargoTexture.Apply();CargoIcon=Sprite.Create(cargoTexture,new Rect(0,0,192,128),new Vector2(.5f,.5f),128);
        }
        // Distinct white monochrome HUD glyphs use the game's team color tint.
        // Textures are constructed ONCE at catalogue initialization, not per UI frame.
        private static Sprite CreateSquadIcon(int kind)
        {
            const int size=64;const int sample=3;
            int mark=RoleMark(kind);
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,false);
            texture.name="NO Infantry squad icon "+kind;
            texture.filterMode=FilterMode.Bilinear;texture.wrapMode=TextureWrapMode.Clamp;
            var pixels=new Color[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                int hits=0;
                for(int sy=0;sy<sample;sy++)for(int sx=0;sx<sample;sx++)
                {
                    float px=(x+(sx+.5f)/sample-32f),py=(y+(sy+.5f)/sample-32f);
                    if(IconMark(mark,px,py))hits++;
                }
                pixels[y*size+x]=new Color(1,1,1,hits/(float)(sample*sample));
            }
            texture.SetPixels(pixels);texture.Apply();
            return Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),64f);
        }
        private static bool Line(float x,float y,float ax,float ay,float bx,float by,float width)
        {
            float dx=bx-ax,dy=by-ay;
            float t=Mathf.Clamp01(((x-ax)*dx+(y-ay)*dy)/Mathf.Max(.001f,dx*dx+dy*dy));
            float px=ax+t*dx,py=ay+t*dy;
            return (px-x)*(px-x)+(py-y)*(py-y)<=width*width;
        }
        private static bool Disk(float x,float y,float cx,float cy,float radius)
        {float dx=x-cx,dy=y-cy;return dx*dx+dy*dy<=radius*radius;}
        private static bool Ring(float x,float y,float cx,float cy,float outer,float inner)
        {return Disk(x,y,cx,cy,outer)&&!Disk(x,y,cx,cy,inner);}
        // Choose a mark from the actual profile, never a new catalogue index.
        // A single bead at six o'clock distinguishes an operator from a team.
        private static int RoleMark(int kind)
        {
            switch(Catalog.Specs[kind].Key)
            {
                case Crockett.Key:return 101;
                case "GREEN_LIGHT":return 102;
                case FpvSquad.Key:return 103;
                case FpvSquad.WingKey:return 104;
            }
            var members=Catalog.Specs[kind].Members;
            return members.Length==1?~(int)members[0]:kind;
        }
        private static bool IconMark(int kind,float x,float y)
        {
            if(kind<0)
            {
                if(y<=-21&&Mathf.Abs(x)<6.5f)return Disk(x,y,0,-26,3.8f);
                if(Ring(x,y,0,0,28,25.8f))return true;
                switch((Role)~kind)
                {
                    case Role.Rifle:
                        return Line(x,y,-14,-13,15,12,3)||Line(x,y,-2,-1,-1,-9,2)||Line(x,y,-18,-9,-10,-17,2);
                    case Role.GuidedAntiTank:
                        return Line(x,y,-18,-8,8,7,3.8f)||Line(x,y,-12,-15,-6,-5,2)||Ring(x,y,13,9,7,4.5f);
                    case Role.LightMachineGun:
                        return Line(x,y,-17,-10,16,10,3.2f)||Line(x,y,-9,-5,-9,-13,2.4f)||
                            Disk(x,y,0,-6,5)||Line(x,y,8,5,17,-6,2.2f);
                    case Role.MachineGun:
                        return Line(x,y,-16,3,18,3,3)||Line(x,y,-7,3,-7,-6,3.5f)||Line(x,y,7,3,14,-10,2.1f);
                    case Role.Grenadier:
                        return Line(x,y,-17,-10,-9,6,2.2f)||Line(x,y,-9,6,0,11,2.2f)||
                            Line(x,y,0,11,8,8,2.2f)||Disk(x,y,14,0,4.8f);
                    case Role.Demolition:
                        return Line(x,y,-15,-10,15,-10,2.6f)||Line(x,y,-15,6,15,6,2.6f)||
                            Line(x,y,-15,6,-15,-10,2.6f)||Line(x,y,15,6,15,-10,2.6f)||
                            Line(x,y,2,6,6,16,2.4f)||Disk(x,y,9,15,3.2f);
                    case Role.Sniper:kind=9;break;
                    case Role.Mortar:kind=5;break;
                    case Role.Manpads:kind=3;break;
                    case Role.Recon:kind=4;break;
                    default:kind=1;break;
                }
            }
            // Same 56px circular frame to keep all map icons legible at 16px.
            if(Ring(x,y,0,0,28,25.8f))return true;
            switch(kind)
            {
                case 101:
                    return Line(x,y,-14,-9,5,7,3)||Disk(x,y,11,12,6)||Line(x,y,-14,-16,0,1,2)||Line(x,y,0,1,12,-16,2);
                case 102:
                    return (y>7&&Ring(x,y,0,4,17,13))||Line(x,y,-16,7,16,7,1.8f)||
                           Line(x,y,14,7,3,-8,1.6f)||Line(x,y,-14,7,-3,-8,1.6f)||(Mathf.Abs(x)<6&&y< -7&&y> -18);
                case 103:
                    return Ring(Mathf.Abs(x),Mathf.Abs(y),11,11,7,4)||Line(x,y,-9,-9,9,9,2)||Line(x,y,-9,9,9,-9,2);
                case 104: // Fixed-wing drone, viewed from above.
                    return Line(x,y,0,18,0,-16,3.2f)||Line(Mathf.Abs(x),y,0,9,19,1,2.7f)||
                        Line(Mathf.Abs(x),y,0,-8,12,-14,2.1f);
                case 0: // rifle: two crossed carbines + three infantry heads
                    return Line(x,y,-15,-16,15,13,2.1f)||Line(x,y,15,-16,-15,13,2.1f)||
                           Disk(x,y,-10,18,2.9f)||Disk(x,y,0,18,2.9f)||Disk(x,y,10,18,2.9f);
                case 1: // anti tank: long heavy launcher with rear sight
                    return Line(x,y,-19,-10,18,12,4f)||Line(x,y,-12,-16,-3,-3,2f)||
                           Line(x,y,-17,-15,-10,-19,2f)||Ring(x,y,17,12,5,3);
                case 2: // machine gun: heavy barrel on tripod
                    return Line(x,y,-17,8,18,8,3.6f)||Line(x,y,2,6,-13,-17,2f)||
                           Line(x,y,2,6,17,-17,2f)||Disk(x,y,-17,8,4);
                case 3: // MANPADS: missile and upward trajectory
                    return Line(x,y,-18,-8,13,6,4f)||Line(x,y,-10,-13,-7,-6,2.3f)||
                           Line(x,y,13,6,20,10,2.7f)||Line(x,y,13,6,20,2,2.7f);
                case 9: // Heavy sniper team
                    return Ring(x,y,0,0,16.5f,13.2f)||Disk(x,y,0,0,2.8f)||
                        (Mathf.Abs(x)<1.9f&&Mathf.Abs(y)>7&&Mathf.Abs(y)<20)||
                        (Mathf.Abs(y)<1.9f&&Mathf.Abs(x)>7&&Mathf.Abs(x)<20);
                case 25: // Field spotter, observation scope and survey tripod.
                    return Line(x,y,-13,2,12,11,4.35f)||Line(x,y,-20,0,-14,2,2.6f)||
                        Line(x,y,10,4,15,17,2.4f)||Line(x,y,-1,4,-13,-15,2.25f)||
                        Line(x,y,-1,4,11,-15,2.25f)||Line(x,y,-1,0,-1,-10,1.9f);
                case 4: // recon: binocular optics
                    return Disk(x,y,-10,-1,7)&&!Disk(x,y,-10,-1,4)||
                           Disk(x,y,10,-1,7)&&!Disk(x,y,10,-1,4)||
                           Line(x,y,-5,0,5,0,3)||Line(x,y,0,10,0,17,2);
                case 12: // ground mortar
                case 5: // mortar: angled tube and shell arc
                    return Line(x,y,-12,-13,5,11,4.1f)||Line(x,y,-17,-15,9,-15,2.6f)||
                           Line(x,y,-3,-12,15,-12,2.5f)||Disk(x,y,14,17,4.5f)||
                           Line(x,y,5,11,14,17,1.9f);
                case 6: // standard: three-figure infantry silhouette
                    return Disk(x,y,0,13,5)||Disk(x,y,-14,7,4)||Disk(x,y,14,7,4)||
                           (Mathf.Abs(x)<8&&y>=-13&&y<=5)||
                           (Mathf.Abs(x+14)<6&&y>=-12&&y<=-2)||
                           (Mathf.Abs(x-14)<6&&y>=-12&&y<=-2);
                case 14: // dedicated SAR uses the rescue cross
                case 8: // special forces CSAR: radio signal around rescue cross
                    return (Mathf.Abs(x)<3.5f&&Mathf.Abs(y)<15f)||
                           (Mathf.Abs(y)<3.5f&&Mathf.Abs(x)<15f)||
                           (Ring(x,y,0,0,21,19)&&y>4f)||
                           Disk(x,y,-19,-17,2.4f)||Disk(x,y,19,-17,2.4f);
                default: // assault: two chevrons and a central vertical spear
                    return Line(x,y,-17,-4,0,12,3.4f)||Line(x,y,0,12,17,-4,3.4f)||
                           Line(x,y,-17,-17,0,-2,3.4f)||Line(x,y,0,-2,17,-17,3.4f)||
                           Line(x,y,0,-21,0,20,2f);
            }
        }
        private static Sprite CreateCargoIcon(int role)
        {
            int mark=RoleMark(role);
            const int width=192,height=96;var tex=new Texture2D(width,height,TextureFormat.RGBA32,false){name="Infantry HUD "+role,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color[width*height];
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {
                int ink=0;for(int sy=0;sy<3;sy++)for(int sx=0;sx<3;sx++)
                {
                    float u=(x+(sx+.5f)/3f-width*.5f)/56f,v=(y+(sy+.5f)/3f-height*.5f)/56f;
                    bool body=mark<0?CargoPerson(u,v,-.22f,0,1.10f):
                        CargoPerson(u,v,-.22f,.07f,.88f)||CargoPerson(u,v,-.67f,-.06f,.65f)||CargoPerson(u,v,.23f,-.06f,.65f);
                    bool badge=IconMark(mark,(u-.79f)*80f,(v+.04f)*80f);
                    if(body||badge)ink++;
                }
                pixels[y*width+x]=new Color(1,1,1,ink/9f);
            }
            tex.SetPixels(pixels);tex.Apply();return Sprite.Create(tex,new Rect(0,0,width,height),new Vector2(.5f,.5f),96);
        }
        private static bool CargoPerson(float x,float y,float cx,float cy,float size)
        {
            x=(x-cx)/size;y=(y-cy)/size;
            bool helmet=x*x+(y-.34f)*(y-.34f)<.145f*.145f&&y>=.31f;
            bool brim=Mathf.Abs(x)<.17f&&y>=.27f&&y<=.32f;
            bool face=Mathf.Abs(x)<.105f&&y>=.09f&&y<.24f;
            bool shoulders=y>=-.39f&&y<=.055f&&Mathf.Abs(x)<.23f-Mathf.Max(0,y+.22f)*.2f;
            return helmet||brim||face||shoulders;
        }
        internal static Mesh Get(string key, Action<MeshBuild> build)
        {
            Init(); Mesh mesh;
            if (!meshes.TryGetValue(key,out mesh)) { var b=new MeshBuild(); build(b); mesh=b.Finish(key); meshes.Add(key,mesh); }
            return mesh;
        }
        internal static MeshRenderer MeshObject(string name, Transform parent, Vector3 pos, Mesh mesh)
        {
            var go=new GameObject(name); go.transform.SetParent(parent,false); go.transform.localPosition=pos;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>(); renderer.sharedMaterial=Material; renderer.shadowCastingMode=ShadowCastingMode.On;
            return renderer;
        }
    }

    internal sealed class MeshBuild
    {
        private readonly List<Vector3> vertices=new List<Vector3>();
        private readonly List<Vector2> uvs=new List<Vector2>();
        private readonly List<int> triangles=new List<int>();
        internal void Tri(Vector3 a,Vector3 b,Vector3 c,int color)
        { int n=vertices.Count; vertices.Add(a);vertices.Add(b);vertices.Add(c); int plane=EquipmentFinish.Plane(a,b,c);uvs.Add(EquipmentFinish.UV(a,plane,color));uvs.Add(EquipmentFinish.UV(b,plane,color));uvs.Add(EquipmentFinish.UV(c,plane,color));triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2); }
        internal void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int color)
        {Tri(a,b,c,color);Tri(a,c,d,color);}
        internal void Box(Vector3 center,Vector3 size,int color) { Box(center,size,color,Quaternion.identity); }
        internal void Box(Vector3 center,Vector3 size,int color,Quaternion rotation)
        {
            Vector3[] c=new Vector3[8];
            for(int i=0;i<8;i++) c[i]=center+rotation*Vector3.Scale(new Vector3((i&1)==0?-.5f:.5f,(i&2)==0?-.5f:.5f,(i&4)==0?-.5f:.5f),size);
            int[] faces={0,2,3,1,4,5,7,6,0,4,6,2,1,3,7,5,2,6,7,3,0,1,5,4};
            for(int i=0;i<faces.Length;i+=4){Tri(c[faces[i]],c[faces[i+1]],c[faces[i+2]],color);Tri(c[faces[i]],c[faces[i+2]],c[faces[i+3]],color);}
        }
        // Presentation-only chamfered box, used for authored civilian/transport props and field storage.
        internal void BevelBox(Vector3 center,Vector3 size,int color,float bevel)
        {
            var half=size*.5f;float b=Mathf.Min(bevel,Mathf.Min(half.x,Mathf.Min(half.y,half.z))*.70f);if(b<.0001f){Box(center,size,color);return;}
            var inner=half-Vector3.one*b;
            Vector3 P(int primary,int primarySign,int i,int si,int j,int sj){var q=Vector3.zero;q[primary]=half[primary]*primarySign;q[i]=inner[i]*si;q[j]=inner[j]*sj;return center+q;}
            Vector3 N(int axis,int sign){var n=Vector3.zero;n[axis]=sign;return n;}
            void Q(Vector3 a,Vector3 c,Vector3 d,Vector3 e,Vector3 outward){if(Vector3.Dot(Vector3.Cross(c-a,d-a),outward)>0)Quad(a,c,d,e,color);else Quad(e,d,c,a,color);}
            void T(Vector3 a,Vector3 c,Vector3 d,Vector3 outward){if(Vector3.Dot(Vector3.Cross(c-a,d-a),outward)>0)Tri(a,c,d,color);else Tri(a,d,c,color);}
            for(int i=0;i<3;i++){int j=(i+1)%3,k=(i+2)%3;foreach(int si in new[]{-1,1})Q(P(i,si,j,-1,k,-1),P(i,si,j,1,k,-1),P(i,si,j,1,k,1),P(i,si,j,-1,k,1),N(i,si));}
            for(int i=0;i<3;i++)for(int j=i+1;j<3;j++){int k=3-i-j;foreach(int a in new[]{-1,1})foreach(int c in new[]{-1,1})Q(P(i,a,j,c,k,-1),P(i,a,j,c,k,1),P(j,c,i,a,k,1),P(j,c,i,a,k,-1),N(i,a)+N(j,c));}
            foreach(int x in new[]{-1,1})foreach(int y in new[]{-1,1})foreach(int z in new[]{-1,1})T(P(0,x,1,y,2,z),P(1,y,0,x,2,z),P(2,z,0,x,1,y),new Vector3(x,y,z));
        }
        internal void Cylinder(Vector3 a,Vector3 b,float radius,int color,int segments=16)
        {
            var axis=(b-a).normalized;var first=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;var second=Vector3.Cross(axis,first);
            for(int i=0;i<segments;i++){float t=i*Mathf.PI*2/segments,u=(i+1)*Mathf.PI*2/segments;var p=(first*Mathf.Cos(t)+second*Mathf.Sin(t))*radius;var q=(first*Mathf.Cos(u)+second*Mathf.Sin(u))*radius;Tri(a+p,b+q,b+p,color);Tri(a+p,a+q,b+q,color);Tri(a,a+q,a+p,color);Tri(b,b+p,b+q,color);}
        }
        internal void Frustum(Vector3 a,Vector3 b,float radiusA,float radiusB,int color,int segments=24)
        {
            var axis=(b-a).normalized;var first=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;var second=Vector3.Cross(axis,first);
            for(int i=0;i<segments;i++)
            {
                float t=i*Mathf.PI*2/segments,u=(i+1)*Mathf.PI*2/segments;
                var p=first*Mathf.Cos(t)+second*Mathf.Sin(t);var q=first*Mathf.Cos(u)+second*Mathf.Sin(u);
                Tri(a+p*radiusA,b+q*radiusB,b+p*radiusB,color);Tri(a+p*radiusA,a+q*radiusA,b+q*radiusB,color);
                Tri(a,a+q*radiusA,a+p*radiusA,color);Tri(b,b+p*radiusB,b+q*radiusB,color);
            }
        }
        internal void Beam(Vector3 a,Vector3 b,float thickness,int color)
        { var delta=b-a; Box((a+b)*.5f,new Vector3(thickness,thickness,delta.magnitude),color,Quaternion.LookRotation(delta)); }
        internal void Ellipsoid(Vector3 center,Vector3 size,int color,int segments=10,int rings=5)
        {
            for(int r=0;r<rings;r++) for(int s=0;s<segments;s++)
            {
                float p0=-Mathf.PI*.5f+Mathf.PI*r/rings,p1=-Mathf.PI*.5f+Mathf.PI*(r+1)/rings;
                float t0=2*Mathf.PI*s/segments,t1=2*Mathf.PI*(s+1)/segments;
                Vector3 a=Sphere(p0,t0),b=Sphere(p1,t0),c=Sphere(p1,t1),d=Sphere(p0,t1);
                a=center+Vector3.Scale(a,size);b=center+Vector3.Scale(b,size);c=center+Vector3.Scale(c,size);d=center+Vector3.Scale(d,size);
                Tri(a,b,c,color);Tri(a,c,d,color);
            }
        }
        private static Vector3 Sphere(float p,float t){return new Vector3(Mathf.Cos(p)*Mathf.Cos(t),Mathf.Sin(p),Mathf.Cos(p)*Mathf.Sin(t));}
        internal int VertexCount=>vertices.Count;
        internal void FloorDirection(float yPerMetre,float zPerMetre)
        {
            for(int i=0;i<vertices.Count;i++)
            {
                var v=vertices[i];
                vertices[i]=new Vector3(v.x,v.y+v.z*yPerMetre,v.z*zPerMetre);
            }
        }
        internal Mesh Finish(string name)
        { var mesh=new Mesh{name="NOInfantry_"+name};mesh.SetVertices(vertices);mesh.SetUVs(0,uvs);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();ArtSurface.SmoothMesh(mesh);return mesh; }
    }

    [Serializable]
    public sealed class ModelRig
    {
        public Transform LeftHip,RightHip,LeftKnee,RightKnee,Upper,Gun;
        public GameObject[] Details;
        public GameObject Corpse,Chute,Tripod;
        internal GameObject Fallen;
        public LODGroup LOD;
        internal MeshFilter Distant;
        internal Mesh DistantRest;
        internal Mesh[] DistantWalking;
        internal Mesh[] DistantWatch;
        internal int DistantDown;
        internal float DistantYaw;
        internal int DistantPose = -1;
        internal bool DetailedRig,DistantAction;
        public bool Dead;
        internal Func<bool,bool> CustomDeathVisual;
    }
    internal static class SoldierModel
    {
        // Below about 15–20 screen pixels at ordinary zoom a one-draw
        // animated mesh replaces the many separate skinned equipment pieces.
        // Narrow optics and close cameras still use the articulated body.
        internal const float DetailedLODHeight = .048f;
        // A 1.8 m soldier is around .0002 screen-height at 5 km with a
        // normal camera FOV. Keep the low-poly silhouette below that size.
        internal const float DistantLODHeight = .00005f;
        private static readonly Dictionary<Role,Mesh[]> distantWalk = new();
        private static readonly Dictionary<Role,Mesh[]> watchFrames=new Dictionary<Role,Mesh[]>();
        private static Mesh[] DistantWatchFrames(Role role)
        {
            if(watchFrames.TryGetValue(role,out var poses))return poses;
            poses=new Mesh[4];
            for(int i=0;i<poses.Length;i++)
            {
                float crouch=(i+1f)/poses.Length;
                poses[i]=ModelAssets.Get("lookout_low_"+role+"_"+i,b=>MarchingSilhouette.Build(b,role,0f,0f,crouch));
            }
            return watchFrames[role]=poses;
        }
        private static Mesh[] DistantWalkFrames(Role role)
        {
            if(distantWalk.TryGetValue(role,out var frames))return frames;
            var rest=ModelAssets.Get("distant_"+role,b=>MarchingSilhouette.Build(b,role,0f,0f));
            frames=new Mesh[VisualAnimationDefaults0916.WalkFrames];
            var bounds=rest.bounds;
            // All infantry sharing this role also share these immutable meshes.
            // One ordinary MeshRenderer, no extra renderers, skinning, or IK.
            for(int i=0;i<frames.Length;i++)
            {
                float phase=i*Mathf.PI*2f/frames.Length;
                frames[i]=ModelAssets.Get("distant_walk_"+role+"_"+i,b=>MarchingSilhouette.Build(b,role,phase,1f));
                bounds.Encapsulate(frames[i].bounds);
            }
            rest.bounds=bounds;
            foreach(var mesh in frames)mesh.bounds=bounds;
            distantWalk.Add(role,frames);
            return frames;
        }
        private static Transform Pivot(string name,Transform parent,Vector3 position)
        {var t=new GameObject(name).transform;t.SetParent(parent,false);t.localPosition=position;return t;}
        internal static ModelRig Build(Transform body,Transform yaw,Transform elevation,Role role,bool emplacement,bool autocannon=false)
        {
            ModelAssets.Init(); var rig=new ModelRig(); var high=new List<Renderer>();
            var lower=Pivot("Infantry legs",body,Vector3.zero);
            high.Add(ModelAssets.MeshObject("Pelvis",lower,new Vector3(0,.88f,0),ModelAssets.Get("pelvis",b=>{b.Box(Vector3.zero,new Vector3(.31f,.2f,.22f),0);b.Box(new Vector3(0,.08f,0),new Vector3(.34f,.07f,.25f),2);} )));
            rig.LeftHip=Leg(lower,-.105f,out rig.LeftKnee,high);rig.RightHip=Leg(lower,.105f,out rig.RightKnee,high);
            rig.Upper=Pivot("Infantry torso",yaw,Vector3.zero);
            high.Add(ModelAssets.MeshObject("Armour and helmet",rig.Upper,Vector3.zero,ModelAssets.Get("torso",Torso)));
            rig.Gun=Pivot("Infantry weapon pose",elevation,new Vector3(.12f,0,.24f));
            high.Add(ModelAssets.MeshObject("Weapon and hands",rig.Gun,Vector3.zero,ModelAssets.Get("weapon_"+role,b=>Weapon(b,role))));
            rig.Tripod=ModelAssets.MeshObject("Deployed tripod",yaw,new Vector3(.12f,0,.24f),ModelAssets.Get(role==Role.Mortar?"mortar base":"tripod",b=>{
                if(role==Role.Mortar)b.Box(new Vector3(0,-1.2f,.0f),new Vector3(.55f,.08f,.5f),1);
                b.Beam(new Vector3(0,-.08f,.22f),new Vector3(-.4f,-1.2f,.5f),.035f,2);
                b.Beam(new Vector3(0,-.08f,.22f),new Vector3(.4f,-1.2f,.5f),.035f,2);
                b.Beam(new Vector3(0,-.08f,.22f),new Vector3(0,-1.2f,-.35f),.035f,2);
                b.Box(new Vector3(-.27f,-1.18f,.2f),new Vector3(.2f,.15f,.28f),1);
            })).gameObject;rig.Tripod.SetActive(emplacement);
            if(role==Role.Mortar)
            {
                rig.Tripod.GetComponent<MeshFilter>().sharedMesh=ModelAssets.Get("Infantry mortar emplacement",SupportEquipmentModels.MortarBase);
                rig.Tripod.transform.SetParent(body,false);
                rig.Tripod.transform.localPosition=new Vector3(0,0,.75f);
                var tube=Pivot("Mortar elevating tube",rig.Tripod.transform,new Vector3(0,.12f,.1f));
                ModelAssets.MeshObject("Mortar barrel and sight",tube,Vector3.zero,
                    ModelAssets.Get("Articulated mortar tube",SupportEquipmentModels.MortarTube));
                tube.localRotation=Quaternion.Euler(-68,0,0);tube.gameObject.AddComponent<MortarTubeView>();rig.Tripod.AddComponent<MortarBipodView>().Tube=tube;
            }
            if(autocannon)AirDefense.Model(rig.Tripod.transform,yaw,elevation,rig.Tripod.GetComponent<MeshFilter>());
            high.AddRange(rig.Tripod.GetComponentsInChildren<Renderer>(true));
            var low=ModelAssets.MeshObject("Infantry distant mesh",body,Vector3.zero,ModelAssets.Get("distant_"+role,b=>MarchingSilhouette.Build(b,role,0f,0f)));
            rig.Distant=low.GetComponent<MeshFilter>();rig.DistantRest=rig.Distant.sharedMesh;
            // Catalogue startup prewarms all poses; spawning a soldier does
            // not generate its own mesh or incur a first-walk allocation.
            rig.DistantWalking=DistantWalkFrames(role);rig.DistantWatch=DistantWatchFrames(role);
            DistantActions.Prepare(role);
            rig.LOD=body.gameObject.AddComponent<LODGroup>();rig.LOD.SetLODs(new[]{new LOD(DetailedLODHeight,high.ToArray()),new LOD(DistantLODHeight,new Renderer[]{low})});rig.LOD.RecalculateBounds();
            rig.Details=new[]{lower.gameObject,rig.Upper.gameObject,rig.Gun.gameObject,low.gameObject,rig.Tripod};
            rig.Corpse=ModelAssets.MeshObject("Fallen soldier",body,new Vector3(.2f,.18f,0),ModelAssets.Get("fallen",b=>Full(b,Role.Rifle,false))).gameObject;
            rig.Corpse.transform.localRotation=Quaternion.Euler(0,25,90);rig.Corpse.SetActive(false);
            rig.Chute=ModelAssets.MeshObject("Infantry parachute",body,new Vector3(0,6.2f,0),ModelAssets.Get("parachute",Parachute)).gameObject;rig.Chute.SetActive(false);
            return rig;
        }
        private static Transform Leg(Transform root,float x,out Transform knee,List<Renderer> list)
        {
            var hip=Pivot(x<0?"Left hip":"Right hip",root,new Vector3(x,.86f,0));
            list.Add(ModelAssets.MeshObject("Thigh",hip,new Vector3(0,-.19f,0),ModelAssets.Get("thigh",b=>{b.Box(Vector3.zero,new Vector3(.15f,.38f,.18f),0);b.Box(new Vector3(0,-.15f,.07f),new Vector3(.16f,.12f,.07f),1);} )));
            knee=Pivot(x<0?"Left knee":"Right knee",hip,new Vector3(0,-.38f,0));
            list.Add(ModelAssets.MeshObject("Shin and boot",knee,Vector3.zero,ModelAssets.Get("shin",b=>{b.Box(new Vector3(0,-.18f,0),new Vector3(.12f,.35f,.14f),0);b.Box(new Vector3(0,-.37f,.045f),new Vector3(.15f,.15f,.25f),2);} )));
            return hip;
        }
        private static void Torso(MeshBuild b)
        {
            b.Box(new Vector3(0,-.13f,0),new Vector3(.34f,.46f,.23f),0);
            b.Box(new Vector3(0,-.1f,.035f),new Vector3(.39f,.34f,.29f),1);
            for(int i=-1;i<=1;i++)b.Box(new Vector3(i*.1f,-.16f,.2f),new Vector3(.08f,.16f,.07f),5);
            b.Box(new Vector3(0,-.12f,-.23f),new Vector3(.29f,.37f,.17f),1);
            b.Beam(new Vector3(.1f,.02f,-.28f),new Vector3(.1f,.52f,-.28f),.012f,2);
            b.Ellipsoid(new Vector3(0,.31f,.01f),new Vector3(.105f,.135f,.11f),3,8,4);
            b.Ellipsoid(new Vector3(0,.405f,0),new Vector3(.145f,.10f,.15f),0,10,4);
            b.Box(new Vector3(0,.31f,.11f),new Vector3(.19f,.055f,.04f),4);
            b.Box(new Vector3(.145f,.32f,0),new Vector3(.035f,.09f,.07f),2);
            b.Box(new Vector3(-.2f,-.01f,0),new Vector3(.06f,.1f,.2f),7);
        }
        private static void Weapon(MeshBuild b,Role role)
        {
            bool launcher=role==Role.AntiTank||role==Role.Manpads;bool mg=role==Role.MachineGun;
            bool mortar=role==Role.Mortar;
            bool sniper=role==Role.Sniper;
            if(mortar)
            {
                b.Box(new Vector3(0,0,.12f),new Vector3(.14f,.14f,.85f),2);


            }
            else if(launcher)
            {
                b.Box(new Vector3(0,.03f,.05f),new Vector3(.15f,.15f,.9f),1);
                b.Box(new Vector3(0,.03f,.53f),new Vector3(.18f,.18f,.08f),2);
                b.Box(new Vector3(-.08f,.12f,.1f),new Vector3(.09f,.12f,.19f),2);
                b.Box(new Vector3(-.08f,.12f,.21f),new Vector3(.06f,.08f,.02f),4);
            }
            else
            {
                b.Box(new Vector3(0,0,.06f),new Vector3(.065f,.10f,.39f),2);
                b.Box(new Vector3(0,-.015f,-.22f),new Vector3(.075f,.1f,.2f),2);
                b.Box(new Vector3(0,.01f,mg?.46f:.39f),new Vector3(.032f,.032f,mg?.46f:.32f),2);
                b.Box(new Vector3(0,-.12f,.03f),new Vector3(mg?.15f:.04f,.16f,.085f),2);
                b.Box(new Vector3(0,.075f,.05f),new Vector3(.04f,.05f,.1f),2);
                if(sniper){b.Box(new Vector3(0,.12f,.04f),new Vector3(.065f,.065f,.28f),2);b.Box(new Vector3(0,.12f,.19f),new Vector3(.05f,.05f,.02f),4);b.Box(new Vector3(0,.01f,.69f),new Vector3(.045f,.045f,.27f),2);}
            }
            b.Beam(new Vector3(.14f,-.12f,-.12f),new Vector3(.02f,-.07f,-.02f),.095f,0);
            b.Beam(new Vector3(-.35f,-.12f,-.15f),new Vector3(-.2f,-.19f,.08f),.11f,0);
            b.Beam(new Vector3(-.2f,-.19f,.08f),new Vector3(-.02f,-.06f,.23f),.09f,0);
            b.Box(new Vector3(.01f,-.06f,0),new Vector3(.07f,.07f,.09f),1);
            b.Box(new Vector3(-.02f,-.06f,.23f),new Vector3(.07f,.07f,.09f),1);
        }
        private static void Full(MeshBuild b,Role role,bool seated,float phase=0f,float stride=0f)
        {
            float h=seated?.95f:1.3f;
            b.Box(new Vector3(0,h-.11f,0),new Vector3(.39f,.46f,.29f),1);
            b.Ellipsoid(new Vector3(0,h+.31f,0),new Vector3(.11f,.13f,.11f),3,6,3);
            b.Ellipsoid(new Vector3(0,h+.4f,0),new Vector3(.145f,.09f,.15f),0,8,3);
            b.Box(new Vector3(0,h-.1f,-.22f),new Vector3(.29f,.35f,.17f),0);
            for(int s=-1;s<=1;s+=2)
            {
                var hip=new Vector3(s*.105f,h-.44f,0);var knee=new Vector3(s*.105f,seated?.42f:.46f,seated?.3f:0);
                var foot=new Vector3(s*.105f,.08f,seated?.35f:.05f);
                Quaternion bootRotation=Quaternion.identity;
                if(!seated&&stride>0f)
                {
                    float swing=Mathf.Sin(phase)*28f*stride*(s<0?1f:-1f);
                    float bend=Mathf.Max(0,(s<0?-1f:1f)*Mathf.Cos(phase))*30f*stride;
                    Vector3 shin=foot-knee;
                    knee=hip+Quaternion.Euler(swing,0,0)*(knee-hip);
                    foot=knee+Quaternion.Euler(swing+bend,0,0)*shin;
                    bootRotation=Quaternion.Euler(swing*.35f,0,0);
                }
                b.Beam(hip,knee,.13f,0);b.Beam(knee,foot,.12f,0);b.Box(foot,new Vector3(.15f,.14f,.25f),2,bootRotation);
                b.Beam(new Vector3(s*.22f,h-.05f,0),new Vector3(s*.08f,h-.1f,.32f),.1f,0);
            }
            bool launcher=role==Role.AntiTank||role==Role.Manpads;
            b.Box(new Vector3(.12f,h,.35f),new Vector3(launcher?.14f:.055f,launcher?.14f:.08f,launcher?.9f:.8f),2);
        }
        private static void Parachute(MeshBuild b)
        {
            b.Ellipsoid(Vector3.zero,new Vector3(1.6f,.48f,1.6f),6,12,4);
            for(int i=0;i<8;i++){float a=i*Mathf.PI/4;var p=new Vector3(Mathf.Cos(a)*1.45f,-.05f,Mathf.Sin(a)*1.45f);b.Beam(p,new Vector3(0,-4.8f,0),.009f,10);}
        }
        internal static void BuildPacked(Transform parent,Vector3 position,Role role)
        {ModelAssets.Init();ModelAssets.MeshObject("Seated infantry",parent,position,ModelAssets.Get("seated_"+role,b=>Full(b,role,true)));}
        internal static ModelRig Bind(Transform body,Turret turret,Role role)
        {
            var transforms=body.GetComponentsInChildren<Transform>(true);
            Func<string,Transform> named=name=>Array.Find(transforms,t=>t.name==name);
            var lower=named("Infantry legs");var upper=named("Infantry torso");var gun=named("Infantry weapon pose");
            var tripod=named("Deployed tripod");var distant=named("Infantry distant mesh");
            var filter=distant.GetComponent<MeshFilter>();
            return new ModelRig{
                Distant=filter,DistantRest=filter.sharedMesh,DistantWalking=DistantWalkFrames(role),DistantWatch=DistantWatchFrames(role),
                LeftHip=named("Left hip"),RightHip=named("Right hip"),LeftKnee=named("Left knee"),RightKnee=named("Right knee"),
                Upper=upper,Gun=gun,LOD=body.GetComponent<LODGroup>(),Tripod=tripod.gameObject,
                Corpse=named("Fallen soldier").gameObject,Chute=named("Infantry parachute").gameObject,
                Details=new[]{lower.gameObject,upper.gameObject,gun.gameObject,distant.gameObject,tripod.gameObject}
            };
        }
        internal static void Dead(ModelRig model,bool leaveBody=true)
        {
            if(model.Dead)return;model.Dead=true;
            model.LOD.enabled=false;foreach(var go in model.Details)if(go!=null)go.SetActive(false);
            model.Chute.SetActive(false);
            bool custom=model.CustomDeathVisual!=null&&model.CustomDeathVisual(leaveBody);
            if(!custom&&Plugin.LeaveBodies.Value&&leaveBody&&model.Corpse.transform.parent.gameObject.activeInHierarchy)
            {
                var corpse=UnityEngine.Object.Instantiate(model.Corpse,model.Corpse.transform.position,model.Corpse.transform.rotation);
                model.Fallen=corpse;corpse.name="Fallen infantry";corpse.SetActive(true);UnityEngine.Object.Destroy(corpse,Plugin.CorpseSeconds.Value);
            }
            model.Corpse.SetActive(false);
        }
        // Preserve the lookout's moving silhouette while using the shared
        // one-renderer gait. No raycasts or per-soldier mesh baking at range.
        internal static void WatchDistant(ModelRig r,int step,float yaw)
        {
            if(!r.Distant||r.Dead||r.DistantWatch==null)return;
            if(r.DistantPose>=0){step=0;yaw=0;}
            if(step!=r.DistantDown)
            {
                r.DistantDown=step;
                if(r.DistantPose<0)r.Distant.sharedMesh=step==0?r.DistantRest:r.DistantWatch[step-1];
            }
            if(Mathf.Abs(Mathf.DeltaAngle(r.DistantYaw,yaw))<.5f)return;
            r.DistantYaw=yaw;
            r.Distant.transform.localRotation=Quaternion.Euler(0,yaw,0);
        }
        internal static void AnimateDistant(ModelRig r,float phase,float movement)
        {
            if(r.Dead||r.Distant==null||r.DistantWalking==null)return;
            int pose=VisualAnimationDefaults0916.WalkPoseIndex(phase,movement);
            if(pose==r.DistantPose)return;
            r.DistantPose=pose;
            if(r.DistantAction)DistantActions.Reset(r);
            if(r.DistantDown!=0||r.DistantYaw!=0)WatchDistant(r,0,0);
            r.Distant.sharedMesh=pose<0?r.DistantRest:r.DistantWalking[pose];
        }
        internal static void Animate(ModelRig r,float phase,float movement,bool tripod,bool airborne)
        {
            if(r.Dead)return;
            AnimateDistant(r,phase,movement);
            // The authored rig owns the detailed limbs once loaded. Its four
            // hidden procedural joints need no per-frame motion or dirty bounds.
            if(r.DetailedRig)
            {
                if(r.Tripod.activeSelf!=(tripod&&!airborne))r.Tripod.SetActive(tripod&&!airborne);
                if(r.Chute.activeSelf!=airborne)r.Chute.SetActive(airborne);
                return;
            }
            float swing=Mathf.Sin(phase)*28*movement;
            r.LeftHip.localRotation=Quaternion.Euler(swing,0,0);r.RightHip.localRotation=Quaternion.Euler(-swing,0,0);
            r.LeftKnee.localRotation=Quaternion.Euler(Mathf.Max(0,-Mathf.Cos(phase))*30*movement,0,0);
            r.RightKnee.localRotation=Quaternion.Euler(Mathf.Max(0,Mathf.Cos(phase))*30*movement,0,0);
            r.Tripod.SetActive(tripod&&!airborne);r.Chute.SetActive(airborne);
        }
    }
}
