using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static CabTerminal terminal;
        static Vector3 SightTray=>new(.547f,.012f,.702f);

        // A world-space LCD. All labels are built on acquisition, before the
        // optic excludes the crew room from its camera. Nothing is painted on
        // the player's HUD. Retain the vertices and strings between samples.
        sealed class CabLCD
        {
            internal readonly RectTransform Screen;
            internal readonly VehicleGlassInk Plot;
            readonly Canvas canvas;
            readonly CanvasGroup group;
            readonly TextMeshProUGUI[] fields;
            int row;

            internal CabLCD(string name,Transform root,Vector3 position,Quaternion angle,int width,int height,int count)
            {
                var obj=new GameObject(name,typeof(RectTransform),typeof(Canvas),typeof(CanvasGroup));
                Screen=(RectTransform)obj.transform;
                Screen.SetParent(root,false);
                Screen.localPosition=position;Screen.localRotation=angle;
                Screen.sizeDelta=new Vector2(width,height);Screen.localScale=Vector3.one/2000f;
                canvas=obj.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
                canvas.additionalShaderChannels=AdditionalCanvasShaderChannels.TexCoord1|
                    AdditionalCanvasShaderChannels.Normal|AdditionalCanvasShaderChannels.Tangent;
                group=obj.GetComponent<CanvasGroup>();group.interactable=group.blocksRaycasts=false;
                RectTransform Layer(string part)
                {
                    var r=(RectTransform)new GameObject(part,typeof(RectTransform)).transform;
                    r.SetParent(Screen,false);r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
                    r.sizeDelta=Screen.sizeDelta;
                    return r;
                }
                Plot=Layer("Graticule").gameObject.AddComponent<VehicleGlassInk>();
                Plot.raycastTarget=false;
                fields=new TextMeshProUGUI[count];
                for(int i=0;i<fields.Length;i++)
                {
                    var text=Layer("Legend").gameObject.AddComponent<TextMeshProUGUI>();
                    text.raycastTarget=text.richText=false;
                    text.textWrappingMode=TextWrappingModes.NoWrap;
                    text.fontStyle=FontStyles.Bold;text.overflowMode=TextOverflowModes.Truncate;
                    text.enableAutoSizing=true;text.enabled=false;
                    fields[i]=text;
                }
                canvas.enabled=false;
            }

            internal bool On=>canvas.enabled;
            internal bool Illuminate(Camera eye,bool visible)
            {
                visible=visible&&eye&&CanSeeVideo(eye,Screen);
                if(visible!=canvas.enabled)canvas.enabled=visible;
                if(visible&&Mathf.Abs(group.alpha-GlassIntensity)>.001f)group.alpha=GlassIntensity;
                return visible;
            }
            internal void Begin(Color32 glass)
            {
                row=0;Plot.BeginPlot();
                if(glass.a!=0)Plot.RectAt(0,0,Screen.sizeDelta.x,Screen.sizeDelta.y,glass);
            }
            internal void End()
            {
                Plot.EndPlot();
                for(int i=row;i<fields.Length&&fields[i].enabled;i++)fields[i].enabled=false;
            }

            // Coordinates use the same top-left reference as VehicleGlassInk.
            internal void Label(float x,float y,float width,string value,int size,Color32 ink,
                TextAlignmentOptions align=TextAlignmentOptions.Midline)
            {
                var label=fields[row++];
                if(!label.enabled)label.enabled=true;
                var r=label.rectTransform;
                float h=size*1.38f;
                var pos=new Vector2(x,-y+h*.5f);
                var extent=new Vector2(width,h);
                if(r.anchoredPosition!=pos)r.anchoredPosition=pos;
                if(r.sizeDelta!=extent)r.sizeDelta=extent;
                if(label.alignment!=align)label.alignment=align;
                if(label.fontSizeMax!=size){label.fontSizeMin=size*.70f;label.fontSizeMax=size;label.fontSize=size;}
                if(label.color!=(Color)ink)label.color=ink;
                if(label.text!=value)label.text=value;
            }
        }

        // There is one terminal per local seat. A page is local to this
        // instrument. Merely looking at it never changes the main display,
        // driver, selected store, targeting authority or native AI state.
        sealed partial class CabTerminal
        {
            enum Page { Defence, Identification, Artillery, Armour, Bay, Supply, March }
            enum Key { Page, Hull, Rear, Limit, Stores, FCS, Nav, Cycle, Manual, Auto, Platoon,
                Filter, Radius, Tracks, Next, Clear, Size, Cease, Manifest, Pickup, Lower, Raise,
                Deploy, Condition, Service, Mobility, Drive }
            readonly CabLCD mission,pod,ocularCue;
            readonly Quaternion eyepieceTurn;
            readonly int eyeCount;
            bool eyeHot,eyeLit;
            readonly Key[] issued=new Key[6];
            readonly float[] travel=new float[9];
            readonly Page[] pages=new Page[6];
            int pageCount,slot,hover=-1,press=-1,hoverFrame=-1;
            float nextPanel,nextPod,release;
            Squad shownSection;
            Page Current=>pages[slot];
            bool ProgramActive=>volleyActive||mine.Order?.Salvo?.Running==true;
            bool HasFcs=>mine.Weapons&&FireDesk(mine);
            bool CanStep=>mine.Weapons&&mine.Mounts.Length>1&&!LaserStation(mine);

            internal CabTerminal(CabFrame frame)
            {
                var fitting=frame.Fitting;
                eyeCount=frame.Eyecups;
                if(eyeCount!=0)
                {
                    eyepieceTurn=Quaternion.AngleAxis(frame.SideCant,Vector3.up);
                    ocularCue=new CabLCD("Sight access",desk.transform,
                        SightTray+eyepieceTurn*new Vector3(0,-.035f,-.1045f),eyepieceTurn,264,44,1);
                }
                quadrant=fitting==CabFitting.Quadrant;
                if(fitting==CabFitting.Driver){route=DashLCD(-1);task=DashLCD(1);}
                else grips=new CabLCD("Thumb switches",face,new Vector3(0,GripY,GripZ),Quaternion.identity,1320,32,2);
                if(fitting==CabFitting.Selectors)
                    bank=new CabLCD("Weapon channel windows",desk.transform,
                        BankRack+BankYaw*new Vector3(.026f,0,-.0488f),BankYaw,316,472,12);
                if(fitting!=CabFitting.Driver)
                    mission=new CabLCD("Mission repeater",desk.transform,
                        ScopeRack+ScopeAngle*new Vector3(0,ScopeMiddle,ScopeGlassZ),ScopeAngle,456,442,22);
                pod=new CabLCD("Drive repeater",face,new Vector3(PodX,PodY,PodGlassZ),
                    Quaternion.identity,162,112,6);
            }

            void FitPages()
            {
                bool air=AirDesk||systems.Role=="RADAR"||systems.Role=="FIRE CONTROL";
                bool indirect=ArtilleryDesk||systems.Strategic||systems.Role=="MLRS"||systems.Role=="ARTILLERY";
                if(air)
                {
                    pages[pageCount++]=Page.Defence;
                    if(AirDesk&&mine.Mounts.Length!=0)pages[pageCount++]=Page.Identification;
                }
                else if(indirect)pages[pageCount++]=Page.Artillery;
                // The commander of a carrier monitors embarkation first. A
                // gunner starts on the weapon repeater but can still see the bay.
                bool bay=systems.Seats>0;
                bool first=bay&&mine.Role==VehicleSeat.Commander;
                if(first)pages[pageCount++]=Page.Bay;
                if(systems.Service!=null)pages[pageCount++]=Page.Supply;
                if(mine.Mounts.Length!=0&&!indirect)pages[pageCount++]=Page.Armour;
                if(bay&&!first)pages[pageCount++]=Page.Bay;
                pages[pageCount++]=Page.March;
            }

            internal void Update()
            {
                if(systems==null||!mine.Ground)return;
                float now=Time.unscaledTime;
                if(!console||hoverFrame<Time.frameCount-1)hover=-1;
                if(now>=release)press=-1;
                for(int i=mission==null?4:0;i<(bank==null?6:9);i++)
                {
                    float d=i==press?.004f:i==hover?.0012f:0;
                    if(travel[i]==d)continue;
                    float speed=d>travel[i]?.19f:.061f;
                    travel[i]=Mathf.MoveTowards(travel[i],d,Time.unscaledDeltaTime*speed);
                    var axis=i<4?KeyAngle*Vector3.forward:i>=6?BankAngle*Vector3.forward:Vector3.forward;
                    cabParts[i+TaskKeys].localPosition=CabPivot(i+TaskKeys)+axis*travel[i];
                }
                bool live=!DynamicMap.mapMaximized&&!VcsView.InMenu;
                var eye=VcsView.Camera;
                TickBank(live,eye,now);
                TickRoad(live,eye,now);
                TickGrips(live,eye);
                if(ocularCue!=null)
                {
                    bool lit=ocularCue.Illuminate(eye,live&&transition<.80f);
                    bool hot=hover==11;
                    if(lit&&(!eyeLit||hot!=eyeHot))
                    {
                        ocularCue.Begin(hot?screenGreen:black);
                        ocularCue.Label(1,21,262,hot?"ENTER SIGHT":"OPTICAL SIGHT",23,hot?black:grey);
                        ocularCue.End();
                    }
                    eyeLit=lit;eyeHot=hot;
                }
                if(mission!=null)
                {
                    if(!mission.Illuminate(eye,live&&transition<.80f))nextPanel=0;
                    else if(now>=nextPanel)
                    {
                        if(pageCount==0)FitPages();
                        PaintPage();
                        nextPanel=now+(Current==Page.Defence?.128f:.10f);
                    }
                }
                if(!pod.Illuminate(eye,live))nextPod=0;
                else if(now>=nextPod)
                {
                    PaintDrive();
                    nextPod=now+.10f;
                }
            }

            internal Vector3 OcularAt(int i)=>SightTray+eyepieceTurn*
                new Vector3(eyeCount==2?(i==0?-.044f:.044f):0,.044f,-.1314f);

            // Hit testing is against each real, angled key face. No colliders,
            // raycasts into the game world or clickable text overlays.
            internal int Index(Vector3 pixel)
            {
                var cam=VcsView.Camera;
                if(!cam||!face||!desk)return -1;
                var ray=cam.ScreenPointToRay(pixel);
                if(grips!=null&&grips.On&&reaching)
                {
                    int hit=GripIndex(ray);
                    if(hit>=0)return hit;
                }
                if(pod.On)
                {
                    var a=face.InverseTransformPoint(ray.origin);
                    var d=face.InverseTransformDirection(ray.direction);
                    if(d.z>.08f&&a.z<PodKeyZ)
                    {
                        var hit=a+d*((PodKeyZ-a.z)/d.z);
                        for(int i=0;i<2;i++)
                        {
                            var delta=hit-DriveKey(i);
                            if(Mathf.Abs(delta.x)<.020f&&Mathf.Abs(delta.y)<.015f)return 4+i;
                        }
                    }
                }
                if(eyeLit)
                {
                    var normal=eyepieceTurn*Vector3.forward;
                    var originInDesk=desk.transform.InverseTransformPoint(ray.origin);
                    var aim=desk.transform.InverseTransformDirection(ray.direction);
                    float dz=Vector3.Dot(aim,normal);
                    float radius=eyeCount==2?.041f:.066f;
                    if(dz>.1f)for(int n=0;n<eyeCount;n++)
                    {
                        var center=OcularAt(n);
                        float t=Vector3.Dot(center-originInDesk,normal)/dz;
                        if(t>0&&(originInDesk+aim*t-center).sqrMagnitude<radius*radius)return 11;
                    }
                }
                if(route!=null)
                {
                    int hit=RoadIndex(ray);
                    if(hit>=0)return hit;
                }
                if(bank!=null&&bank.On)
                {
                    int hit=BankIndex(ray);
                    if(hit>=0)return hit;
                }
                if(mission==null||!mission.On)return -1;
                var q=Quaternion.Inverse(ScopeAngle);
                var from=q*(desk.transform.InverseTransformPoint(ray.origin)-ScopeRack);
                var axis=q*desk.transform.InverseTransformDirection(ray.direction);
                if(axis.z<.08f||from.z>=ScopeKeyZ)return -1;
                var key=from+axis*((ScopeKeyZ-from.z)/axis.z);
                for(int i=0;i<4;i++)
                {
                    var delta=key-ScopeKey(i);
                    if(Mathf.Abs(delta.x)<.027f&&Mathf.Abs(delta.y)<.0187f)return i;
                }
                return -1;
            }

            internal bool AcceptPointer()
            {
                if(!console||systems==null||!Active||!mine.Ground)return false;
                int index=Index(Input.mousePosition);
                hoverFrame=Time.frameCount;
                if(index!=hover){hover=index;nextPanel=nextPod=nextBank=nextRoad=0;}
                if(index<0)
                {
                    if(mission==null||!mission.On||Current!=Page.Defence)return false;
                    return ScopePointer();
                }
                CabFocus(-1);
                if(!Input.GetMouseButtonDown(0))return true;
                press=index;release=Time.unscaledTime+.126f;
                Press(index);
                return true;
            }

            // Validate the actual label that the player clicked. If the pilot,
            // squad or remote operator changes between display and click, never
            // reinterpret that click as the new function of a multifunction key.
            internal void Press(int i)
            {
                if((uint)i>13||!console||!Active||systems==null||!mine.Ground)return;
                if(i>=12){PressGrip(i);return;}
                if(i==11)
                {
                    if(!eyeLit||lens==null||Pending||ProgramActive)
                    {Deny("Sight unavailable while this station is busy.");return;}
                    EnterOptic();
                    return;
                }
                if(i>=9){PressRoad(i);return;}
                if(i>=6){PressBank(i-6);return;}
                if(i<4?(mission==null||!mission.On):!pod.On)return;
                nextPanel=nextPod=nextPaint=0;
                var command=issued[i];
                if(Pending||command!=Function(i))
                {Deny("Station changed. Check the key legend.");return;}
                if(command==Key.Page){slot=(slot+1)%pageCount;CabCue();return;}
                if(command==Key.Filter){filter=(filter+1)%3;CabCue();return;}
                if(command==Key.Radius){range=(range+(RouteModifier?3:1))%4;CabCue();return;}
                if(command==Key.Cease)
                {
                    if(mine.Order?.Salvo?.Running==true){EndSalvo(mine,"CEASED");CabCue();}
                    else Deny("Programme complete.");
                    return;
                }
                if(ProgramActive){Deny("Finish or cancel the current firing programme first.");return;}
                switch(command)
                {
                    case Key.Hull: Main(0);break;
                    case Key.Mobility: Main(1);break;
                    case Key.Condition: Main(2,"CONDITION");break;
                    case Key.Stores: Main(2,"STORES");break;
                    case Key.Tracks: Main(2,"TRACKS");break;
                    case Key.Service: Main(2,"SERVICE");break;
                    case Key.Platoon: Main(2,"PLATOON");break;
                    case Key.Pickup: Main(2,"PICKUP");break;
                    case Key.Manifest: Main(2,"MANIFEST");break;
                    case Key.Rear:
                        bool previous=systemsPage&&systemsTab==1&&rearView;
                        Main(1,null,!previous);break;
                    case Key.FCS: SetOperatorPage(true);break;
                    case Key.Nav:
                        if(operatorPage)SetOperatorPage(false);
                        else {systemsPage=drivePage=false;CabCue();}
                        break;
                    case Key.Limit:
                        if(mine.Waiting!=0){Deny("Waiting for the driver.");break;}
                        CrewAction((byte)(SetLimit+(mine.Limiter+1)%limits.Length));break;
                    case Key.Auto:case Key.Manual:ToggleWeapons();break;
                    case Key.Drive:ToggleDrive();break;
                    case Key.Cycle:NextWeapon(RouteModifier?-1:1);break;
                    case Key.Next:case Key.Clear:case Key.Size:
                        if(!operatorPage)SetOperatorPage(true);
                        if(operatorPage)PressSwitch(command==Key.Size?4:command==Key.Next?2:3);
                        break;
                    case Key.Raise:case Key.Lower:case Key.Deploy:
                        if(!mine.Helm||mine.Waiting!=0||!ReferenceEquals(shownSection,GroundTransport.Passenger(mine.Ground)))
                        {Deny("Bay assignment changed. Check the manifest.");break;}
                        if(Main(2,"MANIFEST",false,false))
                        {
                            int key=command==Key.Deploy?8:6;
                            if(SystemKeyEnabled(key))SwitchSystems(key);
                            else Deny(SystemHint());
                        }
                        break;
                }
            }

            static void Deny(string reason)
            {
                CabCue(denied:true);Vcs.Notify(reason);
            }

            static bool Main(int tab,string detail=null,bool rear=false,bool sound=true)
            {
                int page=detail==null?0:System.Array.IndexOf(systems.Pages,detail);
                if(page<0){Deny("Equipment unavailable at this station.");return false;}
                CancelPan();
                if(operatorPage)SetOperatorPage(false);
                else if(sound)CabCue(rear?"VehicleCamera":"VehicleKey");
                drivePage=false;systemsPage=true;missionIndex=page;
                ChooseSystemsTab(tab);rearView=rear;
                return true;
            }

            Key Function(int i)
            {
                if(i==4)return Key.Rear;
                if(i==5)return mine.Helm?Key.Limit:Key.Hull;
                if(i==0)return pageCount>1?Key.Page:Key.Platoon;
                Key fire=HasFcs?operatorPage?Key.Nav:Key.FCS:Key.Hull;
                switch(Current)
                {
                    case Page.Defence:
                        return i==1?Key.Radius:i==2?Key.Filter:HasFcs?fire:Key.Tracks;
                    case Page.Identification:
                        return i==1?fire:i==2?!HasFcs?Key.Tracks:CanStep?Key.Cycle:Key.Next:
                            HasFcs&&mine.Order!=null?Key.Clear:ManualStation?
                            mine.Input.AutoGun?Key.Manual:Key.Auto:Key.Condition;
                    case Page.Armour:
                        return i==1?fire:i==2?CanStep?Key.Cycle:Key.Stores:
                            ManualStation?mine.Input.AutoGun?Key.Manual:Key.Auto:Key.Condition;
                    case Page.Artillery:
                        if(i==1)return fire;
                        if(i==2)return HasFcs&&!MultipleMissiles&&SalvoControl(mine)?Key.Size:
                            CanStep?Key.Cycle:mine.Mounts.Length!=0?Key.Stores:Key.Mobility;
                        return mine.Order?.Salvo?.Running==true?Key.Cease:!HasFcs?Key.Condition:
                            mine.Order!=null?Key.Clear:Key.Next;
                    case Page.Bay:
                        if(i==1)return Key.Manifest;
                        if(i==2)return !mine.Helm?Key.Mobility:GateOpen?Key.Raise:Key.Lower;
                        return !mine.Helm?Key.Hull:!systems.Section?Key.Pickup:Key.Deploy;
                    case Page.Supply:
                        return i==1?Key.Service:i==2?Key.Condition:Key.Platoon;
                    default:
                        return i==1?Key.Mobility:i==2?Key.Condition:mine.Helm?Key.Drive:
                            pageCount>1?Key.Platoon:Key.Hull;
                }
            }
        }
    }
}
