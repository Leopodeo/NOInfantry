using UnityEngine;
using UnityEngine.Rendering;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    // A very light dielectric coating on the actual optical plane. All aiming,
    // ballistic information and magnification still use the real camera ray.
    internal static class VcsOptic
    {
        static readonly Mesh[] shapes=new Mesh[2];
        static readonly Material[] coatings=new Material[4];
        static Mesh Glass(bool round)
        {
            int id=round?1:0;
            if(shapes[id])return shapes[id];
            int count=round?96:48;
            var pts=new Vector3[count+1];
            var uv=new Vector2[count+1];
            var indices=new int[count*3];
            uv[0]=new Vector2(.5f,.5f);
            for(int i=0;i<count;i++)
            {
                float a=i*Mathf.PI*2/count;
                float x=Mathf.Cos(a),y=Mathf.Sin(a);
                if(!round)
                {
                    float corner=Mathf.Pow(Mathf.Pow(Mathf.Abs(x),7)+Mathf.Pow(Mathf.Abs(y),7),-1f/7f);
                    x*=corner;y*=corner;
                }
                pts[i+1]=P(x,y,0);
                uv[i+1]=new Vector2(.5f+.5f*x,.5f+.5f*y);
                indices[i*3]=0;indices[i*3+1]=(i+1)%count+1;indices[i*3+2]=i+1;
            }
            var glass=new Mesh{name="VCS / optical coating",hideFlags=HideFlags.DontSave};
            glass.vertices=pts;glass.uv=uv;glass.triangles=indices;
            glass.RecalculateBounds();glass.UploadMeshData(true);
            return shapes[id]=glass;
        }
        static Material Coating(bool round,bool scope,bool holo)
        {
            int id=holo?3:scope?2:round?1:0;if(coatings[id])return coatings[id];
            var shader=Shader.Find("Universal Render Pipeline/Unlit");
            var m=shader&&shader.isSupported?new Material(shader):null;
            bool urp=m&&m.HasProperty("_BaseMap")&&m.HasProperty("_Surface")&&m.HasProperty("_SrcBlend")&&m.HasProperty("_DstBlend");
            // A stripped player build can omit URP Unlit but retain the native
            // particle and UI shader. Both paths support graded alpha.
            if(!urp)
            {
                if(m)Object.Destroy(m);
                shader=Shader.Find("Sprites/Default");
                if(!shader||!shader.isSupported)return null;
                m=new Material(shader);
            }
            m.name="VCS / coated optic";
            m.hideFlags=HideFlags.DontSave;
            const int size=128;
            var tex=new Texture2D(size,size,TextureFormat.RGBA32,true){
                name="VCS / edge tint",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
                hideFlags=HideFlags.DontSave};
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                float u=(x+.5f)/size*2-1;
                float v=(y+.5f)/size*2-1;
                float radius=round?Mathf.Sqrt(u*u+v*v):Mathf.Max(Mathf.Abs(u),Mathf.Abs(v));
                float rim=Mathf.Clamp01((radius-.64f)/.36f);
                float band=Mathf.Clamp01(1-Mathf.Abs(v-.32f*u-.57f)*4.3f);
                float glint=band*band*(.26f+.74f*rim);
                Color tint=Color.Lerp(new Color(.047f,.159f,.177f),new Color(.337f,.585f,.673f),.5f+.48f*v);
                tint=Color.Lerp(tint,new Color(.805f,.90f,.865f),glint);
                tint.a=.031f+.178f*rim*rim+.196f*glint;
                if(holo)
                {
                    float coat=Mathf.Clamp01(.60f+.43f*v-.15f*u);
                    tint=Color.Lerp(new Color(.250f,.320f,.342f),new Color(.360f,.533f,.572f),coat);
                    tint=Color.Lerp(tint,new Color(.853f,.925f,.955f),glint);
                    tint.a=.035f+.245f*rim*rim+.191f*glint;
                }
                // The unobstructed bore is visible through a smoky, coated
                // ocular at rest. The live sight picture sits in front of it.
                if(scope)
                {
                    float curve=.19f*u*u-.22f*u+.04f;
                    float sky=Mathf.SmoothStep(0,1,Mathf.InverseLerp(curve-.085f,curve+.042f,v));
                    float crescent=Mathf.Clamp01(1-Mathf.Abs(radius-.864f)*22f);
                    float hot=Mathf.Clamp01(1-((u+.52f)*(u+.52f)*22f+(v-.43f)*(v-.43f)*13f));
                    float light=.18f+.36f*sky+.21f*v+.2f*band*band+.17f*rim-.3f*rim*rim;
                    tint=Color.Lerp(new Color(.014f,.056f,.083f),new Color(.14f,.355f,.399f),light);
                    tint=Color.Lerp(tint,new Color(.51f,.69f,.70f),hot*hot*.44f+.37f*crescent*glint);
                    tint.a=Mathf.Clamp01(.29f+.10f*sky+.34f*rim*rim+.17f*glint+.30f*hot*hot);
                }
                pixels[y*size+x]=tint;
            }
            tex.SetPixels32(pixels);tex.Apply(true,true);
            if(!urp)
            {
                m.mainTexture=tex;
                m.color=Color.white;
                return coatings[id]=m;
            }
            m.SetTexture("_BaseMap",tex);
            if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",Color.white);
            m.SetFloat("_Surface",1);m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
            if(m.HasProperty("_ZWrite"))m.SetFloat("_ZWrite",0);
            if(m.HasProperty("_Cull"))m.SetFloat("_Cull",(float)CullMode.Back);
            m.SetOverrideTag("RenderType","Transparent");
            m.DisableKeyword("_ALPHATEST_ON");m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("ShadowCaster",false);m.SetShaderPassEnabled("DepthOnly",false);
            m.renderQueue=(int)RenderQueue.Transparent;
            return coatings[id]=m;
        }
        internal static void Attach(Transform receiver,Member m,byte slot,bool iron)
        {
            bool sniper=slot==0&&m.Role==Role.Sniper;
            if(iron&&!sniper||slot>2||slot==1&&m.Secondary is DemolitionWeapon||
                slot==2&&VcsKit.FireScreen(m))return;
            bool prism=VcsKit.CombatScope(m,slot,iron);
            if(sniper||prism)
            {
                VcsFieldWeapons.FitGlassBody(receiver,m);
                float r=VcsFieldWeapons.Aperture(m)*1.004f;
                Pane(receiver,"VCS / lens",VcsFieldWeapons.Ocular(m)+Vector3.forward*.0005f,
                    P(r,r,1),true,Coating(true,true,false));
                if(prism)
                    Pane(receiver,"VCS / dot window",VcsFieldWeapons.DotEye,
                        P(.01208f,.00908f,1),false,Coating(false,false,true));
                return;
            }
            bool seeker=slot==1&&m.Secondary is MissileLauncher&&!CannonRules.IsGun(m.Weapon);
            bool holo=slot==0||slot==2&&m.Owner.Spec.Key=="MG_TEAM";
            var line=VcsFieldWeapons.SightLine(m,slot,false);
            var position=holo?line+Vector3.forward*VcsFieldWeapons.HoloPlane:
                line+P(0,seeker?0:-.0015f,seeker?.213f:.255f);
            var scale=holo?P(.0152f,.01175f,1):seeker?P(.0248f,.0248f,1):P(.0204f,.02235f,1);
            Pane(receiver,"VCS / lens",position,scale,seeker,Coating(seeker,false,holo),holo);
        }

        static void Pane(Transform receiver,string name,Vector3 position,Vector3 scale,
            bool round,Material material,bool cant=false)
        {
            if(!material)return;
            var view=new GameObject(name){layer=receiver.gameObject.layer};
            view.transform.SetParent(receiver,false);
            view.transform.localPosition=position;
            view.transform.localScale=scale;
            if(cant)view.transform.localRotation=Quaternion.AngleAxis(4.29f,Vector3.right);
            view.AddComponent<MeshFilter>().sharedMesh=Glass(round);
            var renderer=view.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
        }
    }
}
