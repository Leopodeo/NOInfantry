namespace NOInfantry.Squads
{
    // UI order only. Catalogue indices, hashes, cargo arrays and callbacks
    // retain the original indices, including the distinct mortar and AA mounts.
    internal static class CargoRosterOrder
    {
        internal static readonly int[] Indices={6,0,7,15,16,38,1,2,3,12,20,22,18,21,4,37,9,25,8,14,10,13,19,17,5,11};
        internal static string Header(int index)=>index==6?"Ground squads":index==1?"Weapon teams":index==18?"Logistics & engineering":index==4?"Reconnaissance & rescue":index==10?"Airborne":null;
    }
}
