using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using TMPro;
namespace NOInfantry.Squads
{
    internal static partial class VcsMotorcycle
    {
        static Squad localTeam;
        static Member rider;
        static MotorbikeView bike;
        static Dash dash;
        internal static bool KeyHot{get;private set;}
        internal static bool ProjectKey(out Vector2 point)
        {
            point=default;
            var cam=VcsView.Camera;
            if(!KeyHot||!cam||dash==null||!dash.Key)return false;
            // Project the head of the key, not the socket or the aim tolerance.
            var p=cam.WorldToScreenPoint(dash.Key.TransformPoint(Vector3.back*.031f));
            if(p.z<=0)return false;
            point=new Vector2(p.x,Screen.height-p.y)/VcsDismount.Scale;
            return true;
        }
        static MotorbikeView FindBike(Member m)
        {
            if(m==null||!m.Part||!m.Owner||!Motorbikes.Is(m.Owner.Spec))return null;
            if(m!=rider||!bike)
            {
                if(rider!=null&&rider!=m)DropView();
                rider=m;localTeam=m.Owner;
                m.Part.TryGetComponent(out bike);
            }
            return bike;
        }
        internal static bool Visible(Member m,Renderer renderer)
        {
            var model=m==rider&&bike?bike:FindBike(m);
            if(!model||!model.bike)return false;
            var frame=model.bike.transform;
            // VcsView masks just the body for the rider camera and restores
            // it after drawing. Preserve the native animated wheel children.
            if(renderer.transform==frame)return dash==null||!dash.Root;
            return renderer.transform.IsChildOf(frame);
        }
        internal static void DropView()
        {
            dash?.Dispose();
            CloseOrders();dash=null;rider=null;bike=null;localTeam=null;looking=0;stalledSince=-1;KeyHot=hidden=false;
        }
        internal static void Camera(Transform pivot,Member m,ref float fov)
        {
            if(orderToken!=0&&(!Application.isFocused||Vcs.Roster||DynamicMap.mapMaximized||VcsView.InMenu||
               VcsDeath.Blocked||VcsLink.Pending||VcsTransport.Menu||VcsDeployment.Open||Time.timeScale<=0))CloseOrders();
            var r=Local;
            if(r==null||m==null||!m.Owner||m.Owner!=VcsLink.Local||m.RuntimeIndex!=r.Index||r.Token==0)
            {
                if(dash!=null||hidden)DropView();
                return;
            }
            var model=FindBike(m);
            if(!model||!model.bike)return;
            Blend(m.Owner,r);
            var feet=VcsLink.Feet;
            var frame=r.Rotation;
            var eye=feet+frame*new Vector3(0,1.505f,.005f);
            var view=Quaternion.Euler(Vcs.Pitch-r.Grade*.70f,Vcs.Yaw,r.Bank*.42f);
            pivot.SetPositionAndRotation(eye,view);
            fov=72+Mathf.Clamp01(Mathf.Abs(r.Speed)/Motorbikes.MaxSpeed)*6;
            // Keep the rider-only detail independent of the spectator model.
            // Anchoring to the same interpolated position avoids MP HUD drift.
            if(dash==null||!dash.Root)
            {
                dash?.Dispose();
                dash=new Dash(m);
                // CameraStateManager may shift the floating origin immediately
                // after this callback. Carry the rider detail with its camera.
                dash.Root.SetParent(pivot,false);
            }
            dash.Root.SetPositionAndRotation(feet,frame);
            dash.Update(r);
            KeyHot=Vector3.Angle(view*Vector3.forward,dash.Key.position-eye)<4.2f;
        }

