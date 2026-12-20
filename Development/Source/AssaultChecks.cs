using Cysharp.Threading.Tasks;
namespace NOInfantry.Squads
{
    // The enabled-turret fixture supersedes the old hand-aimed AT-145 test.
    internal static class AssaultChecks
    {
        internal static UniTask Run(){return WeaponsRevisionChecks.Run();}
    }
}
