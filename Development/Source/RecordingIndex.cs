// Runtime sound layout. Both the base mix and the 0.9.22 foley are presentation only.
namespace NOInfantry.Squads
{
    internal enum Recording : byte
    {
        Turf,
        Hard,
        Deck,
        Plank,
        Gravel,
        Cloth,
        Rifle,
        MachineGun,
        Marksman,
        BurstCannon,
        FieldGun,
        Mortar,
        ReportTail,
        LowTail,
        MagOut,
        MagIn,
        Bolt,
        HatchClose,
        HatchOpen,
        Latch,
        Traverse,
        Pack,
        Chute,
        BootLand,
        Pusher,
        Microjet,
        Ignition,
        Launcher,
        Earth,
        Paving,
        ShellBreak,
        InteriorReturn,
        FacadeReturn,
        RigShift,
        CellInflate,
        Motorcycle,
        RollOn,
        StartBike,
        CabinBoot,
        Webbing,
        LineSlide,
        Unclip,
        Fabric,
        Collapse,
        TouchEarth,
        TouchHard,
        BikeDrive,
        StepOff,
        Buckle,
        Count
    }
    internal static class RecordingIndex
    {
        internal static readonly byte[] Variants = { 6, 6, 6, 6, 4, 3, 3, 3, 2, 2, 2, 2, 2, 2, 1, 1, 1, 3, 3, 2, 2, 1, 5, 1, 1, 1, 2, 2, 2, 2, 2, 2, 2, 2, 2, 1, 2, 1, 6, 4, 3, 2, 6, 3, 2, 2, 1, 3, 2 };
        internal const int Clips = 127;
    }
}
