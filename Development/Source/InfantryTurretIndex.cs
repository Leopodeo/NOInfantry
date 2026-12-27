using System.Runtime.CompilerServices;

namespace NOInfantry.Squads
{
    // One relationship per runtime clone. Never cache a target, ammo, team or
    // order here. Each of those can change during the same physics tick.
    internal static class InfantryTurretIndex
    {
        private static readonly ConditionalWeakTable<Turret,Member> slots=new ConditionalWeakTable<Turret,Member>();

        private static readonly ConditionalWeakTable<Weapon,Member> guns=new ConditionalWeakTable<Weapon,Member>();
        private static void Remember(Weapon weapon,Member member)
        {
            if(weapon==null)return;
            guns.Remove(weapon);
            guns.Add(weapon,member);
        }

        // Every emitted round passes through the sound, projectile, shelter and
        // supply hooks. A lookup must never retain a transfer to a different
        // unit, a replacement weapon or a new member array on a reused object.
        internal static Member Shooter(Weapon weapon)
        {
            if(weapon==null||weapon.attachedUnit==null)return null;
            var unit=weapon.attachedUnit;
            if(guns.TryGetValue(weapon,out var member))
            {
                var old=member.Owner;
                if(old!=null&&ReferenceEquals(old.Vehicle,unit)&&old.Members!=null&&
                    (uint)member.RuntimeIndex<(uint)old.Members.Length&&
                    ReferenceEquals(old.Members[member.RuntimeIndex],member)&&
                    (ReferenceEquals(member.Weapon,weapon)||ReferenceEquals(member.Secondary,weapon)))
                    return member;
                guns.Remove(weapon);
            }
            if(!unit.TryGetComponent<Squad>(out var s)||s.Members==null)return null;
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];
                if(m==null||(m.Weapon!=weapon&&m.Secondary!=weapon))continue;
                m.RuntimeIndex=i;
                Remember(weapon,m);
                return m;
            }
            return null;
        }

        internal static void Register(Member member)
        {
            if(member==null)return;
            Remember(member.Weapon,member);
            Remember(member.Secondary,member);
            Register(member.Turret,member);
            Register(member.SecondaryTurret,member);
        }
        private static void Register(Turret turret,Member member)
        {
            if(turret==null)return;
            slots.Remove(turret);
            slots.Add(turret,member);
        }

        // Handles clones before Bind(), replacement launchers and other mods
        // rebuilding weapon mounts. Do not retain native vehicles on misses.
        internal static Member Find(Turret turret)
        {
            if(Registered(turret,out var member))return member;
            var squad=turret.GetComponentInParent<Squad>();
            if(squad==null||squad.Members==null)return null;
            foreach(var m in squad.Members)
            {
                if(m==null||(m.Turret!=turret&&m.SecondaryTurret!=turret))continue;
                Register(turret,m);
                return m;
            }
            return null;
        }
        internal static bool Registered(Turret turret,out Member member)
        {
            if(!slots.TryGetValue(turret,out member))return false;
            if(member.Owner!=null&&(ReferenceEquals(member.Turret,turret)||ReferenceEquals(member.SecondaryTurret,turret)))return true;
            slots.Remove(turret);
            member=null;
            return false;
        }
    }
}
