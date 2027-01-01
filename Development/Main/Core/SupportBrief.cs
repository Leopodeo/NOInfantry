using System;
using System.IO;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using NuclearOption.MissionEditorScripts;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One pilot-side brief for both stock NOInfantry and the optional extension.
    // The extension intercepts an offer before ClientMessage when enabled.
    // A stock-only pilot uses the authenticated NOInfantry channel directly.
    [HarmonyPatch]
    internal static class SupportBrief
    {
        internal const byte Report=193,Reply=192;
        const int MaxTracks=12;
        static Func<byte[],bool> forward;
        static Func<bool> blocked;
        internal static bool Embedded=>forward!=null;
        internal static bool Visible=>brief!=null||finished!=null&&Time.unscaledTime<finishedAt;
        static bool Finite(float v)=>Math.Abs(v)<10000000f;
        static string Short(string text,int limit)
        {
            if(string.IsNullOrEmpty(text))return "";
            text=text.Replace('\r',' ').Replace('\n',' ').Trim();
            if(text.Length<=limit)return text;
            int n=char.IsHighSurrogate(text[limit-2])?limit-2:limit-1;
            return text.Substring(0,n)+"…";
        }
        // Human pilots receive a brief only. Its marks are faction reports,
        // never the unobserved transform of a hostile or a forced target lock.
        sealed class Brief
        {
            internal uint Ticket,Id,Net;
            internal Aircraft Plane;
            internal string Caller,Weapon,Subject;
            internal int Station,Count;
            internal float Expires,Heard;
            internal bool Waiting;
            internal readonly uint[] Targets=new uint[MaxTracks];
            internal readonly GlobalPosition[] Points=new GlobalPosition[MaxTracks];
        }
        static Brief brief;
        static int declined=-1;
        static float answerAt,finishedAt;
        static string finished;
        internal static bool HasOffer=>brief!=null&&brief.Waiting;
        internal static bool PilotActive=>brief!=null&&!brief.Waiting;
        internal static int PilotWeapon=>brief?.Station??-1;
        internal static int PilotTargets=>brief?.Count??0;
        internal static uint PilotTarget(int i)=>i>=0&&i<PilotTargets?brief.Targets[i]:0;
        internal static bool PilotMark(out GlobalPosition mark)
        {
            mark=brief!=null?brief.Points[0]:default;
            return brief!=null;
        }
        static void EndBrief(string reason)
        {
            brief=null;answerAt=0;finished=reason;finishedAt=Time.unscaledTime+2.6f;
        }
        internal static void Receive(byte[] data)=>Read(data,null,null,null);
        internal static void Read(byte[] b,Func<byte[],bool> reply,Func<bool> skip,Action cue)
        {
            if(b==null||b.Length<9||b.Length>1024||!GameManager.GetLocalPlayer<Player>(out var me)||
               !me||me.NetId!=BitConverter.ToUInt32(b,0))return;
            uint ticket=BitConverter.ToUInt32(b,4);byte state=b[8];
            if(ticket==0||state>2)return;
            if(state==0)
            {
                if(b.Length==9&&brief?.Ticket==ticket)EndBrief("Air support   /   Task closed");
                return;
            }
            var plane=me.Aircraft;
            if(b.Length<40||!plane||plane.disabled||plane.persistentID.Id!=BitConverter.ToUInt32(b,9)||
               plane.NetId!=BitConverter.ToUInt32(b,13))return;
            try
            {
                using var stream=new MemoryStream(b);
                using var reader=new BinaryReader(stream);
                stream.Position=17;
                float seconds=reader.ReadSingle();
                if(!Finite(seconds)||seconds<0||seconds>301f)return;
                var m=new Brief{Ticket=ticket,Id=plane.persistentID.Id,Net=plane.NetId,Plane=plane,Waiting=state==1,
                    Heard=Time.unscaledTime,Expires=Time.time+seconds,Caller=Short(reader.ReadString(),24),
                    Station=reader.ReadInt32(),Weapon=Short(reader.ReadString(),32),
                    Subject=Short(reader.ReadString(),30),Count=reader.ReadByte()};
                if(m.Count>MaxTracks||stream.Length-stream.Position!=16*Math.Max(m.Count,1))return;
                for(int i=0;i<Math.Max(m.Count,1);i++)
                {
                    m.Targets[i]=reader.ReadUInt32();
                    float x=reader.ReadSingle(),y=reader.ReadSingle(),z=reader.ReadSingle();
                    if((m.Targets[i]==0)!=(m.Count==0)||!Finite(x)||!Finite(y)||!Finite(z))return;
                    m.Points[i]=new GlobalPosition(x,y,z);
                }
                bool changed=brief?.Ticket!=ticket||brief.Waiting!=m.Waiting;
                brief=m;finished=null;forward=reply;blocked=skip;
                if(changed)
                {
                    answerAt=0;
                    if(!GameManager.IsHeadless&&!Application.isBatchMode)cue?.Invoke();
                }
            }
            catch(Exception e)when(e is IOException||e is ArgumentException||e is FormatException){}
        }
        internal static void ValidateBrief(bool inactive=false)
        {
            if(brief==null)return;
            var a=brief.Plane;
            if(!a||a.disabled||a.NetId!=brief.Net||a.persistentID.Id!=brief.Id||
               !GameManager.GetLocalPlayer<Player>(out var p)||!p||p.Aircraft!=a||
               inactive||Time.time>brief.Expires+.5f||Time.unscaledTime-brief.Heard>5f)
                EndBrief(null);
        }
        internal static bool Answer(bool accept)
        {
            ValidateBrief();
            if(brief==null||accept&&!brief.Waiting||Time.unscaledTime<answerAt)return false;
            using var stream=new MemoryStream(13);
            using var w=new BinaryWriter(stream);
            w.Write(brief.Ticket);w.Write(brief.Id);w.Write(brief.Net);w.Write(accept);
            answerAt=Time.unscaledTime+.45f;
            if(Embedded)return forward(stream.ToArray());
            if(!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return false;
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active||!net.Client.Active)return false;
            try{net.Client.Send(new InfantryPacket{Kind=Reply,Data=stream.ToArray()},Channel.Reliable);return true;}
            catch(InvalidOperationException){return false;}
        }
        static bool PilotChord()=>brief!=null&&Application.isFocused&&Time.timeScale>0&&
            !(blocked!=null?blocked():StockBlocked())&&
            (Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt));
        internal static bool PilotInput()
        {
            if(!PilotChord())return false;
            bool no=Input.GetKeyDown(KeyCode.N);
            if(!no&&(!HasOffer||!Input.GetKeyDown(KeyCode.Y)&&!Input.GetKeyDown(KeyCode.Z)))return false;
            if(no)declined=Time.frameCount;
            Answer(!no);
            return true;
        }
        [HarmonyPostfix,HarmonyPatch(typeof(NightVision),"BlockToggle")]
        static void PilotNight(ref bool __result)
        {
            if(!__result&&(declined==Time.frameCount||PilotChord()&&Input.GetKeyDown(KeyCode.N)))__result=true;
        }
        static bool StockBlocked()=>GameplayUI.GameIsPaused||InputFieldChecker.InsideInputField||
            NativeInfantryPage.TextEntryFocused||TransportUI.IsOpen||SquadCommandUI.IsOpen||InfantryCargoPanel.IsOpen||
            (CursorManager.GetFlags()&~CursorFlags.Map)!=0||(RadialMenuMain.i&&RadialMenuMain.IsInUse());
        internal static void Tick()
        {
            if(Embedded||brief==null)return;
            if(!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded){Clear();return;}
            ValidateBrief();
            if(!GameManager.IsHeadless&&!Application.isBatchMode)PilotInput();
        }
        internal static void Clear()
        {
            brief=null;finished=null;declined=-1;answerAt=finishedAt=0;forward=null;blocked=null;
            font=null;
        }
        static readonly Color32 stockInk=new Color32(9,17,15,230),
            stockText=new Color32(239,244,238,255),stockDim=new Color32(203,216,207,255),
            stockKey=new Color32(172,231,141,255),stockSignal=new Color32(255,209,127,255),
            stockRule=new Color32(122,159,132,90);
        static (Color Ink,Color Text,Color Dim,Color Key,Color Signal,Color Rule) colors;
        static float Scale;
        static GUIStyle face;
        static Font font;
        static string Distance(float m)=>m<1000f?$"{m:0} m":$"{m/1000f:0.0} km";
        static void Box(Rect r,Color color){GUI.color=color;GUI.DrawTexture(r,Texture2D.whiteTexture);}
        static void Label(Rect r,string value,Color color,int size=14,bool bold=false,TextAnchor align=TextAnchor.MiddleLeft)
        {
            if(string.IsNullOrEmpty(value))return;
            face??=new GUIStyle{padding=new RectOffset(),wordWrap=false,clipping=TextClipping.Clip,richText=false};
            face.font=font;face.alignment=align;face.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            face.fontSize=size;face.normal.textColor=color;GUI.color=Color.white;
            GUI.Label(r,value,face);
        }
        internal static void Draw()
        {
            if(Embedded||!Visible||Event.current.type!=EventType.Repaint||StockBlocked())return;
            float scale=Mathf.Min(Mathf.Clamp(Screen.height/900f,.76f,1.8f),Screen.width/342f);
            Present(scale,GUI.skin.label.font,stockInk,stockText,stockDim,stockKey,stockSignal,stockRule);
        }
        internal static void Present(float scale,Font typeface,Color ink,Color text,Color dim,Color key,Color signal,Color rule)
        {
            if(!Visible||scale<=0)return;
            var original=GUI.matrix;var tint=GUI.color;
            try
            {
                colors=(ink,text,dim,key,signal,rule);
                Scale=scale;font=typeface;
                GUI.matrix=Matrix4x4.Scale(new Vector3(Scale,Scale,1f));
                DrawBrief();
            }
            finally{GUI.matrix=original;GUI.color=tint;}
        }
        static void PilotPin(int i)
        {
            var pos=brief.Points[i];
            Vector3 screen;
            if(DynamicMap.mapMaximized)
            {
                var map=DynamicMap.i;
                if(!map||!map.mapImage||map.mapDimension<=0)return;
                var tr=map.mapImage.transform;
                screen=tr.position+new Vector3(pos.x,pos.z,0)*(900f*tr.lossyScale.x/map.mapDimension);
            }
            else
            {
                var manager=CameraStateManager.i;
                if(!manager||!manager.mainCamera)return;
                screen=manager.mainCamera.WorldToScreenPoint(pos.ToLocalPosition());
                if(screen.z<1)return;
            }
            float x=screen.x/Scale,y=(Screen.height-screen.y)/Scale;
            if(x<26||y<42||x>Screen.width/Scale-26||y>Screen.height/Scale-50)return;
            var p=colors;var accent=HasOffer?p.Signal:p.Key;
            float radius=DynamicMap.mapMaximized?8f:13f;
            for(int h=-1;h<=1;h+=2)for(int v=-1;v<=1;v+=2)
            {
                float a=x+radius*h,b=y+radius*v;
                Box(new Rect(a-(h>0?6:0)-1,b-1,9,3),p.Ink);
                Box(new Rect(a-1,b-(v>0?6:0)-1,3,9),p.Ink);
                Box(new Rect(a-(h>0?6:0),b,7,1.5f),accent);
                Box(new Rect(a,b-(v>0?6:0),1.5f,7),accent);
            }
            var plate=new Rect(x-22,y+radius+2,44,16);
            Box(plate,p.Ink);
            Label(plate,brief.Count==0?"AREA":"CAS "+(i+1),accent,11,true,TextAnchor.MiddleCenter);
        }
        static void DrawBrief()
        {
            var p=colors;
            float x=Screen.width/Scale-310,y=DynamicMap.mapMaximized?101:86;
            if(brief==null)
            {
                if(finished!=null&&Time.unscaledTime<finishedAt)
                {
                    Box(new Rect(x,y,286,29),p.Ink);
                    Label(new Rect(x+10,y,268,29),finished,p.Dim,13);
                }
                return;
            }
            if(!brief.Plane||!GameManager.IsLocalAircraft(brief.Plane))return;
            for(int i=0;i<Mathf.Max(1,brief.Count);i++)PilotPin(i);
            var c=brief.Waiting?p.Signal:p.Key;
            var delta=brief.Points[0].ToLocalPosition()-brief.Plane.transform.position;
            int bearing=Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,360f))%360;
            string vector=$"{bearing:000}°   {Distance(delta.magnitude)}";
            bool expanded=brief.Waiting||DynamicMap.mapMaximized;
            var height=expanded?100:64;
            Box(new Rect(x,y,286,height),p.Ink);
            Box(new Rect(x,y,2,height),c);
            Label(new Rect(x+10,y+3,163,21),brief.Waiting?"CAS REQUEST":"CAS   /   "+Short(brief.Caller,13),c,13,true);
            Label(new Rect(x+155,y+3,121,21),vector,p.Text,13,false,TextAnchor.MiddleRight);
            string count=brief.Count>1?"   +"+(brief.Count-1):"";
            Label(new Rect(x+10,y+23,269,17),Short(brief.Subject,16)+count+"   /   "+Short(brief.Weapon,15),p.Text,12);
            if(expanded)
            {
                Label(new Rect(x+10,y+42,229,19),"From   "+brief.Caller,p.Dim,12);
                Label(new Rect(x+228,y+42,48,19),Mathf.Max(0,Mathf.CeilToInt(brief.Expires-Time.time))+" s",c,12,true,TextAnchor.MiddleRight);
                Box(new Rect(x+10,y+65,267,1),p.Rule);
            }
            Label(new Rect(x+10,y+height-25,266,25),brief.Waiting?"Alt + Y    Accept       Alt + N    Decline":"Alt + N    Release task",c,12,true);
        }
    }
}
