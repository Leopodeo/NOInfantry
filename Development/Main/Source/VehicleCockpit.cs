using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // Vehicle-local operator hardware. No colliders or network identity are added.
        // Cockpit and screen share one reference frame, including vehicle pitch and roll.
        // Keep only the last hull's driver and operator geometry. Moving
        // through Commander / Driver / Gunner otherwise rebuilds the same
        // large interior and hardware buffers on every station change.
        static Mesh driverCab,operatorCab,commandCab,steering;
        static string geometryKey;
        static void ForgetGeometry()
        {
            if(driverCab)Object.Destroy(driverCab);
            if(operatorCab)Object.Destroy(operatorCab);
            if(steering)Object.Destroy(steering);
            if(commandCab)Object.Destroy(commandCab);
            if(monitorKey)Object.Destroy(monitorKey);monitorKey=null;
            driverCab=operatorCab=commandCab=steering=null;geometryKey=null;
        }
        static void DropControls()
        {
            ForgetGeometry();
            for(int i=0;i<cabSwitches.Length;i++)
            {
                if(cabSwitches[i])Object.Destroy(cabSwitches[i]);
                cabSwitches[i]=null;
            }
            if(cabinet)Object.Destroy(cabinet);
            cabinet=null;CabCoating.Drop();
        }
        static void BuildDesk(Station l)
        {
            CabCoating.Prepare();
            desk=new GameObject("VCS / vehicle controls"){hideFlags=HideFlags.DontSave};
            desk.SetActive(false);
            face=new GameObject("Navigation and crew display").transform;
            face.SetParent(desk.transform,false);face.localPosition=faceOrigin;face.localRotation=faceTilt;
            bool driver=l.Role==VehicleSeat.Driver;
            var series=Series(l.Unit.definition as VehicleDefinition);
            string key=l.Unit.definition.jsonKey??l.Unit.definition.name;
            if(geometryKey!=key){ForgetGeometry();geometryKey=key;}
            bool commander=l.Role==VehicleSeat.Commander;
            shellMesh=driver?driverCab:commander?commandCab:operatorCab;
            var frame=new CabFrame(series,key,l.Role);
            if(!shellMesh)
            {
                shellMesh=frame.Dashboard(driver,IsArmored(l));
                if(driver)driverCab=shellMesh;else if(commander)commandCab=shellMesh;else operatorCab=shellMesh;
            }
            Surface(face,shellMesh);
            var fitting=frame.Fitting;
            MountCabControls(l,fitting);
            terminal=new CabTerminal(frame);
            if(driver)
            {
                wheel=new GameObject("Steering yoke").transform;
                wheel.SetParent(face,false);wheel.localPosition=CabWheelCenter;
                if(!steering)steering=new CabFrame(series,key).Yoke();
                wheelMesh=steering;
                Surface(wheel,wheelMesh);
            }
        }
        static void Surface(Transform t,Mesh mesh)
        {
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial=CabMaterial;
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
        }

        const float ScreenW=820,ScreenH=428;
        static readonly Rect chart=new Rect(126,46,338,338);
        static Vector2 chartCursor=chart.center;
        static float span=15000;
        static List<VcsDatalink.Contact> PlotReports()=>
            VcsDatalink.MonitorContacts(mine.Unit,mine.Unit.transform.position+Vector3.up*2);
        // Function indexes keep the same meaning on both the controller and
        // the hardware. These rectangles are legends, never touchscreen keys.
        static readonly int[] keyRows={0,1,2,3,4,8,7,5,9,10,11,6};
        static readonly Rect[] switches=System.Array.ConvertAll(keyRows,k=>
            new Rect(k<6?3:699,29+64*(k%6),118,50));
        static Rect Face()
        {
            var c=VcsView.Camera;if(!c||!face)return default;
            Vector3 Corner(float x,float y)=>c.WorldToScreenPoint(face.TransformPoint(
                new Vector3(x*faceSize.x*.5f,y*faceSize.y*.5f,GlassZ)));
            var tl=Corner(-1,1);var tr=Corner(1,1);var bl=Corner(-1,-1);var br=Corner(1,-1);
            if(tl.z<=.01f||tr.z<=.01f||bl.z<=.01f||br.z<=.01f)return default;
            return Rect.MinMaxRect(Mathf.Max(tl.x,bl.x),Screen.height-Mathf.Min(tl.y,tr.y),
                Mathf.Min(tr.x,br.x),Screen.height-Mathf.Max(bl.y,br.y));
        }
        static Vector2 CursorPoint(Rect display)
        {
            if(stickPointer)return screenChoice<0?chartCursor:switches[screenChoice].center;
            var camera=VcsView.Camera;
            if(!face||!camera)return new Vector2(-1,-1);
            var ray=camera.ScreenPointToRay(Input.mousePosition);
            var a=face.InverseTransformPoint(ray.origin);
            var d=face.InverseTransformDirection(ray.direction);
            if(d.z<.05f)return new Vector2(-1,-1);
            var local=a+d*((GlassZ-a.z)/d.z);
            return new Vector2((.5f+local.x/faceSize.x)*ScreenW,(.5f-local.y/faceSize.y)*ScreenH);
        }
        static bool Available(int i)
        {
            if(operatorPage)return OperatorAvailable(i);
            if(systemsPage&&SystemKey(i))return SystemKeyEnabled(i);
            if(i<=2&&Crewed(mine.Unit,(VehicleSeat)(i+1)))return false;
            return i switch
            {
                0=>mine.Mounts.Length!=0,1=>true,2=>mine.Mounts.Length!=0,
                3=>mine.Helm&&!Handling(mine.Ground),4=>ManualStation,
                5=>true,6=>!systemsPage||mine.Weapons&&mine.Mounts.Length>1,
                7=>BrakeAuthority&&!Handling(mine.Ground),8=>true,9=>true,10=>true,11=>!FireDesk(mine)||mine.Weapons,_=>false
            };
        }

        static int MoveFocus(int current,int dx,int dy)
        {
            // The first row has three seats, the remaining rows two
            // switches. Move spatially and skip unavailable controls.
            Vector2 origin=current<0?chartCursor:switches[current].center;
            int choice=current;
            float best=float.MaxValue;
            for(int i=0;i<switches.Length;i++)
            {
                if(i==current||!Available(i))continue;
                var delta=switches[i].center-origin;
                float step=delta.x*dx+delta.y*dy;
                float drift=Mathf.Abs(delta.x*dy-delta.y*dx);
                if(step<=0||dy!=0&&current>=0&&drift>25)continue;
                float cost=step*step+drift*drift*.85f;
                if(cost>=best)continue;
                best=cost;choice=i;
            }
            if(current<0&&choice<0)return Mathf.Clamp((int)Seat-1,0,2);
            return choice;
        }
        static void Halt()
        {
            if(!Active||!mine.Helm||!mine.Ground)return;
            mine.Park();
            ToggleConsole(false);Vcs.Notify("Brake held. Release PARK or select AI drive.");
        }
        static void ConsoleInput()
        {
            // A stationary desktop pointer over a physical switch must never
            // eat D-pad or stick navigation on the center display.
            bool move=!mapPressed&&VcsPad.Move.sqrMagnitude>.04f;
            bool step=!mapPressed&&(VcsPad.Right||VcsPad.Left||VcsPad.Up||VcsPad.Down);
            if(Input.GetMouseButtonDown(0)||Mathf.Abs(Input.mouseScrollDelta.y)>.01f||
                Mathf.Abs(Input.GetAxisRaw("Mouse X"))+Mathf.Abs(Input.GetAxisRaw("Mouse Y"))>.01f)
                stickPointer=false;
            else if(move||step)stickPointer=true;
            if(!mapPressed&&!stickPointer)
            {
                if(reaching&&monitor!=null&&monitor.AcceptPointer())return;
                if(terminal!=null&&terminal.AcceptPointer())return;
            }
            var display=Face();if(display.width<1||display.height<1){CancelPan();return;}
            if(move)
            {
                stickPointer=true;screenChoice=-1;
                chartCursor+=new Vector2(VcsPad.Move.x,-VcsPad.Move.y)*Time.unscaledDeltaTime*282f;
                chartCursor.x=Mathf.Clamp(chartCursor.x,chart.x+3,chart.xMax-3);
                chartCursor.y=Mathf.Clamp(chartCursor.y,chart.y+3,chart.yMax-3);
            }
            if(step)
            {
                stickPointer=true;
                int side=VcsPad.Left?-1:VcsPad.Right?1:0;
                screenChoice=MoveFocus(screenChoice,side,side!=0?0:VcsPad.Up?-1:1);
            }
            var cursor=CursorPoint(display);
            int hit=stickPointer?screenChoice:HardwareIndex(Input.mousePosition);
            CabFocus(hit>=0?keyRows[hit]:hit);
            if(drivePage||systemsPage)CancelPan();
            else if((mapPressed||hit==-1||Down(KeyCode.Home))&&
                MapInput(chart,cursor,false,Input.GetMouseButtonDown(0),Input.GetMouseButton(0),Input.mouseScrollDelta.y))return;
            if(hit==-4||hit==-5)
            {
                float scroll=Input.mouseScrollDelta.y;
                if(Mathf.Abs(scroll)>.01f||Input.GetMouseButtonDown(0))
                    TurnDial(hit==-4,scroll);
                return;
            }
            if(!Input.GetMouseButtonDown(0)&&!VcsPad.Confirm)return;
            if(hit==-2){BrakeSelector();return;}
            if(hit==-3){if(ManualStation)ToggleWeapons();else CabCue(denied:true);return;}
            if(hit<0)
            {
                if(!drivePage&&!systemsPage&&chart.Contains(cursor))ChartClick(cursor);
                return;
            }
            PressSwitch(hit);
        }
        static void PressSwitch(int i)
        {
            if((uint)i>=(uint)keyRows.Length||(!console&&!overlayPointer)||!Active||Pending)return;
            if(!overlayPointer)CabPress(keyRows[i]);
            if(!Available(i))
            {
                if(systemsPage&&(RearPage||PickupPage||ServicePage)&&SystemKey(i))CrewFeedback(false,SystemHint());
                else CabCue(denied:true);
                return;
            }
            if(operatorPage){OperatorSwitch(i);return;}
            if(i==5)
            {
                systemsPage=!systemsPage;
                if(systemsPage){systems??=new CabSystems(mine);missionIndex=rangeStep=0;}
                ChooseSystemsTab(0);
                nextPaint=0;CabCue();
                return;
            }
            if(systemsPage&&SystemKey(i)){SwitchSystems(i);return;}
            if(i==11)
            {
                systemsPage=false;
                if(FireDesk(mine))SetOperatorPage(true);
                else{drivePage=!drivePage;CabCue();}
                return;
            }
                switch(i)
                {
                    case 0:case 1:case 2:
                        var seat=(VehicleSeat)(i+1);
                        if(seat==Seat)ToggleConsole(false);
                        else Take(mine.Unit,seat);
                        break;
                    case 3:ToggleDrive();break;
                    case 4:ToggleWeapons();break;
                    case 6:StepScale(span>=80000?-6:1);CabCue();break;
                    case 7:BrakeSelector();break;
                    case 8:ToggleConsole(false);if(DynamicMap.i)DynamicMap.i.Maximize();break;
                    case 9:Release();break;
                    case 10:ToggleConsole(false);break;
                }
        }

        static bool Contact(Unit u,out Vector3 point)
        {
            if(u&&(u is Building||ArtilleryDesk&&u.NetworkHQ!=mine.Unit.NetworkHQ))return Report(mine,u,out point);
            point=default;
            var hq=mine.Unit.NetworkHQ;
            if(!hq||!u||u.disabled||u==mine.Unit||!u.definition||
                !(u is GroundVehicle||u is Aircraft)||
                u.NetworkHQ!=hq&&(hq.trackingDatabase==null||!NativeContacts.KnownEnemy(hq,u))||
                !hq.TryGetKnownPosition(u,out var p)||
                u.TryGetComponent<Squad>(out var s)&&s.Mode==SquadMode.Carried)return false;
            point=p.ToLocalPosition();
            return !VcsGrenades.Blocked(mine.Unit.transform.position+Vector3.up*2,point);
        }
        static Vector2 ToChart(Vector3 at)
        {
            return MapPixel(chart,at,0);
        }
        static void ChartClick(Vector2 pixel)
        {
            var v=mine.Ground;
            if(!v)return;
            if(RouteModifier){DrivePick(pixel);return;}
            if(operatorPage){OperatorClick(pixel);return;}
            float best=15*15;
            Unit selected=null;
            foreach(var report in PlotReports())
            {
                var u=report.Unit;
                // Do not steer toward a visible hostile just because this mount
                // cannot engage it. RouteModifier above is the explicit override.
                if(report.Friendly||report.LastKnown)continue;
                var p=report.Point;
                float cost=(ToChart(p)-pixel).sqrMagnitude;
                if(cost>=best)continue;
                best=cost;selected=u;
            }
            if(PickHistoricalPoint(pixel,best))return;
            if(selected)
            {
                if(!mine.Weapons||!Report(mine,selected,out _))
                {Vcs.Notify("Contact incompatible with this station");CabCue(denied:true);return;}
                // A contact pick never becomes a driver destination and it
                // leaves the operator in the same display and viewing mode.
                SelectMark(selected,default);
                return;
            }
            DrivePick(pixel);
        }
    }
}
