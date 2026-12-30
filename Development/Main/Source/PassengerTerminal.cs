using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    // One passenger-local handset. The screen and both moving legends are
    // world geometry in metres. Only the two actual cap faces accept clicks.
    internal static class VcsPassengerTerminal
    {
        const float Width=.092f,KeyY=-.0219f,KeyX=.0467f,CapWidth=.088f,CapHeight=.0198f;
        const float Front=-.0135f,ScreenZ=-.0079f,Pixel=.00024f;
        // Use the active finish on the LCD and the switch lamps. Keep the
        // housing material separate and the backlit glass fully opaque.
        static Color32 White=>VcsInterface.P.Text;
        static Color32 Mint=>VcsInterface.P.Key;
        static Color32 Dim=>VcsInterface.P.Dim;
        static Color32 Amber=>VcsInterface.P.Signal;
        static Color32 Dark {get{var c=VcsInterface.P.Ink;c.a=255;return c;}}
        static Color32 Border=>VcsInterface.P.Line;
        static Color32 Muted=>Color32.Lerp(Dim,Dark,.28f);
        static int tone=-1;
        static Camera camera;
        static Transform mount;
        static Mesh chassis,button;
        static RectTransform panel;
        static TextMeshProUGUI vehicle,status,destination,remaining,readout,feedback,guide;
        static Image condition,glass,upper,lower;
        static readonly Key[] keys={new(),new()};
        static float next,lagX,lagY,lastPitch,lastYaw;
        static bool previousPointer,previousPad;
        static string previousPhase;
        static uint owner;
        static int member;

        sealed class Key
        {
            internal Transform Cap;
            internal RectTransform Ink;
            internal Image Edge,Light;
            internal TextMeshProUGUI Label;
            internal float Until;
            internal bool Live,Ready;
        }
        internal static bool Visible=>mount&&mount.gameObject.activeSelf;

        internal static void Clear()
        {
            if(mount){mount.gameObject.SetActive(false);Object.Destroy(mount.gameObject);}
            if(chassis)Object.Destroy(chassis);
            if(button)Object.Destroy(button);
            mount=null;chassis=button=null;camera=null;panel=null;condition=null;
            glass=upper=lower=null;tone=-1;
            vehicle=status=destination=remaining=readout=feedback=guide=null;
            for(int i=0;i<keys.Length;i++)keys[i]=new Key();
            owner=0;member=-1;previousPhase=null;
        }
        internal static void Hide()
        {
            if(!mount)return;
            if(!VcsView.Active||!VcsJourney.Aboard){Clear();return;}
            if(mount.gameObject.activeSelf)mount.gameObject.SetActive(false);
        }

        static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
        static Vector3 KeyCentre(int i)=>P(i==0?-KeyX:KeyX,KeyY,0);
        static void Hardware(Transform part,Mesh mesh)
        {
            part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var surface=part.gameObject.AddComponent<MeshRenderer>();
            surface.sharedMaterial=VcsFieldWeapons.HandMaterial;
            surface.shadowCastingMode=ShadowCastingMode.Off;
            surface.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
        }
        // Clipped corners carry the protective rubber bumper around the
        // housing. The glass sits below the lip, clear of the two rocker keys.
        static Mesh Shell()
        {
            var b=new MeshBuild();
            void Block(float x,float y,float z,float w,float h,float d,int paint,float cut=.001f)=>
                b.BevelBox(P(x,y,z),P(w,h,d),paint,cut);
            void Bolt(float x,float y,float z)
            {
                b.Cylinder(P(x,y,z),P(x,y,z-.0007f),.0025f,15,12);
                b.Frustum(P(x,y,z-.00067f),P(x,y,z-.00135f),.00195f,.00155f,6,12);
                b.Cylinder(P(x,y,z-.00132f),P(x,y,z-.00146f),.00084f,15,6);
            }
            Block(0,0,.011f,.218f,.107f,.0295f,2,.009f);
            Block(0,0,.008f,.219f,.107f,.004f,15,.0012f);
            Block(0,.0006f,.001f,.213f,.102f,.0138f,1,.0046f);
            Block(0,.0175f,-.0052f,.194f,.0578f,.0041f,15,.0015f);
            Block(0,.0175f,-.0065f,.189f,.054f,.0022f,4,.00068f);
            Block(0,.0452f,-.006f,.194f,.0033f,.0062f,10);
            Block(0,-.0103f,-.006f,.194f,.0027f,.0057f,2);
            Block(0,-.0219f,-.005f,.191f,.0235f,.0055f,15,.0017f);
            Block(0,-.0219f,-.0079f,.0042f,.024f,.008f,1,.0013f);
            Block(0,-.0401f,-.0056f,.190f,.0128f,.0032f,2);
            for(int i=0;i<2;i++)
            {
                float side=i==0?-1:1;
                Block(.095f*side,.0175f,-.0062f,.0046f,.055f,.006f,10,.00145f);
                Block(.095f*side,-.0215f,-.0067f,.0056f,.024f,.0095f,2,.00115f);
                Block(.104f*side,0,.001f,.0145f,.082f,.018f,2,.0038f);
                for(int j=0;j<2;j++)
                {
                    float top=j==0?1:-1;
                    Block(.1005f*side,.0399f*top,.005f,.0225f,.0245f,.030f,15,.0065f);
                    Block(.1005f*side,.0399f*top,-.0048f,.0176f,.0198f,.0129f,10,.0031f);
                    Bolt(.1008f*side,.0398f*top,-.0111f);
                    Block(.079f*side,.0497f*top,.0002f,.031f,.0087f,.013f,2,.0027f);
                }
                for(int n=-5;n<=5;n++)
                    Block(.106f*side,n*.0047f,-.005f,.0109f,.0022f,.0095f,10,.00065f);
                // Lower webbing loops continue onto the lap below the frame.
                Block(.073f*side,-.064f,.015f,.033f,.055f,.006f,11);
                for(int j=-1;j<=1;j+=2)
                    Block(.073f*side+.0138f*j,-.065f,.0119f,.0012f,.055f,.0009f,3,.0002f);
                Block(.073f*side,-.053f,.010f,.039f,.0063f,.012f,2);
                for(int j=0;j<5;j++)
                    Block(side*(.03f+j*.008f),.0492f,-.003f,.005f,.00165f,.002f,15);
            }
            // Ribbed locking collar and strain relief on the wired intercom.
            Vector3 Jack(float x)=>P(x,.013f,.0046f);
            b.Cylinder(Jack(.110f),Jack(.117f),.009f,6,16);
            b.Cylinder(Jack(.117f),Jack(.129f),.008f,2,16);
            for(int j=0;j<5;j++)
                b.Cylinder(Jack(.117f+.0022f*j),Jack(.1182f+.0022f*j),.00865f,j==0?8:10,16);
            b.Frustum(Jack(.128f),Jack(.138f),.0068f,.0039f,2,16);
            var prior=Jack(.138f);
            for(int j=1;j<=12;j++)
            {
                float t=j/12f;
                var point=P(.138f+.039f*t-.051f*t*t,.013f-.094f*t*t,.0046f-.011f*t);
                b.Cylinder(prior,point,.0037f,2,10);
                prior=point;
            }
            return VcsFieldWeapons.CloseMesh(b,"Passenger / intercom");
        }
        static Mesh Switch()
        {
            var b=new MeshBuild();
            b.BevelBox(P(0,0,-.00855f),P(CapWidth,CapHeight,.0082f),2,.0026f);
            b.BevelBox(P(0,0,-.0116f),P(CapWidth-.0032f,CapHeight-.0029f,.0033f),1,.001f);
            b.BevelBox(P(0,0,-.0127f),P(CapWidth-.010f,CapHeight-.0046f,.0013f),15,.0004f);
            for(int side=-1;side<=1;side+=2)
                for(int j=0;j<3;j++)
                    b.Box(P(.0405f*side,.0028f*(j-1),-.0131f),P(.0023f,.0011f,.0012f),10);
            return VcsFieldWeapons.CloseMesh(b,"Passenger / sealed switch");
        }
        // World-space canvas only. The artwork uses a 0.24 mm design grid.
        // No graphic raycaster, colliders, global canvas or extra camera.
        static RectTransform Face(Transform parent,string name,float x,float y,float z,float w,float h)
        {
            var r=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            r.SetParent(parent,false);
            r.sizeDelta=new Vector2(w,h);
            r.localPosition=P(x,y,z);
            return r;
        }
        static Image Line(RectTransform parent,float x,float y,float w,float h,Color32 tint)
        {
            var strip=Face(parent,"Inlay",x,y,0,w,h).gameObject.AddComponent<Image>();
            strip.raycastTarget=false;strip.color=tint;
            return strip;
        }
        static TextMeshProUGUI Type(RectTransform parent,string label,float x,float y,float w,float h,
            float size,Color32 color,TextAlignmentOptions alignment=TextAlignmentOptions.Midline)
        {
            var field=Face(parent,label,x,y,-.35f,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            field.raycastTarget=false;
            field.fontStyle=FontStyles.Bold;field.color=color;
            field.alignment=alignment;
            field.fontSize=size;field.enableAutoSizing=true;
            field.fontSizeMin=Mathf.Max(21f,size*.70f);field.fontSizeMax=size;
            field.textWrappingMode=TextWrappingModes.NoWrap;
            field.overflowMode=TextOverflowModes.Truncate;
            field.richText=false;
            return field;
        }
        static void Build(Camera view)
        {
            Clear();camera=view;
            var unit=new GameObject("VCS / passenger intercom"){hideFlags=HideFlags.DontSave};
            unit.SetActive(false);
            mount=unit.transform;
            mount.SetParent(view.transform,false);
            chassis=Shell();button=Switch();
            Hardware(mount,chassis);
            panel=Face(mount,"Passenger terminal",0,0,0,940,440);
            panel.localScale=Vector3.one*Pixel;
            var canvas=panel.gameObject.AddComponent<Canvas>();
            canvas.renderMode=RenderMode.WorldSpace;
            canvas.worldCamera=view;
            canvas.additionalShaderChannels=AdditionalCanvasShaderChannels.TexCoord1|
                AdditionalCanvasShaderChannels.Normal|AdditionalCanvasShaderChannels.Tangent;
            var lcd=Face(panel,"Inlaid route display",0,.0175f/Pixel,ScreenZ/Pixel,2*Width/Pixel,206);
            glass=Line(lcd,0,0,2*Width/Pixel,206,Dark);
            upper=Line(lcd,0,56,736,2,Border);
            lower=Line(lcd,0,-55,736,2,Border);
            condition=Line(lcd,-362,80,7,24,Mint);
            vehicle=Type(lcd,"Carrier",-166,80,352,41,31,Dim,TextAlignmentOptions.MidlineLeft);
            status=Type(lcd,"Crew status",198,80,338,41,31,Mint,TextAlignmentOptions.MidlineRight);
            destination=Type(lcd,"Destination",-236,24,261,53,40,Mint,TextAlignmentOptions.MidlineLeft);
            remaining=Type(lcd,"Range and ETA",137,24,458,53,40,White,TextAlignmentOptions.MidlineRight);
            readout=Type(lcd,"Fix and telemetry",0,-29,732,40,30,Dim);
            readout.fontStyle=FontStyles.Normal;
            feedback=Type(lcd,"Crew intercom",0,-79,738,42,30,White);
            guide=Type(panel,"Function strip",0,-.0401f/Pixel,744,44,28,White);
            guide.fontStyle=FontStyles.Normal;
            guide.rectTransform.localPosition+=Vector3.back*(.0075f/Pixel);
            for(int i=0;i<keys.Length;i++)
            {
                var k=keys[i];
                k.Cap=new GameObject(i==0?"Door switch":"Auxiliary switch").transform;
                k.Cap.SetParent(mount,false);k.Cap.localPosition=KeyCentre(i);
                Hardware(k.Cap,button);
                k.Ink=Face(panel,"Switch legend",0,0,0,317,57);
                k.Ink.localPosition=(KeyCentre(i)+Vector3.forward*Front)/Pixel;
                k.Edge=Line(k.Ink,0,0,317,57,Dark);
                k.Light=Line(k.Ink,-148,0,7,34,Mint);
                k.Label=Type(k.Ink,"Key binding",8,0,275,50,31,White);
                k.Label.fontSizeMin=20;
            }
        }
        static void Set(Key key,string caption,bool enabled,bool ready=false)
        {
            key.Label.text=caption;key.Live=enabled;key.Ready=ready;
        }
        static void Refresh(Unit carrier)
        {
            if(tone!=VcsInterface.Tone)
            {
                tone=VcsInterface.Tone;
                glass.color=Dark;upper.color=lower.color=Border;
                vehicle.color=remaining.color=guide.color=White;
                readout.color=Dim;
            }
            bool direct=VcsJourney.Direct,ready=VcsJourney.Ready,human=VcsJourney.OtherPilot;
            bool rest=VcsJourney.AtRest,tracked=VcsJourney.Tracking,pad=VcsPad.Last&&!VcsDismount.Pointer;
            var commands=new VcsDismount.Legend(pad);
            var air=carrier as Aircraft;
            var ground=carrier as GroundVehicle;
            var body=air?air.rb:ground?ground.rb:null;
            string phase=tracked?VcsJourney.Phase:human?"PLAYER CREW":rest?"PARKED":"UNDER WAY";
            var tint=VcsJourney.Alert||!ready&&VcsJourney.StandBy?Amber:Mint;
            vehicle.text=carrier.definition?carrier.definition.unitName:air?"Helicopter":"Vehicle";
            status.text=phase;status.color=condition.color=tint;
            string motion=body?$"{body.linearVelocity.magnitude*3.6f:0} km/h":"";
            if(air)motion+=$"     {Mathf.Max(0,air.radarAlt):0} m AGL";
            if(tracked)
            {
                var point=VcsJourney.Point;
                var d=point.ToLocalPosition()-carrier.transform.position;
                int bearing=TacticalRules.Bearing(Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg);
                string fix=VcsJourney.Transit?"WP":air?"LZ":"STOP";
                destination.text=fix+(d.x*d.x+d.z*d.z<4?"   HERE":$"   {bearing:000}°");
                destination.color=tint;
                remaining.text=VcsJourney.Relative();
                readout.text=$"X {point.x:0}   Z {point.z:0}      "+motion;
            }
            else
            {
                destination.text=human?air?"PILOT":"DRIVER":"NO ROUTE";destination.color=Dim;
                remaining.text=motion;
                var squad=VcsLink.Local;
                string unit=squad.Spec.Name;
                string slot=VcsRules.Leader(squad)==member?"Leader":$"Member {member+1:00}";
                readout.text=$"{unit}     {slot}     {squad.AliveCount} aboard";
            }
            string hint=ready?(VcsJourney.Phase=="READY TO ROPE"?"Rope ready for descent":"Exit ready for dismount"):
                direct?(VcsJourney.Alert?"Exit blocked. Cancel and choose a new site.":"Wait for the crew signal"):
                VcsJourney.Alert?"Check the route or choose another site":
                VcsJourney.StandBy?"Approaching drop-off. Stand by.":
                VcsJourney.Transit?"Following the existing route":
                human?(rest?"Stopped. Wait for a clear exit.":"U    Request a drop-off from the crew"):
                tracked?"Automatic deployment on arrival":
                rest?"Select a destination or open the doors":"Select a destination or request a stop";
            feedback.text=hint;feedback.color=VcsJourney.Alert||VcsJourney.StandBy||ready?tint:Dim;
            // Each legend labels its physical cap. Do not light a disabled
            // key or suggest that pressing Q directly places a destination.
            Set(keys[0],(commands.MainLive?commands.MainKey+"   ":"")+commands.MainAction,commands.MainLive,ready);
            Set(keys[1],(commands.OtherLive&&VcsDismount.Split?commands.OtherKey+"   ":"")+
                commands.OtherAction,commands.OtherLive);
            string route=commands.RouteKey.Length==0?"":commands.RouteKey+"  Route     ";
            guide.text=route+(pad?"Y    Seats        RB + View    Release":
                VcsSettings.SeatLabel+"   Seats      U   Transport      "+Vcs.ReturnKey+"   Release");
        }
        internal static void Press(int i)
        {
            if(!Visible||(uint)i>=keys.Length)return;
            keys[i].Until=Time.unscaledTime+.14f;
            next=0;
        }
        static void Switches()
        {
            int hover=VcsDismount.Pointer?Pointed():-1;
            for(int i=0;i<keys.Length;i++)
            {
                var k=keys[i];
                bool pressed=Time.unscaledTime<k.Until;
                float z=Mathf.MoveTowards(k.Cap.localPosition.z,pressed?.0022f:0f,
                    Mathf.Min(.06f,Time.unscaledDeltaTime)*.059f);
                k.Cap.localPosition=KeyCentre(i)+Vector3.forward*z;
                k.Ink.localPosition=(k.Cap.localPosition+Vector3.forward*Front)/Pixel;
                bool selected=(hover==i||pressed)&&k.Live;
                k.Label.color=selected||k.Ready?Mint:k.Live?White:Muted;
                k.Light.color=k.Live?pressed?White:Mint:Border;
                var inlay=Dark;inlay.a=105;
                k.Edge.color=selected?VcsInterface.P.Select:inlay;
            }
        }
        internal static int Pointed()
        {
            if(!Visible||!camera)return -1;
            var ray=camera.ScreenPointToRay(Input.mousePosition);
            for(int i=0;i<keys.Length;i++)
            {
                if(!keys[i].Live)continue;
                var cap=keys[i].Cap;
                var plane=new Plane(cap.forward,cap.TransformPoint(Vector3.forward*Front));
                if(!plane.Raycast(ray,out float distance))continue;
                var hit=cap.InverseTransformPoint(ray.GetPoint(distance));
                if(Mathf.Abs(hit.x)<=CapWidth*.5f&&Mathf.Abs(hit.y)<=CapHeight*.5f)return i;
            }
            return -1;
        }
        internal static Rect ProjectedKey(int i)
        {
            if(!Visible||!camera||(uint)i>=keys.Length)return default;
            var cap=keys[i].Cap;
            var min=new Vector2(float.MaxValue,float.MaxValue);var max=-min;
            for(int j=0;j<4;j++)
            {
                var point=cap.TransformPoint(P((j%2-.5f)*CapWidth,(j/2-.5f)*CapHeight,Front));
                var pixel=camera.WorldToScreenPoint(point);
                if(pixel.z<=0)return default;
                var p=new Vector2(pixel.x,Screen.height-pixel.y)/VcsDismount.Scale;
                min=Vector2.Min(min,p);max=Vector2.Max(max,p);
            }
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }
        internal static void Tick(Camera view)
        {
            var s=VcsLink.Local;
            if(!view||!s||!new PersistentID{Id=s.CarrierId}.TryGetUnit(out var carrier)||!carrier)
            {Hide();return;}
            if(!mount||camera!=view)Build(view);
            bool start=!Visible||owner!=s.CarrierId||member!=VcsLink.Index;
            bool pointer=VcsDismount.Pointer;
            if(start)
            {
                owner=s.CarrierId;member=VcsLink.Index;
                lastYaw=Vcs.Yaw;lastPitch=Vcs.Pitch;lagX=lagY=0;
                foreach(var k in keys)k.Until=0;
            }
            // Keep the receiver inside arm's reach. Follow the seat frame
            // through the camera parent, with a small inertial response to
            // head movement. Hold the controls still when using the pointer.
            float decay=Mathf.Exp(-11*Mathf.Min(.1f,Time.unscaledDeltaTime));
            lagX=pointer?0:Mathf.Clamp(lagX*decay-Mathf.DeltaAngle(lastYaw,Vcs.Yaw)*.00044f,-.015f,.015f);
            lagY=pointer?0:Mathf.Clamp(lagY*decay+Mathf.DeltaAngle(lastPitch,Vcs.Pitch)*.00027f,-.005f,.005f);
            lastYaw=Vcs.Yaw;lastPitch=Vcs.Pitch;
            float t=Time.time;
            float bob=pointer?0:Mathf.Sin(t*2.15f)*.0008f+Mathf.Sin(t*(carrier is Aircraft?24f:12f))*.00029f;
            float scale=Mathf.Clamp(view.aspect/.89f,.65f,.91f);
            // Fit between the two passenger readouts, including the cable
            // on the right. Preserve the full-size physical keys at 16:9.
            float safeHalf=(Screen.width*.5f-323f*VcsDismount.Scale)/Mathf.Max(1,Screen.height);
            float fit=Mathf.Clamp(safeHalf/.435f,.53f,1);
            mount.localScale=Vector3.one*(scale*fit);
            mount.localPosition=P(lagX,-.122f+lagY+bob,.28f)*scale;
            mount.localRotation=Quaternion.Euler(22f+lagY*150f,-lagX*95f,lagX*126f);
            // Status and button eligibility must change together. Keep the
            // slower telemetry clock for speed, range and estimated arrival.
            if(start||Time.unscaledTime>=next||pointer!=previousPointer||tone!=VcsInterface.Tone||
               VcsJourney.Phase!=previousPhase||VcsPad.Last!=previousPad)
            {
                previousPointer=pointer;previousPhase=VcsJourney.Phase;previousPad=VcsPad.Last;
                next=Time.unscaledTime+.095f;
                Refresh(carrier);
            }
            if(!mount.gameObject.activeSelf)mount.gameObject.SetActive(true);
            Switches();
        }
    }
}
