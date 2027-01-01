using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static CabMonitor monitor;
        static Mesh monitorKey;

        // Both video displays use complete additional world cameras. Never
        // submit two more world renders in one frame. At low FPS give each
        // display a turn if both are due, retaining the last completed frame.
        static int videoFrame=-1;
        static bool rearLast,monitorWaiting;
        static bool RequestVideo(bool rear)
        {
            if(videoFrame==Time.frameCount)
            {
                if(!rear)monitorWaiting=true;
                return false;
            }
            if(rear&&rearLast&&monitorWaiting)
            {
                monitorWaiting=false;
                return false;
            }
            rearLast=rear;
            videoFrame=Time.frameCount;
            if(!rear)monitorWaiting=false;
            return true;
        }

        static readonly Vector3[] videoCorners=new Vector3[4];
        static bool CanSeeVideo(Camera cam,RectTransform panel)
        {
            if(!cam||!panel||!panel.gameObject.activeInHierarchy)return false;
            panel.GetWorldCorners(videoCorners);
            int outside=31;
            foreach(var p in videoCorners)
            {
                Vector3 v=cam.WorldToViewportPoint(p);
                if(v.z<=cam.nearClipPlane)continue;
                outside&=(v.x<-.025f?1:v.x>1.025f?2:0)|(v.y<-.025f?4:v.y>1.025f?8:0);
                if(outside==0)return true;
            }
            return false;
        }

        // A closed station gets a separate, local video unit. It sees from
        // the vehicle's optics, never from a detached camera at a map point.
        // The feed, symbology and buttons do not own any weapon state.
        sealed class CabMonitor
        {
            const float Pane=.735f,KeyFront=.698f,Middle=.014f;
            const int W=876,H=447;
            readonly Transform room;
            readonly Vector3 frontLens,rearLens;
            readonly RectTransform screen;
            readonly Canvas canvas;
            readonly CanvasGroup dimmer;
            readonly Transform[] keys=new Transform[6];
            readonly TextMeshProUGUI[] legends=new TextMeshProUGUI[6];
            readonly TextMeshProUGUI channel,azimuth,zoomText,condition,platform;
            readonly TextMeshProUGUI slotBadge,storeName,stock,zeroText;
            const int ZeroX=600,ZeroWidth=166;
            int zeroMetres;
            const int StripX=207,StripY=H-92;
            readonly RawImage image;
            readonly VehicleGlassInk strokes;
            readonly Color32 night=new(7,13,8,255),shade=new(4,9,5,241);
            readonly int[] powers={1,3,6};
            int source,zoom,pressed=-1,over=-1,exclude;
            float next,infoAt,unlatch;
            bool symbols=true,power=true,live,available;
            Camera eye;
            RenderTexture picture;
            internal bool Powered=>power;
            internal int Source=>source;
            internal int Power=>source==0?(lens?.Power??1):powers[zoom];
            internal Camera LensEye=>power&&live&&available&&image.enabled?eye:null;
            internal bool SelectBore()
            {
                if(!power)return false;
                if(source!=0){source=0;live=false;image.enabled=false;next=infoAt=0;}
                return true;
            }
            internal int Frames{get;private set;}
            static bool Port(int i)=>i<2||i==4;
            static float Row(int i)=>i>=4?201:i%2==0?96:306;
            static Vector3 KeyAt(int i)=>new Vector3(Port(i)?-.331f:.331f,i>=4?.014f:i%2==0?.084f:-.056f,KeyFront);
            static Mesh MakeKey()
            {
                var b=new MeshBuild();
                b.BevelBox(new Vector3(0,0,.011f),new Vector3(.039f,.047f,.020f),2,.0038f);
                b.BevelBox(new Vector3(0,0,.002f),new Vector3(.033f,.041f,.005f),10,.0028f);
                b.Box(new Vector3(0,0,-.00075f),new Vector3(.017f,.0032f,.001f),14);
                for(int s=-1;s<=1;s+=2)
                    b.Box(new Vector3(0,s*.012f,-.0005f),new Vector3(.017f,.00175f,.0009f),2);
                return VcsFieldWeapons.CloseMesh(b,"Optic pushbutton");
            }
            internal CabMonitor(Station l)
            {
                room=desk.transform;
                source=0; // the operator can slew the bore immediately from a cold seat
                // The Boltstrike block occupies the central roof sight line.
                // Attach the two driving cameras at the actual ends of its hull.
                if(l.Unit.definition.jsonKey=="RadarSAM1")
                {
                    var v=l.Ground;
                    var bounds=v.TryGetComponent<MeshCollider>(out var hull)&&hull.sharedMesh? hull.sharedMesh.bounds:
                        v.TryGetComponent<BoxCollider>(out var box)?new Bounds(box.center,box.size):
                        new Bounds(Vector3.up, new Vector3(2f,2f,Mathf.Max(2f,v.definition.length)));
                    frontLens=new Vector3(bounds.center.x,hatch.y+.16f,bounds.max.z-.08f);
                    rearLens=new Vector3(bounds.center.x,hatch.y+.16f,bounds.min.z+.08f);
                }
                if(!monitorKey)monitorKey=MakeKey();
                for(int i=0;i<6;i++)
                {
                    var cap=new GameObject(i switch {0=>"Video source",1=>"Magnification",2=>"Markings",3=>"Power",4=>"Thermal imaging",_=>"Store select"}).transform;
                    cap.SetParent(room,false);cap.localPosition=KeyAt(i);Surface(cap,monitorKey);
                    keys[i]=cap;
                }
                var obj=new GameObject("Crew optic monitor",typeof(RectTransform),typeof(Canvas),typeof(CanvasGroup));
                screen=(RectTransform)obj.transform;screen.SetParent(room,false);
                screen.sizeDelta=new Vector2(W,H);
                screen.localPosition=new Vector3(0,Middle,Pane);
                screen.localScale=Vector3.one/1500f;
                canvas=obj.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
                canvas.additionalShaderChannels=AdditionalCanvasShaderChannels.TexCoord1|AdditionalCanvasShaderChannels.Normal|AdditionalCanvasShaderChannels.Tangent;
                dimmer=obj.GetComponent<CanvasGroup>();dimmer.interactable=dimmer.blocksRaycasts=false;
                var backing=Place("Inactive glass",0,0,W,H).gameObject.AddComponent<Image>();
                backing.color=night;backing.raycastTarget=false;
                image=Place("Exterior video",0,0,W,H).gameObject.AddComponent<RawImage>();
                image.raycastTarget=false;image.color=Color.white;
                image.enabled=false;
                strokes=Place("Optic markings",0,0,W,H).gameObject.AddComponent<VehicleGlassInk>();
                strokes.raycastTarget=false;
                channel=Field("Channel",18,2,295,44,25,TextAlignmentOptions.MidlineLeft);
                azimuth=Field("Bearing",320,2,236,44,27);
                zoomText=Field("Optic",562,2,296,44,24,TextAlignmentOptions.MidlineRight);
                condition=Field("Condition",15,H-45,500,43,23,TextAlignmentOptions.MidlineLeft);
                platform=Field("Model",527,H-45,331,43,21,TextAlignmentOptions.MidlineRight);
                slotBadge=Field("Selected slot",StripX,StripY,78,40,22);
                slotBadge.color=night;
                zeroText=Field("Laser zero",ZeroX,H*.5f-17,ZeroWidth,34,23);
                zeroText.color=phosphor;zeroText.text="";
                storeName=Field("Selected weapon",StripX+91,StripY,337,40,25,TextAlignmentOptions.MidlineLeft);
                storeName.color=deckWhite;
                stock=Field("Weapon supply",StripX+438,StripY,211,40,24,TextAlignmentOptions.MidlineRight);
                for(int i=0;i<6;i++)legends[i]=Field("Key legend",Port(i)?0:W-90,Row(i),90,44,21);
                RenderPipelineManager.beginCameraRendering+=OnBeforePicture;
                RenderPipelineManager.endCameraRendering+=OnPicture;
            }
            RectTransform Place(string name,float x,float y,float width,float height)
            {
                var t=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
                t.SetParent(screen,false);t.anchorMin=t.anchorMax=t.pivot=new Vector2(0,1);
                t.sizeDelta=new Vector2(width,height);t.anchoredPosition=new Vector2(x,-y);
                return t;
            }
            TextMeshProUGUI Field(string name,float x,float y,float w,float h,int size,
                TextAlignmentOptions align=TextAlignmentOptions.Midline)
            {
                var t=Place(name,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
                t.raycastTarget=false;t.richText=false;t.textWrappingMode=TextWrappingModes.NoWrap;
                t.fontStyle=FontStyles.Bold;t.fontSize=size;t.overflowMode=TextOverflowModes.Truncate;
                t.enableAutoSizing=true;t.fontSizeMin=size*.73f;t.fontSizeMax=size;
                t.alignment=align;t.color=deckWhite;return t;
            }

            // The six caps use the physical panel plane. The live video
            // has a separate pick ray. Neither sends a steering order.
            internal int Index(Vector3 pixel)
            {
                if(!room||!VcsView.Camera)return -1;
                var r=VcsView.Camera.ScreenPointToRay(pixel);
                var a=room.InverseTransformPoint(r.origin);
                var d=room.InverseTransformDirection(r.direction);
                if(d.z<=.12f||a.z>=KeyFront)return -1;
                var p=a+d*((KeyFront-a.z)/d.z);
                for(int i=0;i<6;i++)
                {
                    var delta=p-KeyAt(i);
                    if(Mathf.Abs(delta.x)<.023f&&Mathf.Abs(delta.y)<.026f)return i;
                }
                return -1;
            }
            internal bool AcceptPointer()
            {
                int i=Index(Input.mousePosition);
                if(over!=i){over=i;infoAt=0;}
                if(i<0)return VideoInput(Input.mousePosition);
                CabFocus(-1);
                if(!Input.GetMouseButtonDown(0))return true;
                pressed=i;unlatch=Time.unscaledTime+.12f;
                if(i==3)power=!power;
                else if(power&&i==4)
                {
                    if(!SelectBore())return true;
                    SensorKey(6);next=infoAt=0;return true;
                }
                else if(power&&i==5)
                {
                    if(!CanCycle){CabCue(denied:true);Vcs.Notify("No alternate weapon");return true;}
                    NextWeapon(RouteModifier?-1:1);SelectBore();next=infoAt=0;return true;
                }
                else if(!power){CabCue(denied:true);return true;}
                else if(i==0)source=(source+1)%3;
                else if(i==1&&source==0&&lens!=null)
                {if(lens.Power>=lens.Max)lens.Power=1;else SensorKey(0);}
                else if(i==1)zoom=(zoom+1)%powers.Length;
                else symbols=!symbols;
                if(i!=2){live=false;image.enabled=false;}
                next=infoAt=0;CabCue("VehicleCamera");
                return true;
            }

            bool CanCycle=>mine!=null&&mine.Weapons&&mine.Mounts.Length>1&&!LaserStation(mine);
            // Display coordinates use the top-left origin of the video plot.
            // Keep the gaps between physical controls usable for designation.
            Station feedSeat;
            byte shownSlot=byte.MaxValue,shownSupply=byte.MaxValue;
            bool ShowStore=>power&&feedSeat!=null&&feedSeat.Weapons&&feedSeat.Input.Weapon<feedSeat.Mounts.Length;
            bool OnPicture(float x,float y,bool diagram)
            {
                if(x<14||y<62||x>W-14||y>H-62)return false;
                if((x<104||x>W-104)&&(Mathf.Abs(y-118)<35||Mathf.Abs(y-328)<35||Mathf.Abs(y-223)<35))return false;
                if(ShowStore&&x>StripX-12&&y>StripY-12)return false;
                if(zeroMetres>0&&x>ZeroX-14&&x<ZeroX+ZeroWidth+14&&Mathf.Abs(y-H*.5f)<31)return false;
                return !diagram||x<=97||x>=201||y<=H-152;
            }
            const int MaxSymbols=84;
            readonly Unit[] marks=new Unit[MaxSymbols];
            readonly Vector2[] pixels=new Vector2[MaxSymbols];
            int markCount;
            bool VideoInput(Vector3 cursor)
            {
                if(!power||!live||source!=0||!eye||!screen||!mine.Weapons)return false;
                if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(screen,cursor,VcsView.Camera,out var pos)||
                    !screen.rect.Contains(pos))return false;
                CabFocus(-1);
                float wheel=Input.mouseScrollDelta.y;
                if(Mathf.Abs(wheel)>.01f){SensorKey(wheel>0?0:1);next=infoAt=0;return true;}
                if(!Input.GetMouseButtonDown(0))return true;
                var mouse=new Vector2(pos.x+W*.5f,H*.5f-pos.y);
                if(!OnPicture(mouse.x,mouse.y,symbols))
                {Vcs.Notify("Select a point on the live image");return true;}
                // Use exactly the contacts painted on the last video frame.
                // Reprojecting here can select a different unit after a fast pan.
                Unit pick=null;
                float best=26*26;
                if(symbols)for(int i=0;i<markCount;i++)
                {
                    var track=marks[i];
                    if(!track)continue;
                    float cost=(pixels[i]-mouse).sqrMagnitude;
                    if(cost>=best||!Report(mine,track,out _))continue;
                    best=cost;pick=track;
                }
                if(PointModifier)
                {
                    DesignateTerrain(eye.ViewportPointToRay(new Vector3(.5f+pos.x/W,.5f+pos.y/H,0)));
                    next=infoAt=0;return true;
                }
                if(pick)ToggleTrack(pick);
                else if(mine.Order!=null)DropLock(mine,false);
                else
                {
                    var r=eye.ViewportPointToRay(new Vector3(.5f+pos.x/W,.5f+pos.y/H,0));
                    HandOver(mine);
                    mine.HoldBearing=sightBrowsing=false;
                    Station.SetDirection(ref mine.Input,r.direction);CabCue();
                }
                next=infoAt=0;
                return true;
            }
            void PointMark(Station l)
            {
                var op=l.Order;
                if(source!=0||op==null||op.Lost||op.Contact!=0||!eye)return;
                var at=eye.WorldToViewportPoint(op.Mark.ToLocalPosition());
                var center=new Vector2(W*at.x,H*(1-at.y));
                if(at.z<=0||!OnPicture(center.x,center.y,true))return;
                for(int i=0;i<4;i++)
                {
                    int dx=(i&1)==0?-1:1,dy=i<2?-1:1;
                    var corner=center+new Vector2(17*dx,17*dy);
                    var a=corner-Vector2.right*(9*dx);
                    var b=corner-Vector2.up*(9*dy);
                    strokes.Stroke(a,corner,5,night);strokes.Stroke(b,corner,5,night);
                    strokes.Stroke(a,corner,2.5f,deckOrange);strokes.Stroke(b,corner,2.5f,deckOrange);
                }
            }
            void GunDiagram(Station l)
            {
                var center=new Vector2(151,H-99);
                float az=Heading(eye.transform.forward);
                var dir=CompassAxis(Heading(l.Unit.transform.forward)-az);
                var gun=CompassAxis(RingBearing(l)-az);
                var right=new Vector2(-dir.y,dir.x);
                strokes.RectAt(109,H-141,84,84,shade);
                for(int s=-1;s<=1;s+=2)
                {
                    var side=center+right*(12*s);
                    strokes.Stroke(side-dir*19,side+dir*19,5,deckWhite);
                    strokes.Stroke(side+dir*19,center+dir*25,2.4f,deckWhite);
                }
                strokes.Stroke(center-dir*17,center+dir*18,16,deckGrey);
                strokes.Stroke(center-gun*4,center+gun*35,6,night);
                strokes.Stroke(center-gun*4,center+gun*35,3.2f,deckOrange);
                strokes.RectAt(center.x-6,center.y-6,12,12,deckOrange);
                var muzzle=l.Selected?.Muzzle;
                if(source!=0||!muzzle)return;
                // The center cross represents the sight. The small segmented
                // box represents the actual gun travel while tracking or slewing.
                var at=eye.WorldToViewportPoint(muzzle.position+muzzle.forward*500);
                var d=new Vector2((at.x-.5f)*W,(.5f-at.y)*H);
                if(at.z<=0)d=-d;
                if(d.sqrMagnitude<100&&at.z>0)return;
                d=Vector2.ClampMagnitude(d,126);
                float x=W*.5f+d.x,y=H*.5f+d.y;
                for(int s=-1;s<=1;s+=2)
                {
                    strokes.RectAt(x+s*9-1.5f,y-7,3,14,deckOrange);
                    strokes.RectAt(x-5,y+s*8,10,2,deckOrange);
                }
            }

            void StartVideo(Camera main)
            {
                picture=new RenderTexture(768,392,24,RenderTextureFormat.ARGB32)
                {
                    name="VCS / vehicle video",hideFlags=HideFlags.DontSave,
                    filterMode=FilterMode.Bilinear,useMipMap=false,autoGenerateMips=false
                };
                if(!picture.Create()){Object.Destroy(picture);picture=null;return;}
                image.texture=picture;
                var obj=new GameObject("VCS / auxiliary optic"){hideFlags=HideFlags.DontSave};
                eye=obj.AddComponent<Camera>();eye.enabled=false;
                eye.targetTexture=picture;eye.depth=main.depth-8;
                eye.allowHDR=false;eye.allowMSAA=false;eye.useOcclusionCulling=true;
                eye.aspect=768f/392f;eye.nearClipPlane=.16f;
                eye.clearFlags=CameraClearFlags.Skybox;eye.backgroundColor=main.backgroundColor;
                eye.farClipPlane=Mathf.Clamp(main.farClipPlane,1000,16000);
                var urp=eye.GetUniversalAdditionalCameraData();
                urp.renderShadows=false;urp.renderPostProcessing=false;
                urp.requiresColorTexture=false;urp.requiresDepthTexture=false;
                // Isolate only the local desk on a vacant layer already
                // visible to the main eye. Never edit the game's camera mask.
                for(int i=31;i>=8;i--)
                {
                    if((main.cullingMask&(1<<i))==0||!string.IsNullOrEmpty(LayerMask.LayerToName(i)))continue;
                    exclude=1<<i;
                    foreach(var part in room.GetComponentsInChildren<Transform>(true))part.gameObject.layer=i;
                    break;
                }
            }
            void OnBeforePicture(ScriptableRenderContext context,Camera rendered)
            {
                if(eye&&rendered==eye&&source==0&&OpticThermal)VcsThermal.Cab(eye);
            }
            void OnPicture(ScriptableRenderContext context,Camera rendered)
            {
                if(!eye||rendered!=eye)return;
                eye.enabled=false;
                if(!power||!available)return;
                if(!live){live=true;image.enabled=true;infoAt=0;}
                Frames++;
            }
            internal void Suspend()
            {
                if(eye)eye.enabled=false;
            }
            internal void Close()
            {
                RenderPipelineManager.beginCameraRendering-=OnBeforePicture;
                RenderPipelineManager.endCameraRendering-=OnPicture;
                if(eye){eye.enabled=false;eye.targetTexture=null;Object.Destroy(eye.gameObject);}
                if(image)image.texture=null;
                if(picture){picture.Release();Object.Destroy(picture);}
                eye=null;picture=null;
            }

            internal void Update(Station l,Camera main)
            {
                if(canvas.worldCamera!=main)canvas.worldCamera=main;
                if(!Mathf.Approximately(dimmer.alpha,GlassIntensity))dimmer.alpha=GlassIntensity;
                if(!reaching&&over!=-1){over=-1;infoAt=0;}
                if(Time.unscaledTime>=unlatch)pressed=-1;
                for(int i=0;i<6;i++)
                {
                    var goal=KeyAt(i)+Vector3.forward*(i==pressed?.004f:i==over?.001f:0);
                    if(keys[i].localPosition!=goal)keys[i].localPosition=Vector3.MoveTowards(keys[i].localPosition,goal,Time.unscaledDeltaTime*.052f);
                }
                bool watching=transition<.80f&&!DynamicMap.mapMaximized&&!VcsView.InMenu&&
                    CanSeeVideo(main,screen);
                // A sliver of the upper display can remain in frame while
                // the fire panel is focused. Do not show its suspended feed
                // or its stale status messages over the live fire panel.
                if(canvas.enabled!=watching){canvas.enabled=watching;infoAt=0;}
                if(!watching){Suspend();return;}
                var t=l.Unit.transform;
                var selected=FeedSeat(l);
                if(feedSeat!=selected||shownSlot!=selected.Input.Weapon||shownSupply!=selected.SupplySlot)
                {
                    feedSeat=selected;shownSlot=selected.Input.Weapon;shownSupply=selected.SupplySlot;
                    nextPaint=next=infoAt=0;
                }
                var muzzle=selected.Selected?.Muzzle;
                available=source!=0||muzzle;
                var rot=source==0&&muzzle?(l.Stabilized&&l.Weapons?SensorRotation(l):muzzle.rotation):t.rotation*Quaternion.Euler(6,source==1?0:180,0);
                if(power&&available&&Time.unscaledTime>=next)
                {
                    if(!RequestVideo(false))return;
                    if(!eye)StartVideo(main);
                    if(eye)
                    {
                        var center=t.TransformPoint(hatch);
                        var origin=center+t.up*.085f;
                        if(source!=0&&frontLens!=Vector3.zero)
                        {
                            var lens=t.TransformPoint(source==1?frontLens:rearLens);
                            if(Physics.Linecast(center,lens,out var stop,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                                lens=Vector3.MoveTowards(stop.point,center,.08f);
                            origin=lens;
                        }
                        if(source==1&&l.Unit.definition&&l.Unit.definition.jsonKey=="HLT-MART")
                        {
                            // The stowed cannon sits directly over the center of the cab.
                            // The right roof corner gives the fixed front camera a clear
                            // view without moving the sight away from the actual bore.
                            var corner=center+t.right*.80f+t.forward*.46f+t.up*.31f;
                            if(!Physics.Linecast(center,corner,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                                origin=corner;
                        }
                        if(source==0&&muzzle)origin=SensorEye(l);
                        eye.transform.SetPositionAndRotation(origin,Quaternion.LookRotation(rot*Vector3.forward,rot*Vector3.up));
                        eye.cullingMask=main.cullingMask&~exclude;
                        float fov=source==0?30:47;
                        eye.fieldOfView=2*Mathf.Atan(Mathf.Tan(fov*Mathf.Deg2Rad*.5f)/Power)*Mathf.Rad2Deg;
                        eye.enabled=true;
                    }
                    next=Time.unscaledTime+(eye?1f/24:2f);
                }
                if(!power||!available){Suspend();live=false;image.enabled=false;}
                if(Time.unscaledTime<infoAt)return;
                infoAt=Time.unscaledTime+.105f;
                Paint(l,rot);
            }

            readonly int[] occupied=new int[44*23];
            int paintStamp;
            void VideoContacts(Station l)
            {
                if(!eye||!l.Unit)return;
                // The video has its own lens, aspect and pose. Never project these
                // points with the cabin camera, which only sees the panel itself.
                int frame=++paintStamp;
                var origin=eye.transform.position;
                var inv=Quaternion.Inverse(eye.transform.rotation);
                float scale=.5f*H/Mathf.Tan(eye.fieldOfView*Mathf.Deg2Rad*.5f);
                var list=VcsDatalink.MonitorContacts(l.Unit,origin);
                int painted=0;
                // Reserve pixels for selected returns and missiles before the general
                // picture. Remembered positions never consume a live target slot.
                for(int pass=0;pass<4;pass++)
                {
                    foreach(var c in list)
                    {
                        bool chosen=!c.LastKnown&&SelectionCount>0&&SelectedTrack(c.Unit);
                        if(pass!=(c.LastKnown?3:chosen||c.Urgent?0:c.Missile?1:2))continue;
                        var p=inv*(c.Point-origin);
                        if(p.z<=.35f)continue;
                        float x=W*.5f+p.x*scale/p.z,y=H*.5f-p.y*scale/p.z;
                        if(!OnPicture(x,y,true))continue;
                        int index=(int)(y*.05f)*44+(int)(x*.05f);
                        if(occupied[index]==frame&&!chosen)continue;
                        occupied[index]=frame;
                        var tint=c.LastKnown?deckGrey:chosen?deckOrange:c.Friendly?deckGreen:c.Closing?deckOrange:deckRed;
                        float r=c.Urgent?10:c.Metres>15000?5.5f:7f;
                        void Segment(float ax,float ay,float bx,float by)
                        {
                            var a=new Vector2(x+ax,y+ay);var b=new Vector2(x+bx,y+by);
                            strokes.Stroke(a,b,4.4f,night);strokes.Stroke(a,b,2.1f,tint);
                        }
                        if(!strokes.Symbol(c.Unit,new Vector2(x,y),2.6f*r,tint,c.Friendly,c.LastKnown,0,true))
                        {
                            if(c.Missile)
                            {
                                Segment(0,-r,r,0);Segment(r,0,0,r);
                                Segment(0,r,-r,0);Segment(-r,0,0,-r);
                            }
                            else if(c.Air)
                            {
                                Segment(0,-r,-r,r*.75f);Segment(-r,r*.75f,r,r*.75f);Segment(r,r*.75f,0,-r);
                            }
                            else
                            {
                                Segment(-r,-r,r,-r);Segment(r,-r,r,r);
                                Segment(r,r,-r,r);Segment(-r,r,-r,-r);
                            }
                        }
                        if(chosen)
                        {
                            if(HasPrimary(c.Unit)&&l.Signal==VehicleSignal.Ready)tint=deckGreen;
                            for(int j=0;j<4;j++)
                            {
                                int a=(j&1)==0?-1:1,b=j<2?-1:1;
                                Segment(16*a,16*b,7*a,16*b);Segment(16*a,16*b,16*a,7*b);
                            }
                        }
                        if(source==0&&!c.LastKnown&&!c.Friendly&&c.Unit)
                        {
                            marks[markCount]=c.Unit;
                            pixels[markCount++]=new Vector2(x,y);
                        }
                        if(++painted>=MaxSymbols)return;
                    }
                }
            }

            void Paint(Station l,Quaternion rotation)
            {
                bool feed=power&&live&&available;
                strokes.BeginPlot();
                void Block(float x,float y,float w,float h,Color32 tint)=>strokes.RectAt(x,y,w,h,tint);
                Block(0,0,W,46,shade);Block(0,H-46,W,46,shade);
                Block(0,45,W,2,plotLine);Block(0,H-47,W,2,plotLine);
                for(int i=0;i<6;i++)
                {
                    Block(Port(i)?0:W-90,Row(i),90,44,shade);
                    Block(Port(i)?0:W-5,Row(i)+2,5,40,over==i?deckOrange:phosphor);
                    legends[i].color=over==i?deckOrange:!power&&i!=3||i==5&&!CanCycle?inactive:i==4&&OpticThermal?deckOrange:phosphor;
                }
                legends[0].text="CAM";legends[1].text="ZOOM";
                legends[2].text="SYM";legends[3].text="PWR";
                legends[4].text=OpticThermal?"DAY":"IR";legends[5].text=CanCycle?"WPN":"---";
                channel.text=power?source==0?OpticThermal?OpticWhite?"V01   /   WHOT":"V01   /   BHOT":"V01   /   DAY":source==1?"V02   /   FRONT":"V03   /   REAR":"VIDEO   /   OFF";
                channel.color=phosphor;
                // Keep weapon selection independent of the tracking footer.
                // The slot and its ammunition stay visible through selections,
                // declutter, camera changes, IR and multi-target launches.
                bool cycling=ReloadProgress(feedSeat,out var fraction,out var seconds);
                if(ShowStore)
                {
                    Block(StripX,StripY,W-StripX-7,40,shade);
                    Block(StripX,StripY,78,40,phosphor);
                    slotBadge.text=(feedSeat.Input.Weapon+1)+" / "+feedSeat.Mounts.Length;
                    storeName.text=Armament(feedSeat);
                    bool beam=LaserStation(feedSeat),shared=feedSeat!=l;
                    bool waiting=feedSeat.Input.Weapon!=feedSeat.SupplySlot;
                    stock.text=shared?Title(feedSeat.Role):StoreState();
                    stock.color=!shared&&!waiting&&!beam&&l.Loaded<=0?deckOrange:phosphor;
                    if(cycling)
                    {
                        float width=W-StripX-98;
                        Block(StripX+90,StripY+38,width,5,plotLine);
                        Block(StripX+90,StripY+38,width*fraction,5,deckOrange);
                    }
                }
                else slotBadge.text=storeName.text=stock.text="";
                if(markCount!=0){System.Array.Clear(marks,0,markCount);markCount=0;}
                int metres=feed&&symbols&&source==0&&feedSeat==l?SavedZeroMetres(l):0;
                if(metres!=zeroMetres)
                {
                    zeroMetres=metres;
                    zeroText.text=metres>0?"ZERO "+metres+" M":"";
                }
                if(feed&&symbols)
                {
                    VideoContacts(l);GunDiagram(feedSeat);PointMark(l);
                    if(zeroMetres>0)Block(ZeroX,H*.5f-17,ZeroWidth,34,shade);
                }
                bool warn=feed&&symbols&&VcsDatalink.ClosestThreat;
                azimuth.text=warn?(VcsDatalink.EstimatedThreat?"MSL?  ":"MSL   ")+Bearing(Heading(VcsDatalink.ThreatPosition-eye.transform.position)):
                    feed?"AZ    "+Bearing(Heading(rotation*Vector3.forward)):"";
                azimuth.color=warn?VcsDatalink.EstimatedThreat?deckOrange:deckRed:phosphor;
                zoomText.text=power?Power+"x   /   "+Title(l.Role):"";
                bool failed=feed&&source==0&&feedSeat==l&&Time.time<zeroFailedUntil;
                condition.text=!power?"PRESS PWR TO START":!available?"CHANNEL UNAVAILABLE":!feed?"ACQUIRING VIDEO":
                    failed?"LRF   /   NO RETURN":
                    source==0&&feedSeat!=l?Title(feedSeat.Role)+"   /   "+(feedSeat.Input.AutoGun?"AUTO":"MANUAL"):
                    source==0&&l.Order!=null?
                    (volleyActive?"RIPPLE   /   "+VolleyLeft+" LEFT":l.Order.Lost?"TRACK LOST":
                        (l.Order.Contact==0?"POINT LOCK":l.Order.Track?MarkedName(l.Order.Track):"TRACK")+"   /   "+Indicator(l)):
                    source==0?(!l.Weapons?"OBSERVATION":l.Input.AutoGun?"AUTO TRACK":"DIRECT   /   "+Indicator(l)):
                    source==1?"HULL    /    "+Speed(l).ToString("0")+" KM/H":"REAR VIEW    /    "+Speed(l).ToString("0")+" KM/H";
                // A drive image, disabled channel or held interlock must never
                // advertise a shot. The lower desk has its own FIRE / CEASE
                // control. Keep the hardware prompt local to the live sight.
                bool direct=feed&&source==0&&feedSeat==l&&HandFire;
                bool blocked=direct&&(l.Signal!=VehicleSignal.Ready||l.Order?.Lost==true||
                    Handling(l.Ground)||cycling);
                bool prompt=direct&&!blocked&&!failed&&!console&&!overlayPointer&&
                    !volleyActive&&l.Order?.Salvo?.Running!=true&&CanCabFire;
                condition.color=!feed||failed||l.Order?.Lost==true||blocked?deckOrange:deckWhite;
                platform.text=!power||!feed?"":!l.Weapons?"VIEW ONLY":l.Input.AutoGun?"AI GUNNER":
                    cycling?"RELOAD    "+CycleLabel(seconds):
                    "MANUAL"+(targets.Count>1?"   "+targets.Count+" SEL":"")+
                    (prompt?(VcsPad.Last?"   RB+RT":"   SPACE"):"");
                platform.color=cycling?deckOrange:prompt?phosphor:deckGrey;
                // The fixed driving cameras are observation feeds. They
                // retain the contact picture and hull diagram without a
                // false reticle indicating a firing line through the rear.
                if(feed&&symbols&&source==0)
                {
                    float cx=W*.5f,cy=H*.5f;
                    Color32 tint=phosphor;
                    for(int i=-1;i<=1;i+=2)
                    {
                        float x=i<0?cx-39:cx+10;
                        Block(x-1,cy-3,31,6,shade);Block(x,cy-1.5f,29,3,tint);
                        float y=i<0?cy-28:cy+10;
                        Block(cx-3,y-1,6,20,shade);Block(cx-1.5f,y,3,18,tint);
                        for(int n=1;n<5;n++)Block(cx+i*(45+n*16)-1,cy-(n%2==0?8:4),2,n%2==0?16:8,shade);
                    }
                    Block(cx-3,cy-3,6,6,shade);Block(cx-1.5f,cy-1.5f,3,3,tint);
                }
                strokes.EndPlot();
            }
        }
    }
}
