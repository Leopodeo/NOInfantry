namespace NOInfantry.Squads
{
    // One extensible definition of static infantry positions. Add future
    // autocannon, missile, artillery and fortification roles here instead of
    // cloning separate stationary/movement detection systems.
    internal static class Emplacements
    {
        internal static bool Deployed(Squad squad,Member member,float speed)
        {return squad!=null&&member!=null&&!member.Model.Dead&&squad.Mode==SquadMode.Ground&&squad.DugIn&&squad.StationaryForPose&&speed<.4f&&CrewServed(squad,member);}
        internal static bool CrewServed(Squad squad,Member member)
        {
            return member!=null&&(member.Role==Role.Mortar||
                   member.Role==Role.MachineGun&&squad!=null&&(squad.Spec.Key=="MG_TEAM"||AirDefense.HasCannon(squad.Spec,member.Role)));
        }
    }
}
