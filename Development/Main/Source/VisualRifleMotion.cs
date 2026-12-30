using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsHands
    {
        static Vector2 carryDirection;
        static float firingGrip;

        // Local to the spectator camera. This only positions the view model.
        // The motor and each native weapon still own aim, fire and ballistics.
        static void RifleCarry(Camera cam,Vector3 shoulder,float weight,ref Vector3 hip,ref Vector3 bearing)
        {
            float dt=Mathf.Min(Time.deltaTime,.05f);
            var input=new Vector2(Vcs.Current.X,Vcs.Current.Y);
            carryDirection=Vector2.MoveTowards(carryDirection,Vector2.ClampMagnitude(input,1),dt*6);
            bool firing=Vcs.Current.Fire||Vcs.Kick>.06f;
            firingGrip=Mathf.MoveTowards(firingGrip,firing?1:0,dt*(firing?16f:4.7f));

            bool longGun=role==Role.Sniper;
            var ready=longGun?P(.112f,-.146f,.117f):P(.101f,-.123f,.066f);
            // Converge the bore with the centre of the actual lens. A local
            // ray avoids subtracting two large world positions. Recompute the
            // angle as the shoulder breathes and leans, keeping the cross clear.
            var ray=cam.ViewportPointToRay(P(.5f,.5f,0));
            var axis=cam.transform.InverseTransformDirection(ray.direction);
            var toward=axis*(longGun?3.05f:2.35f)-(ready+shoulder);
            float horizontal=Mathf.Sqrt(toward.x*toward.x+toward.z*toward.z);
            var point=P(-Mathf.Atan2(toward.y,horizontal)*Mathf.Rad2Deg,
                Mathf.Atan2(toward.x,toward.z)*Mathf.Rad2Deg,longGun?-3.2f:-4.6f);

            // The feet drive the change of posture. Partial stick deflections,
            // crouching and crawling all keep more of the rifle shouldered.
            float stride=Mathf.Min(carryDirection.magnitude,Vcs.Travel);
            float walk=Mathf.SmoothStep(0,1,stride)*(1-Mathf.SmoothStep(0,1,firingGrip));
            float sprint=Mathf.SmoothStep(0,1,run);
            float side=carryDirection.x,back=Mathf.Max(0,-carryDirection.y);
            float phase=Vcs.Stride;
            // Shoulder, wrist and muzzle settle on different parts of a step.
            // Both glove grips remain fixed to the receiver as the elbows flex.
            float swing=Mathf.Sin(phase-.42f),follow=Mathf.Sin(phase-.93f);
            float weightShift=Mathf.Cos(2*phase-.36f),rise=Mathf.Sin(2*phase-.54f);
            float mass=longGun?.79f:belt?.88f:1;
            var carry=Vector3.Lerp(P(.143f,-.147f,.112f),P(.165f,-.154f,.159f),sprint);
            if(longGun)carry+=P(.005f,-.009f,.019f);
            carry+=P((.009f+.009f*sprint)*swing-.009f*side,
                (.0045f+.004f*sprint)*weightShift+.0016f*follow,
                (.004f+.0035f*sprint)*rise-.008f*back)*mass;
            var across=Vector3.Lerp(P(4.4f,-20,10),P(10,-43,24),sprint);
            across+=P((.75f+.47f*sprint)*rise+.27f*swing,
                (1.7f+1.35f*sprint)*follow+2.6f*side+2.2f*back,
                (1.85f+1.65f*sprint)*swing-2.4f*side+.38f*weightShift)*mass;
            hip=Vector3.Lerp(hip,Vector3.Lerp(ready,carry,walk),weight);
            bearing=Vector3.Lerp(bearing,Vector3.Lerp(point,across,walk),weight);
        }
    }
}
