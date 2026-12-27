using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class GroundTransportHatch : MonoBehaviour
    {
        internal const float OpeningSeconds = .82f;
        private const float OpenAngle = -117f;
        private HullAperture opening;
        private MeshCollider chassis;
        private bool inspected;
        private Transform hinge, surround;
        private MeshRenderer surroundRenderer, rampRenderer;
        private MaterialPropertyBlock paintBlock;
        private Texture2D paintAtlas;
        private Color32 lastPaint;
        private float refreshPaintAt;
        private float closedAngle, openAngle=OpenAngle, panelHeight, extendedHeight;
        private bool hasLanding;
        internal Vector3 Lip => rampRenderer.transform.TransformPoint(Vector3.up*.94f);
        // Used only by the passenger's presentation. This is the actual upper
        // edge of the painted opening including vehicle pitch and hull scale.
        internal bool Passage(out Vector3 sill,out Vector3 lintel)
        {
            sill=lintel=default;
            if(surround==null||hinge==null||Fraction<.05f)return false;
            sill=surround.position;
            lintel=surround.TransformPoint(Vector3.up*.968f);
            return true;
        }

        // Signed distance to the live tread, in metres along its normal.
        // Match the visible width, entrance and lip of this collisionless
        // overlay. No physics material or transport waypoint changes here.
        internal bool Tread(out Matrix4x4 toRamp,out Vector3 normal,out float units)
        {
            toRamp=default;normal=Vector3.up;units=0;
            if(rampRenderer==null||Fraction<.87f||!rampRenderer.gameObject.activeInHierarchy)return false;
            var panel=rampRenderer.transform;
            toRamp=panel.worldToLocalMatrix;
            // Inverse transpose handles scaled hulls and non-square panels.
            normal=new Vector3(toRamp.m20,toRamp.m21,toRamp.m22);
            float length=normal.magnitude;
            if(length<.00001f)return false;
            units=1f/length;
            normal*=units;
            return normal.y>.46f;
        }

        internal static float BelowTread(in Matrix4x4 toRamp,float units,Vector3 position)
        {
            Vector3 local=toRamp.MultiplyPoint3x4(position);
            if(Mathf.Abs(local.x)>.455f||local.y<.02f||local.y>.94f)return -10f;
            float top=Mathf.Abs(local.x)>.38f?.078f:.048f;
            return (top-local.z)*units;
        }

        private static readonly Dictionary<Mesh, Mount> mounts = new Dictionary<Mesh, Mount>();

        internal readonly struct Mount
        {
            internal readonly Vector3 Sill;
            internal readonly float Width, Height, Tilt;
            internal readonly bool Sampled;

            internal Mount(Vector3 sill, float width, float height, float tilt, bool sampled)
            { Sill = sill; Width = width; Height = height; Tilt = tilt; Sampled = sampled; }
        }
        private GroundVehicle carrier;
        private float openUntil;
        internal float Fraction { get; private set; }

        internal static bool RearSill(GroundVehicle carrier, out MeshCollider hull, out Vector3 sill)
        {
            hull = carrier.GetComponent<MeshCollider>();
            sill = default;
            if (hull == null || hull.sharedMesh == null) return false;
            sill = Placement(carrier, hull).Sill + Vector3.back * .035f;
            return true;
        }

        internal static Mount Placement(GroundVehicle carrier, MeshCollider collider)
        {
            var mesh = collider.sharedMesh;
            if (mounts.TryGetValue(mesh, out var saved)) return saved;
            if(HullAperture.Measured(collider,out var measured))
            {mounts[mesh]=measured;return measured;}
            var bounds = mesh.bounds;
            bool tracked = carrier.definition.jsonKey.StartsWith("Linebreaker_");
            float bottom = Mathf.Lerp(bounds.min.y, bounds.max.y, tracked ? .31f : .28f);
            float top = Mathf.Lerp(bounds.min.y, bounds.max.y, tracked ? .76f : .81f);
            float x = bounds.center.x;
            float rearBottom = bounds.min.z + .42f, rearTop = rearBottom;
            bool sampled = false;
            if (mesh.isReadable)
            {
                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                sampled = RearSurface(vertices, triangles, x, bottom, out var low) &&
                          RearSurface(vertices, triangles, x, top, out rearTop);
                if (sampled) rearBottom = low;
                else rearTop = rearBottom;
            }

            if (!sampled)
            {
                Physics.SyncTransforms();
                if (RearSurface(collider, bounds, x, bottom, out var low) &&
                    RearSurface(collider, bounds, x, top, out var high))
                {
                    rearBottom = low;
                    rearTop = high;
                    sampled = true;
                }
            }

            // A central hitch, handle or recessed strip can project beyond
            // the door plane. Fit the frame to the two sides as well.
            float width=bounds.size.x*(tracked?.46f:.51f);
            if(sampled)
            {
                rearBottom=PanelPlane(collider,bounds,x,bottom,width,rearBottom);
                rearTop=PanelPlane(collider,bounds,x,top,width,rearTop);
            }
            // The MRAP collision shell tapers in above the bumper, but the
            // visible double doors are vertical. The 6x6 has projecting top locks.
            // Keep the walk origin and the hinge together on the painted face.
            string model=carrier.definition.jsonKey;
            if(sampled && model=="Truck2-MRAP")
            {
                rearBottom-=.072f;
                rearTop=rearBottom;
                top+=.135f;
            }
            else if(sampled && (model=="6x6_1_APC" || model=="6x6_1_IFV"))
            {
                rearBottom-=.033f;
                rearTop=rearBottom-.037f;
            }
            // Work in mesh-local coordinates. Bounds include bumpers and
            // mudflaps, which are farther aft than the real hatch face.
            float tilt = Mathf.Atan2(rearTop - rearBottom, top - bottom) * Mathf.Rad2Deg;
            float height = new Vector2(top - bottom, rearTop - rearBottom).magnitude;
            var result = new Mount(new Vector3(x, bottom, rearBottom - .02f),
                width, height, tilt, sampled);
            mounts[mesh] = result;
            return result;
        }

        private static float PanelPlane(MeshCollider hull, Bounds bounds,float x,float y,float width,float center)
        {
            if(!RearSurface(hull,bounds,x-width*.34f,y,out var left) ||
               !RearSurface(hull,bounds,x+width*.34f,y,out var right) ||
               Mathf.Abs(left-right)>.16f)return center;
            return Mathf.Clamp((left+right)*.5f,center-.18f,center+.18f);
        }

        private static bool RearSurface(MeshCollider hull, Bounds bounds, float x, float y, out float z)
        {
            var root = hull.transform;
            var local = new Vector3(x, y, bounds.min.z - 1.6f);
            var ray = new Ray(root.TransformPoint(local), root.forward);
            if (hull.Raycast(ray, out var panel, bounds.size.z + 3f))
            {
                z = root.InverseTransformPoint(panel.point).z;
                return true;
            }
            z = 0f;
            return false;
        }

        private static bool RearSurface(Vector3[] vertices, int[] triangles, float x, float y, out float z)
        {
            z = float.PositiveInfinity;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var a = vertices[triangles[i]];
                var b = vertices[triangles[i + 1]] - a;
                var c = vertices[triangles[i + 2]] - a;
                float area = b.x * c.y - b.y * c.x;
                if (Mathf.Abs(area) < .00001f) continue;
                float px = x - a.x, py = y - a.y;
                float u = (px * c.y - py * c.x) / area;
                float v = (b.x * py - b.y * px) / area;
                if (u < -.001f || v < -.001f || u + v > 1.001f) continue;
                z = Mathf.Min(z, a.z + u * b.z + v * c.z);
            }
            return !float.IsPositiveInfinity(z);
        }

        internal static void Hold(uint carrierId,Vector3? landing=null,Squad boarding=null)
        {
            var vehicle = GroundTransport.Carrier(carrierId);
            if (vehicle == null || vehicle.disabled) return;
            var hatch = Attach(vehicle);
            if(hatch==null)return;
            if(!hatch.hasLanding && !landing.HasValue && boarding!=null)
            {
                var probe=hatch.hinge.position-Vector3.ProjectOnPlane(vehicle.transform.forward,Vector3.up).normalized*
                    Mathf.Clamp(hatch.panelHeight*.84f,.8f,1.65f);
                if(WalkSurface.GroundNear(probe,boarding.Vehicle,vehicle,.04f,.65f,1.8f,out var foot))landing=foot;
            }
            if(landing.HasValue && !hatch.hasLanding)hatch.Fit(landing.Value);
            hatch.openUntil=Time.time+.28f;
        }

        // Match the visible lip to the same point used for the passengers.
        // Work in the hinge parent's frame so pitch and hull scale are included.
        private void Fit(Vector3 landing)
        {
            var local=hinge.parent.InverseTransformPoint(landing)-hinge.localPosition;
            if(local.z>=-.15f)return;
            openAngle=Mathf.Clamp(Mathf.Atan2(local.z,local.y)*Mathf.Rad2Deg,-158f,-55f);
            extendedHeight=Mathf.Clamp(new Vector2(local.y,local.z).magnitude/.94f,panelHeight*.8f,panelHeight*1.85f);
            hasLanding=true;
        }

        private static GroundTransportHatch Attach(GroundVehicle vehicle)
        {
            var hatch = vehicle.GetComponent<GroundTransportHatch>();
            if (hatch != null) return hatch;
            if (GroundTransport.Capacity(vehicle.definition) == 0 || !RearSill(vehicle, out var hull, out _)) return null;
            hatch = vehicle.gameObject.AddComponent<GroundTransportHatch>();
            hatch.carrier = vehicle;
            hatch.Build(hull, Placement(vehicle, hull));
            return hatch;
        }

        private void Build(MeshCollider hull, Mount mount)
        {
            // Defer reading any GPU buffers until this particular model opens.
            // Unsupported third-party bodies keep the conservative generic hatch.
            chassis=hull;
            float width = mount.Width;
            float height = mount.Height;
            closedAngle = mount.Tilt;
            panelHeight=extendedHeight=height;
            var frame = new GameObject("Infantry rear access").transform;
            frame.SetParent(hull.transform, false);
            surround = frame;
            frame.localPosition = mount.Sill;
            frame.localRotation = Quaternion.Euler(closedAngle, 0f, 0f);
            frame.localScale = new Vector3(width, height, 1f);
            bool doubleDoor=carrier.definition.jsonKey=="Truck2-MRAP";
            surroundRenderer=ModelAssets.MeshObject("Rear access surround", frame, Vector3.zero, ModelAssets.Get(
                doubleDoor?"Ground transport double door surround":"Ground transport hatch surround", b =>
            {
                // The stock double-door handles sit proud of the collision shell.
                // Keep the interior behind the frame and ahead of those handles.
                b.Box(new Vector3(0, .50f, doubleDoor?-.048f:.006f), new Vector3(.94f, .97f, .032f), 15);
                for (int side = -1; side <= 1; side += 2)
                    b.Box(new Vector3(side * .48f, .5f, -.038f), new Vector3(.06f, 1.02f, .078f), 1);
                b.Box(new Vector3(0, 1.015f, -.038f), new Vector3(1.02f, .06f, .085f), 1);
                // Shallow steps and side jambs give the opening depth on solid hulls.
                for (int side=-1;side<=1;side+=2)
                    b.Box(new Vector3(side*.389f,.48f,-.021f),new Vector3(.06f,.88f,.022f),4);
                b.Box(new Vector3(0,.066f,-.025f),new Vector3(.75f,.07f,.033f),4);
                // Rubber return, upper latch and bearings on the fixed surround.
                b.Box(new Vector3(0,.965f,-.044f),new Vector3(.89f,.034f,.036f),2);
                b.Box(new Vector3(0,.984f,-.092f),new Vector3(.22f,.054f,.05f),5);
                b.Cylinder(new Vector3(-.46f,.018f,-.055f),new Vector3(.46f,.018f,-.055f),.038f,2,10);
                for (int side=-1;side<=1;side+=2)
                {
                    b.Cylinder(new Vector3(side*.32f,.018f,-.055f),new Vector3(side*.46f,.018f,-.055f),.055f,5,10);
                    b.Box(new Vector3(side*.433f,.51f,-.04f),new Vector3(.025f,.93f,.035f),2);
                    for(int i=0;i<3;i++)
                        b.Box(new Vector3(side*.48f,.19f+i*.32f,-.083f),new Vector3(.039f,.056f,.018f),5);
                }
            }));
            // Pivot on an unscaled transform so the world rotation is clean.
            hinge = new GameObject("Infantry hatch hinge").transform;
            hinge.SetParent(hull.transform, false);
            hinge.localPosition = frame.localPosition + Vector3.back * .035f;
            hinge.localRotation = frame.localRotation;
            var panel = ModelAssets.MeshObject("Rear infantry ramp", hinge, Vector3.zero, ModelAssets.Get("Ground transport hatch panel", b =>
            {
                b.Box(new Vector3(0, .48f, 0), new Vector3(.91f, .92f, .075f), 0);
                b.Box(new Vector3(0, .84f, -.046f), new Vector3(.80f, .12f, .025f), 5);
                b.Box(new Vector3(.26f, .72f, -.065f), new Vector3(.14f, .025f, .035f), 2);
                // Recessed tread and edge strips remain on the walking face.
                b.Box(new Vector3(0,.47f,.039f),new Vector3(.69f,.83f,.012f),1);
                b.Box(new Vector3(0,.918f,.036f),new Vector3(.91f,.048f,.025f),3);
                for (int side = -1; side <= 1; side += 2)
                {
                    b.Box(new Vector3(side*.408f,.49f,.043f),new Vector3(.056f,.84f,.069f),5);
                    b.Box(new Vector3(side*.415f,.49f,.08f),new Vector3(.024f,.74f,.009f),2);
                    for(int i=0;i<7;i++)
                        b.Box(new Vector3(side*.19f,.123f+i*.115f,.047f),new Vector3(.34f,.019f,.019f),2);
                    b.Box(new Vector3(side*.352f,.47f,-.048f),new Vector3(.045f,.7f,.042f),5);
                }
            }));
            rampRenderer=panel;
            panel.transform.localScale = new Vector3(width, height, 1f);
            surround.gameObject.SetActive(false);
            hinge.gameObject.SetActive(false);
        }

        private static readonly Dictionary<Texture,Color> bodyPaint=new Dictionary<Texture,Color>();

        private Color SampleBodyPaint()
        {
            string faction=(carrier.HQ.Value as FactionHQ)?.faction?.factionName??"";
            Color fallback=faction.IndexOf("Primev",System.StringComparison.OrdinalIgnoreCase)>=0?
                new Color(.57f,.51f,.41f):faction.IndexOf("Boscal",System.StringComparison.OrdinalIgnoreCase)>=0?
                new Color(.34f,.39f,.28f):new Color(.43f,.45f,.46f);
            Renderer body=null;
            float size=0f;
            foreach(var r in carrier.GetComponentsInChildren<MeshRenderer>(true)){
                if(r==null||r==rampRenderer||r==surroundRenderer||!r.enabled||!r.gameObject.activeInHierarchy||
                   r.sharedMaterial==null)continue;
                var e=r.bounds.size;
                float rank=e.x*e.y*e.z;
                if(rank>size){body=r;size=rank;}
            }
            if(body==null)return fallback;
            var mat=body.sharedMaterial;
            var tex=mat.HasProperty("_BaseMap")?mat.GetTexture("_BaseMap"):mat.mainTexture;
            Color tint=mat.HasProperty("_BaseColor")?mat.GetColor("_BaseColor"):
                mat.HasProperty("_Color")?mat.GetColor("_Color"):Color.white;
            if(tex==null)return tint.r>.95f&&tint.g>.95f&&tint.b>.95f?fallback:tint;
            if(!bodyPaint.TryGetValue(tex,out var sample)){
                if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return fallback;
                var old=RenderTexture.active;
                RenderTexture rt=null;
                Texture2D read=null;
                try {
                    rt=RenderTexture.GetTemporary(32,32,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                    read=new Texture2D(32,32,TextureFormat.RGBA32,false);
                    Graphics.Blit(tex,rt);
                    RenderTexture.active=rt;
                    read.ReadPixels(new Rect(0,0,32,32),0,0);
                    var pixels=read.GetPixels();
                    var counts=new int[512];
                    var sums=new Vector3[512];
                    int dominant=-1;
                    foreach(var c in pixels){
                        float high=Mathf.Max(c.r,Mathf.Max(c.g,c.b));
                        float low=Mathf.Min(c.r,Mathf.Min(c.g,c.b));
                        if(c.a<.85f||high<.20f||high>.88f||high-low<.035f||high-low>.38f)continue;
                        int index=Mathf.Min(7,(int)(c.r*8))*64+Mathf.Min(7,(int)(c.g*8))*8+Mathf.Min(7,(int)(c.b*8));
                        sums[index]+=new Vector3(c.r,c.g,c.b);counts[index]++;
                        if(dominant<0||counts[index]>counts[dominant])dominant=index;
                    }
                    if(dominant<0){if(bodyPaint.Count<128)bodyPaint[tex]=Color.clear;return fallback;}
                    var mean=sums[dominant]/counts[dominant];
                    sample=new Color(mean.x,mean.y,mean.z,1);
                    if(bodyPaint.Count<128)bodyPaint[tex]=sample;
                }
                catch(System.Exception){return fallback;}
                finally{
                    RenderTexture.active=old;
                    if(read!=null)Destroy(read);
                    if(rt!=null)RenderTexture.ReleaseTemporary(rt);
                }
            }
            return sample.a<=0f?fallback:sample*tint;
        }

        private void RefreshPaint()
        {
            Color32 paint=SampleBodyPaint();

            if(paintAtlas!=null&&lastPaint.Equals(paint))return;
            lastPaint=paint;
            if(paintAtlas==null)paintAtlas=new Texture2D(16,1,TextureFormat.RGBA32,false)
                {name="Infantry ramp livery",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            var palette=new Color[16];
            Color basePaint=(Color)paint;
            for(int i=0;i<palette.Length;i++)palette[i]=basePaint;
            palette[1]=Color.Lerp(basePaint,Color.black,.35f);
            palette[2]=Color.Lerp(basePaint,Color.black,.54f);
            palette[3]=Color.Lerp(basePaint,new Color(.51f,.51f,.46f),.52f);
            palette[4]=Color.Lerp(basePaint,Color.black,.82f);
            palette[5]=Color.Lerp(basePaint,Color.black,.17f);
            palette[15]=new Color(.035f,.04f,.04f,1f);
            paintAtlas.SetPixels(palette);paintAtlas.Apply();
            if(paintBlock==null)paintBlock=new MaterialPropertyBlock();
            paintBlock.SetTexture("_BaseMap",paintAtlas);
            paintBlock.SetTexture("_MainTex",paintAtlas);
            if(surroundRenderer!=null)surroundRenderer.SetPropertyBlock(paintBlock);
            if(rampRenderer!=null)rampRenderer.SetPropertyBlock(paintBlock);
        }

        private void OnDestroy()
        {
            opening?.Dispose();
            if(paintAtlas!=null)Destroy(paintAtlas);
            if(hinge)Destroy(hinge.gameObject);
            if(surround)Destroy(surround.gameObject);
        }

        private void LateUpdate()
        {
            if (hinge == null || carrier == null) return;
            if (carrier.disabled)
            {
                opening?.Animate(0,closedAngle);
                hinge.gameObject.SetActive(false);
                surround.gameObject.SetActive(false);
                enabled=false;return;
            }
            float target = Time.time < openUntil ? 1f : 0f;
            if(!inspected&&target>0&&chassis)
            {
                inspected=true;
                opening=HullAperture.Prepare(chassis);
                if(opening!=null)
                {
                    surroundRenderer.enabled=false;
                    rampRenderer.GetComponent<MeshFilter>().sharedMesh=TroopBayDetail.Tread;
                }
            }
            if(opening==null&&(target>0f||Fraction>0f)&&Time.unscaledTime>=refreshPaintAt){refreshPaintAt=Time.unscaledTime+.55f;RefreshPaint();}
            if (Fraction == target) return;
            bool fullyClosed=Fraction<=0;
            if(fullyClosed&&target>0)FieldAudio.Play(Recording.HatchOpen,hinge.position,FieldAudio.Bus.Hardware,.56f,66f,.92f,.075f);
            Fraction = Mathf.MoveTowards(Fraction, target, Time.deltaTime / (target > 0f ? OpeningSeconds : .94f));
            float angle=Mathf.SmoothStep(closedAngle,openAngle,Fraction);
            opening?.Animate(Fraction,angle);
            bool slide=opening!=null&&opening.SideHinge;
            hinge.localRotation=Quaternion.Euler(slide?openAngle:angle,0f,0f);
            var size=rampRenderer.transform.localScale;
            // Twin outward-swing doors use a sliding tread, not a second door.
            size.y=slide?extendedHeight*Mathf.Max(.002f,Mathf.SmoothStep(0f,1f,
                Mathf.InverseLerp(.23f,1f,Fraction))):Mathf.SmoothStep(panelHeight,extendedHeight,Fraction);
            rampRenderer.transform.localScale=size;
            if(!fullyClosed&&Fraction==0f)FieldAudio.Play(Recording.HatchClose,hinge.position,FieldAudio.Bus.Hardware,.72f,88f,.94f,.065f);
            if(Fraction==0f){hasLanding=false;openAngle=OpenAngle;extendedHeight=panelHeight;}
            bool visible = Fraction > .015f;
            if (hinge.gameObject.activeSelf != visible)
            {
                surround.gameObject.SetActive(visible);
                hinge.gameObject.SetActive(visible);
            }
        }

        [HarmonyPatch(typeof(GroundVehicle), "OnStartClient")]
        private static class AttachClient
        {
            private static void Postfix(GroundVehicle __instance)
            {
                if (GroundTransport.Capacity(__instance.definition) > 0) Attach(__instance);
            }
        }
    }
}
