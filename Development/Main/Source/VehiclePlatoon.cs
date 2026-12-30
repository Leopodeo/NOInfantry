using UnityEngine;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static bool SectionPage=>systemsPage&&systemsTab==2&&DetailTitle=="PLATOON";
        static void OpenSectionPage()
        {
            if(!mine.Ground||mine.Door)return;
            if(SectionPage&&console){ToggleConsole(false);return;}
            if(!inside||peeking)ChooseView(SeatViewMode);
            systems??=new CabSystems(mine);
            ToggleConsole(true);reaching=false;
            operatorPage=triggerKey=drivePage=false;systemsPage=true;
            missionIndex=System.Array.IndexOf(systems.Pages,"PLATOON");
            ChooseSystemsTab(2);CabCue();
        }
        static bool JoinCandidates()
        {
            if(!GameManager.GetLocalPlayer<Player>(out var p))return false;
            for(int i=0;i<VcsDeployment.TeamCount;i++)
                if(VcsDeployment.GroupUnit(i,p) is GroundVehicle v&&v!=mine.Ground&&!v.TryGetComponent<Squad>(out _))return true;
            return false;
        }
        static readonly int[] platoonRows=new int[VcsDeployment.Limit];
        static void SectionDisplay()
        {
            var lead=mine.Ground;
            if(!lead||!GameManager.GetLocalPlayer<Player>(out var p))return;
            var axis=lead.transform.forward;axis.y=0;axis.Normalize();
            var across=Vector3.Cross(Vector3.up,axis);
            var position=lead.transform.position;
            int n=VcsDeployment.PlatoonRows(p,platoonRows);
            bool unlisted=false;
            int size=VcsDeployment.Spacing;
            int crews=0,attached=VcsDeployment.WingCount;
            float radius=size*2.35f;
            for(int i=0;i<n;i++)
            {
                if(platoonRows[i]<0)unlisted=true;
                var v=VcsDeployment.PlatoonUnit(platoonRows[i],p);
                if(!v||v==lead)continue;
                if(v is GroundVehicle&&!v.TryGetComponent<Squad>(out _))crews++;
                float range=(v.transform.position-position).magnitude;
                radius=Mathf.Max(radius,Mathf.Min(range*1.10f,450f));
            }
            // Keep the entire footprint visible, including the long diagonal
            // of an echelon. Far-away units get edge markers at the scale cap.
            int count=VcsDeployment.Linked?attached:crews;
            radius=Mathf.Max(radius,VcsDeployment.StationOffset(count,axis).magnitude*1.12f);
            float scale=128/radius;
            float half=Mathf.Clamp(size*scale*.29f,2.5f,7f);
            var center=new Vector2(301,211);
            Vector2 Point(Vector3 delta)=>center+Vector2.ClampMagnitude(
                new Vector2(Vector3.Dot(delta,across),-Vector3.Dot(delta,axis))*scale,128);
            CenterAt(301,60,318,VcsDeployment.PlatoonPending?"PLATOON   /   WAIT":
                VcsDeployment.Linked?"FOLLOW   /   "+attached+" LINKED":"PLATOON   /   PLAN",phosphor,17);
            for(int k=-3;k<=3;k++)
            {
                Tile(center.x+44*k,79,1,264,plotLine);
                Tile(148,center.y+44*k,306,1,plotLine);
            }
            CenterAt(301,361,307,"HULL UP    /    GRID  "+(44/scale).ToString("0")+" M",deckGrey,13);
            Tile(center.x-6,center.y-9,12,18,phosphor);
            Tile(center.x-1,center.y-19,2,12,phosphor);
            Tile(center.x-3,center.y-5,6,10,plotLine);
            DataRow(0,"FORMATION     /     "+size+" M",VcsDeployment.ShapeName,phosphor,17);
            int next=0;
            if(n==0)
            {
                DataRow(1,"01    /    MAP","SELECT VEHICLE",plotText,16);
                DataRow(2,"02    /    "+VcsInterface.KeyText+"   PLATOON","ORGANIZE",plotText,16);
                DataRow(3,"03    /    ROSTER","ADD SELECTION",plotText,16);
                DataRow(4,"04    /    FORM UP","LEAD THE GROUP",phosphor,16);
            }
            for(int i=0;i<n;i++)
            {
                int row=platoonRows[i];
                var v=VcsDeployment.PlatoonUnit(row,p);
                string name=row<0?"WING "+(-row):VcsDeployment.TeamName(row);
                if(!v){DataRow(i+1,name,"LOST",deckRed);continue;}
                bool self=v==lead;
                bool vehicle=v is GroundVehicle&&!v.TryGetComponent<Squad>(out _);
                int link=VcsDeployment.WingNumber(v);
                string state=self?"LEAD":link>0?VcsDeployment.WingLabel(v):!vehicle?"FOOT":
                    Driving((GroundVehicle)v)?"CREW":((GroundVehicle)v).GetHoldOrderedByPlayer()?"HOLD":
                    VcsDeployment.Linked?"FREE":"AI";
                var delta=v.transform.position-position;
                var tint=self?phosphor:state=="PATH"?deckOrange:link>0?deckGreen:plotText;
                DataRow(i+1,name+"    "+state+"    "+(self?"":Distance(delta.magnitude)),
                    Fit(v.definition.unitName.ToUpperInvariant(),20),tint,15);
                if(self)continue;
                var dot=Point(delta);
                int index=VcsDeployment.Linked?link:vehicle?++next:0;
                if(index>0)
                {
                    var dest=Point(VcsDeployment.StationOffset(index,axis));
                    Tile(dest.x-half,dest.y-half,2*half,1,deckGrey);
                    Tile(dest.x-half,dest.y+half,2*half,1,deckGrey);
                    Tile(dest.x-half,dest.y-half,1,2*half,deckGrey);
                    Tile(dest.x+half,dest.y-half,1,2*half,deckGrey);
                }
                if(vehicle)
                {
                    var nose=v.transform.forward;
                    var direction=new Vector2(Vector3.Dot(nose,across),-Vector3.Dot(nose,axis)).normalized;
                    BeamLine(dot,dot+direction*11,2,tint);
                }
                Tile(dot.x-3.5f,dot.y-3.5f,7,7,tint);
                float labelX=dot.x+(dot.x>center.x+109?-14:14);
                CenterAt(labelX,Mathf.Clamp(dot.y-9,88,334),22,row<0?(-row).ToString():name.Substring(0,1),tint,14);
            }
            if(unlisted)DataRow(5,VcsInterface.KeyText+"   /   PLATOON","DETACH WING",deckOrange,15);
            else if(n>0&&crews==0)DataRow(5,VcsInterface.KeyText+"   /   PLATOON","ADD VEHICLE",deckOrange,15);
            else DataRow(5,"LEAD  /  "+Bearing(Heading(axis)),Fit(systems.Name,20),phosphor,15);
        }
    }
}
