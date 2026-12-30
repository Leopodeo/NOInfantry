// Simulation adapter. Use a straight floor to exercise the production
// lease, input gating, carrier checks, seat actions and state serialization.
// Real hatches, pose and moving cabin geometry are tested by Transit and Air.
static bool Supported=>true;
internal static bool OnFoot(Squad s,int i)=>s!=null&&s.Mode==SquadMode.Ground;
static void SetExit(object state,Squad s,int i,bool hold) {s.Deployment=hold?state:null;}
static void SetEntry(object state,Squad s,int i,bool hold) {s.Boarding=hold?state:null;}
sealed class Walker {
    internal readonly int Index;
    internal readonly uint Id;
    internal readonly Unit Carrier;
    internal object Session;
    internal Leg State;
    internal float Received,Yaw;
    internal float Head=>1.5f;
    internal Vector3 Local,Previous;
    internal Vector3 Display=>Local;
    internal Vector3 World(bool server)=>new Vector3(Local.x,Local.y,Local.z+10);
    internal Walker(Squad s,int i,Unit carrier) {Index=i;Id=s.CarrierId;Carrier=carrier;}
    internal bool Begin(Squad s) {State=Leg.Inside;Session=s.Boarding??s.Deployment;return true;}
    internal bool Walk(Squad s,VcsInput input,bool walking,bool press,float dt) {
        if(press)return false;
        if(walking)Local.z+=input.Y*dt;
        return true;
    }
    internal void Pose(Squad s) {s.Members[Index].Part.transform.position=World(s.Server);}
}
