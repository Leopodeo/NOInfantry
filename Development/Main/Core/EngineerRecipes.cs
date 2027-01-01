namespace NOInfantry.Squads
{
    internal static class EngineerRecipes
    {
        internal static string[] Names={"Helipad FOB","23mm AA Gun","20mm PIVADS","AT-145 Launcher","Ammunition Cache (100kg)","Protective Barricade","155mm Howitzer","Infantry Bunker","Pillbox"};
        internal static int[] Costs={240,120,80,160,120,40,240,320,280};
        internal static float[] Seconds={25,20,15,25,20,10,35,40,35};
        // Original IDs 0–8 remain stable. An optional field weapon is registered
        // before any engineer screens are constructed, on every active peer.
        internal static int Extension=-1;
        internal static int AppendField(string name,int cost,float seconds)
        {
            if(Extension>=0)return Extension;
            int slot=Names.Length;
            System.Array.Resize(ref Names,slot+1);
            System.Array.Resize(ref Costs,slot+1);
            System.Array.Resize(ref Seconds,slot+1);
            Names[slot]=name;Costs[slot]=cost;Seconds[slot]=seconds;
            return Extension=slot;
        }
        internal static void RollbackField()
        {
            if(Extension<0)return;
            System.Array.Resize(ref Names,Extension);
            System.Array.Resize(ref Costs,Extension);
            System.Array.Resize(ref Seconds,Extension);
            Extension=-1;
        }
        internal static int FieldKind(int recipe)
        {
            if(recipe>0&&recipe<=3)return recipe-1;
            if(recipe==6)return 3;
            return Extension>=0&&recipe==Extension?FieldVariants.ExtensionKind:-1;
        }
        internal static bool Valid(int index)=>index>=0&&index<Names.Length;
    }
}
