public static partial class VcsSimulation {
    static Squad s=>World.Authority;
    static Squad c=>World.Replica;
    static Queue<InfantryPacket> up=>World.Uplinks[1].Inbox;
    static Queue<InfantryPacket> down=>World.Peer.Inbox;
    static List<string> report=new();
    static void Check(bool ok,string text){
        if(!ok)throw new InvalidOperationException("FAIL "+text);
        report.Add("PASS "+text);
    }
    static void Upload(){
        World.Server=true;
        while(up.Count>0)H.ServerMessage(World.Peer,up.Dequeue());
    }
    static void Download(){
        World.Server=false;
        while(down.Count>0)if(!C.ClientMessage(down.Dequeue()))throw new Exception("Packet not recognized");
    }
    static void TimeStep(float dt=.1f){Time.unscaledTime+=dt;}
    static void Claim(int i){
        TimeStep();World.Server=false;C.Take(c,i);
        if(up.Count!=1||up.Peek().Kind!=80)throw new Exception("Missing request");
        Upload();
        if(down.Count!=1||down.Peek().Kind!=83)throw new Exception("Missing reply");
        Download();
    }
    static InfantryPacket Send(VcsInput input){
        TimeStep();World.Server=false;C.Tick(input);
        return up.Peek();
    }
    static InfantryPacket Simulate(){
        Upload();H.Tick(default);var snapshot=down.Peek();Download();return snapshot;
    }
    public static string[] Run(){
        report.Clear(); Reset();
        World.Remote.HQ=new Faction(); Claim(0);
        Check(C.Local==null&&!H.Active(s,0),"Wrong faction refused");
        World.Remote.HQ=World.Friendly;s.CommandOwner=1;Claim(0);
        Check(C.Local==null&&!H.Active(s,0),"Another deployment owner refused");
        s.CommandOwner=0;SquadNet.Visible=false;Claim(0);
        Check(C.Local==null&&!H.Active(s,0),"Unobserved squad refused");
        SquadNet.Visible=true;c.Vehicle.NetId++;Claim(0);
        Check(C.Local==null&&!H.Active(s,0),"Stale unit network ID refused");
        c.Vehicle.NetId--;
        var aircraft=World.Remote.Aircraft=new Aircraft{Player=World.Remote,Landed=false, persistentID=new PersistentID{Id=95}};
        Claim(2);
        Check(C.Local==null&&!H.Active(s,2),"Host refused airborne pilot on existing squad");
        aircraft.Landed=true;aircraft.rb.linearVelocity.x=3;Claim(2);
        Check(C.Local==null&&!H.Active(s,2),"Host refused moving pilot on existing squad");
        aircraft.Landed=false;aircraft.Ejected=true;Claim(2);
        Check(C.Local==c&&H.Active(s,2),"Ejected pilot can join a soldier");
        C.Release();Upload();
        aircraft.Ejected=false;aircraft.Landed=true;aircraft.rb.linearVelocity.x=0;
        s.Mode=c.Mode=SquadMode.Carried;
        s.CarrierId=c.CarrierId=World.Air[0].persistentID.Id;
        H.ReservePassenger(World.Remote,World.Peer,s,30);
        H.Take(s,2);
        Check(H.Local==null&&!H.Active(s,2)&&s.CommandOwner==0,"Converting passenger reserved without taking AI control or changing command ownership");
        World.Server=false;C.CancelPassenger(29);Upload();H.Take(s,2);
        Check(H.Local==null,"Stale cancellation cannot free a newer reservation");
        World.Server=false;C.CancelPassenger(30);Upload();H.Take(s,2);
        Check(H.Local==s,"Activation cancellation frees the passenger");
        H.Release();
        H.ReservePassenger(World.Remote,World.Peer,s,31);
        TimeStep(H.BoardingWindow+.01f);H.Tick(default);H.Take(s,2);
        Check(H.Local==s,"Abandoned passenger reservation expires");
        H.Release();
        H.ReservePassenger(World.Remote,World.Peer,s,32);
        H.Forget(World.Peer);H.Take(s,2);
        Check(H.Local==s,"Disconnect clears passenger reservation");
        H.Release();
        H.ReservePassenger(World.Remote,World.Peer,s,33);
        World.Server=false;TimeStep();C.Take(c,0);C.Take(c,1);
        Check(C.Pending&&up.Count==1,"Rapid second tap preserves the unanswered request");
        Upload();Download();
        Check(C.Local==c&&C.Index==0&&H.Controls(World.Remote,s)&&!H.Controls(World.Host,s)&&s.CommandOwner==0,"Remote acquired leader without changing command ownership");
        World.Server=false;C.CancelPassenger(33);Upload();
        Check(C.Local==c&&H.Active(s,0),"Late reservation cancellation leaves the granted soldier alone");
        s.Mode=c.Mode=SquadMode.Ground;
        s.CarrierId=c.CarrierId=0;
        World.Server=true; H.Take(s,1);
        Check(H.Local==null&&H.Active(s,0)&&!H.Active(s,1)&&Vcs.Notice.Contains("Another player"),"Competing host claim refused");
        var first=Send(new VcsInput{Y=1,Aim=true,Fire=true,Pitch=3,Yaw=90});
        var oldPose=Simulate();
        Check(first.Data.Length==27&&oldPose.Data.Length==69&&VcsMotor.Intent.Aim&&C.Ammo==29&&C.Shots==1&&C.Reserve==210&&Math.Abs(C.Feet.z-.4)<.001,
              "Authority received movement and trigger, peer received position, shot count and ammunition");
        Send(new VcsInput{Y=1,Fire=true});Simulate();TimeStep(.06f);
        Check(C.Ammo==28&&C.Shots==2&&Math.Abs(C.Feet.z-.8)<.001,"Second pose interpolated to correct endpoint");
        down.Enqueue(oldPose);Download();
        Check(C.Shots==2&&C.Ammo==28,"Out-of-order pose ignored");
        Send(default);up.Enqueue(first);Simulate();
        Check(!VcsMotor.Intent.Fire&&C.Shots==2,"Stale movement and fire datagram ignored");
        Send(new VcsInput{Reload=true,Fire=true});up.Clear();
        Send(default);Simulate();
        Check(C.Shots==3&&C.Ammo==27&&C.Reloading,"Dropped tap recovered once using trigger and reload counters");
        Send(default);Simulate();
        Check(C.Shots==3&&!C.Reloading,"Recovered tap does not latch");
        Claim(1);
        Check(C.Index==1&&H.Active(s,1)&&!H.Active(s,0)&&s.Members[0].Stops==1,"Member switch stops previous control");
        up.Enqueue(first);Simulate();
        Check(C.Shots==0&&C.Ammo==30&&!VcsMotor.Intent.Fire,"Previous assignment token rejected");
        s.Members[1].Dead=true;s.Members[0].Dead=true;
        TimeStep(); World.Server=true;H.Tick(default);Download();
        Check(C.Index==2&&H.Active(s,2)&&!H.Active(s,1),"Surviving member promoted and control reassigned");
        s.Mode=c.Mode=SquadMode.Carried;
        c.Members[2].Part.transform.position.z=30;
        Send(new VcsInput{Y=1,Fire=true});Simulate();
        Check(C.Local==c&&C.Index==2&&C.Feet.z==30,"Carried member retains assignment and uses local seat transform");
        s.Mode=c.Mode=SquadMode.Ground;
        Send(new VcsInput{Y=1,Fire=true});Simulate();
        TimeStep(.26f);Simulate();
        Check(!VcsMotor.Intent.Fire&&VcsMotor.Intent.Y==0&&C.Index==2,"Input silence neutralizes intent before control expires");
        TimeStep(3.6f);Simulate();
        Check(C.Local==null&&!H.Active(s,2),"Remote timeout revoked assignment and notified peer");
        Claim(2);World.Server=false;C.Release();Upload();
        Check(!H.Active(s,2)&&C.Local==null&&s.CommandOwner==0,"Voluntary return cleared both endpoints");
        H.Take(s,2);H.Tick(default);Download();
        Check(H.Local==s&&C.Local==null&&C.Active(c,2),"Host acquired released member, client observes without taking control");
        World.Server=true;H.Release();TimeStep(.61f);World.Server=false;C.Tick(default);
        Check(!C.Active(c,2)&&H.Local==null,"Observer pose expired after host return");
        Claim(2); World.Server=true;H.Forget(World.Peer);
        Check(!H.Active(s,2),"Disconnect released server assignment");
        World.Server=false;C.Clear();Claim(2);World.Remote.HQ=new Faction();Simulate();
        Check(C.Local==null&&!H.Active(s,2),"Faction change revoked existing assignment");
        World.Remote.HQ=World.Friendly;TimeStep();C.Take(c,2);C.Release();Upload();Download();
        Check(C.Local==null&&!H.Active(s,2),"Cancelled acquisition ignores its delayed grant");
        World.Air[0]=aircraft;
        s.Mode=c.Mode=SquadMode.Carried;
        s.CarrierId=c.CarrierId=aircraft.persistentID.Id;
        s.Members[0].Dead=false;
        Claim(2);
        aircraft.Landed=false;VcsFerry.Flight=aircraft;
        s.CarrierId++;Claim(0);
        Check(C.Index==2&&H.Active(s,2),"A different aircraft cannot grant an airborne member switch");
        s.CarrierId--;Claim(0);
        Check(C.Index==0&&H.Active(s,0),"Active ferry permits a switch within the same squad");
        s.Members[0].Dead=true;TimeStep();World.Server=true;H.Tick(default);Download();
        Check(C.Index==2&&H.Active(s,2),"Active ferry preserves succession after a member dies");
        s.Mode=c.Mode=SquadMode.Ground;s.CarrierId=c.CarrierId=0;
        s.Members[0].Dead=false;Claim(0);
        Check(C.Index==2&&H.Active(s,2),"A hovering aircraft alone cannot grant an on-foot switch");
        VcsFerry.Covered=s;Claim(0);
        Check(C.Index==0&&H.Active(s,0),"The same passenger can switch after a confirmed rope exit");
        C.Release();Upload();Claim(2);
        Check(C.Local==null&&!H.Active(s,2),"Active ferry cannot authorize a new airborne acquisition");
        AdditionalScenarios();
        report.Add(report.Count+" checks passed");
        return report.ToArray();
    }
}
