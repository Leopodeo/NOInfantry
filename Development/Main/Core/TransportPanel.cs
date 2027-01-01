using System;
using System.Text;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class NativeTransportView
    {
        // Use the same passenger identities and kit rules as InfantryManifest.Release.
        // Visibility is advisory. Every action still goes through the host's validation.
        internal struct CabinOptions
        {
            internal bool Pods,RearOnly,GroundOnly,RopeEnabled,HasLZ,Attached,Rescue,Equipment,Stabo,Manifest,Full;
            internal int Doors,Squads,Chutes,Steerable,Foot;
            internal void Add(TeamSpec spec,bool chute)
            {
                if(spec==null)return;
                Squads++;
                if(!Motorbikes.Is(spec))Foot++;
                if(!chute)return;
                Chutes++;
                if(ParachutePlan.Capable(spec))Steerable++;
            }
        }

        private readonly StringBuilder manifestLines=new StringBuilder(512);
        private void Passenger(string name,int size,bool chute)
        {
            if(manifestLines.Length!=0)manifestLines.Append('\n');
            manifestLines.Append(name).Append("   /   ").Append(size).Append(" aboard");
            if(chute)manifestLines.Append("   /   parachutes");
        }
        private void Detail(string detail)
        {
            if(manifestLines.Length!=0)manifestLines.Append('\n');
            manifestLines.Append(detail);
        }
        internal void ShowOptions(CabinOptions c)
        {
            hasAircraft=true;
            bool cabin=!c.Pods&&c.Doors!=0;
            haveGround=cabin&&c.Squads>0;
            havePickup=cabin&&!c.Full;
            haveJump=!c.GroundOnly&&c.Chutes>0;
            havePlan=haveJump&&c.Steerable>0;
            haveRope=c.Foot>0;
            ropeAvailable=c.RopeEnabled&&!c.RearOnly&&!c.GroundOnly&&cabin;
            sideAccess=!c.RearOnly&&!c.GroundOnly&&cabin&&(c.Doors&6)!=0;
            rampAccess=!c.GroundOnly&&!c.Pods&&((c.Doors&1)!=0||c.Equipment);
            canChooseDoors=sideAccess&&c.Doors==7;
            marked=c.HasLZ;
            hasManifest=c.Manifest;
            manifestHeight=hasManifest?Mathf.Max(28f,Survivors.GetPreferredValues(Survivors.text,ContentWidth,Mathf.Infinity).y+7):0;
            SetPassengerContext(c.Attached,c.Rescue,c.Equipment,c.Stabo);
        }

        private static string Shortcut(string value)
        {
            if(string.IsNullOrEmpty(value)||value=="None")return "";
            return "  ["+value.Replace("Alpha","").Replace("LeftAlt","LAlt").Replace("RightAlt","RAlt")
                .Replace("LeftControl","LCtrl").Replace("RightControl","RCtrl").Replace(" + ","+").ToUpperInvariant()+"]";
        }

        internal void RefreshPolicy(bool allowed,bool autonomous,bool stop)
        {
            Navigation.interactable=allowed;
            Caption(Navigation,!allowed?"NO FACTION":stop?"HOLD ALL SQUADS":"FOLLOW OBJECTIVES");
            Policy.text=!allowed?"Choose a faction to change squad orders.":
                autonomous?"Your squads follow objectives. Map orders take priority.":
                stop?"Hold stops current orders for all your squads.":"Your squads hold between map orders.";
        }

        internal string RefreshTransport(Aircraft a)
        {
            if(a==null||!Transport.Supported(a.definition))
            {
                SetAircraftControls(false);
                Status.text="GROUND ORDERS   /   ALL YOUR SQUADS";
                return "Open squad orders to select individual units.";
            }

            var fresh=Transport.Fresh(a);
            var recovered=Transport.Carried(a);
            int seats=Transport.SeatsUsed(a);
            int capacity=CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a));
            int pilots=CSAR.Count(a,true);
            int approaching=CSAR.Count(a)-pilots;
            var jump=ParachutePlan.For(a);
            var c=new CabinOptions{
                Doors=CargoBayOccupancy.Doors(a),Pods=PrimroseCompatibility.Is(a.definition),Full=seats>=capacity,
                GroundOnly=KarTransport.Is(a.definition),RearOnly=DoorRouting.RearRampOnly(a.definition),
                RopeEnabled=TransportPolicy.FastRopeEnabled,Attached=PhysicalRopes.Deployed(a),
                HasLZ=jump.HasLZ,Equipment=FieldCabin.HasLoad(a),Stabo=Stabo.Supported(a)
            };
            var external=c.Stabo?Stabo.Attached(a):null;
            int suspended=external!=null?CSAR.ExternalCount(a):0;
            c.Stabo=c.Stabo&&(external!=null||!a.IsLanded());
            c.Rescue=pilots>0||suspended>0;
            manifestLines.Clear();
            foreach(var cargo in fresh)
            {
                var team=cargo.definition.unitPrefab.GetComponent<Squad>();
                if(team==null)continue;
                bool chute=ParachuteKit.Available(cargo);
                c.Add(team.Spec,chute);
                if(!Low)Passenger(team.Spec.Name,team.Members.Length,chute);
            }
            foreach(var team in recovered)
            {
                bool chute=ParachuteKit.Available(team);
                c.Add(team.Spec,chute);
                if(!Low)Passenger(team.Spec.Name,team.AliveCount,chute);
            }
            if(!Low)
            {
                if(pilots>0)Detail("Rescued pilots aboard   /   "+pilots);
                if(approaching>0)Detail("Pilots approaching   /   "+approaching);
                if(external!=null)Detail("STABO   /   "+external.Spec.Name+"   /   "+external.External?.Phase);
                foreach(var gun in FieldCabin.Guns(a))Detail(gun.Vehicle.unitName+"   /   "+gun.Status);
                string updated=manifestLines.ToString();
                if(Survivors.text!=updated)Survivors.text=updated;
                c.Manifest=manifestLines.Length>0;
            }
            string cabin=c.Pods?"Drop pods":c.GroundOnly?"Rear exit":c.Doors==0?"No troop access":
                c.RearOnly||c.Doors==1?"Ramp only":c.Doors==6?"Side doors only":"";
            Status.text=a.definition.unitName+"   /   "+seats+" of "+capacity+" seats   /   "+
                c.Squads+(c.Squads==1?" squad":" squads")+(cabin==""?"":"   /   "+cabin);
            string pickupKey=Shortcut(Plugin.PickupShortcut.Value.ToString());
            Caption(StaboButton,external==null?"STABO EXTRACT"+pickupKey:"SET DOWN STABO");
            StaboButton.interactable=external==null||external.External?.Phase==StaboFlight.Stage.Suspended;
            Caption(dropPilotButton,"RETURN "+(pilots+suspended)+(pilots+suspended==1?" PILOT":" PILOTS")+" AT BASE");
            Caption(automatic,"AUTO DEPLOY"+Shortcut(Plugin.AutoDeployShortcut.Value.ToString()));
            Caption(pickup,"PICK UP"+pickupKey);
            Caption(ground,"GROUND UNLOAD");
            var minimum=Transport.MinimumJumpHeight(c.Steerable>0?jump.Mode:(byte)0);
            Caption(drop,a.radarAlt<minimum?"AIRDROP  /  "+Mathf.CeilToInt(minimum)+" M AGL MIN":"AIRDROP  ("+c.Chutes+")");
            Caption(Rope,"FAST ROPE  ("+c.Foot+")");
            Caption(readyButton,TransportReadiness.Ordered(a)?"SEAT TROOPS":"READY TROOPS");
            Caption(HotDrop,"HOT DROP  /  "+(Transport.HotDrop(a)?"ON":"OFF"));
            Caption(sideDoors,IbisDoors.Manual(a)?"RELEASE SIDE DOORS":"OPEN SIDE DOORS");
            Caption(JumpMode,"JUMP  /  "+ParachutePlan.Name(jump.Mode));
            Caption(LZ,jump.HasLZ?"MOVE LZ ON MAP":"MARK LZ ON MAP");
            if(c.Chutes>0&&!Low)Caption(AirdropFormation,"FORMATION  /  "+Transport.PatternName(a));
            if(c.Doors==7&&!c.RearOnly&&!c.GroundOnly&&!c.Pods)
                for(int i=0;i<DoorChoices.Length;i++)
                    Caption(DoorChoices[i],DoorNames[i]+"  /  "+DoorRouting.Name(DoorRouting.Choice(a,(DoorOperation)i)));
            Tempo.SetValueWithoutNotify(DeploymentTempo.Value);
            Tempo.interactable=NetworkManagerNuclearOption.IsLoaded&&NetworkManagerNuclearOption.i.Server.Active;
            TempoText.text="DEPLOY + PICKUP  /  "+DeploymentTempo.Value.ToString("F2")+"x"+(Tempo.interactable?"":"  HOST ONLY");
            ShowOptions(c);
            if(approaching>0)return approaching+(approaching==1?" pilot approaching.":" pilots approaching.")+" Stay on the ground.";
            if(external!=null)return "STABO   /   "+external.AliveCount+" outside"+(suspended>0?" with "+suspended+" rescued":"");
            if(c.Rescue)return "Land at a friendly base to return the rescued pilots.";
            if(c.Squads==0&&c.Stabo&&!c.Equipment)return c.Doors==0?"Hold a low hover over a rescue or airborne team to extract by STABO.":
                "Hover over a rescue or airborne team for STABO. Land to pick up squads inside.";
            if(c.Squads==0)return c.Equipment?"Land and stop to unload emplacements.":c.Pods?"No drop pods aboard.":
                c.Doors==0?"The current cargo blocks troop access.":c.Full?"No free seats for pickup.":"Pick up friendly squads within "+TransportPolicy.PickupRadius+" m.";
            if(c.GroundOnly)return "Stop on solid ground to unload. Open squad orders to choose a single squad.";
            if(jump.HasLZ&&havePlan)return "LZ marked   /   "+ParachutePlan.Name(jump.Mode)+"   /   "+c.Steerable+" compatible";
            if(c.Chutes==0)return ropeAvailable&&haveRope?"No parachutes aboard. Unload on the ground or fast rope from a low hover.":"Land and stop to unload. No parachutes aboard.";
            if(c.Chutes<c.Squads)return "Airdrop releases "+c.Chutes+" of "+c.Squads+" squads. The others stay aboard.";
            return "Use squad orders to deploy specific teams. Auto deploy chooses the insertion method.";
        }
    }
}
