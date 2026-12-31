namespace NOInfantry.Squads
{
    // Both stock and player flights use the same airframe, sound and rotor animation.
    internal static partial class VcsFpv
    {
        static void Present(Flight f,bool riding)
        {
            f.Model??=new FpvSquad.View();
            f.Model.Update(f.Position,f.Rotation,f.Motor,riding);
        }
    }
}
