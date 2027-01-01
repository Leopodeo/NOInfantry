using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using BepInEx;
using Newtonsoft.Json;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        struct DeploymentFormation
        {
            internal Shape Layout;
            internal byte Gap;
            internal bool Changed;
        }
        static DeploymentFormation draft;
        const byte FormationTag=0xd6;
        // The indices used by the original deployment packet are local catalogue
        // indices. Confirm their meaning as well as validating the actual purchase.
        static uint CatalogueTag(List<Item> items)
        {
            uint result=2166136261;
            void Append(string key)
            {
                if(key!=null)foreach(var c in key)result=unchecked((result^c)*16777619);
                result=unchecked(result*16777619);
            }
            foreach(var e in items)
            {
                if(e.Armor){Append(pool[e.Seat].Key);continue;}
                var spec=Catalog.Specs[e.Index];Append(spec.Key);
                foreach(var role in spec.Members)Append(role.ToString());
                Append(e.Air?e.Type.jsonKey:carriers[e.Carrier]);
                if(e.Section!=0)Append(sectionNames[e.Section]);
            }
            return result;
        }
        static void WriteFormation(BinaryWriter w,List<Item> items)
        {
            w.Write(FormationTag);
            w.Write((byte)((byte)draft.Layout|(draft.Changed?128:0)));
            w.Write(draft.Gap);
            w.Write(CatalogueTag(items));
        }
        static bool ReadFormation(byte[] bytes,ref int offset,List<Item> items,out DeploymentFormation plan)
        {
            plan=default;
            // Keep the pre-planner ground and landing-zone writers readable.
            if(offset==bytes.Length||offset+10==bytes.Length&&bytes[offset]<5)return true;
            if(offset+7>bytes.Length||bytes[offset]!=FormationTag)return false;
            int form=bytes[offset+1]&127;
            byte spacing=bytes[offset+2];
            if(form>=shapeNames.Length||spacing>=gaps.Length||BitConverter.ToUInt32(bytes,offset+3)!=CatalogueTag(items))return false;
            plan=new DeploymentFormation{Layout=(Shape)form,Gap=spacing,Changed=form!=0||spacing!=0||(bytes[offset+1]&128)!=0};
            offset+=7;
            return true;
        }

        // Local drafts are descriptions only. Never persist an order, a player,
        // an LZ, a balance, a ticket, a quote, or permission to submit a purchase.
        [Serializable] sealed class SavedElement
        {
            public string Team,Hull,Lift;
            public int Seat,Carrier,Section;
            public bool Solo,Chutes;
        }
        [Serializable] sealed class Preset
        {
            public int Version,Layout,Spacing,Method,Order;
            public SavedElement[] Elements;
            public string Aircraft;
            public string[] Stations,Stores;
        }
        static readonly string[] slotNames={"Alpha","Bravo","Charlie","Delta","Echo"};
        static int planSlot,fitSlot;
        static string SlotPath(bool aircraft,int n)
        {
            if((uint)n>=slotNames.Length)throw new ArgumentOutOfRangeException(nameof(n));
            return Path.Combine(Paths.ConfigPath,"BattleSpace","Presets",
                (aircraft?"Flight-":"Formation-")+slotNames[n]+".json");
        }
        // The player build's Unity JSON serializer may omit fields on nested
        // assembly types. Use the same plain object codec in graphical and
        // headless processes, with no global settings or runtime type metadata.
        static JsonSerializer PresetSerializer()=>new JsonSerializer
        {
            TypeNameHandling=TypeNameHandling.None,MetadataPropertyHandling=MetadataPropertyHandling.Ignore,
            DateParseHandling=DateParseHandling.None,MaxDepth=8,CheckAdditionalContent=true,
            Formatting=Formatting.Indented,NullValueHandling=NullValueHandling.Ignore
        };
        static string EncodePreset(Preset saved)
        {
            using var output=new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            PresetSerializer().Serialize(output,saved);
            return output.ToString();
        }
        static Preset DecodePreset(string data)
        {
            using var reader=new StringReader(data);
            return PresetSerializer().Deserialize(reader,typeof(Preset)) as Preset;
        }
        static Preset ReadSlot(bool aircraft,int n,out string reason)
        {
            try
            {
                string path=SlotPath(aircraft,n);
                if(!File.Exists(path)){reason="Empty";return null;}
                if(new FileInfo(path).Length>65536)throw new InvalidDataException();
                var saved=DecodePreset(File.ReadAllText(path));
                if(saved==null||saved.Version!=1)throw new InvalidDataException();
                if(aircraft)
                {
                    if(string.IsNullOrEmpty(saved.Aircraft)||saved.Stations==null||saved.Stores==null||
                        saved.Stores.Length>128||saved.Stores.Length!=saved.Stations.Length)throw new InvalidDataException();
                }
                else
                {
                    if(saved.Elements==null||saved.Elements.Length==0||saved.Elements.Length>Limit||
                        saved.Elements.Any(e=>e==null)||(uint)saved.Layout>=shapeNames.Length||
                        (uint)saved.Spacing>=gaps.Length||(uint)saved.Method>=destinations.Length||
                        (uint)saved.Order>=instructions.Length)throw new InvalidDataException();
                }
                reason=null;return saved;
            }
            catch(JsonException){reason="Invalid preset data";return null;}
            catch(InvalidDataException){reason="Unsupported preset format";return null;}
            catch(Exception ex){reason="Preset unavailable ("+ex.GetType().Name+")";return null;}
        }
        static bool SaveSlot(bool aircraft,int n)
        {
            if(pending!=0)return false;
            var saved=new Preset{Version=1};
            if(aircraft)
            {
                var type=PilotChoice;
                if(!type||!acceptable||arms==null){status="Select a valid aircraft and loadout";return false;}
                var sets=type.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
                saved.Aircraft=type.jsonKey;
                saved.Stations=new string[sets.Length];saved.Stores=new string[sets.Length];
                for(int i=0;i<sets.Length;i++)
                {
                    saved.Stations[i]=sets[i]?.name??"";
                    var mount=arms[i]==0?null:sets[i].weaponOptions[arms[i]-1];
                    if(mount&&string.IsNullOrWhiteSpace(mount.jsonKey))
                    {status="This store has no persistent catalogue name";return false;}
                    saved.Stores[i]=mount?mount.jsonKey:"";
                }
            }
            else
            {
                if(cart.Count==0||cart.Count>Limit||cart.Any(e=>!e.Valid())){status="Add an available unit first";return false;}
                saved.Layout=(int)draft.Layout;saved.Spacing=draft.Gap;
                saved.Method=(int)directive.Method;saved.Order=(int)directive.Post;
                saved.Elements=cart.Select(e=>new SavedElement{Team=e.Armor?"":Catalog.Specs[e.Team].Key,
                    Hull=e.Armor?pool[e.Seat].Key:"",Lift=e.Air?e.Type.jsonKey:"",
                    Seat=e.Armor?0:e.Seat,Carrier=e.Carrier,Solo=e.Solo,Chutes=e.Chutes,Section=e.Section}).ToArray();
            }
            try
            {
                string path=SlotPath(aircraft,n);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string data=EncodePreset(saved);
                if(System.Text.Encoding.UTF8.GetByteCount(data)>65536)throw new InvalidDataException();
                var temporary=path+".writing";
                File.WriteAllText(temporary,data);
                var verify=DecodePreset(File.ReadAllText(temporary));
                if(verify==null||verify.Version!=1||data!=EncodePreset(verify))
                    throw new InvalidDataException("Preset did not survive round trip");
                if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);
                status=slotNames[n]+" saved on this computer";return true;
            }
            catch(Exception ex)
            {
                Plugin.Log.LogWarning("BattleSpace preset save: "+ex.Message);
                status="Could not save this preset. Check the BattleSpace config folder";return false;
            }
        }
        static bool RecallStores(Player p,Preset saved,int n)
        {
            var def=aircraftList.FirstOrDefault(d=>d&&d.jsonKey==saved.Aircraft);
            if(!def){status="Saved aircraft unavailable here. Choose another airbase";return false;}
            var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            var choices=new ushort[sets.Length];
            if(sets.Length!=saved.Stores.Length){status="The aircraft station layout changed";return false;}
            for(int i=0;i<sets.Length;i++)
            {
                var set=sets[i];
                if((set?.name??"")!=saved.Stations[i]){status="The aircraft station layout changed";return false;}
                if(string.IsNullOrEmpty(saved.Stores[i]))continue;
                int k=0;
                if(set?.weaponOptions!=null)foreach(var mount in set.weaponOptions)
                {
                    k++;
                    if(mount&&mount.jsonKey==saved.Stores[i]&&CanMount(mount,set,p,OriginFor(def))){choices[i]=(ushort)k;break;}
                }
                if(choices[i]==0){status="Saved store unavailable on station "+(i+1);return false;}
            }
            if(!AirQuote(p,OriginFor(def),def,choices,out _,out _,out _))
            {status="Saved stores or aircraft unavailable at this base";return false;}
            ResetBays();planeRow=aircraftList.IndexOf(def);storeRow=package=0;SetLoad(p,0);
            arms=choices;fitName=slotNames[n];Quote(p);
            status=fitName+" loaded   /   Review cost before dispatch";return true;
        }
        static bool RecallSlot(Player p,bool aircraft,int n)
        {
            if(pending!=0)return false;
            var saved=ReadSlot(aircraft,n,out status);
            if(saved==null)return false;
            if(aircraft)return RecallStores(p,saved,n);
            var proposed=new List<Item>(saved.Elements.Length);
            foreach(var row in saved.Elements)
            {
                if((uint)row.Carrier>AirLift||(uint)row.Seat>254||(uint)row.Section>2||row.Section!=0&&row.Carrier!=AirLift){status="Unsupported role or transport";return false;}
                Item e;
                if(!string.IsNullOrEmpty(row.Hull))
                {
                    int at=Array.FindIndex(pool,x=>x.Key==row.Hull);
                    if(at<0||row.Solo||row.Carrier!=0){status="Saved vehicle unavailable";return false;}
                    e=new Item{Team=255,Seat=(byte)at};
                }
                else
                {
                    int at=Array.FindIndex(Catalog.Specs,s=>s.Key==row.Team);
                    if((uint)at>=255){status="Saved squad unavailable";return false;}
                    e=new Item{Team=(byte)at,Seat=(byte)row.Seat,Carrier=(byte)row.Carrier,Solo=row.Solo,Chutes=row.Chutes,Section=(byte)row.Section};
                    if(e.Seat>=Catalog.Specs[at].Members.Length||e.Index<0){status="This role is no longer available";return false;}
                    if(e.Air)
                    {
                        e.Type=VcsTransport.DeploymentLifts(p,site,Catalog.Specs[e.Index])
                            .FirstOrDefault(d=>d&&d.jsonKey==row.Lift);
                        if(!e.Type){status="Saved transport unavailable. Try another airbase";return false;}
                        e.Seats=VcsTransport.LiftSeats(e.Type);
                    }
                }
                proposed.Add(e);
            }
            if(!ReplaceDraft(p,proposed))return false;
            draft=new DeploymentFormation{Changed=true,Layout=(Shape)saved.Layout,Gap=(byte)saved.Spacing};
            directive=new Directive{Post=(OnArrival)saved.Order,Method=(Delivery)saved.Method};
            status=slotNames[n]+" loaded   /   Verify the route and cost before deployment";
            editRow=0;
            return true;
        }

        static bool ReplaceDraft(Player p,List<Item> proposed)
        {
            if(pending!=0||proposed.Count>Limit)return false;
            var rebuilt=new List<Item>(proposed.Count);
            bool personal=false;
            foreach(var e in proposed)
            {
                if(!e.Valid()){status="Check the team, role and available capacity";return false;}
                if(e.Fly)
                {
                    if(personal||!LiftFor(p,site,e)){status="This aircraft cannot take the requested squad here";return false;}
                    personal=true;
                }
                rebuilt.Add(AssignLift(e,rebuilt,rebuilt.Count));
            }
            cart.Clear();cart.AddRange(rebuilt);
            if(!cart.Any(x=>x.Air))directive.Method=Delivery.Land;
            status=null;
            return true;
        }
        static bool AirborneDraft(Player p,List<Item> rows)
        {
            var teams=new[]{"PARATROOPER","PARA_AT","PARA_AA"}.Select(k=>Array.FindIndex(Catalog.Specs,x=>x.Key==k))
                .Where(i=>(uint)i<255).ToList();
            var lifts=teams.Select(i=>VcsTransport.DeploymentLifts(p,site,Catalog.Specs[i])).ToArray();
            // Prefer a two-squad single lift. Fall back to an available single
            // team rather than requiring two free hangars at a small airfield.
            for(int count=2;count>=1;count--)
            for(int i=0;i<teams.Count;i++)
            foreach(var def in lifts[i].OrderByDescending(d=>NOInfantry.Squads.Transport.IsIbis(d)))
            {
                int capacity=VcsTransport.LiftSeats(def),firstTeam=teams[i];
                int next=-1;
                if(count==2)
                {
                    for(int k=i+1;k<teams.Count;k++)
                        if(lifts[k].Contains(def)&&Catalog.Specs[firstTeam].Members.Length+Catalog.Specs[teams[k]].Members.Length<=capacity)
                        {next=teams[k];break;}
                    if(next<0)continue;
                }
                rows.Add(new Item{Team=(byte)firstTeam,Carrier=AirLift,Type=def,Seats=capacity});
                if(next>=0)rows.Add(new Item{Team=(byte)next,Carrier=AirLift,Type=def,Seats=capacity});
                return true;
            }
            status="No compatible airborne lift. Choose a friendly field with an open hangar";
            return false;
        }
        static bool QuickDraft(Player p,bool airborne)
        {
            if(pending!=0)return false;
            var rows=new List<Item>();
            if(airborne)
            {
                if(!AirborneDraft(p,rows))return false;
            }
            else
            {
                foreach(string kind in new[]{"RIFLE_SQUAD","AT_SQUAD"})
                {
                    int index=Array.FindIndex(Catalog.Specs,s=>s.Key==kind);
                    if((uint)index>=255)continue;
                    foreach(byte type in new byte[]{3,2,6,5,8,7,1})
                    {
                        var e=new Item{Team=(byte)index,Carrier=type};
                        if(!e.Valid())continue;
                        rows.Add(e);break;
                    }
                }
                if(rows.Count!=2){status="No suitable pair of troop carriers is available";return false;}
            }
            if(!ReplaceDraft(p,rows))return false;
            draft=new DeploymentFormation{Layout=airborne?Shape.Wedge:Shape.Column,Gap=airborne?(byte)0:(byte)1,Changed=true};
            directive=new Directive{Post=OnArrival.Reinforce,Method=airborne&&Plugin.IndividualAirdrop.Value?Delivery.Haho:Delivery.Land};
            editRow=0;
            status=airborne?"Airborne draft   /   Choose an LZ and insertion":"Mechanized draft   /   Two mounted teams";
            return true;
        }
    }
}
