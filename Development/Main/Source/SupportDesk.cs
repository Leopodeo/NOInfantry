using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsRecon
    {
        internal const CursorFlags Flag=(CursorFlags)(1<<24);
        internal static bool DeskOpen { get; private set; }
        static int deskClosed=-1,deskFrame=-1,focus,first;
        static uint deskLease,sequence,lookup;
        static int member;
        static float refreshAt,warningUntil;
        static bool ready,lostFlight;
        static string issue,subject;
        static Squad team;
        static Unit hovered;
        static GlobalPosition cue;
        static readonly List<Unit> targets=new();
        static readonly List<Row> flights=new();
        sealed class Row
        {
            internal Aircraft Plane;
            internal uint Id,Net,Crew;
            internal string Name,Who;
            internal readonly List<Store> Stores=new();
            internal bool Checked;
            internal int Store;
            internal bool Current=>Plane&&!Plane.disabled&&Plane.NetId==Net&&Plane.persistentID.Id==Id;
        }
        readonly struct Store
        {
            internal readonly int Index;
            internal readonly uint Key;
            internal readonly string Label;
            internal Store(int index,uint key,string label){Index=index;Key=key;Label=label;}
        }
        internal static int FlightCount=>flights.Count;
        internal static Aircraft Flight(int index)=>(uint)index<flights.Count?flights[index].Plane:null;
        internal static bool DeskClosedThisFrame=>deskClosed==Time.frameCount;
        static int SelectedCount
        {
            get{int n=0;foreach(var row in flights)if(row.Checked)n++;return n;}
        }
        static bool CurrentDesk=>DeskOpen&&team&&team.Vehicle&&!team.Vehicle.disabled&&team==VcsLink.Local&&
            VcsLink.Assignment(team)==deskLease&&member==VcsLink.Index&&team.Mode==SquadMode.Ground&&
            !VcsLink.Pending&&!VcsVehicle.Active&&!VcsDeath.Blocked&&!DynamicMap.mapMaximized&&
            (VcsKit.Slot==3||VcsKit.Slot==4)&&!VcsScout.Open;
        internal static void OpenDesk(Squad s,Unit contact,GlobalPosition mark,List<Unit> tracks)
        {
            if(DeskOpen)return;
            if(SupportActive){Vcs.Notify("Air support active   /   X to cancel");return;}
            if(!s||!s.Vehicle||s!=VcsLink.Local||VcsLink.Pending||VcsLink.Assignment(s)==0)return;
            team=s;member=VcsLink.Index;deskLease=VcsLink.Assignment(s);
            hovered=contact;cue=mark;targets.Clear();targets.AddRange(tracks);
            if(targets.Count>0&&targets[0])s.Vehicle.NetworkHQ?.TryGetKnownPosition(targets[0],out cue);
            subject=targets.Count>0?"Selected only   /   "+targets.Count+(targets.Count==1?" contact":" contacts"):
                hovered?"Selected only   /   "+Short(contact.unitName,28):"Area search   /   1.5 km radius";
            DeskOpen=true;deskFrame=Time.frameCount;ready=lostFlight=false;
            first=0;focus=-1;issue=null;flights.Clear();
            if(!GameManager.IsHeadless)CursorManager.SetFlag(Flag,true);
            Inspect();
        }
        static void Inspect()
        {
            refreshAt=Time.unscaledTime+2.25f;
            if(++sequence==0)++sequence;
            lookup=sequence;
            using var stream=new MemoryStream(28);
            using var w=new BinaryWriter(stream);
            w.Write(lookup);w.Write(team.Vehicle.persistentID.Id);w.Write(team.Vehicle.NetId);
            w.Write(deskLease);w.Write(cue.x);w.Write(cue.y);w.Write(cue.z);
            if(!ToHost(InspectFlights,stream.ToArray()))Warn("Awaiting connection to host");
        }
        static void Warn(string message)
        {
            issue=message;warningUntil=Time.unscaledTime+3f;
        }
        static void CloseDesk()
        {
            if(DeskOpen)
            {
                DeskOpen=false;deskClosed=Time.frameCount;
                if(!GameManager.IsHeadless)CursorManager.SetFlag(Flag,false);
            }
            flights.Clear();targets.Clear();team=null;hovered=null;lookup=deskLease=0;subject=issue=null;
        }
        static void ClearDesk()
        {
            CloseDesk();deskClosed=-1;deskRates=new();
            if(SupportBrief.Embedded)SupportBrief.Clear();
        }
        static void RefreshDesk()
        {
            if(SupportBrief.Embedded)SupportBrief.ValidateBrief(VcsLink.Local||VcsVehicle.Active);
            if(!DeskOpen)return;
            if(!CurrentDesk){CloseDesk();return;}
            if(Time.unscaledTime>=refreshAt)Inspect();
        }
        internal static void ReceiveFlights(byte[] b)
        {
            if(!CurrentDesk||b==null||b.Length<17||b.Length>23000||b[16]>ListLimit||
                BitConverter.ToUInt32(b,0)!=lookup||BitConverter.ToUInt32(b,4)!=team.Vehicle.persistentID.Id||
                BitConverter.ToUInt32(b,8)!=team.Vehicle.NetId||BitConverter.ToUInt32(b,12)!=deskLease)return;
            var fresh=new List<Row>(b[16]);
            try
            {
                using var stream=new MemoryStream(b);
                using var reader=new BinaryReader(stream);
                stream.Position=17;
                for(int i=0;i<b[16];i++)
                {
                    uint id=reader.ReadUInt32(),net=reader.ReadUInt32(),crew=reader.ReadUInt32();
                    float distance=reader.ReadSingle();
                    bool dedicated=reader.ReadBoolean();
                    string who=Short(reader.ReadString(),24);
                    int n=reader.ReadByte();
                    if(n<1||n>StoreLimit||distance<0||!TacticalRules.Finite(distance))return;
                    var row=new Row{Id=id,Net=net,Crew=crew};
                    row.Stores.Add(new Store(-1,0,"Pilot choice"));
                    for(int j=0;j<n;j++)
                    {
                        int station=reader.ReadInt32();uint key=reader.ReadUInt32();
                        int ammo=reader.ReadInt32();string name=Short(reader.ReadString(),32);
                        if(station<0||key==0||ammo<=0)return;
                        row.Stores.Add(new Store(station,key,name+"   × "+ammo));
                    }
                    if(!new PersistentID{Id=id}.TryGetUnit(out var unit)||unit is not Aircraft a||!a||!a.definition||
                       a.disabled||a.NetId!=net||a.HQ.Value!=team.Vehicle.HQ.Value)continue;
                    row.Plane=a;row.Name=Short(a.definition.unitName,24);
                    var delta=a.transform.position-cue.ToLocalPosition();
                    int bearing=Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,360f))%360;
                    row.Who=(crew!=0?Short(who,14):dedicated?"Assigned AI":"AI")+$"   /   {bearing:000}°   {Distance(distance)}";
                    fresh.Add(row);
                }
                if(stream.Position!=stream.Length)return;
            }
            catch(Exception e)when(e is IOException||e is ArgumentException||e is FormatException){return;}
            // Keep the list still under the pointer as pilots cross paths.
            // A re-equipped aircraft never silently becomes pilot's choice.
            int before=SelectedCount;
            bool onSend=focus==flights.Count;
            var focused=(uint)focus<(uint)flights.Count?flights[focus]:null;
            var merged=new List<Row>(fresh.Count);
            foreach(var old in flights)
            {
                int i=fresh.FindIndex(x=>x.Id==old.Id&&x.Net==old.Net&&x.Crew==old.Crew);
                if(i<0)continue;
                var row=fresh[i];fresh.RemoveAt(i);
                var store=old.Stores[old.Store];
                int index=row.Stores.FindIndex(x=>x.Index==store.Index&&x.Key==store.Key);
                if(index>=0){row.Store=index;row.Checked=old.Checked;}
                merged.Add(row);
            }
            flights.Clear();flights.AddRange(merged);flights.AddRange(fresh);ready=true;
            if(SelectedCount<before)
            {
                lostFlight=true;
                Warn("Flight or weapon changed. Review your selection.");
            }
            // Preserve keyboard focus by aircraft, including after a flight
            // above it leaves the list. Never select its replacement by index.
            focus=onSend?flights.Count:focused==null?-1:
                flights.FindIndex(r=>r.Id==focused.Id&&r.Net==focused.Net&&r.Crew==focused.Crew);
            KeepVisible();
        }
        internal static bool Choose(Aircraft a,int station=-1)
        {
            if(!CurrentDesk||!a)return false;
            foreach(var row in flights)
            {
                if(!row.Current||row.Plane!=a)continue;
                int index=row.Stores.FindIndex(x=>x.Index==station);
                if(index<0)return false;
                if(!row.Checked&&SelectedCount>=TacticalRules.MaxFlights){Warn("Select up to "+TacticalRules.MaxFlights+" aircraft");return false;}
                lostFlight=false;row.Checked=!row.Checked||row.Store!=index;
                row.Store=index;
                return true;
            }
            return false;
        }
        static void SelectStore(int rowIndex,int step)
        {
            var row=flights[rowIndex];
            int i=(row.Store+row.Stores.Count+step)%row.Stores.Count;
            Choose(row.Plane,row.Stores[i].Index);
        }
        static void Toggle(int i)
        {
            var row=flights[i];Choose(row.Plane,row.Stores[row.Store].Index);
        }
        internal static void WriteDesk(BinaryWriter w)
        {
            w.Write(hovered?hovered.persistentID.Id:0u);w.Write(hovered?hovered.NetId:0u);
            w.Write(cue.x);w.Write(cue.y);w.Write(cue.z);
            foreach(var u in targets){w.Write(u.persistentID.Id);w.Write(u.NetId);}
            foreach(var r in flights)
            {
                if(!r.Checked)continue;
                var store=r.Stores[r.Store];
                w.Write(r.Id);w.Write(r.Net);w.Write(r.Crew);w.Write(store.Index);w.Write(store.Key);
            }
            w.Write((byte)targets.Count);w.Write((byte)SelectedCount);
        }
        internal static bool Auto()
        {
            if(!CurrentDesk)return false;
            lostFlight=false;
            foreach(var r in flights)r.Checked=false;
            return Submit();
        }
        internal static bool Submit()
        {
            if(!CurrentDesk)return false;
            if(lostFlight&&SelectedCount==0){Warn("Select another flight or choose Automatic.");return false;}
            if(!ReferenceEquals(hovered,null)&&(!hovered||hovered.disabled)||targets.Exists(t=>!t||t.disabled))
            {CloseDesk();Vcs.Notify("Contact lost. Review marks.");return false;}
            foreach(var row in flights)if(row.Checked&&!row.Current){Warn("Flight unavailable. Review your selection.");return false;}
            VcsTactical.ConfirmStrike(team);
            CloseDesk();
            return true;
        }
        const int Visible=6;
        static void KeepVisible()
        {
            if(focus>=0&&focus<flights.Count)first=Mathf.Clamp(first,focus-Visible+1,focus);
            first=Mathf.Clamp(first,0,Math.Max(0,flights.Count-Visible));
        }
        internal static void DeskInput()
        {
            if(!CurrentDesk){CloseDesk();return;}
            if(!Application.isFocused||VcsView.InMenu||Time.timeScale<=0||Time.frameCount==deskFrame)return;
            if(Input.GetMouseButtonDown(1)||Input.GetKeyDown(KeyCode.Escape)||VcsPad.Back){CloseDesk();return;}
            if(Input.GetMouseButtonDown(0)){PointerDesk();return;}
            if(Input.GetKeyDown(KeyCode.N)&&!TacticalInput.Alt){Submit();return;}
            if(Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter)){Submit();return;}
            float wheel=Input.mouseScrollDelta.y;
            if(wheel!=0&&flights.Count>Visible)
            {
                // Scroll the viewport on the first notch. Do not spend six
                // notches moving keyboard focus through already visible rows.
                first=Mathf.Clamp(first+(wheel<0?1:-1),0,flights.Count-Visible);
                focus=Mathf.Clamp(Mathf.FloorToInt((PointerPos.y-DeskTop-95)/43f),0,Visible-1)+first;
                return;
            }
            int move=VcsPad.Up||Input.GetKeyDown(KeyCode.UpArrow)||wheel>0?-1:
                VcsPad.Down||Input.GetKeyDown(KeyCode.DownArrow)||wheel<0?1:0;
            if(move!=0){focus=Mathf.Clamp(focus+move,-1,flights.Count);KeepVisible();return;}
            if(VcsPad.Confirm||Input.GetKeyDown(KeyCode.Space))
            {
                if(focus==flights.Count)Submit();
                else if(focus<0)Auto();else Toggle(focus);
                return;
            }
            if(focus<0||focus>=flights.Count)return;
            if(VcsPad.Left||Input.GetKeyDown(KeyCode.LeftArrow))SelectStore(focus,-1);
            if(VcsPad.Right||Input.GetKeyDown(KeyCode.RightArrow))SelectStore(focus,1);
        }
    }
}