        sealed class Dash
        {
            internal readonly Transform Root,Key;
            readonly VcsHands.RiderArms arms;
            readonly Renderer[] nearParts;
            readonly Canvas lcd;
            bool shown=true;
            readonly TextMeshProUGUI digits,gear;
            readonly Image power;
            readonly RectTransform bar;
            readonly RectTransform screen;
            static readonly Vector3 PanelAt=new Vector3(0,1.047f,.492f);
            static readonly Quaternion Plane=Quaternion.Euler(43,0,0);
            // The physical dashboard keeps its own LCD palette in all HUD styles.
            static readonly Color light=new Color32(213,234,201,255),green=new Color32(152,206,139,255),
                amber=new Color32(246,192,103,255);
            int kph=-200;
            Ignition previous=(Ignition)255;
            internal Dash(Member m)
            {
                Root=new GameObject("VCS / mounted rider").transform;
                var housing=ModelAssets.MeshObject("Instrument binnacle",Root,PanelAt,
                    ModelAssets.Get("VCS / motorcycle cluster",b=>
                    {
                        b.BevelBox(new Vector3(0,0,.022f),new Vector3(.236f,.096f,.051f),2,.008f);
                        b.BevelBox(new Vector3(-.026f,0,-.004f),new Vector3(.165f,.080f,.012f),1,.004f);
                        b.BevelBox(new Vector3(-.026f,.042f,-.020f),new Vector3(.176f,.009f,.042f),2,.004f);
                        for(int i=-1;i<=1;i+=2)
                        {
                            b.BevelBox(new Vector3(-.026f+i*.084f,0,-.009f),new Vector3(.006f,.079f,.021f),2,.002f);
                            b.Cylinder(new Vector3(.078f*i,-.029f,.017f),new Vector3(.078f*i,-.080f,.046f),.012f,2,12);
                            b.Cylinder(new Vector3(.086f,.032f*i,0),new Vector3(.086f,.032f*i,-.007f),.004f,6,6);
                            b.Box(new Vector3(.086f,.032f*i,-.007f),new Vector3(.006f,.001f,.001f),2);
                        }
                        b.Cylinder(new Vector3(.086f,0,0),new Vector3(.086f,0,-.007f),.023f,1,24);
                        b.Cylinder(new Vector3(.086f,0,-.007f),new Vector3(.086f,0,-.013f),.017f,6,24);
                        b.Cylinder(new Vector3(.086f,0,-.013f),new Vector3(.086f,0,-.015f),.011f,2,20);
                        b.Box(new Vector3(.086f,.020f,-.008f),new Vector3(.002f,.004f,.003f),14);
                        b.Box(new Vector3(.105f,0,-.008f),new Vector3(.004f,.002f,.003f),8);
                        Handlebar.Build(b,PanelAt,Plane);
                    }));
                housing.shadowCastingMode=ShadowCastingMode.Off;
                var panel=housing.transform;
                panel.localRotation=Plane;
                Key=ModelAssets.MeshObject("Starter key",panel,new Vector3(.086f,0,-.014f),
                    ModelAssets.Get("VCS / rider ignition",b=>
                    {
                        b.Cylinder(Vector3.zero,new Vector3(0,0,-.014f),.006f,10,12);
                        b.BevelBox(new Vector3(0,0,-.021f),new Vector3(.013f,.032f,.021f),2,.003f);
                        b.BevelBox(new Vector3(0,.011f,-.031f),new Vector3(.011f,.006f,.003f),8,.001f);
                        for(int j=0;j<4;j++)b.Box(new Vector3(0,-.012f+j*.004f,-.031f),new Vector3(.010f,.0014f,.002f),1);
                    })).transform;
                var obj=new GameObject("Rider LCD",typeof(RectTransform),typeof(Canvas));
                screen=(RectTransform)obj.transform;screen.SetParent(panel,false);
                screen.sizeDelta=new Vector2(308,134);screen.localScale=Vector3.one*.0005f;
                screen.localPosition=new Vector3(-.026f,0,-.011f);
                var canvas=obj.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
                canvas.additionalShaderChannels=AdditionalCanvasShaderChannels.TexCoord1|AdditionalCanvasShaderChannels.Normal|AdditionalCanvasShaderChannels.Tangent;
                Block("LCD",0,0,308,134,new Color32(12,18,14,255));
                Block("Instrument divide",26,-10,2,76,new Color32(82,104,75,255));
                power=Block("Power indicator",127,4,14,14,amber);
                bar=Block("Engine load",-140,51,277,9,green).rectTransform;
                bar.pivot=new Vector2(0,.5f);bar.anchoredPosition=new Vector2(-140,51);
                digits=Text("Speed",-56,-6,166,107,94);
                var unit=Text("Unit",80,-41,101,28,25);
                unit.text="KM/H";
                gear=Text("Drive",74,6,80,54,46);
                gear.color=green;
                arms=new VcsHands.RiderArms(Root,m);
                lcd=canvas;
                nearParts=Root.GetComponentsInChildren<Renderer>(true);
                RenderPipelineManager.beginCameraRendering+=ViewPass;
            }
            // Only the primary rider lens sees the close cockpit. Other
            // cameras retain the unchanged squad model and its normal LOD.
            void ViewPass(ScriptableRenderContext context,UnityEngine.Camera camera)
            {
                if(!Root||!camera||(camera.cullingMask&(1<<Root.gameObject.layer))==0)return;
                bool near=camera==VcsView.Camera;
                if(shown==near)return;
                shown=near;
                foreach(var part in nearParts)if(part)part.forceRenderingOff=!near;
                if(lcd)lcd.enabled=near;
            }
            internal void Dispose()
            {
                RenderPipelineManager.beginCameraRendering-=ViewPass;
                if(Root){Root.gameObject.SetActive(false);Object.Destroy(Root.gameObject);}
            }
            RectTransform Area(string title,float x,float y,float w,float h)
            {
                var a=(RectTransform)new GameObject(title,typeof(RectTransform)).transform;
                a.SetParent(screen,false);a.sizeDelta=new Vector2(w,h);a.anchoredPosition=new Vector2(x,y);
                return a;
            }
            Image Block(string title,float x,float y,float w,float h,Color c)
            {
                var image=Area(title,x,y,w,h).gameObject.AddComponent<Image>();
                image.raycastTarget=false;image.color=c;return image;
            }
            TextMeshProUGUI Text(string title,float x,float y,float w,float h,int size)
            {
                var t=Area(title,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
                t.raycastTarget=false;t.richText=false;t.textWrappingMode=TextWrappingModes.NoWrap;
                t.fontStyle=FontStyles.Bold;t.fontSize=size;t.overflowMode=TextOverflowModes.Truncate;
                t.alignment=TextAlignmentOptions.Midline;t.color=light;
                return t;
            }
            internal void Update(Ride r)
            {
                bool spin=r.Phase==Ignition.Starting;
                bool on=r.Phase==Ignition.Running;
                float t=r.Turn;
                float keyAngle=on?78:spin?Mathf.SmoothStep(0,96,Mathf.InverseLerp(.30f,.65f,t))-
                    Mathf.SmoothStep(0,18,Mathf.InverseLerp(.65f,.8f,t)):0;
                Key.localRotation=Quaternion.Euler(0,0,-keyAngle);
                float hand=spin?Mathf.SmoothStep(0,1,t/.35f)*Mathf.SmoothStep(0,1,(1-t)/.3f):0;
                arms.Place(PanelAt+Plane*(Key.localPosition+Vector3.back*.017f),hand,keyAngle,r.Speed);
                int speed=r.Kph;
                if(speed==kph&&previous==r.Phase&&!spin)return;
                previous=r.Phase;kph=speed;
                int abs=Mathf.Abs(speed);
                power.color=on?green:amber;
                digits.fontSize=abs>=100?76:94;
                digits.text=on?abs.ToString("00"):spin?"88":"--";
                gear.text=on?r.Gear:spin?"8":"";
                bar.localScale=new Vector3(on?.07f+.93f*Mathf.Clamp01(abs/100f):spin?t:0,1,1);
            }
        }
    }

