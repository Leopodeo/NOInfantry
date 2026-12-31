using UnityEngine;

namespace NOInfantry.Squads
{
    // One camera stays attached to the gunner. The tube and terminal are
    // the same transforms used by the world model, including origin shifts.
    internal static class VcsTube
    {
        static float focus,duck,settled,until,atStand;
        static int previous;
        static bool waiting,active;
        internal static bool InLoad=>active&&(waiting||duck>.01f);
        internal static bool Locked=>Preparing||waiting||duck>.08f||focus>.04f;
        internal static bool Looking=>focus>.97f;
        internal static float Focus=>focus;
        internal static bool Portable(Member m)=>m!=null&&m.Role==Role.Mortar&&!CannonRules.IsGun(m.Weapon)&&!FieldOperators.Detached(m);
        internal static void Clear(){CancelSetup();focus=duck=settled=until=atStand=0;previous=0;waiting=active=false;VcsFirePanel.ResetTarget();VcsHowitzer.Clear();}
        // The player explicitly asked to use this weapon. Stop this assignment
        // once, then wait for the real deployment and mount. Never queue a shot.
        static Member settingUp;
        static uint setupToken;
        static byte setupSlot;
        static bool acknowledged,openReload,padReload,plotAfterSetup;
        static float setupDeadline;
        internal static bool Preparing=>settingUp!=null;
        internal static bool NeedsHold(Squad s)=>s.HasDestination||VcsFollow.Active(s)||s.WalkingSpeed>.02f||!s.DugIn;
        static void CancelSetup(){settingUp=null;plotAfterSetup=false;acknowledged=openReload=padReload=false;}
        internal static void PrepareReceipt(bool accepted)
        {
            if(!Preparing)return;
            if(!accepted)CancelSetup();
            else acknowledged=true;
        }
        internal static void Prepare(Member m,bool reload)
        {
            if(Preparing)return;
            var s=m.Owner;
            if(!s||s!=VcsLink.Local||VcsLink.Pending||FieldOperators.Detached(m))return;
            settingUp=m;setupToken=VcsLink.Assignment(s);setupSlot=VcsKit.Slot;
            openReload=reload;padReload=reload&&VcsPad.ReloadDown;
            setupDeadline=Time.unscaledTime+7f;
            acknowledged=!NeedsHold(s);
            if(!acknowledged)VcsTools.Prepare(s);
            else Vcs.Notify("Deploying weapon");
        }
        static void UpdateSetup(Squad s,int i)
        {
            if(!Preparing)return;
            var m=settingUp;
            if(!s||s.Mode!=SquadMode.Ground||VcsLink.Pending||VcsLink.Assignment(s)!=setupToken||
               (uint)i>=s.Members.Length||s.Members[i]!=m||VcsKit.Slot!=setupSlot||VcsVehicle.Active||
               VcsView.Blocked||Vcs.Roster||!m.Part||m.Model==null||m.Model.Dead||VcsMedical.Assisting(m)||
               FieldOperators.Detached(m)||Input.GetKeyDown(KeyCode.X)||VcsPad.Back)
            {CancelSetup();return;}
            if(Time.unscaledTime>=setupDeadline)
            {CancelSetup();Vcs.Notify("Weapon setup interrupted");return;}
            if(!acknowledged||NeedsHold(s))return;
            bool reload=openReload,pad=padReload,plot=plotAfterSetup;
            if(Portable(m))
            {
                if(!Ready(s))return;
                CancelSetup();VcsFirePanel.Show(s,m);
            }
            else if(VcsCannon.Station(m,setupSlot))
            {
                if(!VcsCannonLoad.Station||VcsCannon.For(m)?.Deployed!=true)return;
                CancelSetup();
                if(plot)VcsFirePanel.Show(s,m);
                else if(reload)VcsCannonLoad.ResumeReload(m,pad);
            }
            else
            {
                if(!VcsDirectLoad.Station||VcsDirect.For(m)?.Deployed!=true)return;
                CancelSetup();
                if(reload)VcsDirectLoad.ResumeReload(m,pad);
            }
        }
        internal static void Filter(Squad team,ref VcsInput input)
        {
            if(input.Slot!=2||!Portable(team.Members[VcsLink.Index]))return;
            input.Crouch=input.Prone=false;
            if(input.X*input.X+input.Y*input.Y>.01f)settled=0;
        }
        internal static bool Ready(Squad s)=>!s.HasDestination&&s.DugIn&&s.WalkingSpeed<=.02f&&settled>=.55f;
        internal static void Tick()
        {
            var s=VcsLink.Local;int i=VcsLink.Index;
            UpdateSetup(s,i);
            if(VcsFirePanel.Open&&s&&(uint)i<s.Members.Length&&VcsCannon.Station(s.Members[i],2))
                VcsFirePanel.Follow(s);
            VcsHowitzer.Tick(s&&(uint)i<s.Members.Length?s.Members[i]:null);
            if(!s||i<0||i>=s.Members.Length||s.Mode!=SquadMode.Ground||VcsKit.Slot!=2||!VcsKit.FireScreen(s.Members[i]))
            {if(active)Clear();return;}
            var m=s.Members[i];active=true;
            if(!s.HasDestination&&s.DugIn&&s.WalkingSpeed<=.02f)settled+=Time.deltaTime;
            else settled=0;
            if(VcsFirePanel.Open&&Portable(m)&&!Ready(s))VcsFirePanel.Close();
            atStand=Mathf.MoveTowards(atStand,Ready(s)?1:0,3.8f*Time.deltaTime);
            focus=Mathf.MoveTowards(focus,VcsFirePanel.Open?1:0,Time.deltaTime*3.5f);
            var loading=VcsIndirect.Loading(m);
            bool loaded=VcsIndirect.Loaded(m);
            if(VcsLink.Shots>previous&&previous>=0)until=Time.time+.31f;
            previous=VcsLink.Shots;
            waiting=loading;
            bool brace=(loading&&VcsIndirect.Progress(m)>.73f)||loaded||Time.time<until;
            duck=Mathf.MoveTowards(duck,brace?1:0,Time.deltaTime*(brace?4.7f:2.9f));
            VcsFirePanel.Follow(s);
        }
        internal static void Open(Squad s,Member m)
        {
            if(Preparing)return;
            if(VcsCannon.Station(m,2))
            {
                if(VcsCannon.For(m)?.QueuedPoint==true){Vcs.Notify("X   Cancel the assigned mission first");return;}
                if(NeedsHold(s)||!VcsCannonLoad.Station||VcsCannon.For(m)?.Deployed!=true)
                {Prepare(m,false);plotAfterSetup=settingUp==m;return;}
                VcsFirePanel.Show(s,m);return;
            }
            if(waiting||VcsIndirect.Loaded(m)){Vcs.Notify("X    Cancel the current load first");return;}
            if(!Portable(m)||Ready(s)&&!NeedsHold(s)){VcsFirePanel.Show(s,m);return;}
            Prepare(m,false);
        }
        internal static void Camera(Transform cam,Member m,ref float fov)
        {
            if(!Portable(m)||VcsKit.Slot!=2)return;
            var tube=VcsVisualMotion.Tube(m);
            if(!tube)return;
            bool order=VcsIndirect.Active(m)&&VcsFirePanel.TargetSet;
            var delta=VcsFirePanel.Target-VcsFirePanel.Gun(m);
            float bearing=order?Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg:Vcs.Yaw;
            float elevation=Mathf.Clamp(65-Vcs.Pitch*.38f,47,83);
            if(order)
            {
                var muzzle=F.Get<Transform[]>(m.Weapon,"muzzles");
                if(muzzle!=null&&muzzle.Length>0&&muzzle[0])
                    elevation=Mathf.Clamp(Mathf.Asin(Mathf.Clamp(muzzle[0].forward.y,-1,1))*Mathf.Rad2Deg,47,84);
            }
            VcsVisualMotion.Aim(m,bearing,elevation);
            Vector3 head=cam.position;
            var lip=tube.position+tube.forward*1.015f;
            bool loading=VcsIndirect.Loading(m);
            float progress=loading?VcsIndirect.Progress(m):0;
            float reach=loading?Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.21f,progress))*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.72f,1,progress))):0;
            var back=Vector3.ProjectOnPlane(tube.position-m.Part.transform.position,Vector3.up).normalized;
            if(back.sqrMagnitude<.1f)back=Quaternion.Euler(0,Vcs.Yaw,0)*Vector3.forward;
            var side=Vector3.Cross(Vector3.up,back);
            float stand=Mathf.SmoothStep(0,1,atStand);
            // Settle beside the terminal, then lean over the same world-space lip
            // used by the arms. Preserve vertical look near both pitch limits.
            // Step to the loading side of the console. Track the lip in
            // world space, including when aiming across the gunner's body.
            Vector3 offset=Vector3.ProjectOnPlane(lip-head,Vector3.up);
            var toward=offset.sqrMagnitude>.015f?offset.normalized:back;
            Vector3 station=offset-toward*.49f+side*Mathf.SmoothStep(-.19f,.19f,Mathf.InverseLerp(.05f,.24f,Vector3.Dot(offset,side)));
            var shift=Vector3.Lerp(-side*.095f-back*.12f-Vector3.up*.09f,
                Vector3.ClampMagnitude(station,.82f)-Vector3.up*.095f,reach)*stand;
            shift-=(Vector3.up*.46f+back*.11f)*duck;
            if(shift.sqrMagnitude>.0001f&&Physics.SphereCast(head,.075f,shift.normalized,out var obstruction,
                shift.magnitude,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))
                shift=shift.normalized*Mathf.Max(0,obstruction.distance-.018f);
            cam.position=head+shift;
            cam.rotation*=Quaternion.Euler(19*stand*Mathf.Clamp01(1-Mathf.Abs(Vcs.Pitch)/72),0,0);
            if(reach>0)cam.rotation=Quaternion.Slerp(cam.rotation,Quaternion.LookRotation(lip+tube.forward*.135f-cam.position),reach);
            cam.rotation*=Quaternion.Euler(duck*18,0,duck*-4);
            var console=VcsVisualMotion.Screen(m);
            if(!console||focus<=0)return;
            float ease=Mathf.SmoothStep(0,1,focus);
            Vector3 at=console.position+console.forward*.21f;
            cam.position=Vector3.Lerp(cam.position,at,ease);
            cam.rotation=Quaternion.Slerp(cam.rotation,Quaternion.LookRotation(-console.forward,console.up),ease);
            float viewHeight=Screen.height/VcsDismount.Scale;
            fov=Mathf.Lerp(fov,2*Mathf.Atan(.135f*viewHeight/(2*.21f*622))*Mathf.Rad2Deg,ease);
        }
    }
}
