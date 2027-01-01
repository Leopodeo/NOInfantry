#Requires -Version 7.0
param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$Candidate=(Join-Path $PSScriptRoot '../../Build/Expansion/VCSInfantry.dll')
)
$ErrorActionPreference='Stop'
$file=(Resolve-Path -LiteralPath $Candidate).ProviderPath
$managed=Join-Path $GamePath 'NuclearOption_Data\Managed'
$core=Join-Path $GamePath 'BepInEx\core'
if (!(Test-Path -LiteralPath "$managed\UnityEngine.CoreModule.dll")) { throw 'Pass -GamePath with the game installation root.' }

# Exercise the compiled implementation. Do not initialize a Unity scene or
# replace the production decoder with a test double. No game process required.
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;

public static class VcsLinkChecks
{
    const BindingFlags Methods = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidDataException(reason);
    }

    public static void Run(string file, string managed, string core, string inventory)
    {
        ResolveEventHandler resolve = (sender,args) => {
            string name = new AssemblyName(args.Name).Name + ".dll";
            foreach (var dir in new[]{managed, core, Path.GetDirectoryName(file)})
            {
                string path = Path.Combine(dir, name);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        AppDomain.CurrentDomain.AssemblyResolve += resolve;
        try { var dll=Assembly.LoadFrom(file); Verify(dll); CheckCatalog(dll,File.ReadAllLines(inventory)); }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolve; }
    }

    // Run the deployed vehicle rules without creating Unity objects. Ground
    // physics, network replay, real gate movement and AI are separate scenarios.
    static void CrewRules(Assembly dll)
    {
        const string prefix="NOInfantry.Squads.";
        var rules=dll.GetType(prefix+"VehicleRules",true);
        var intent=dll.GetType(prefix+"VehicleIntent",true);
        var seat=dll.GetType(prefix+"VehicleSeat",true);
        var drive=rules.GetMethod("CanDrive",Methods);
        var shoot=rules.GetMethod("CanShoot",Methods);
        var aim=rules.GetMethod("ValidAim",Methods);
        var live=rules.GetMethod("Live",Methods);
        var newer=rules.GetMethod("Newer",Methods);
        int combinations=0;
        foreach(var role in Enum.GetValues(seat))
        {
            string name=role.ToString();
            bool door=name=="Port"||name=="Starboard";
            foreach(bool wheel in new[]{false,true})
            foreach(bool gun in new[]{false,true})
            {
                bool expectedDrive=name=="Driver"||name=="Commander"&&!wheel;
                bool expectedShot=door||name=="Gunner"||name=="Commander"&&!gun;
                Check((bool)drive.Invoke(null,new object[]{role,wheel})==expectedDrive,"Driver role "+name);
                Check((bool)shoot.Invoke(null,new object[]{role,gun})==expectedShot,"Gunner role "+name);
                combinations++;
            }
            if(name=="Passenger")continue;
            float limit=door?59:name=="Driver"?105:180;
            float high=door?62:name=="Driver"?58:75;
            float low=door?-12:name=="Driver"?-32:-85;
            foreach(float sign in new[]{-1f,1f})
            {
                bool InArc(float yaw,float pitch)=>(bool)aim.Invoke(null,new object[]{role,yaw,pitch});
                Check(InArc(limit*sign,low)&&InArc(limit*sign,high),"Valid arc "+name);
                Check(!InArc((limit+.1f)*sign,0)&&!InArc(0,low-.1f)&&!InArc(0,high+.1f),"Excess arc "+name);
                Check(!InArc(float.NaN,0)&&!InArc(0,float.PositiveInfinity),"Nonfinite arc "+name);
            }
        }
        Check(combinations==24,"Check new crew seats");
        for(int bits=0;bits<32;bits++)
            Check((bool)live.Invoke(null,new object[]{(bits&1)!=0,(bits&2)!=0,(bits&4)!=0,(bits&8)!=0,(bits&16)!=0})==(bits==31),
                "Rejected or granted the wrong lease "+bits);
        foreach(var x in new (uint next,uint last,bool accept)[]{(1,0,true),(0,0,false),(5,5,false),
            (4,5,false),(0,uint.MaxValue,false),(1,uint.MaxValue,true),(uint.MaxValue,1,false)})
            Check((bool)newer.Invoke(null,new object[]{x.next,x.last})==x.accept,"Vehicle input order");
        Console.WriteLine("PASS  {0} seat combinations, crew viewing arcs, 32 lease states and 7 crew sequence cases",combinations);

        var read=intent.GetMethod("Read",Fields);
        var flags=intent.GetProperty("Flags",Fields);
        for(int value=0;value<=255;value++)
        {
            var input=Activator.CreateInstance(intent);
            bool ok=(bool)read.Invoke(input,new object[]{(byte)value});
            Check(ok==(value<32)&&(!ok||(byte)flags.GetValue(input)==value),"Vehicle input flags "+value);
        }
        foreach(string axis in new[]{"Turn","Throttle","Azimuth","Pitch"})
        foreach(float value in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity,181,-181})
        {
            var input=Activator.CreateInstance(intent);
            intent.GetField(axis,Fields).SetValue(input,value);
            Check(!(bool)read.Invoke(input,new object[]{(byte)0}),"Vehicle axis "+axis);
        }
        Console.WriteLine("PASS  256 vehicle flag values and 20 invalid vehicle axes");

        var pedals=rules.GetMethod("Pedals",Methods);
        int count=0;
        foreach(float limit in new[]{10f/3.6f,25f/3.6f,40f/3.6f,28f})
        foreach(float speed in new[]{-30f,-limit,-1f,0f,1f,limit,30f})
        foreach(float demand in new[]{-1f,0f,1f})
        foreach(bool tracks in new[]{false,true})
        foreach(bool brake in new[]{false,true})
        {
            object[] args={speed,limit,1f,demand,brake,tracks,null,null,null};
            pedals.Invoke(null,args);
            float throttle=(float)args[6],steer=(float)args[7],stop=(float)args[8];
            Check(Math.Abs(throttle)<=1&&Math.Abs(steer)<=1&&stop>=0&&stop<=1,"Pedal envelope");
            if(brake||speed*demand<-.8f)Check(throttle==0&&stop==1,"Brake before reversing");
            if(Math.Abs(speed)>=limit)Check(throttle==0,"Limiter exceeded");
            if(!brake&&speed==0&&demand!=0)Check(demand*throttle>0&&stop==0,"Initial acceleration");
            if(speed==0)Check(tracks?steer>0:steer==0,"Stationary steering");
            count++;
        }
        Console.WriteLine("PASS  {0} speed, direction, brake and steering combinations",count);
    }

    static void CheckCatalog(Assembly dll,string[] stock)
    {
        var available=new System.Collections.Generic.HashSet<string>();
        foreach(var line in stock)available.Add(line.Split('\t')[0]);
        var deploy=dll.GetType("NOInfantry.Squads.VcsDeployment",true);
        var item=deploy.GetNestedType("Item",BindingFlags.NonPublic);
        var pool=(Array)deploy.GetField("pool",Methods).GetValue(null);
        var lookup=deploy.GetMethod("PoolKey",Methods);
        var valid=item.GetMethod("Valid",Fields);
        object Vehicle(int slot)
        {
            var v=Activator.CreateInstance(item);
            item.GetField("Team",Fields).SetValue(v,(byte)255);
            item.GetField("Seat",Fields).SetValue(v,(byte)slot);
            return v;
        }
        var seen=new System.Collections.Generic.HashSet<string>();
        var pages=new System.Collections.Generic.HashSet<string>();
        var roster=(System.Collections.IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(item));
        string previous="";
        int invalid=0;
        for(int i=0;i<256;i++)
        {
            var x=Vehicle(i);
            if(i>=pool.Length)
            {
                Check(!(bool)valid.Invoke(x,null),"Invalid chassis index accepted at "+i);
                invalid++;continue;
            }
            int kind=(byte)item.GetProperty("Hull",Fields).GetValue(x);
            string key=(string)lookup.Invoke(null,new object[]{kind});
            string title=(string)item.GetProperty("Name",Fields).GetValue(x);
            string code=(string)item.GetProperty("Badge",Fields).GetValue(x);
            Check(seen.Add(key)&&available.Contains(key)&&key.IndexOf("TBM",StringComparison.Ordinal)<0,"Unlisted or repeated vehicle "+key);
            if(i<2)Check(key==(i==0?"MBT1":"MBT")&&kind==(i==0?4:9),"Original tank slot changed");
            if(code!=previous)Check(pages.Add(code),"Chassis groups must stay adjacent");
            previous=code;
            Check(title.Length>0&&title.Length<=24&&code.Length<=3,"Selection label "+title);
            int cost=(int)item.GetMethod("Cost",Fields).Invoke(x,new object[]{0});
            Check(cost==2||cost==3,"Unexpected cost");
            foreach(int rank in new[]{cost*3-1,cost*3})
                Check((int)item.GetMethod("Cost",Fields).Invoke(x,new object[]{rank})==(rank==cost*3?0:cost),"Rank price for "+title);
            foreach(string extra in new[]{"Solo","Carrier"})
            {
                var broken=Vehicle(i);
                item.GetField(extra,Fields).SetValue(broken,extra=="Solo"?(object)true:(byte)1);
                Check(!(bool)valid.Invoke(broken,null),"Vehicle accepted "+extra);
                invalid++;
            }
            roster.Clear();roster.Add(x);
            byte[] order=(byte[])deploy.GetMethod("Packet",Methods).Invoke(null,new object[]{5u,(ushort)4,true,roster});
            Check(order.Length==20&&BitConverter.ToUInt32(order,0)==5u&&BitConverter.ToUInt16(order,5)==4&&order[7]==1&&order[8]==1&&order[9]==255&&order[10]==i&&order[11]==0&&order[12]==0,"Deployment request");
            // Ground orders now carry seven more bytes for formation and catalogue identity.
            Check(order[13]==0xd6&&order[14]==0&&order[15]==0,"Default platoon layout");
            var decoder=deploy.GetMethod("ReadFormation",Methods);
            bool ReadPlan(byte[] bytes,int expected)
            {
                object[] args={bytes,13,roster,null};
                bool ok=(bool)decoder.Invoke(null,args);
                return ok&&(int)args[1]==expected;
            }
            Check(ReadPlan(order,20),"Rejected current deployment");
            byte[] legacy=new byte[13]; Array.Copy(order,legacy,legacy.Length);
            Check(ReadPlan(legacy,13),"Rejected legacy deployment");
            var change=(byte[])order.Clone();
            change[14]=132; change[15]=2;
            Check(ReadPlan(change,20),"Rejected explicit echelon");
            foreach(int pos in new[]{13,14,15,16,17,18,19})
            {
                var mismatch=(byte[])order.Clone();
                mismatch[pos]^=127;
                var args=new object[]{mismatch,13,roster,null};
                Check(!(bool)decoder.Invoke(null,args),"Invalid formation byte accepted at "+pos);
            }
        }
        Check(pool.Length==31&&pages.Count==9,"Review changed vehicle inventory");
        Console.WriteLine("PASS  {0} stock vehicle slots across {1} groups, costs, rank thresholds, order encoding and {2} invalid choices. Verified legacy and current formation decoding and 217 invalid suffixes",pool.Length,pages.Count,invalid);
    }

    static void Verify(Assembly dll)
    {
        var link = dll.GetType("NOInfantry.Squads.VcsLink", true);
        var input = dll.GetType("NOInfantry.Squads.VcsInput", true);
        var read = link.GetMethod("ReadInput", Methods);
        var write = link.GetMethod("WriteInput", Methods);
        var newer = link.GetMethod("Newer", Methods);
        var isRequest = link.GetMethod("IsRequest", Methods);
        var infantry=Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(dll.Location),"NOInfantry.dll"));
        var allows = infantry.GetType("NOInfantry.Squads.SquadOwnership", true).GetMethod("Allows", Methods);
        string[] names = { "X", "Y", "Yaw", "Pitch", "Sprint", "Crouch", "Fire", "Aim", "Reload", "Slot", "Prone" };
        FieldInfo[] fields = Array.ConvertAll(names, n => input.GetField(n, Fields));
        float[] axis = { -1f, -.125f, 0f, .625f, 1f };
        float[] yaw = { -360000f, -90.125f, 0f, 315.5f, 360000f };
        float[] pitch = { -90f, -60.5f, 0f, 1.125f, 90f };
        int cases = 0;
        foreach (float x in axis)
        foreach (float y in axis)
        foreach (float h in yaw)
        foreach (float v in pitch)
        for (int flags=0; flags<=byte.MaxValue; flags++)
        {
            // Bits 4..6 encode one of the eight inventory slots. Prone
            // uses bit 7 and requires the crouched, non-sprinting stance.
            if ((flags & 128)!=0 && (flags & 3)!=2) continue;
            var value = Activator.CreateInstance(input);
            float[] original = {x, y, h, v};
            for (int i=0;i<4;i++) fields[i].SetValue(value,original[i]);
            for (int i=0;i<4;i++) fields[i+4].SetValue(value,(flags & 1<<i)!=0);
            // Reload is its own press counter. It must not alias an aim/fire flag.
            fields[8].SetValue(value,true);
            fields[9].SetValue(value,(byte)((flags>>4)&7));
            fields[10].SetValue(value,(flags&128)!=0);
            int offset = (cases & 1) == 0 ? 8 : 17; // control input and pose carrier
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(new byte[offset]);
            write.Invoke(null,new object[]{writer,value});
            byte[] data = stream.ToArray();
            Check(data.Length == offset + 17 && data[offset+16] == flags,"Unexpected flag layout or input body length.");
            for (int i=0;i<4;i++) Check(BitConverter.ToSingle(data,offset+4*i)==original[i],"Wrong wire order.");
            var arguments = new object[]{data,offset,null};
            Check((bool)read.Invoke(null,arguments),"Valid input rejected.");
            for (int i=0;i<fields.Length;i++) if(i!=8) Check(Equals(fields[i].GetValue(value),fields[i].GetValue(arguments[2])),"Round trip failed for "+names[i]);
            Check(!(bool)fields[8].GetValue(arguments[2]),"Unexpected reload command in pose.");
            cases++;
        }
        Check(cases==100000,"Missing stance or inventory combinations.");
        Console.WriteLine("PASS  {0} input round trips with exact wire layout",cases);

        int rejected = 0;
        foreach (int p in new[]{8,17})
        {
            for (int flags=128;flags<256;flags++)
            {
                if((flags&3)==2)continue;
                byte[] b = new byte[p+17];
                b[p+16]=(byte)flags;
                Check(!(bool)read.Invoke(null,new object[]{b,p,null}),"Invalid prone stance accepted.");
                rejected++;
            }
            float[] limits = {1,1,360000,90};
            for (int i=0;i<4;i++)
            foreach (float bad in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity,
                float.MaxValue,float.MinValue,limits[i]+.125f,-limits[i]-.125f})
            {
                byte[] b = new byte[p+17];
                BitConverter.GetBytes(bad).CopyTo(b,p+i*4);
                Check(!(bool)read.Invoke(null,new object[]{b,p,null}),"Invalid "+names[i]+" accepted.");
                rejected++;
            }
        }
        Console.WriteLine("PASS  {0} invalid flags, nonfinite or out-of-range values rejected",rejected);

        var pairs = new (uint next,uint last,bool accept)[] {
            (0,0,false), (1,0,true), (42,42,false), (41,42,false), (43,42,true),
            (0,uint.MaxValue,false), (1,uint.MaxValue,true), (uint.MaxValue,1,false),
            (uint.MaxValue,uint.MaxValue-1,true), (1,0x80000001u,false), (0x80000001u,1,false),
            (0x80000000u,1,true), (0x80000002u,1,false)
        };
        foreach (var p in pairs)
            Check((bool)newer.Invoke(null,new object[]{p.next,p.last})==p.accept,"Sequence mismatch "+p.next+" after "+p.last);
        Console.WriteLine("PASS  {0} sequence checks including duplicates, replay and wraparound",pairs.Length);
        for (int kind=0;kind<=255;kind++)
            Check((bool)isRequest.Invoke(null,new object[]{(byte)kind})==(kind==80||kind==81||kind==82),"Bad request kind "+kind);
        Console.WriteLine("PASS  256 message kinds checked for server request routing");

        int ownership = 0;
        foreach (bool team in new[]{false,true})
        foreach (ulong owner in new ulong[]{0,17,ulong.MaxValue})
        foreach (ulong actor in new ulong[]{17,23,ulong.MaxValue})
        {
            bool accepted = (bool)allows.Invoke(null,new object[]{team,owner,actor});
            Check(accepted==(team && (owner==0 || owner==actor)),"Ownership mismatch.");
            ownership++;
        }
        Console.WriteLine("PASS  {0} faction and deployment owner checks",ownership);
        CrewRules(dll);
    }
}
'@
Write-Output "Compiled candidate $file"
Write-Output "SHA256 $((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash)"
[VcsLinkChecks]::Run($file,$managed,$core,(Join-Path $PSScriptRoot '../Fleet/Stock.tsv'))
