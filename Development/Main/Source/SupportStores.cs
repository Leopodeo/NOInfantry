using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Station indices refer to the live aircraft, not the available-stores
    // menu. Empty stations must never shift another player's selection.
    internal static class SupportStores
    {
        internal readonly struct Option
        {
            internal readonly int Index,Ammo;
            internal readonly string Name;
            internal readonly uint Key;

            internal Option(Aircraft a,int index,WeaponStation station)
            {
                Index=index;
                Ammo=station.Ammo;
                Name=SupportStores.Name(a,index);
                Key=SupportStores.Key(a,index);
            }
        }

        static WeaponStation Station(Aircraft a,int index)
        {
            if(!a||a.disabled||a.weaponStations==null||(uint)index>=(uint)a.weaponStations.Count)return null;
            return a.weaponStations[index];
        }

        static bool SurfaceStore(WeaponStation station,bool ready)
        {
            if(station==null||station.Cargo||station.Ammo<=0||
                ready&&(station.Reloading||station.SalvoInProgress))return false;
            var w=station.WeaponInfo;
            return w&&!w.nuclear&&!w.strategic&&!w.cargo&&!w.troops&&!w.mountedUnit&&!w.jammer&&
                (w.gun||w.missile||w.bomb||w.glideBomb)&&w.targetRequirements.maxRange>0&&
                (w.effectiveness.antiSurface>0||w.effectiveness.antiRadar>0);
        }

        internal static void List(Aircraft a,List<Option> into)
        {
            into.Clear();
            if(!a||a.disabled||a.weaponStations==null)return;
            for(int i=0;i<a.weaponStations.Count;i++)
            {
                var station=a.weaponStations[i];
                if(SurfaceStore(station,true))into.Add(new Option(a,i,station));
            }
        }

        static bool Check(Aircraft a,int index,bool ready)
        {
            if(index!=-1)return SurfaceStore(Station(a,index),ready);
            if(!a||a.disabled||a.weaponStations==null)return false;
            foreach(var station in a.weaponStations)
                if(SurfaceStore(station,ready))return true;
            return false;
        }

        // Dispatch needs a ready weapon. In flight, reloading or firing a
        // salvo must not by itself cancel an accepted request.
        internal static bool Valid(Aircraft a,int index)=>Check(a,index,true);
        internal static bool Available(Aircraft a,int index)=>Check(a,index,false);

        internal static string Name(Aircraft a,int index)
        {
            if(index==-1)return "Pilot choice";
            var w=Station(a,index)?.WeaponInfo;
            if(!w)return "Unavailable";
            if(!string.IsNullOrWhiteSpace(w.shortName))return w.shortName;
            if(!string.IsNullOrWhiteSpace(w.weaponName))return w.weaponName;
            return string.IsNullOrWhiteSpace(w.name)?"Station "+(index+1):w.name;
        }

        // Detect a changed loadout between selection and acceptance. Match
        // the store type, not a local Unity instance ID or the ammo count.
        internal static uint Key(Aircraft a,int index)
        {
            var w=Station(a,index)?.WeaponInfo;
            if(!w)return 0;
            uint key=2166136261;
            foreach(char c in w.shortName??"")key=unchecked((key^c)*16777619);
            key=unchecked((key^31)*16777619);
            foreach(char c in w.weaponName??"")key=unchecked((key^c)*16777619);
            if(string.IsNullOrWhiteSpace(w.shortName)&&string.IsNullOrWhiteSpace(w.weaponName))
                foreach(char c in w.name??"")key=unchecked((key^c)*16777619);
            return key==0?1u:key;
        }

        internal static bool Compatible(Aircraft a,int index,Unit target)
        {
            // Unrestricted orders retain the caller's normal eligibility
            // checks, including the native any-station assessment.
            if(index==-1)return true;
            var station=Station(a,index);
            if(!SurfaceStore(station,true))return false;
            if(ReferenceEquals(target,null))return true; // area search
            if(!target||target.disabled||!target.definition||!a.definition||!a.NetworkHQ||
                target.NetworkHQ==a.NetworkHQ||target is Aircraft||target is Missile||target is Scenery)return false;
            var track=a.NetworkHQ.GetTrackingData(target.persistentID);
            if(track==null||!track.TryGetUnit(out var unit)||unit!=target)return false;
            // Match VcsRecon.Eligible and CombatAI.ChooseHQTarget. Aircraft
            // may be inbound, well outside the immediate release envelope.
            float range=Vector3.Distance(a.transform.position,target.transform.position);
            var result=CombatAI.AnalyzeTarget(station,a,track,out bool waiting,0,range,100f);
            return !waiting&&result.opportunity>0;
        }

        // Called only for a positive native score on this sortie's target.
        // Never amplify an opportunity or change threat, release authority,
        // station selection on a human aircraft, or the aircraft's loadout.
        // Long-range stores get a 100x native bias, so attenuate alternatives
        // sufficiently to let a viable requested store win that comparison.
        // No aircraft state survives the sortie or needs to be restored.
        internal static float Preference(Aircraft a,int index,WeaponStation candidate)
        {
            if(index<0||!a||!a.IsServer||a.Player!=null)return 1f;
            var selected=Station(a,index);
            return candidate==selected||!SurfaceStore(selected,true)?1f:1f/256f;
        }
    }
}
