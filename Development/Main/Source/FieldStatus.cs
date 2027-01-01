using UnityEngine;
using UI=NOInfantry.Squads.VcsInterface;

namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        static Texture2D feather;
        static readonly Color32 typeShadow=new Color32(0,0,0,224);
        static int heldStore=-1;
        static float enteredKit,seatReminder;
        static uint seatVehicle;
        static string lastOrder;
        static float orderTime;
        static float TipOpacity(float until)=>Mathf.SmoothStep(0,1,(until-Time.unscaledTime)/.44f);
        static float BriefOpacity=>UI.Tips?TipOpacity(Mathf.Max(Vcs.StartTime,enteredKit)+3.5f):0;
        static void ResetStatus()
        {
            if(feather)Object.Destroy(feather);feather=null;
            heldStore=-1;lastOrder=null;seatVehicle=0;
        }
        // A single area of even contrast underneath the group, with a
        // narrow falloff only along its perimeter. Tint is independent of
        // text colour. The short fade keeps neighbouring lines distinct.
        internal static void ShadeUnder(float x,float y,float width,float height,float strength=.65f,float opacity=1)
        {
            if(!feather)
            {
                const int cols=128,rows=48;
                feather=new Texture2D(cols,rows,TextureFormat.RGBA32,false)
                    {name="BattleSpace / instrument film",wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
                var pixels=new Color32[cols*rows];
                for(int j=0;j<rows;j++)for(int i=0;i<cols;i++)
                {
                    float a=UI.FilmAlpha(2f*i/(cols-1)-1,2f*j/(rows-1)-1);
                    pixels[j*cols+i]=new Color32(255,255,255,(byte)(a*255));
                }
                feather.SetPixels32(pixels);feather.Apply(false,true);
            }
            var ink=UI.Backing(strength);ink.a*=opacity;GUI.color=ink;
            float extra=Mathf.Min(17,width*.042f);
            GUI.DrawTexture(new Rect(x-extra,y-5,width+extra*2,height+10),feather);
        }
        static readonly GUIContent widthLabel=new GUIContent();
        static float TypeWidth(string label,int size,bool bold=true)
        {
            if(string.IsNullOrEmpty(label))return 0;
            style.fontSize=size;style.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            widthLabel.text=label;
            return Mathf.Ceil(style.CalcSize(widthLabel).x)+2;
        }
        static void Caption(float x,float y,float space,string value,Color color,int points=14,
            TextAnchor align=TextAnchor.MiddleLeft,bool bold=true)
        {
            if(string.IsNullOrEmpty(value))return;
            Text(x-.65f,y-.6f,space,value,new Color(0,0,0,.52f),points,align,bold);
            Text(x+.7f,y+1.25f,space,value,typeShadow,points,align,bold);
            Text(x,y,space,value,color,points,align,bold);
        }
        static void Prompt(string hint,float mid,float y,float maximum=455,float opacity=1)
        {
            if(opacity<=0||string.IsNullOrWhiteSpace(hint))return;
            int size=hint.Length>43?12:14;
            float width=Mathf.Min(maximum,Mathf.Max(65,TypeWidth(hint,size)));
            ShadeUnder(mid-width*.5f-19,y-13,width+38,27,.64f,opacity);
            if(opacity>=1){Caption(mid-width*.5f,y,width,hint,Bright,size,TextAnchor.MiddleCenter);return;}
            var fg=Bright;fg.a*=opacity;
            Color shadow=typeShadow;shadow.a*=opacity;
            Text(mid-width*.5f+.7f,y+1.25f,width,hint,shadow,size,TextAnchor.MiddleCenter,true);
            Text(mid-width*.5f,y,width,hint,fg,size,TextAnchor.MiddleCenter,true);
        }
        static float MapWidth=>UI.Section?211:UI.Quiet?130:153;
        static float MapHeight=>UI.Section?148:UI.Quiet?111:135;
        const float Edge=23;
        static void StatusLine(Squad team,string order,string destination,bool foot)
        {
            var me=team.Members[VcsLink.Index];
            int hp=me.Part?Mathf.Clamp(Mathf.CeilToInt(me.Part.hitPoints),0,100):0;
            bool danger=hp<36,wounded=VcsMedical.Down(me);
            bool standard=!UI.Quiet&&!VcsKit.Zoomed;
            float x=Edge,y=h-Edge-7;
            bool health=standard||hp<100||wounded;
            if(health)
            {
                Color tint=danger||wounded?Danger:hp<65?Amber:Bright;
                ShadeUnder(x-11,y-15,standard?MapWidth+22:66,28,.58f);
                Box(x-1,y-2,14,5,GlassBlack);Box(x+4,y-6,5,13,GlassBlack);
                var healthInk=hp>=65?Mint:tint;
                Box(x,y-1.5f,12,3,healthInk);Box(x+4.5f,y-6,3,12,healthInk);
                Caption(x+18,y-1,36,hp.ToString(),tint,16);
                if(standard)
                {
                    float span=MapWidth-54;
                    Box(x+54,y-3,span,5,GlassBlack);
                    Box(x+55,y-2,(span-2)*hp*.01f,3,healthInk);
                }
            }
            if(Plot)PlotMap(team,x,y-18-MapHeight,MapWidth,MapHeight);
            if(lastOrder!=order){lastOrder=order;orderTime=Time.unscaledTime;}
            bool expanded=UI.Section&&!VcsKit.Zoomed&&foot;
            bool walking=order=="MOVE"||order=="REGROUP"||order=="PICKUP";
            bool transient=foot&&order!="FOLLOW"&&Time.unscaledTime-orderTime<2.5f;
            float top=Plot?y-32-MapHeight:y-(health?26:0);
            if(expanded)
            {
                // Compact roster for the squad layout only. Full names, jobs,
                // weapons and orders remain in the interactive roster.
                int current=VcsLink.Index,lead=VcsRules.Leader(team);
                int n=team.Members.Length;float cell=Mathf.Min(25,MapWidth/Mathf.Max(n,1));
                ShadeUnder(x-13,top-36,MapWidth+27,52,.59f);
                for(int j=0;j<n;j++)
                {
                    var m=team.Members[j];
                    bool live=m.Part&&m.Part.hitPoints>0&&!m.Model.Dead;
                    var c=!live?Soft:VcsMedical.Down(m)?Danger:j==current?Mint:Bright;
                    float left=x+j*cell;
                    Caption(left,top-1,cell,!live?"–":VcsMedical.Down(m)?"+":(j+1).ToString(),c,12,TextAnchor.MiddleCenter);
                    if(j==lead)Box(left+cell*.5f-2,top-11,4,2,Amber);
                    if(live)Box(left+1,top+6,(cell-2)*Mathf.Clamp01(m.Part.hitPoints*.01f),j==current?3:1.6f,c);
                }
                top-=23;
            }
            if(expanded||walking||transient||team.HoldFire)
            {
                var text=walking&&destination!="No waypoint"?destination:order;
                if(team.HoldFire)text=walking?"HOLD FIRE   "+text:"HOLD FIRE";
                if(!expanded)ShadeUnder(x-13,top-13,TypeWidth(text,text.Length>25?12:13)+28,26,.61f);
                Caption(x,top,268,text,team.HoldFire?Amber:Bright,text.Length>25?12:13);
            }
        }
        static void StoreIcon(Member m,int key,float x,float mid,Color tint)
        {
            Symbol(m,key,x+1,mid+1,typeShadow);
            Symbol(m,key,x,mid,tint);
        }
        static void Stores(Squad squad,Member m,KitNumbers issued,int slot,float bottom)
        {
            int rows=issued.Count;
            if(rows<1)return;
            bool expanded=UI.Section&&!VcsKit.Zoomed;
            float gap=Mathf.Clamp((w*.41f-54)/rows,48,65);
            float start=w-Edge-rows*gap;
            if(expanded)ShadeUnder(w-234,bottom-rows*21+2,235,rows*21+17,.57f);
            else ShadeUnder(start-18,bottom-25,rows*gap+37,32,.61f);
            for(int next=0;next<rows;next++)
            {
                int i=issued.SlotAt(next+1);
                bool uas=i==VcsKit.Count;
                bool selected=!uas&&i==slot;
                float px=expanded?w-Edge-193:start+next*gap;
                float mid=expanded?bottom-(rows-next-1)*21:bottom-9;
                int count=!uas&&i>=6?VcsGrenades.Count(m,i):-1;
                Color ink=selected?Mint:count==0?Amber:Bright;
                string key=uas&&VcsPad.Last?"RS":issued.Label(i);
                Caption(px,mid,16,key,ink,12,TextAnchor.MiddleCenter);
                if(!uas)StoreIcon(m,i,px+(expanded?19:count<0?14:7),mid,ink);
                else Caption(px+16,mid,37,"UAS",ink,11,TextAnchor.MiddleCenter);
                if(expanded)
                {
                    string label=uas?(VcsFpv.Team(squad)?"FPV DRONES":"RECON DRONE"):VcsKit.Name(m,(byte)i);
                    Caption(px+65,mid,124,label,ink,label.Length>15?11:12);
                }
                if(count>=0)Caption(px+(expanded?169:36),mid,expanded?21:22,expanded?count.ToString():"×"+count,
                    ink,expanded?12:11,expanded?TextAnchor.MiddleRight:TextAnchor.MiddleLeft);
                else if(uas&&expanded)Caption(px+152,mid,41,VcsFpv.Team(squad)?VcsFpv.Stock(squad).ToString("00"):VcsScout.Flight(squad)!=null?"LINK":squad.DroneTeam.Gone(0)?"OUT":"01",
                    Mint,11,TextAnchor.MiddleRight);
                if(selected)Box(px+1,mid+9,expanded?12:gap-5,1.6f,ink);
            }
        }
        static void ReadWeapon(Member m,byte slot,string name,string count,string detail,string status,bool warn,
            bool reloading,float fraction,int capacity,int airborne)
        {
            bool standard=!UI.Quiet&&!VcsKit.Zoomed;
            bool simple=slot<=1&&!(slot==1&&m.Secondary is DemolitionWeapon)&&!CannonRules.IsLauncher(m);
            bool progress=reloading||VcsKit.DrawTime>0||VcsGrenades.Charging||slot==5&&fraction<1||
                slot==2&&(VcsDirectLoad.Station&&VcsDirect.For(m)?.Open==true||VcsKit.FireScreen(m)&&VcsIndirect.Loading(m));
            bool showing=Time.unscaledTime-enteredKit<2.3f;
            bool plain=status=="READY"||status=="STANDING"||status=="SPRINT"||status=="PRONE"||status=="SIGHTED"||
                status=="CROUCHED"||status=="DEPLOYED"||status=="GUNNER"||status=="EQUIPPING"||
                status=="OBSERVING"||status=="FIRE SUPPORT"||status=="LOADED";
            if(airborne>0)status=airborne+"   IN FLIGHT";
            bool notice=airborne>0||!plain;
            bool active=notice||!simple&&(showing||slot==5)||showing&&standard;
            float edge=w-Edge,y=h-Edge-(standard?19:16);
            var accent=warn?Amber:Bright;
            bool fast=simple||slot==6; // Smoke needs room for the full selected color.
            // Keep the large number on one baseline. No replica health panel,
            // idle posture, inventory class, full-width box or round-by-round blocks.
            float space=fast?60:Mathf.Min(134,Mathf.Max(70,detail.Length*8+9));
            if(slot==7)space=Mathf.Max(space,TypeWidth(detail,14)+5);
            float backing=space+(!active&&(UI.Quiet||VcsKit.Zoomed)?109:Mathf.Max(67,TypeWidth(count,count.Length>2?28:34)+18));
            if(active)backing=Mathf.Max(backing,Mathf.Min(265,TypeWidth(notice?status:name,13)));
            float rise=active?41:23;
            ShadeUnder(edge-backing-16,y-rise,backing+34,rise+24,.62f);
            Caption(edge-space-86,y-2,78,count,accent,count.Length>2?28:34,TextAnchor.MiddleRight);
            if(simple)detail="/ "+VcsLink.Reserve;
            Caption(edge-space+3,y+1,space-3,detail,PanelType,fast?18:detail.Length>12?11:14,TextAnchor.MiddleLeft);
            float lineY=y+17;
            if(progress)
            {
                Box(edge-space-65,lineY,space+65,4,GlassBlack);
                Box(edge-space-64,lineY+1,(space+63)*Mathf.Clamp01(fraction),2.6f,warn?Amber:Mint);
            }
            else if(standard&&capacity>0&&slot<3&&VcsLink.Ammo<=Mathf.Max(3,capacity/4))
            {
                Box(edge-space-64,lineY,space+64,2,GlassBlack);
                Box(edge-space-64,lineY,(space+64)*Mathf.Clamp01(fraction),2,Amber);
            }
            if(active)Caption(edge-265,y-28,265,notice?status:name,notice&&warn?Amber:Bright,13,TextAnchor.MiddleRight);
            else if(UI.Quiet||VcsKit.Zoomed)StoreIcon(m,slot,edge-space-109,y,Mint);
        }
    }
}
