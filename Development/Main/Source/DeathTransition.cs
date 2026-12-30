using System;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    // A client may see the reliable replacement lease before it sees the
    // old soldier's hit or the transport's destruction. The server sends a
    // small token-bound warning on that same reliable channel first. Damage
    // and lease acquisition remain entirely under the existing authority.
    internal static class VcsDeath
    {
        const byte Fall=140;
        const float Hold=3f, Fade=.47f, MaximumHold=5f;
        static uint soldierToken,vehicleToken;
        static float started,uncover,deadline;
        static bool active,switched,retried,positionKnown;
        static int cleared=-1;
        static Squad team;
        static GlobalPosition here;
        static Quaternion facing;
        static GameObject canvas;
        static Image veil;

        // A time limit is essential even with simultaneous crew losses and
        // a delayed server response. Never gate controls on a network reply.
        static bool Render=>!GameManager.IsHeadless&&!Application.isBatchMode&&
            SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null;
        internal static bool Blocked=>active&&Time.unscaledTime<deadline;
        internal static VcsInput Neutral()=>new VcsInput{Yaw=Vcs.Yaw,Pitch=Vcs.Pitch,Slot=VcsKit.Slot};

        static bool Fell(Squad s,int i)
        {
            if(!s||!s.Vehicle||s.Vehicle.disabled)return true;
            if(s.Members==null||(uint)i>=s.Members.Length)return false;
            var m=s.Members[i];
            return m!=null&&!VcsMedicalEvac.Transferred(m)&&(!m.Part||m.Part.hitPoints<=0||m.Model==null||m.Model.Dead||VcsMedical.Down(m));
        }
        static void Send(INetworkPlayer peer,uint token,bool vehicle)
        {
            if(peer==null||token==0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
            SquadNet.SendAuthenticated(peer,Fall,new[]{(byte)token,(byte)(token>>8),(byte)(token>>16),
                (byte)(token>>24),(byte)(vehicle?1:0)});
        }
        internal static void Check(INetworkPlayer peer,Squad s,int i,uint token)
        {
            if(peer!=null&&Fell(s,i))Send(peer,token,false);
        }
        internal static void CheckVehicle(INetworkPlayer peer,Unit u,uint token)
        {
            if(!u||u.disabled)Send(peer,token,true);
        }
        internal static bool Message(InfantryPacket packet)
        {
            if(packet.Kind!=Fall)return false;
            var d=packet.Data;
            if(d==null||d.Length!=5||d[4]>1)return true;
            uint token=BitConverter.ToUInt32(d,0);
            bool vehicle=d[4]!=0;
            // A stale notification must never mask a new player assignment.
            if(token!=0&&token==(vehicle?VcsVehicle.StationToken:VcsLink.Assignment(VcsLink.Local)))
                Begin(token,vehicle);
            return true;
        }
        internal static void Lost(Squad s,int i)
        {
            if(Fell(s,i))Begin(VcsLink.Assignment(s),false);
        }
        internal static void VehicleLost(Unit u)
        {
            if(!u||u.disabled)Begin(VcsVehicle.StationToken,true);
        }

        static void Begin(uint token,bool vehicle)
        {
            if(cleared==Time.frameCount||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
            if(token!=0&&token==(vehicle?vehicleToken:soldierToken))return;
            if(token==0&&active)return;
            if(vehicle)vehicleToken=token;else soldierToken=token;
            float now=Time.unscaledTime;
            if(!Blocked)
            {
                started=now;
                var manager=CameraStateManager.i;
                positionKnown=Render&&manager&&manager.mainCamera&&manager.currentState!=null;
                if(positionKnown)manager.GetCameraPosition(out here,out facing);
                team=VcsLink.Local;
            }
            else if(!team)team=VcsLink.Local;
            active=true;switched=retried=false;
            uncover=Mathf.Min(started+MaximumHold,now+Hold);
            deadline=uncover+Fade;

            // Clear input state once per casualty, before a new lease can
            // inherit a release, a menu click or an in-progress reload.
            Vcs.Current=Neutral();
            Vcs.Roster=false;
            // A reliable fall notice can arrive between Update and the
            // vehicle release. Close local controls on that very frame.
            // Keep the host lease intact for the survivor handoff.
            VcsVehicle.PauseForDeath();
            VcsTransport.CloseForDeath();
            VcsScout.CloseForDeath();
            if(!Render)return;
            VcsDeployment.CancelForDeath();
            VcsManifest.Cancel();
            VcsManifest.ClearSelection();
            VcsPad.Reset();VcsFirePanel.Close();VcsDismount.Close();
            VcsCannonLoad.Clear();VcsDirectLoad.Clear();VcsTube.Clear();VcsLanyard.Clear();
            if(DynamicMap.mapMaximized&&DynamicMap.i)DynamicMap.i.Minimize();
            Mask(1);
        }

        internal static void Tick()
        {
            var s=VcsLink.Local;
            if(!ReferenceEquals(s,null)&&Fell(s,VcsLink.Index))Lost(s,VcsLink.Index);
            if(VcsVehicle.StationToken!=0)VehicleLost(VcsVehicle.Local);
            if(!active)return;
            VcsVehicle.PauseForDeath();
            float now=Time.unscaledTime;
            // Normally the existing authority has already reserved the next
            // member. Retry once when eligibility returned after a handoff
            // (e.g. a crew member who survived the end of a dismount).
            if(!retried&&now>=uncover-.35f)
            {
                retried=true;
                if(!s&&!VcsVehicle.Active&&!VcsLink.Pending&&team&&team.Vehicle&&!team.Vehicle.disabled)
                {
                    int next=VcsRules.Leader(team);
                    if(next>=0)VcsLink.Take(team,next);
                }
            }
            if(!switched&&now>=uncover)
            {
                if(VcsLink.Pending)
                {
                    if(now<started+MaximumHold-.15f)
                    {
                        uncover=now+.10f;deadline=uncover+Fade;return;
                    }
                    // A survivor retry starts late in the blackout. Its
                    // network timeout can outlive the camera hold. Cancel
                    // in reliable order before revealing freecam so a late
                    // receipt cannot steal the view after the fade.
                    if(!VcsLink.Local&&!VcsVehicle.Active)VcsLink.Release();
                }
                switched=true;
                if(Render&&!VcsLink.Local&&!VcsVehicle.Active)
                {
                    // VcsView normally restores the parked aircraft or the
                    // previous spectator. A death has an explicit free exit.
                    VcsView.Clear();
                    var manager=CameraStateManager.i;
                    if(manager&&manager.mainCamera&&manager.isActiveAndEnabled&&manager.currentState!=null)
                    {
                        if(positionKnown)
                        {
                            var at=here.ToLocalPosition();
                            var turn=Quaternion.Euler(16,facing.eulerAngles.y,0);
                            manager.SetCameraPosition((at+Vector3.up*5f-turn*Vector3.forward*3f).ToGlobalPosition(),turn);
                        }
                        else manager.SetFollowingUnit(null);
                        CursorManager.Refresh();
                    }
                    Vcs.Notify("No squad member available   /   Free camera");
                }
            }
            if(now>=deadline)
            {
                // SetMember runs under the mask, so its normal three-second
                // notice has already expired. Announce the actual survivor,
                // including a second handoff if another member also fell.
                int i=VcsLink.Index;
                if(Render&&team&&VcsLink.Local==team&&!VcsVehicle.Active&&VcsRules.Eligible(team,i))
                    Vcs.Notify($"INF {i+1:00}   /   "+(VcsRules.Leader(team)==i?"Squad lead":"Squad member")+"   /   "+team.Spec.Name);
                Finish();return;
            }
            if(Render)Mask(Opacity(now));
        }
        static float Opacity(float now)=>Mathf.SmoothStep(1,0,Mathf.Clamp01((now-uncover)/Fade));

        static void Mask(float opacity)
        {
            if(!veil)
            {
                canvas=new GameObject("VCS / transition",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
                var layer=canvas.GetComponent<Canvas>();layer.renderMode=RenderMode.ScreenSpaceOverlay;
                layer.sortingOrder=short.MaxValue;
                var panel=new GameObject("Blackout",typeof(RectTransform),typeof(Image));
                var rect=panel.GetComponent<RectTransform>();
                rect.SetParent(canvas.transform,false);
                rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
                rect.sizeDelta=rect.anchoredPosition=Vector2.zero;
                veil=panel.GetComponent<Image>();
                veil.raycastTarget=true;
            }
            veil.color=new Color(0,0,0,opacity);
        }
        internal static bool Draw()
        {
            if(!active||!Render)return false;
            // Independent escape route when a mission or camera disappears
            // between a network callback and the next simulation update.
            if(!MissionManager.IsRunning||!Blocked){Finish();return false;}
            if(Event.current.type==EventType.Repaint&&(!veil||Time.unscaledTime<=uncover))
            {
                int depth=GUI.depth;
                var color=GUI.color;
                GUI.depth=-32000;
                GUI.color=new Color(0,0,0,Opacity(Time.unscaledTime));
                GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
                GUI.color=color;GUI.depth=depth;
            }
            return true;
        }
        static void Finish()
        {
            if(canvas){canvas.SetActive(false);UnityEngine.Object.Destroy(canvas);}
            canvas=null;veil=null;active=false;team=null;
        }
        internal static void Clear()
        {
            Finish();
            cleared=Time.frameCount;
            vehicleToken=soldierToken=0;
        }
    }

    internal static partial class VcsVehicle
    {
        internal static uint StationToken=>mine?.Token??0;
        internal static void PauseForDeath()
        {
            // The console and ALT pointer are local UI. Their lifetime
            // cannot depend on the borrowed seat's grant/revoke ordering.
            if(overlayPointer)ResetOverlay();
            if(console||reaching)ToggleConsole(false);
            if(mine==null)return;
            mine.Input.Turn=mine.Input.Throttle=0;
            mine.Input.Aim=mine.Pressed=mine.OngoingSlew=false;
            // Use the local release latch. Station.Rearm is cleared by
            // incoming network samples only and would strand a host laser
            // if a new seat grant arrived during this player's blackout.
            ResetTrigger();
            spaceLatched=true;
            if(volleyActive)HaltVolley("CANCELLED");
            if(mine.Order?.Salvo?.Running==true)EndSalvo(mine,"CEASED");
        }
    }

    internal static partial class VcsScout
    {
        internal static void CloseForDeath()
        {
            // Drop this receiver only. The scout belongs to the unit.
            if(lease!=0)Close(false);
        }
    }

    internal static partial class VcsTransport
    {
        internal static void CloseForDeath()
        {
            // Close the menu and release its cursor. Keep live requests,
            // crew cards and transactions belonging to the surviving squad.
            if(Menu)Close();
        }
    }

    internal static partial class VcsDeployment
    {
        internal static void CancelForDeath()
        {
            if(Open)Close();
            enterId=0;
        }
    }
}