    internal static partial class VcsHands
    {
        internal sealed class RiderArms
        {
            readonly AidArm left,right;
            internal RiderArms(Transform frame,Member m)
            {
                var anchor=new GameObject("Rider eye").transform;
                anchor.SetParent(frame,false);anchor.localPosition=new Vector3(0,1.505f,.005f);
                var relative=new GameObject("Rider contacts").transform;
                relative.SetParent(anchor,false);relative.localPosition=-anchor.localPosition;
                bool tan=FactionUniform.For(m.Owner.Vehicle)==InfantryFactionLook.PALA;
                left=new AidArm(relative,m,tan,false);right=new AidArm(relative,m,tan,true);
            }
            internal void Place(Vector3 key,float reach,float angle,float v)
            {
                var rightGrip=new Vector3(.322f,1.065f,.491f);
                var turn=Quaternion.Euler(0,90,137);
                var throttle=Quaternion.Euler(0,90,137-Mathf.Clamp(v,0,24)*.85f);
                left.Hold(new Vector3(-.322f,1.065f,.491f),Quaternion.identity,turn,.04f);
                var hand=Vector3.Lerp(rightGrip,key,reach)+new Vector3(0,.078f,-.085f)*Mathf.Sin(reach*Mathf.PI);
                right.Hold(hand,Quaternion.identity,Quaternion.Slerp(throttle,Quaternion.Euler(36,12,121+angle*.65f),reach),.055f+.23f*reach);
            }
        }
    }
}
