using System.Collections.Generic;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsFirePanel
    {
        // The small symbols can be a couple of pixels apart on the battery
        // overview. Inspect a mark without discarding the user's previous pan.
        static Vector2 returnCenter;
        static float returnSpan;
        internal static bool Detail{get;private set;}
        static void HomePlot(Member m)
        {
            Detail=false;
            Center=Gun(m);Span=Mathf.Clamp(Range(m)*2.96f,1200,100000);
        }
        static void InspectMark()
        {
            if(Detail)
            {
                Center=returnCenter;Span=returnSpan;Detail=false;
            }
            else
            {
                if(!TargetSet){Vcs.Notify("Select a contact or ground first");return;}
                returnCenter=Center;returnSpan=Span;
                Center=Target;Span=Mathf.Min(Span,Mathf.Clamp(Range(operatorAt)*.064f,640,1600));
                Detail=true;
            }
            if(usingPad)virtualCursor=Map.center;
            VcsAudio.Cue(2);
        }

        // Reuse a short-lived display list. Selection and firing always
        // consult fresh native reports, never a cached or extrapolated fix.
        internal readonly struct MapReturn
        {
            internal readonly Unit Report;
            internal readonly Vector2 Fix;
            internal readonly bool Ally;
            internal MapReturn(Unit u,GlobalPosition point,bool own)
            {Report=u;Fix=XZ(point);Ally=own;}
        }
        static readonly List<MapReturn> rows=new(128);
        internal static List<MapReturn> Plot=>rows;
        static float plotAt;
        static Unit closest,labelUnit;
        static string trackText;
        static uint textId;
        static string TrackLabel(Unit u)
        {
            uint id=u.persistentID.Id;
            if(labelUnit==u&&textId==id&&trackText!=null)return trackText;
            labelUnit=u;textId=id;
            string name=u.definition?u.definition.unitName?.Trim():null;
            name=string.IsNullOrEmpty(name)?"CONTACT":name.ToUpperInvariant();
            string suffix="  #"+id.ToString("000");
            int cap=22-suffix.Length;
            if(name.Length>cap)name=name.Substring(0,cap-1)+".";
            return trackText=name+suffix;
        }
        internal static string HoverText=>closest?TrackLabel(closest):null;
        internal static void SamplePlot(Squad s,Rect area,Vector2 center,float zoom)
        {
            closest=null;
            var hq=s.Vehicle.NetworkHQ;
            if(!Contacts||!hq){plotAt=0;rows.Clear();return;}
            if(Time.unscaledTime>=plotAt)
            {
                plotAt=Time.unscaledTime+.1f;
                rows.Clear();
                void Visit(Unit u,bool friend)
                {
                    if(!u||u.disabled||u==s.Vehicle||!(u is GroundVehicle||u is Building)||
                        !friend&&!IndirectFire.IsTarget(hq,u)||!hq.TryGetKnownPosition(u,out var point))return;
                    rows.Add(new MapReturn(u,point,friend));
                }
                foreach(var id in hq.factionUnits)if(id.TryGetUnit(out var unit))Visit(unit,true);
                foreach(var u in NativeContacts.For(hq))Visit(u,false);
            }
            var cursor=Pointer;
            if(!area.Contains(cursor)||Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift))return;
            float best=13*13;
            foreach(var dot in rows)
            {
                if(dot.Ally)continue;
                var point=area.center+Vector2.Scale(dot.Fix-center,new Vector2(zoom,-zoom));
                if(!area.Contains(point))continue;
                float d=(point-cursor).sqrMagnitude;
                if(d<best&&dot.Report&&!dot.Report.disabled){best=d;closest=dot.Report;}
            }
        }
    }
}
