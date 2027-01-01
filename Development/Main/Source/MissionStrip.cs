using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Local view of existing receipts. Identity stays stable across heartbeats
    // but never across orders: a confirmation cannot act on a replacement.
    internal static class MissionStrip
    {
        internal sealed class Row
        {
            internal string id,title,status,detail,summary,kind;
            internal string caption,phase,reading,brief;
            internal uint ticket;
            internal bool deskOnly,urgent;
            internal float until;
        }
        static readonly List<Row> entries=new(6);
        static int Priority(string key)=>key switch
        {
            "medical"=>0,"ride"=>1,"cargo"=>2,"air"=>3,"reinforce"=>4,_=>5
        };
        internal static Row Find(string key)
        {
            for(int i=0;i<entries.Count;i++)if(entries[i].id==key)return entries[i];
            return null;
        }
        static void Expire(float now)
        {
            for(int i=entries.Count-1;i>=0;i--)
                if(entries[i].until<=now)entries.RemoveAt(i);
        }
        internal static bool Live(Row row)=>row!=null&&row.until>Time.unscaledTime&&Find(row.id)==row;
        internal static void Report(string key,string title,string status,string detail,float lifetime=2.5f,
            string summary=null,uint ticket=0,bool deskOnly=false,bool urgent=false)
        {
            if(string.IsNullOrEmpty(key))return;
            float now=Time.unscaledTime;
            Expire(now);
            if(key=="air")ticket=VcsRecon.MissionOrder;
            if(key=="cargo")ticket=VcsTransport.MissionCargo;
            var row=Find(key);
            if(row==null||row.ticket!=ticket)
            {
                if(row!=null)entries.Remove(row);
                row=new Row{id=key,ticket=ticket,kind=key switch
                {
                    "ride"=>"Transport","medical"=>"MEDEVAC","cargo"=>"Cargo Delivery",
                    "air"=>"Air support","reinforce"=>"Reinforcements",_=>"Transport returns"
                }};
                int index=0;
                while(index<entries.Count&&Priority(entries[index].id)<=Priority(key))index++;
                entries.Insert(index,row);
            }
            row.title=key=="air"&&title!="AIR SUPPORT"?"Air support · "+title:title??row.kind;
            if(key=="reinforce")row.kind=row.title;
            row.status=status??"";row.detail=detail??"";row.summary=summary;
            row.until=now+Mathf.Max(.1f,lifetime);row.deskOnly=deskOnly;row.urgent=urgent||key=="medical";
            // Fit only the HUD copies. Q retains the full flight and cargo
            // manifest, including long names supplied by a modded aircraft.
            row.phase=VcsManifest.ShortLabel(row.status,23);
            row.caption=VcsManifest.ShortLabel(row.title,Mathf.Clamp(41-row.phase.Length,19,32));
            row.reading=VcsManifest.ShortLabel(row.detail,41);
            row.brief=VcsManifest.ShortLabel(summary,41);
        }
        internal static void Remove(string key)
        {
            for(int i=entries.Count-1;i>=0;i--)if(entries[i].id==key)entries.RemoveAt(i);
        }
        static float nextSample;
        static int rideDrawn=-1,medicalDrawn=-1;
        static Squad observer;
        internal static void Clear()
        {
            entries.Clear();nextSample=0;observer=null;rideDrawn=medicalDrawn=-1;
        }
        internal static IReadOnlyList<Row> Current()
        {
            float now=Time.unscaledTime;
            Expire(now);
            if(observer!=VcsLink.Local)
            {
                observer=VcsLink.Local;nextSample=0;
                Remove("ride");Remove("medical");
            }
            if(now>=nextSample)
            {
                nextSample=now+.2f;
                VcsTransport.ReportMissions(observer);
            }
            return entries;
        }
        // Tactical radio is painted before us. Its caller already filters out
        // maps, menus, external stations and the roster.
        internal static bool HandlesMedical
        {
            get
            {
                if(VcsTactical.Open||VcsPad.Wheel)return false;
                Current();return Find("medical")!=null;
            }
        }
        // Transport markers are painted afterwards. The old status readout
        // remains available whenever a specialist view hides our strip.
        internal static bool HandlesPickup(bool medical)=>(medical?medicalDrawn:rideDrawn)==Time.frameCount;
        internal static void Draw(float width,float height)
        {
            if(Current().Count==0)return;
            int count=0;Row primary=null;
            foreach(var row in entries)if(!row.deskOnly){primary??=row;count++;}
            if(count==0)return;
            if(Find("ride")?.deskOnly==false)rideDrawn=Time.frameCount;
            if(Find("medical")!=null)medicalDrawn=Time.frameCount;
            float y=VcsTransport.SeparateNotice?Mathf.Max(96,VcsTransport.ReservedNoticeBottom/VcsDismount.Scale):96;
            VcsHud.MissionList(entries,primary,count,width-333,y,height-151-y);
        }
    }

    internal static partial class VcsHud
    {
        static string previousMissionKey,missionHint;
        internal static void MissionList(List<MissionStrip.Row> rows,MissionStrip.Row primary,int count,float x,float y,float available)
        {
            // One backing, one full readout. Additional missions occupy a single
            // line each. The same side list in Q carries all detail and actions.
            if(previousMissionKey!=VcsInterface.KeyText)
            {
                previousMissionKey=VcsInterface.KeyText;
                missionHint=previousMissionKey+"   Missions";
            }
            bool manifest=!string.IsNullOrEmpty(primary.summary)&&count==1;
            int visible=Mathf.Min(count,Mathf.Max(1,Mathf.FloorToInt((available-(manifest?57:39))/20)));
            float total=visible*20+(manifest?57:39);
            ShadeUnder(x-13,y-6,336,total+10,.74f);
            foreach(var row in rows)
            {
                if(row.deskOnly)continue;
                if(visible--<=0)break;
                Color ink=row.urgent?Amber:Mint;
                float right=Mathf.Clamp(TypeWidth(row.phase,12)+6,62,165);
                Box(x,y+4,2,row==primary?31:12,ink);
                RideCaption(x+9,y+10,292-right,row.caption,Bright,13);
                RideCaption(x+309-right,y+10,right,row.phase,ink,12,TextAnchor.MiddleRight);
                y+=20;
                if(row!=primary)continue;
                RideCaption(x+9,y+8,300,row.reading,Soft,12,TextAnchor.MiddleLeft,false);
                y+=18;
                if(manifest){RideCaption(x+9,y+8,300,row.brief,Bright,12,TextAnchor.MiddleLeft,false);y+=18;}
            }
            RideCaption(x+9,y+9,300,missionHint,Soft,11,TextAnchor.MiddleRight);
        }
    }
}
