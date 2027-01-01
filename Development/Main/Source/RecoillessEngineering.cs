namespace NOInfantry.Squads
{
    internal static partial class VcsRecoilless
    {
        internal static int Recipe { get; private set; }=-1;
        internal const int ConstructionCost=100;
        internal const float ConstructionTime=18f;
        static void RegisterProject()
        {
            if(Recipe>=0)return;
            Recipe=EngineerRecipes.AppendField("VR-96 Recoilless Rifle",ConstructionCost,ConstructionTime);
            originals.Push(EngineerRecipes.RollbackField);
        }
    }
}
