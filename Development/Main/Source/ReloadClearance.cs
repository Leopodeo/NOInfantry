using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // Only the gunner's main camera, after the last IK and camera updates.
    // The carriage, turret and loading camera can all have different yaw.
    internal sealed class ReloadClearance
    {
        sealed class Rig
        {
            public GameObject Model;
            public Transform Left,Right,LeftElbow,RightElbow,LeftHand,RightHand;
            public bool Hidden;
        }
        readonly Dictionary<Member,Rig> rigs=new Dictionary<Member,Rig>();
        readonly List<Transform> bones=new List<Transform>(96);
        readonly List<Renderer> parts=new List<Renderer>(48);
        readonly List<Renderer> hidden=new List<Renderer>(64);
        readonly List<ShadowCastingMode> modes=new List<ShadowCastingMode>(64);
        Member owner;
        Vector3 eye,front;
        float margin;

        // Test the lens and a short section of the sightline. Never cast
        // downrange, where the loader's hands must still meet the round.
        internal static bool Touches(Vector3 point,Vector3 a,Vector3 b,float radius)
        {
            Vector3 axis=b-a, delta=point-a;
            float square=axis.sqrMagnitude;
            float t=square<.000001f?0:Mathf.Clamp01(Vector3.Dot(delta,axis)/square);
            return (delta-axis*t).sqrMagnitude<radius*radius;
        }

        bool Blocks(Vector3 a,Vector3 b,float thickness)
        {
            float radius=thickness+margin;
            return Touches(eye,a,b,radius)||Touches(front,a,b,radius-.045f);
        }

        bool Arm(Transform shoulder,Transform elbow,Transform hand)
        {
            return elbow&&((shoulder&&Blocks(shoulder.position,elbow.position,.115f))||
                           (hand&&Blocks(elbow.position,hand.position,.083f)));
        }

        void Check(Member m)
        {
            if(m==null||m==owner||!m.Part||m.Model==null||m.Model.Dead)return;
            var root=m.Part.transform;
            if((root.position-eye).sqrMagnitude>6.25f)
            {
                if(rigs.TryGetValue(m,out var far))far.Hidden=false;
                return;
            }
            m.Part.TryGetComponent<SoldierAppearance>(out var pose);
            GameObject model=pose?pose.visual:null;
            if(!rigs.TryGetValue(m,out var rig)||rig.Model!=model)
            {
                rigs[m]=rig=new Rig{Model=model};
                if(model)
                {
                    model.GetComponentsInChildren(true,bones);
                    foreach(var bone in bones)
                        switch(bone.name)
                        {
                            case "Arm_L":rig.Left=bone;break;
                            case "Arm_R":rig.Right=bone;break;
                            case "Forearm_L":rig.LeftElbow=bone;break;
                            case "Forearm_R":rig.RightElbow=bone;break;
                            case "Palm_L":rig.LeftHand=bone;break;
                            case "Palm_R":rig.RightHand=bone;break;
                        }
                    bones.Clear();
                }
            }

            // Seven centimetres of hysteresis keep small camera movements
            // from flickering a helper on and off at the edge of the shot.
            margin=rig.Hidden?.19f:.12f;
            Vector3 hip=pose&&pose.pelvisBone?pose.pelvisBone.position:root.position+Vector3.up*.68f;
            Vector3 neck=pose&&pose.headBone?pose.headBone.position:root.position+Vector3.up*1.52f;
            rig.Hidden=Blocks(hip,neck,.32f)||Blocks(neck,neck+Vector3.up*.24f,.208f)||
                Arm(rig.Left,rig.LeftElbow,rig.LeftHand)||Arm(rig.Right,rig.RightElbow,rig.RightHand);
            if(!rig.Hidden)return;

            m.Part.GetComponentsInChildren(false,parts);
            foreach(var r in parts)
            {
                if(!r||!r.enabled||r.forceRenderingOff||r.shadowCastingMode==ShadowCastingMode.ShadowsOnly||
                   r is ParticleSystemRenderer||r is LineRenderer||r is TrailRenderer||
                   StationDetail.Visible(r)||VcsVisualMotion.VisibleStation(m,r))continue;
                var mode=r.shadowCastingMode;
                hidden.Add(r);modes.Add(mode);
                if(mode==ShadowCastingMode.Off)r.forceRenderingOff=true;
                else r.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
            }
            parts.Clear();
        }

        internal void Mask(Camera camera,Squad team,Member gunner)
        {
            bool loading=team&&team.Mode==SquadMode.Ground&&
                (VcsCannonLoad.Active||VcsHowitzer.Active||VcsDirectLoad.Active||VcsTube.InLoad);
            if(!loading||owner!=gunner)
            {
                if(owner!=null)rigs.Clear();
                owner=loading?gunner:null;
                if(!loading)return;
            }
            eye=camera.transform.position;
            front=eye+camera.transform.forward*.22f;
            foreach(var m in team.Members)Check(m);
            // A standalone emplacement may borrow operators from another squad.
            var station=FieldOperators.For(gunner)?.Field;
            if(station)
                foreach(var a in FieldOperators.assigned.Values)
                    if(a.Field==station&&a.Squad!=team)Check(a.Member);
        }

        internal void Restore()
        {
            for(int i=hidden.Count-1;i>=0;i--)
            {
                var r=hidden[i];
                if(!r)continue;
                if(modes[i]==ShadowCastingMode.Off)r.forceRenderingOff=false;
                else r.shadowCastingMode=modes[i];
            }
            hidden.Clear();modes.Clear();
        }
    }
}
