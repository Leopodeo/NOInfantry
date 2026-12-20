using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using NuclearOption.SavedMission;

namespace NOInfantry.Squads
{
    internal static class LoadoutExtensions
    {
        private static readonly ConditionalWeakTable<Loadout,LoadoutWeaponSlots> views =
            new ConditionalWeakTable<Loadout,LoadoutWeaponSlots>();

        internal static LoadoutWeaponSlots WeaponSlots(this Loadout loadout) =>
            views.GetValue(loadout, key=>new LoadoutWeaponSlots(key.mounts));

        internal static bool SameManifest(this Loadout first,Loadout second)
        {
            if(first.mounts.Count!=second.mounts.Count)return false;
            for(int i=0;i<first.mounts.Count;i++)
            {
                var a=first.mounts[i];var b=second.mounts[i];
                if(a.WeaponMount!=b.WeaponMount||a.MountType!=b.MountType)return false;
                var left=a.CargoLoad?.CarriedUnits;var right=b.CargoLoad?.CarriedUnits;
                if((left?.Count??0)!=(right?.Count??0)||
                    left!=null&&left.Count>0&&!left.SequenceEqual(right))return false;
            }
            return true;
        }
    }

    // Infantry occupy individual mount stations. Native cargo retains its own
    // CargoLoad record, including the contents selected in the stock cargo UI.
    internal sealed class LoadoutWeaponSlots : IEnumerable<WeaponMount>
    {
        private readonly List<Loadout.Mount> slots;
        internal LoadoutWeaponSlots(List<Loadout.Mount> slots) => this.slots=slots;

        internal int Count => slots.Count;
        internal WeaponMount this[int index]
        {
            get => slots[index].WeaponMount;
            set
            {
                if(slots[index].WeaponMount==value)return;
                slots[index]=Loadout.Mount.FromWeaponMountSafe(value);
            }
        }

        internal static Loadout Create(IEnumerable<WeaponMount> weapons)
        {
            var loadout=new Loadout();
            var view=loadout.WeaponSlots();
            foreach(var weapon in weapons)view.Add(weapon);
            return loadout;
        }

        internal void Add(WeaponMount weapon) => slots.Add(Loadout.Mount.FromWeaponMountSafe(weapon));
        internal void RemoveRange(int start,int count) => slots.RemoveRange(start,count);

        public IEnumerator<WeaponMount> GetEnumerator()
        {
            foreach(var slot in slots)yield return slot.WeaponMount;
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
