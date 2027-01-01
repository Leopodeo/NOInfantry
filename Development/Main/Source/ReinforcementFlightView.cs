using System;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        const int VisibleStores=6,VisibleLoads=6;
        static int VisibleBayRows=>bayTab==BayTab.Cargo?5:VisibleLoads;
        static readonly string[] filters={"All","Fixed wing","Rotary"};
        static string TrimBay(string text,int n)=>string.IsNullOrEmpty(text)?"—":text.Length>n?text.Substring(0,n-1)+"…":text;
        static int BayLineCount()
        {
            if(bayTab==BayTab.Troops)return bayTeams.Count;
            int n=0,slot=ActiveBay;
            foreach(var fit in bayChoices)if(fit.Slot==slot)n++;
            return n;
        }
        static void FlightLayout(Player p,bool input,float x,float y)
        {
            Rect R(float a,float b,float c,float d)=>new Rect(x+a,y+b,c,d);
            bool B(float a,float b,float c,float d,string label,bool active=false,bool enable=true)=>Button(R(a,b,c,d),label,active,input,enable);
            void T(float a,float b,float c,string t,Color col,int size=14,bool bold=false)
            {if(!input)Caption(R(a,b,c,25),t,col,size,bold);}
            for(int i=0;i<filters.Length;i++)
                if(B(193+i*109,497,104,31,filters[i],(int)filter==i))
                {if((int)filter!=i){filter=(FlightFilter)i;ListFlights(p);}return;}
            if(!PilotChoice)
            {
                T(15,111,640,"No free "+(filter==FlightFilter.Fixed?"runway hangars":filter==FlightFilter.Rotary?"rotary aircraft":"support aircraft")+" at friendly bases.",Mark);
                T(15,143,640,"Choose another type below or reopen Air support to check availability.",Faint);
                return;
            }
            if(B(12,92,30,31,"‹")||B(302,92,30,31,"›"))
            {ChangePlane(p,VcsDismount.Cursor.x<x+200?-1:1);return;}
            T(50,95,246,TrimBay(PilotChoice.unitName,28),Heading,16,true);
            if(B(344,92,99,31,"Weapons",bayTab==BayTab.Stores)){SelectBay(p,BayTab.Stores);return;}
            if(B(448,92,105,31,"Troop bay",bayTab==BayTab.Troops,supportsTroops)){SelectBay(p,BayTab.Troops);return;}
            if(B(558,92,112,31,"Cargo bay",bayTab==BayTab.Cargo,supportsCargo)){SelectBay(p,BayTab.Cargo);return;}
            string origin=LaunchField.DisplayName??LaunchField.UniqueName;
            T(14,129,319,(Plane(PilotChoice)?"Fixed wing":"Rotary")+"   /   "+TrimBay(origin,23),site==LaunchField?Faint:Sea,13);
            var sets=PilotChoice.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            if(bayTab==BayTab.Stores)
            {
                if(B(344,128,29,26,"‹")||B(641,128,29,26,"›")){SetLoad(p,VcsDismount.Cursor.x<x+500?-1:1);return;}
                T(381,129,250,fitName,Sea,14,true);
                if(stations.Count==0)T(16,177,631,"No combat stores at this base. Choose a bay for transport.",Faint);
                for(int line=storeRow;line<Math.Min(stations.Count,storeRow+VisibleStores);line++)
                {
                    int i=stations[line];var set=sets[i];float sy=164+33*(line-storeRow);
                    T(16,sy,272,(i+1).ToString("00")+"    "+(set?.name??"Station"),Faint);
                    var m=arms[i]==0?null:set.weaponOptions[arms[i]-1];
                    if(B(304,sy,28,27,"‹")||B(641,sy,28,27,"›")){ChangeStore(p,i,VcsDismount.Cursor.x<x+475?-1:1);return;}
                    T(343,sy,290,m?m.info.shortName:"Empty",m?Heading:Faint);
                }
                T(15,370,641,stations.Count>VisibleStores?"Wheel   Stations "+(storeRow+1)+"–"+Math.Min(stations.Count,storeRow+VisibleStores)+" of "+stations.Count+
                    "    /    Full fuel    /    Combat stores only":"Full fuel    /    Aircraft and stores charged together",Faint,13);
                T(13,417,642,status??(!acceptable?"Check station conflicts, stock and hangar availability":
                    estimate>p.Allocation?"Insufficient personal funds":"AI combat sortie   /   Prioritizes compatible binocular tasks once airborne"),status!=null||!acceptable||estimate>p.Allocation?Mark:Faint);
                T(15,457,390,"Launch from "+TrimBay(origin,34),Heading,13);
                if(B(420,452,250,33,pending!=0?"Requested":"Dispatch   "+VcsTransport.CostLabel(estimate),true,pending==0&&acceptable&&estimate<=p.Allocation))
                    PurchaseFlight(p);
                return;
            }
            int total=BayLineCount();
            string pages=total<=VisibleBayRows?"":$"Wheel   {bayOffset+1}–{Math.Min(bayOffset+VisibleBayRows,total)} of {total}     /     ";
            if(bayTab==BayTab.Troops)
            {
                if(splitSeating)
                {
                    for(byte i=0;i<3;i++)
                        if(B(344+i*110,128,106,26,sectionNames[i],bench==i)){ChooseBench(i);return;}
                }
                else T(350,129,318,VcsTransport.LiftSeats(PilotChoice)+" cabin seats per aircraft",Sea,14,true);
                for(int i=bayOffset;i<Math.Min(total,bayOffset+VisibleLoads);i++)
                {
                    var item=AssignLift(bayTeams[i],cart,cart.Count);
                    bool fits=item.Section==0||item.Block>=0&&!Motorbikes.Is(Catalog.Specs[item.Index]);
                    string fare=fits?item.Cost(p.PlayerRank)+" DP":"Auto only";
                    if(B(12,164+(i-bayOffset)*33,318,28,"+  "+TrimBay(item.RowName,24)+"    "+fare,false,fits&&cart.Count<Limit))
                    {AddBayTeam(i);return;}
                }
                for(int i=0;i<cart.Count;i++)
                {
                    var e=cart[i];float sy=164+i*33;
                    T(344,sy,143,e.RowName,Heading,13);T(491,sy,145,RideLabel(e),e.Type==PilotChoice?Sea:Faint,13);
                    if(B(641,sy,29,26,"×")){RemoveAt(i);return;}
                }
                if(B(343,320,155,33,directive.Set?"Edit LZ   /   "+destinations[(int)directive.Method]:"Set LZ",directive.Set)){PickOrders();return;}
                if(B(504,320,166,33,DirectiveLabel+"   ›")){CycleDirective();return;}
                int dp=cart.Sum(z=>z.Cost(p.PlayerRank));
                T(14,370,649,pages+(splitSeating?"F / R  Front / rear. A new flight is added if the chosen section is full.":
                    "All listed elements deploy. Teams share flights until the cabin is full."),Faint,13);
                T(14,417,649,status??(dp>points?"Insufficient deployment points":!HasBayTeam?"Select a compatible squad to add it to the formation":
                    "Troop transport only   /   AI crew   /   No stores or cargo charge"),status!=null||dp>points?Mark:Faint,13);
                T(14,457,390,"Stage at "+TrimBay((site.DisplayName??site.UniqueName),36),Heading,13);
                if(B(420,452,250,33,pending!=0?"Requested":!directive.Set?"Set LZ":"Deploy     "+dp+" DP",true,
                    pending==0&&dp<=points&&HasBayTeam&&Available(site,p)))Send();
                return;
            }
            int bay=ActiveBay;
            if(bay<0)
            {
                T(16,173,640,status??"No compatible cargo at this field",Mark);return;
            }
            if(noseBay>=0&&rampBay>=0)
            {
                if(wholeBay>=0&&B(344,128,106,26,StationTitle(wholeBay),bay==wholeBay)){ChooseCompartment(wholeBay);return;}
                if(B(454,128,106,26,StationTitle(noseBay),bay==noseBay)){ChooseCompartment(noseBay);return;}
                if(B(564,128,106,26,StationTitle(rampBay),bay==rampBay)){ChooseCompartment(rampBay);return;}
            }
            else T(350,129,318,"Delivery stations   /   "+baySlots.Count,Sea,14,true);
            if(B(14,161,29,26,"‹",false,baySlots.Count>1)||B(641,161,29,26,"›",false,baySlots.Count>1))
            {
                int next=(baySlot+baySlots.Count+(VcsDismount.Cursor.x<x+300?-1:1))%baySlots.Count;
                ChooseCompartment(baySlots[next]);return;
            }
            T(51,161,348,(bay+1).ToString("00")+"  "+TrimBay(sets[bay].name,28)+"   "+(baySlot+1)+"/"+baySlots.Count,Sea,13,true);
            bool blocked=BayBlocked(bay);
            float mass=0;
            foreach(var fit in bayManifest)if(fit.Slot==bay&&fit.Cargo)mass+=fit.Cargo.mass;
            var capacity=sets[bay].massLimit;
            T(403,161,233,blocked?"Conflicting hold in use":capacity>0&&capacity<1e6f?
                mass.ToString("0")+" / "+capacity.ToString("0")+" kg":"Station load",blocked?Mark:Faint,13);
            if(total==0)T(16,202,648,"No available stores or cargo here. Check the airfield and depot.",Mark);
            int visible=-1;
            for(int i=0;i<bayChoices.Count;i++)
            {
                var fit=bayChoices[i];
                if(fit.Slot!=bay||++visible<bayOffset)continue;
                if(visible>=bayOffset+VisibleBayRows)break;
                float sy=194+(visible-bayOffset)*33;
                int count=0,last=-1;
                for(int j=0;j<bayManifest.Count;j++)if(bayManifest[j]==fit){count+=fit.Quantity;last=j;}
                T(16,sy,343,TrimBay(fit.Label,34)+(fit.Quantity>1?"  ×"+fit.Quantity:""),count>0?Sea:Heading);
                T(366,sy,159,fit.RequiresLanding?"Landing":fit.Glider?"Guided drop":"Airdrop",Faint,13);
                if(B(530,sy,33,26,"−",false,last!=-1)){RemoveBayLoad(p,last);return;}
                T(579,sy,44,count.ToString(),count>0?Sea:Faint,14,true);
                if(B(636,sy,34,26,"+",false,!blocked&&(fit.Cargo||last==-1))){AddBayLoad(p,i);return;}
            }
            int totalItems=0;foreach(var line in bayManifest)totalItems+=line.Quantity;
            T(14,365,648,pages+totalItems+" loaded across all bays   /   "+(bayMethod??"Select cargo")+"   /   Delivery only",Faint,13);
            T(14,388,648,"Flight fee "+VcsTransport.DeliveryPercent+"% plus full cargo cost. The AI returns after delivery.",Faint,13);
            string issue=status??(blocked?"Full hold and half bays cannot overlap. Remove the conflicting load first.":VcsTransport.CargoActive?"A cargo delivery is already active":bayTotal>p.Allocation?"Insufficient personal funds":null);
            T(14,417,649,issue??(cargoZone.Set?"Cargo zone set   /   "+ParaFlight.Horizontal(cargoZone.Site-LaunchField.Center).magnitude.ToString("0")+" m from "+origin:
                "Select a cargo zone. Loads without parachutes need a clear landing."),issue==null?Faint:Mark,13);
            if(B(14,452,188,33,cargoZone.Set?"Change zone":"Set cargo zone",cargoZone.Set)){PickCargoZone();return;}
            T(218,457,195,TrimBay(origin,22),Heading,13);
            if(B(420,452,250,33,pending!=0?"Requested":!cargoZone.Set?"Set zone":"Dispatch   "+VcsTransport.CostLabel(bayTotal),true,
               pending==0&&HasBayOrder&&bayTotal>0&&bayTotal<=p.Allocation&&!VcsTransport.CargoActive))PurchaseCargo();
        }
    }
}
