using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class AirborneTracking
    {
        internal static bool Position(Unit unit,out Vector3 center,out float radius)
        {
            center=Vector3.zero;radius=0f;
            var squad=unit==null?null:unit.GetComponent<Squad>();
            if(squad==null||squad.Mode!=SquadMode.Paradropping||squad.Flight==null)return false;

            int count=0;
            Vector3 minimum=new Vector3(float.MaxValue,float.MaxValue,float.MaxValue);
            Vector3 maximum=-minimum;
            for(int i=0;i<squad.Members.Length;i++)
            {
                var soldier=squad.Members[i];
                var phase=squad.Flight.Members[i].Phase;
                if(phase==FlightPhase.Waiting||phase==FlightPhase.Dead||soldier.Model.Dead||soldier.Part.hitPoints<=0)continue;
                var point=soldier.Part.transform.position;
                center+=point;
                minimum=Vector3.Min(minimum,point);
                maximum=Vector3.Max(maximum,point);
                count++;
            }
            if(count==0)return false;
            center=center/count+Vector3.up;
            radius=Mathf.Clamp((maximum-minimum).magnitude*.45f+2f,3f,42f);
            return true;
        }

        internal static bool VisibleToLocalFaction(Unit unit)
        {
            return !GameManager.GetLocalFaction(out var local)||local==null||
                unit.HQ.Value is FactionHQ hq&&hq.faction==local;
        }

        internal static GlobalPosition MarkerPosition(Unit unit)
        {
            if(Position(unit,out var center,out _)&&VisibleToLocalFaction(unit))
                return center.ToGlobalPosition();
            return UrbanShelter.TargetPosition(unit);
        }

        internal static bool PresentationPosition(Unit unit,out Vector3 center,out float radius) =>
            Position(unit,out center,out radius)||UrbanShelter.Observe(unit,out center,out radius);

        internal static Vector3 FollowPosition(Transform target)
        {
            var squad=target.GetComponent<Squad>();
            return squad!=null&&PresentationPosition(squad.Vehicle,out var center,out _)?center:target.position;
        }


    }

    [HarmonyPatch(typeof(UnitMapIcon),"UpdateIcon")]
    internal static class AirborneMapIcon
    {
        private sealed class ShelterBadge { internal OccupiedMapBadge Visual; }
        private static readonly ConditionalWeakTable<UnitMapIcon,ShelterBadge> badges =
            new ConditionalWeakTable<UnitMapIcon,ShelterBadge>();

        private static void Postfix(UnitMapIcon __instance,float __0)
        {
            var unit=__instance.unit;
            Vector3 center=default;
            bool friendly=unit!=null&&Catalog.Is(unit.definition)&&AirborneTracking.VisibleToLocalFaction(unit);
            bool sheltered=friendly&&UrbanShelter.Observe(unit,out center,out _);
            if(!sheltered&&badges.TryGetValue(__instance,out var old)&&old.Visual!=null)
                old.Visual.gameObject.SetActive(false);
            if(!friendly||!sheltered&&!AirborneTracking.Position(unit,out center,out _))return;
            var map=center.ToGlobalPosition().AsVector3()*__0;
            F.Set(__instance,"globalPosition",map);
            var image=F.Get<Image>(__instance,"iconImage");
            if(image==null)return;
            image.transform.localPosition=new Vector3(map.x,map.z,0);
            if(!sheltered)return;
            var badge=badges.GetOrCreateValue(__instance);
            if(badge.Visual==null)badge.Visual=OccupiedMapBadge.Create(image.rectTransform);
            badge.Visual.gameObject.SetActive(true);
            badge.Visual.Place(image.rectTransform,image.color,upright:true);
        }
    }

    [HarmonyPatch(typeof(HUDUnitMarker),"UpdatePosition")]
    internal static class AirborneHudMarker
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var original=AccessTools.Method(typeof(GlobalPositionExtensions),"GlobalPosition",new[]{typeof(Unit)});
            var replacement=AccessTools.Method(typeof(AirborneTracking),nameof(AirborneTracking.MarkerPosition));
            foreach(var instruction in instructions)
            {
                if(instruction.Calls(original))instruction.operand=replacement;
                yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(CameraOrbitState),"CameraMotion")]
    internal static class AirborneOrbit
    {
        private static void SetFollowPivot(Transform pivot,Vector3 defaultPosition)
        {
            var parent=pivot.parent;
            pivot.localPosition=parent!=null&&parent.TryGetComponent<Squad>(out var squad)&&
                AirborneTracking.PresentationPosition(squad.Vehicle,out var center,out _)
                ?parent.InverseTransformPoint(center):defaultPosition;
        }

        private static float FollowRadius(Unit unit) =>
            AirborneTracking.PresentationPosition(unit,out _,out var radius)?radius:unit.maxRadius;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source)
        {
            var code=new List<CodeInstruction>(source);

            var getPosition=AccessTools.PropertyGetter(typeof(Transform),nameof(Transform.position));
            var getTransform=AccessTools.PropertyGetter(typeof(Component),nameof(Component.transform));
            var follow1=AccessTools.Field(typeof(CameraOrbitState),"follow1");
            var follow2=AccessTools.Field(typeof(CameraOrbitState),"follow2");
            var setLocalPosition=AccessTools.PropertySetter(typeof(Transform),nameof(Transform.localPosition));
            var maxRadius=AccessTools.Field(typeof(Unit),nameof(Unit.maxRadius));

            var position=AccessTools.Method(typeof(AirborneTracking),nameof(AirborneTracking.FollowPosition));
            var setPivot=AccessTools.Method(typeof(AirborneOrbit),nameof(SetFollowPivot));
            var followRadius=AccessTools.Method(typeof(AirborneOrbit),nameof(FollowRadius));
            for(int i=0;i<code.Count;i++)
            {
                var instruction=code[i];
                if(i>=2&&instruction.Calls(getPosition)&&code[i-1].Calls(getTransform)&&
                    (code[i-2].LoadsField(follow1)||code[i-2].LoadsField(follow2)))
                {
                    instruction.opcode=OpCodes.Call;
                    instruction.operand=position;
                }
                // The native settled orbit resets the pivot inside CameraMotion.
                else if(instruction.Calls(setLocalPosition))
                {
                    instruction.opcode=OpCodes.Call;
                    instruction.operand=setPivot;
                }
                else if(instruction.LoadsField(maxRadius))
                {
                    instruction.opcode=OpCodes.Call;
                    instruction.operand=followRadius;
                }
                yield return instruction;
            }
        }
    }
}
