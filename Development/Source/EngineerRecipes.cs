namespace NOInfantry.Squads
{
    internal static class EngineerRecipes
    {
        internal static readonly string[] Names={"Helipad FOB","23mm AA Gun","20mm PIVADS","AT-145 Launcher","Ammunition Cache (100kg)","Protective Barricade","155mm Howitzer","Infantry Bunker","Pillbox"};
        internal static readonly int[] Costs={240,120,80,160,120,40,240,320,280};
        internal static readonly float[] Seconds={25,20,15,25,20,10,35,40,35};
        internal static bool Valid(int index)=>index>=0&&index<Names.Length;
    }
}
