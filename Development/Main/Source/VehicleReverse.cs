using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // Only a viewed camera consumes a render pass. This screen lives on
        // the same rect and glass plane as the map and all other MFD pages.
        const float VideoX=138,VideoY=86,VideoWidth=324,VideoHeight=210;
        static RawImage reverseImage;
        static RenderTexture reverseTexture;
        static Camera reverseCamera;
        static Vector3 reverseLens;
        static float reverseAt;
        static bool reverseLive,reverseBlocked;
        static bool ShowRear=>systemsPage&&(systemsTab==1&&rearView||
            systemsTab==0&&systems!=null&&systems.Seats>0&&(GateOpen||systems.Ramp>.02f));

        static void BuildReverseImage()
        {
            reverseImage=PanelLayer("Rear camera").gameObject.AddComponent<RawImage>();
            reverseImage.raycastTarget=reverseImage.enabled=false;
            reverseImage.rectTransform.anchoredPosition=new Vector2(VideoX,-VideoY);
            reverseImage.rectTransform.sizeDelta=new Vector2(VideoWidth,VideoHeight);
            // Show the vehicle's left and right on the driver's left and right.
            reverseImage.uvRect=new Rect(1,0,-1,1);
        }
        // The hull collider is often inset from the visible engine deck.
        // On the Type-12, a ray at the centre of the stern goes through the
        // open slat armour and mounts the camera *inside* the cage. Project
        // the actual rigid chassis parts into hull space only on acquisition.
        // A world AABB would make the lens move as the vehicle turned.
        static readonly System.Collections.Generic.List<Renderer> sternParts=new(72);
        static Vector3 ReversingLens(GroundVehicle v)
        {
            var t=v.transform;
            var bounds=v.TryGetComponent<MeshCollider>(out var hull)&&hull.sharedMesh?
                hull.sharedMesh.bounds:v.TryGetComponent<BoxCollider>(out var box)?
                new Bounds(box.center,box.size):
                new Bounds(Vector3.up,new Vector3(Mathf.Max(1f,v.definition.width),2,Mathf.Max(2f,v.definition.length)));
            float y=Mathf.Lerp(bounds.min.y,bounds.max.y,.78f);
            float rear=bounds.min.z;
            float limit=rear-Mathf.Clamp(bounds.size.z*.55f,1.3f,3.8f);
            var vehicle=t.worldToLocalMatrix;
            v.GetComponentsInChildren(false,sternParts);
            foreach(var r in sternParts)
            {
                if(!r||!r.enabled||!(r is MeshRenderer||r is SkinnedMeshRenderer))continue;
                // Do not mount to a barrel swung over the engine, a passenger,
                // or an animation whose pose changes during a dismount.
                var local=vehicle*r.localToWorldMatrix;
                var extent=r.localBounds.extents;
                var centre=local.MultiplyPoint3x4(r.localBounds.center);
                float Half(int row)=>Mathf.Abs(local[row,0])*extent.x+Mathf.Abs(local[row,1])*extent.y+
                    Mathf.Abs(local[row,2])*extent.z;
                float z=centre.z-Half(2);
                if(z>=rear||z<limit||centre.y-Half(1)>bounds.max.y+.3f||
                    Mathf.Abs(centre.x-bounds.center.x)-Half(0)>bounds.extents.x+.2f)continue;
                if(r.GetComponentInParent<Turret>()||r.GetComponentInParent<Unit>()!=v)continue;
                rear=z;
            }
            sternParts.Clear();
            return t.InverseTransformPoint(t.TransformPoint(new Vector3(bounds.center.x,y,rear))
                -t.forward*.125f+t.up*.1f);
        }
        static void StartReverseVideo(Camera main)
        {
            reverseLens=ReversingLens(mine.Ground);
            reverseTexture=new RenderTexture(540,350,24,RenderTextureFormat.ARGB32)
            {
                name="VCS / reversing camera",hideFlags=HideFlags.DontSave,filterMode=FilterMode.Bilinear,
                useMipMap=false,autoGenerateMips=false
            };
            if(!reverseTexture.Create()){Object.Destroy(reverseTexture);reverseTexture=null;return;}
            reverseImage.texture=reverseTexture;
            var mount=new GameObject("VCS / rear lens"){hideFlags=HideFlags.DontSave};
            reverseCamera=mount.AddComponent<Camera>();reverseCamera.enabled=false;
            reverseCamera.targetTexture=reverseTexture;
            reverseCamera.depth=main.depth-9;
            reverseCamera.allowMSAA=reverseCamera.allowHDR=false;
            reverseCamera.clearFlags=CameraClearFlags.Skybox;reverseCamera.backgroundColor=main.backgroundColor;
            reverseCamera.aspect=VideoWidth/VideoHeight;reverseCamera.fieldOfView=66f;
            reverseCamera.nearClipPlane=.07f;reverseCamera.farClipPlane=Mathf.Min(main.farClipPlane,1700f);
            var urp=reverseCamera.GetUniversalAdditionalCameraData();
            urp.renderShadows=urp.renderPostProcessing=urp.requiresColorTexture=urp.requiresDepthTexture=false;
            RenderPipelineManager.endCameraRendering+=OnReversingPicture;
        }
        static void OnReversingPicture(ScriptableRenderContext context,Camera rendered)
        {
            if(!reverseCamera||rendered!=reverseCamera)return;
            reverseCamera.enabled=false;
            if(!ShowRear||!reverseImage)return;
            if(!reverseLive){reverseLive=true;reverseImage.enabled=true;nextPaint=0;}
        }
        static void CloseReverseVideo()
        {
            RenderPipelineManager.endCameraRendering-=OnReversingPicture;
            if(reverseCamera)
            {
                reverseCamera.enabled=false;reverseCamera.targetTexture=null;
                Object.Destroy(reverseCamera.gameObject);
            }
            if(reverseImage)reverseImage.texture=null;
            if(reverseTexture){reverseTexture.Release();Object.Destroy(reverseTexture);}
            reverseCamera=null;reverseTexture=null;reverseImage=null;
            reverseAt=0;reverseLive=reverseBlocked=false;
        }
        static void UpdateReverseVideo(bool show)
        {
            if(!reverseImage)return;
            if(!show||!Active||!ShowRear||!cabCamera||
                !mine.Ground||VcsView.InMenu||DynamicMap.mapMaximized)
            {
                if(reverseCamera)reverseCamera.enabled=false;
                reverseImage.enabled=reverseLive=reverseBlocked=false;
                reverseAt=0;return;
            }
            if(Time.unscaledTime<reverseAt)return;
            if(!overlayPointer&&!CanSeeVideo(cabCamera,reverseImage.rectTransform))return;
            if(!RequestVideo(true))return;
            if(!reverseCamera)StartReverseVideo(cabCamera);
            reverseAt=Time.unscaledTime+(reverseCamera?1f/20f:1f);
            if(!reverseCamera)return;
            var t=mine.Unit.transform;
            var from=t.TransformPoint(reverseLens);
            // Never retract the optical head through the deck. A wall directly
            // against the mount should deny the feed instead of revealing space
            // beyond it or bringing the camera back inside the armoured hull.
            reverseBlocked=Physics.Linecast(from+t.forward*.18f,from,out var stop,PhysicsLayers.StaticsMask,
                QueryTriggerInteraction.Ignore)&&!stop.transform.IsChildOf(t);
            if(reverseBlocked)
            {
                reverseCamera.enabled=reverseLive=reverseImage.enabled=false;
                return;
            }
            reverseCamera.transform.SetPositionAndRotation(from,t.rotation*Quaternion.Euler(19f,180,0));
            reverseCamera.cullingMask=cabCamera.cullingMask;
            reverseCamera.enabled=true;
        }
        static void ReverseDisplay()
        {
            var t=mine.Unit.transform;
            TypeAt(139,63,183,"REAR    /    "+Bearing(Heading(-t.forward)),phosphor,17,TextAnchor.MiddleLeft,true);
            TypeAt(330,63,130,reverseLive?"LIVE":reverseBlocked?"BLOCKED":"ACQUIRING",reverseLive?deckGreen:deckOrange,15,TextAnchor.MiddleRight,true);
            if(!reverseLive)
            {
                Tile(VideoX,VideoY,VideoWidth,VideoHeight,deckInk);
                CenterAt(300,190,306,reverseBlocked?"CHECK CLEARANCE":"VIDEO    /    STANDBY",reverseBlocked?deckOrange:deckGrey,18);
            }
            for(int i=-1;i<=1;i+=2)
            {
                // Compact reference brackets stay on the glass. They are
                // deliberately uncalibrated for a bumpy or sloping road.
                float x=300+148*i;
                Tile(x-1,102,2,18,plotText);Tile(x-1,262,2,18,plotText);
                Tile(x-(i>0?16:0),102,16,2,plotText);Tile(x-(i>0?16:0),278,16,2,plotText);
                Tile(x-9,176,18,26,deckInk);CenterAt(x,189,18,i<0?"L":"R",plotText,13);
            }
            CenterAt(300,320,322,Handling(mine.Ground)?"RAMP   /   DRIVE LOCKED":
                Speed(mine)<-.8f?"REVERSING":"REAR   /   MIRRORED",Handling(mine.Ground)?deckOrange:phosphor,15);
            if(systemsTab==0)BarReadout(350,"RAMP",systems.RampText,systems.Ramp,deckOrange);
            else BarReadout(350,"STEERING",mine.Manual?(100*mine.Input.Turn).ToString("+0;-0;0")+" %":"CREW",
                mine.Manual?mine.Input.Turn:0,phosphor,true);
        }
    }
}
