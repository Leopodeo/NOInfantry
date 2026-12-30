using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        static readonly string[] actions={
            "OPEN BREECH","EJECTING CASE","LIFT ROUND","ALIGN ROUND","SEAT ROUND","CLOSE BREECH","HANDS CLEAR","LOADED"
        };
        static void Stroke(Vector2 a,Vector2 b,float thickness,Color c)
        {
            var saved=GUI.matrix;var d=b-a;
            Rotate(Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg,a);
            Box(a.x,a.y-thickness*.5f,d.magnitude,thickness,c);
            GUI.matrix=saved;
        }
        static void CrossCorners(Vector2 pt,float size,float t,Color c)
        {
            float l=size*.6f;
            for(int i=0;i<4;i++)
            {
                float dx=i<2?1:-1,dy=(i&1)==0?1:-1;
                float x=pt.x+dx*size,y=pt.y+dy*size;
                Box(x-(dx>0?l:0),y-(dy>0?t:0),l,t,c);
                Box(x-(dx>0?t:0),y-(dy>0?l:0),t,l,c);
            }
        }
        // The three reload views project different hardware. Keep the
        // handle and pull endpoint identical to the interactive controls.
        static void ReloadGesture(float scale,Vector2 control,Vector2 to,Vector2 pointer,bool held,bool gamepad)
        {
            Vector2 Point(Vector2 screen)=>new(screen.x/scale,h-screen.y/scale);
            var at=Point(control);var goal=Point(to);
            float size=held?11:15;
            var dir=(goal-at).normalized;
            var side=new Vector2(-dir.y,dir.x);
            var ink=held?Bright:Mint;
            if((goal-at).magnitude>size+12)
            {
                var begin=at+dir*(size+5);
                for(int i=1;i>=0;i--)
                {
                    Color c=i==1?Ink:ink;
                    Stroke(begin,goal,2+i*2,c);
                    Stroke(goal,goal-dir*10+side*6,2+i*2,c);
                    Stroke(goal,goal-dir*10-side*6,2+i*2,c);
                }
            }
            CrossCorners(at,size+1,4,Ink);CrossCorners(at,size,2,ink);
            if(!gamepad)return;
            var p=Point(pointer);
            Box(p.x-6,p.y-2,12,4,Ink);Box(p.x-2,p.y-6,4,12,Ink);
            Box(p.x-5,p.y-1,10,2,Mint);Box(p.x-1,p.y-5,2,10,Mint);
        }
        static readonly string[] strokes={"1","2","3","4","5","6"};
        static void ReloadStrip(string weapon,string action,string crew,int step,int count,float progress,
            bool gamepad,string automatic=null,bool cancelMission=false)
        {
            const float width=378;
            float x=Mathf.Round((w-width)*.5f),y=h-65;
            // Put all text in the opaque part of the footprint. This leaves
            // the part, both hands and the motion guide clear of the strip.
            ShadeUnder(x-52,y-21,width+104,70,.76f);
            Text(x,y,36,strokes[Mathf.Min(step,count-1)]+" / "+strokes[count-1],Mint,13,TextAnchor.MiddleLeft,true);
            Text(x+40,y-1,184,action,Bright,16,TextAnchor.MiddleLeft,true);
            Text(x+224,y,154,weapon,Soft,13,TextAnchor.MiddleRight,true);
            float pitch=(width+4)/count;
            for(int i=0;i<count;i++)
            {
                float start=x+i*pitch;
                Box(start,y+14,pitch-4,3,Line);
                float part=i<step?1:i==step?Mathf.Clamp01(progress):0;
                if(part>0)Box(start,y+14,(pitch-4)*part,3,Mint);
            }
            string guide=automatic??(gamepad?"RT + right stick   Move part":"LMB   Drag along arrow");
            Text(x,y+31,174,guide,Bright,13);
            if(crew!=null)Text(x+176,y+31,79,crew,Soft,12,TextAnchor.MiddleCenter);
            if(automatic==null)
                Text(x+255,y+31,123,(gamepad?"B":"RMB")+(cancelMission?"   Cancel mission":"   Back"),
                    Soft,13,TextAnchor.MiddleRight);
        }
        static void CannonHud(float scale)
        {
            int k=Mathf.Clamp(VcsCannonLoad.Step,0,7);
            bool pad=VcsCannonLoad.Gamepad;
            if(VcsCannonLoad.Focused)
                ReloadGesture(scale,VcsCannonLoad.Control,VcsCannonLoad.To,VcsCannonLoad.Pointer,VcsCannonLoad.Dragging,pad);
            int n=VcsCannonLoad.Helpers;
            ReloadStrip(VcsCannonLoad.Guided?"120 mm   ATGM":"120 mm   Gun",
                k==2&&VcsCannonLoad.Offered?"TAKE ROUND":actions[k],
                n==0?"Solo":n==1?"1 assist":"2 assists",k,6,VcsCannonLoad.Progress,pad,
                k>=6?"Returning to sight":k==1?"Automatic ejection":null);
        }
    }
}
