using System.Runtime.CompilerServices;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsCannonCrew
    {
        // The local first-person mechanism can lead the last received host
        // frame. Sample its exact stroke for the palms and shell together.
        sealed class HandOff
        {
            internal float Stroke;
            internal int Frame=-1;
        }
        static readonly ConditionalWeakTable<Detail,HandOff> handOffs=new();

        static float CycleStep(Detail t)
        {
            if(handOffs.TryGetValue(t,out var view)&&view.Frame==Time.frameCount)return view.Stroke;
            var b=VcsCannon.For(t.Gunner);
            return b!=null&&b.Spent?b.Stage+b.Progress/255f:t.Progress*6;
        }
        static float Rise(float step)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(.30f,1.77f,step));
        static Vector3 Offer(float step)
        {
            float t=Rise(step);
            // Take the shell close to the loader's body as the knees rise,
            // then extend it toward the gunner without crossing the breech.
            return new Vector3(.51f+.085f*Mathf.Sin(Mathf.PI*t),.29f+.62f*t,-.79f);
        }

        internal static bool Presentation(Member gunner,out Vector3 position,out Quaternion rotation,float completed=-1f)
        {
            position=default;rotation=Quaternion.identity;
            if(Get(gunner?.Owner) is not Detail t||t.Gunner!=gunner)return false;
            if(completed>=0&&completed<=7)
            {
                var view=handOffs.GetValue(t,_=>new HandOff());
                view.Stroke=completed;view.Frame=Time.frameCount;
            }
            var h=t.Hands[0];
            if(!h.InPlace||!Available(gunner.Owner,h.Soldier))return false;
            float step=CycleStep(t);
            if(step>=4)return false;
            var f=new Frame(t);
            var foot=f.Local(h.Soldier.Part.transform.position);
            if((foot-loaderPosts[0]).sqrMagnitude>.55f*.55f)return false;
            position=f.World(Offer(step));
            rotation=f.Yaw;
            return true;
        }
    }
}
