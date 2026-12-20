using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class ParachuteKitCargo : MonoBehaviour { }

    internal static class ParachuteKit
    {
        internal const string Missing="This squad has no parachutes. Use ground unload or fast rope.";
        internal static bool Equipped(MountedUnit cargo) => cargo!=null&&cargo.GetComponent<ParachuteKitCargo>()!=null;
        internal static bool Available(Squad squad) => squad!=null&&!SupportTeams.GroundOnly(squad.Spec)&&!Motorbikes.Is(squad.Spec)&&(squad.OptionalParachutes||ParachutePlan.Capable(squad.Spec));
        internal static bool Available(MountedUnit cargo) => cargo!=null&&!SupportTeams.GroundOnly(cargo.definition?.unitPrefab.GetComponent<Squad>()?.Spec)&&!Motorbikes.Is(cargo.definition?.unitPrefab.GetComponent<Squad>()?.Spec)&&(Equipped(cargo)||
            (cargo!=null&&cargo.definition!=null&&ParachutePlan.Capable(cargo.definition.unitPrefab.GetComponent<Squad>()?.Spec)));

        internal static void Equip(Squad squad)
        {
            if(SupportTeams.GroundOnly(squad.Spec)||squad.OptionalParachutes||ParachutePlan.Capable(squad.Spec))return;
            squad.OptionalParachutes=true;
            foreach(var member in squad.Members)
            {
                ApplyCapacity(member.Weapon);
                ApplyCapacity(member.Secondary);
            }
            foreach(var station in squad.Vehicle.weaponStations){station.AssessAmmo();station.AccountAmmo();}
            if(squad.Server)SquadNet.Dirty=true;
        }

        private static void ApplyCapacity(Weapon weapon)
        {
            if(weapon==null)return;
            int half=Mathf.Max(0,weapon.GetFullAmmo()/2);
            if(weapon is Gun gun)
            {
                int originalSize=Mathf.Max(1,F.Get<int>(gun,"magazineCapacity"));
                int size=originalSize;
                // Keep native magazines and rearm. Prefer the original
                // capacity, then an exact smaller magazine when practical.
                if(half>0)
                {
                    size=Mathf.Min(half,originalSize);
                    int minimum=Mathf.Max(1,originalSize/2);
                    while(size>minimum&&half%size!=0)size--;
                }
                int magazines=half/size;
                int remaining=Mathf.Min(magazines*size,SquadSupply.GunAmmo(gun));
                int loaded=Mathf.Min(size,remaining);
                int reserve=(remaining-loaded)/size;
                F.Set(gun,"magazineCapacity",size);
                F.Set(gun,"maxMagazines",magazines-1);
                F.Set(gun,"bulletsLoaded",loaded);
                F.Set(gun,"magazines",reserve);
                F.Set(gun,"timeUntilReload",0f);
                gun.ammo=loaded+reserve*size;
            }
            else if(weapon is MissileLauncher missile)
            {
                F.Set(missile,"maxAmmo",half);
                missile.ammo=Mathf.Min(half,missile.ammo);
            }
            else if(weapon is DemolitionWeapon charges)
            {
                int remaining=charges.ammo;charges.SetCapacity(half);
                charges.ammo=Mathf.Min(remaining,half);
            }
        }
    }
}
