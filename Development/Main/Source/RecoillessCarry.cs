using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsRecoilless
    {
        // The base soldier has an articulated weapon bone and two grip points.
        // Leave the native walk and shoulder solver in charge of all three.
        // Attach the rolled tripod once per visual, never to the shared art asset.
        [HarmonyPostfix,HarmonyPatch(typeof(SoldierAppearance),"Adopt")]
        static void Backpack(SoldierAppearance __instance)
        {
            var m=__instance.member;
            if(!Gunner(m)||!__instance.visual||!m.Model.LOD)return;
            var pose=__instance.weaponPose;
            var skin=pose?.ibisWeaponRenderer;
            // Flat fallback art combines hands and weapon into one body skin.
            // Suppressing that one would also suppress the soldier.
            if(!skin||!pose.weapon||!pose.rightGrip||!pose.leftGrip)return;
            var weapon=pose.weapon;
            var carry=weapon.GetComponent<VcsRifleCarry>();
            if(carry){carry.Bind(m,skin);return;}
            if(weapon.lossyScale.sqrMagnitude<.0000001f)return;
            var rotation=weapon.rotation*Quaternion.Inverse(pose.weaponAxes);
            var grip=new Vector3(-.037f,-.132f,.214f);
            var left=grip+Quaternion.Inverse(rotation)*(pose.leftGrip.position-pose.rightGrip.position);
            var pack=ModelAssets.MeshObject("VR-96 folded tripod",null,Vector3.zero,
                ModelAssets.Get("VCS VR-96 folded tripod",b=>
                {
                    DirectModel.PackedRifle(b,false);
                    // Both grips meet the same bones as the close carry animation.
                    void Handle(Vector3 at)
                    {
                        b.Beam(new Vector3(0,.039f,at.z),at,.027f,1);
                        b.Cylinder(at+Vector3.up*.053f,at-Vector3.up*.058f,.021f,2,9);
                    }
                    Handle(grip);Handle(left);
                }));
            pack.transform.SetPositionAndRotation(pose.rightGrip.position-rotation*grip,rotation);
            pack.transform.SetParent(weapon,true);
            var levels=m.Model.LOD.GetLODs();
            if(levels.Length==0){Object.Destroy(pack.gameObject);return;}
            var close=levels[0].renderers;
            System.Array.Resize(ref close,close.Length+1);close[close.Length-1]=pack;
            levels[0].renderers=close;m.Model.LOD.SetLODs(levels);
            carry=weapon.gameObject.AddComponent<VcsRifleCarry>();
            carry.Pack=pack;
            carry.Bind(m,skin);
        }
    }

    [DefaultExecutionOrder(570)]
    internal sealed class VcsRifleCarry:MonoBehaviour
    {
        internal MeshRenderer Pack;
        Member owner;
        internal void Bind(Member m,SkinnedMeshRenderer original)
        {
            owner=m;
            // This skin belongs solely to the VR-96 operator. The original gun
            // stays on the stock prefab and every other soldier using that rig.
            if(original&&Pack)original.enabled=false;
            LateUpdate();
        }
        void LateUpdate()
        {
            if(!Pack)return;
            bool carry=owner!=null&&owner.Owner&&owner.Owner.Mode==SquadMode.Ground&&
                owner.Model?.LOD&&owner.Model.LOD.enabled&&!owner.Model.Dead&&
                !owner.Model.Tripod.activeSelf&&!FieldOperators.Detached(owner);
            if(Pack.enabled!=carry)Pack.enabled=carry;
        }
    }
}
