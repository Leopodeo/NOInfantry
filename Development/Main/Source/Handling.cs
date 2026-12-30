using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class VcsHandling
    {
        static Member user;
        static byte slot;
        static bool raised,shouldered,sling,sprinting,grip;
        static float nextMotion,nextZoom,spin,aimedAt,boltAt=-1,phase=-1,prevZoom;
        static int magazine;
        static uint jitter=397u;
        static float RandomPitch()
        {
            jitter^=jitter<<13;jitter^=jitter>>17;jitter^=jitter<<5;
            return .972f+.056f*(jitter&0xffff)/65535f;
        }
        static bool Long(Member m)=>VcsVisualMotion.Heavy(m)||slot==1||m.Role==Role.MachineGun;
        static float Body=>Long(user)?.88f:user?.Role==Role.LightMachineGun?.94f:1;
        internal static bool Replaces(Member m)=>m!=null&&m==user&&
            (slot==0||slot==2&&m.Owner.Spec.Key=="MG_TEAM")&&!VcsView.Blocked;
        static void Play(string key,Recording fallback,float gain,float pan=0,float pitch=1)
        {
            VcsSoundPack.Play(key,fallback,gain,pan,pitch*Body*RandomPitch());
        }
        internal static void Reset()
        {
            user=null;raised=shouldered=sling=sprinting=grip=false;
            spin=nextZoom=aimedAt=0;nextMotion=0;boltAt=phase=-1;magazine=0;
        }
        // Follow render poses, not the weapon's request key. A rejected
        // reload, a switched kit or a lost assignment must not play the rest.
        internal static void Magazine(Member m,float current)
        {
            if(!Replaces(m)||!VcsHands.Reloading){phase=-1;magazine=0;return;}
            if(phase<0||current+.1f<phase)
            {
                // A late join or re-entry should not burst through stale cues.
                magazine=current<.28f?0:current<.765f?1:current<.855f?2:3;
            }
            phase=current;
            if(magazine==0&&current>=.171f){Play("MagOut",Recording.MagOut,.79f,-.2f);magazine++;}
            if(magazine==1&&current>=.751f){Play("MagIn",Recording.MagIn,.87f,-.09f);magazine++;}
            if(magazine==2&&current>=.855f){Play("Action",Recording.Bolt,.76f,.09f);magazine++;}
        }
        internal static void Tick(Member m,int fired)
        {
            if(m==null||!m.Owner||VcsView.Blocked||Vcs.Roster||VcsCannonLoad.Active||VcsDirectLoad.Station||VcsHowitzer.Active||VcsFirePanel.Open||
                VcsVehicle.Active&&!VcsVehicle.Door||!VcsTransit.OnFoot(m.Owner,m.RuntimeIndex)&&!VcsVehicle.Door||
                VcsKit.Slot>=5||VcsMedical.Assisting(m))
            {Reset();return;}
            float now=Time.unscaledTime;
            if(user!=m||slot!=VcsKit.Slot)
            {
                Reset();user=m;slot=VcsKit.Slot;prevZoom=VcsKit.Magnification;nextMotion=now+.2f;
            }
            if(slot==0&&m.Role==Role.Sniper||slot==3)
            {
                float zoom=VcsKit.Magnification;
                if(Mathf.Abs(zoom-prevZoom)>.1f&&now>=nextZoom)
                {Play("OpticStep",Recording.Buckle,.49f,.13f,.98f);nextZoom=now+.065f;}
                prevZoom=zoom;
            }
            if(slot>=3||VcsKit.FireScreen(m)&&slot==2)return;
            bool aim=(VcsVehicle.Door?VcsVehicle.Aiming:Vcs.Current.Aim)&&!VcsHands.Reloading;
            if(aim!=raised)
            {
                // Respond on the first frame. Contact and release follow only
                // if the motion crosses the shoulder or the low-carry position.
                if(aim){Play("AimIn",Recording.RigShift,.67f,-.07f);aimedAt=now;}
                else {Play("AimOut",Recording.Fabric,.61f,.07f);sling=shouldered||now-aimedAt>.09f;}
                raised=aim;shouldered=false;nextMotion=now+.28f;
            }
            if(raised&&!shouldered&&Vcs.Aim>=.79f)
            {
                Play("Shoulder",Recording.Buckle,.65f,.14f);
                shouldered=true;sling=false;
            }
            if(!raised&&sling&&Vcs.Aim<=.21f)
            {
                Play("Sling",Recording.Webbing,.54f,-.16f);
                sling=false;
            }
            if(fired>0&&slot==0&&m.Role==Role.Sniper)boltAt=now+(Long(m)?.173f:.11f);
            if(boltAt>0&&now>=boltAt)
            {
                if(now-boltAt<.15f&&!VcsHands.Reloading)Play("BoltSnap",Recording.Bolt,.54f,.17f);
                boltAt=-1;
            }
            if(slot>1||VcsHands.Reloading||VcsKit.DrawTime>.01f)return;
            var x=Vcs.Current;
            if(!raised&&x.Sprint!=sprinting&&now>=nextMotion)
            {
                Play(x.Sprint?"KitSweep":"ShiftGrip",Recording.RigShift,.54f,-.11f,x.Sprint?.93f:1);
                nextMotion=now+.33f;
            }
            sprinting=x.Sprint;
            // A short, damped rustle as the weapon changes direction. Neither
            // idle sway nor small mouse noise should constantly play a sample.
            float speed=Vcs.Sway.magnitude;
            spin=Mathf.Lerp(spin,speed,1-Mathf.Exp(-18*Mathf.Min(Time.deltaTime,.05f)));
            if(spin<.33f)grip=false;
            if(!grip&&spin>1.17f&&now>=nextMotion)
            {
                Play("ShiftGrip",Recording.Fabric,raised?.23f:.44f,Mathf.Clamp(Vcs.Sway.x*.095f,-.26f,.26f));
                grip=true;nextMotion=now+.37f;
            }
        }
    }
}
