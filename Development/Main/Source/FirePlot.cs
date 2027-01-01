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
            internal readonly bool Ally,LastKnown,Air,Missile;
            internal MapReturn(in VcsDatalink.Contact c)
            {
                Report=c.Unit;Fix=XZ(c.Known);Ally=c.Friendly;LastKnown=c.LastKnown;
                Air=c.Air;Missile=c.Missile;
            }
            internal bool Ground=>Report is GroundVehicle||Report is Building;
        }
        static readonly List<MapReturn> rows=new(128);
        internal static List<MapReturn> Plot=>rows;
        static float plotAt;
        static Unit plottedFor;
        static FactionHQ plottedSide;
        static bool hoverOld;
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
            if(name.Length>22)name=name.Substring(0,21)+".";
            return trackText=name;
        }
        internal static string HoverText=>closest?hoverOld?"LAST KNOWN   /   FIXED POINT":TrackLabel(closest):null;
        internal static void SamplePlot(Squad s,Rect area,Vector2 center,float zoom,bool preview=false)
        {
            if(!preview)closest=null;
            var hq=s.Vehicle.NetworkHQ;
            if(!Contacts||!hq){plotAt=0;rows.Clear();return;}
            if(Time.unscaledTime>=plotAt||plottedFor!=s.Vehicle||plottedSide!=hq)
            {
                plotAt=Time.unscaledTime+.08f;
                plottedFor=s.Vehicle;plottedSide=hq;
                rows.Clear();
                foreach(var c in VcsDatalink.MonitorContacts(s.Vehicle,s.Vehicle.transform.position))
                    rows.Add(new MapReturn(c));
            }
            if(preview)return;
            var cursor=Pointer;
            if(!area.Contains(cursor)||Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift))return;
            float best=13*13;
            foreach(var dot in rows)
            {
                if(dot.Ally||!dot.Ground)continue;
                var point=area.center+Vector2.Scale(dot.Fix-center,new Vector2(zoom,-zoom));
                if(!area.Contains(point))continue;
                float d=(point-cursor).sqrMagnitude;
                if(d<best&&dot.Report&&!dot.Report.disabled){best=d;closest=dot.Report;hoverOld=dot.LastKnown;}
            }
        }
    }
}
