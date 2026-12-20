using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Read-only, on-demand API discovery. We cannot safely postpone the native
    // rescue reward until we know how the game's pilot/rescue state is owned.
    // Never patch, teleport, spawn, destroy or mark any native pilot as rescued.
    internal static class CSARNativeProbe
    {
        private const BindingFlags InstanceMembers=BindingFlags.Instance|BindingFlags.Public|
            BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
        private static bool Relevant(string name)
        {
            if(string.IsNullOrEmpty(name))return false;
            name=name.ToLowerInvariant();
            return name.Contains("pilot")||name.Contains("rescu")||name.Contains("captur")||
                name.Contains("eject")||name.Contains("parachut")||name.Contains("embark")||
                name.Contains("board")||name.Contains("recover")||name.Contains("sortie")||
                name.Contains("land")||name.Contains("pickup")||name.Contains("dismount");
        }
        private static void DescribeType(StringBuilder output,Type type,int maxMethods)
        {
            if(type==null)return;
            output.AppendLine("  "+type.FullName);
            int shown=0;
            try
            {
                foreach(var field in type.GetFields(InstanceMembers))
                {
                    if(!Relevant(field.Name))continue;
                    if(shown++>=12){output.AppendLine("    ... fields truncated");break;}
                    output.AppendLine("    field "+field.FieldType.Name+" "+field.Name);
                }
                shown=0;
                foreach(var property in type.GetProperties(InstanceMembers))
                {
                    if(!Relevant(property.Name))continue;
                    if(shown++>=8){output.AppendLine("    ... properties truncated");break;}
                    output.AppendLine("    property "+property.PropertyType.Name+" "+property.Name);
                }
                shown=0;
                foreach(var method in type.GetMethods(InstanceMembers))
                {
                    if(method.IsSpecialName||!Relevant(method.Name))continue;
                    if(shown++>=maxMethods){output.AppendLine("    ... methods truncated");break;}
                    var line=new StringBuilder("    method "+method.ReturnType.Name+" "+method.Name+"(");
                    var parameters=method.GetParameters();
                    for(int p=0;p<parameters.Length&&p<8;p++)
                    {if(p>0)line.Append(", ");line.Append(parameters[p].ParameterType.Name);}
                    if(parameters.Length>8)line.Append(", ...");
                    line.Append(")");output.AppendLine(line.ToString());
                }
            }
            catch(Exception ex){output.AppendLine("    inspection unavailable: "+ex.GetType().Name);}
        }
        internal static string Report()
        {
            var output=new StringBuilder(8192);
            output.AppendLine("--- NATIVE CSAR DISCOVERY (READ-ONLY) ---");
            output.AppendLine("No pilot capture, rescue, scoring, embarkation or sortie events are changed by this probe.");
            try
            {
                var assets=GameAssets.i;
                if(assets==null){output.AppendLine("GameAssets not initialized; export while in a mission.");return output.ToString();}
                var prefab=assets.pilotDismounted;
                if(prefab==null){output.AppendLine("Native pilotDismounted prefab unavailable.");return output.ToString();}
                output.AppendLine("Native dismounted pilot prefab: "+prefab.name);
                var scriptTypes=new List<Type>();
                var seen=new HashSet<Type>();
                foreach(var component in prefab.GetComponentsInChildren<Component>(true))
                {
                    if(component==null)continue;
                    var type=component.GetType();
                    if(!seen.Add(type))continue;
                    if(type.Assembly==typeof(GameAssets).Assembly || Relevant(type.Name))
                        scriptTypes.Add(type);
                }
                output.AppendLine("Relevant prefab component types: "+scriptTypes.Count);
                int typeCount=0;
                foreach(var type in scriptTypes)
                {
                    if(typeCount++>=24){output.AppendLine("  ... prefab components truncated");break;}
                    DescribeType(output,type,18);
                    if(!typeof(MonoBehaviour).IsAssignableFrom(type))continue;
                    if(!Relevant(type.Name))continue;
                    try
                    {
                        // Only called by an explicit F6 export, never a frame poll.
                        var active=UnityEngine.Object.FindObjectsOfType(type);
                        output.AppendLine("    active scene instances: "+active.Length);
                    }
                    catch(Exception ex){output.AppendLine("    instance check unavailable: "+ex.GetType().Name);}
                }
                // Include likely native rescue APIs even when the pilot prefab
                // uses a generic unit type and the rescue manager is elsewhere.
                Type[] gameTypes;
                try{gameTypes=typeof(GameAssets).Assembly.GetTypes();}
                catch(ReflectionTypeLoadException ex){gameTypes=ex.Types;}
                int discovered=0;
                output.AppendLine("Game assembly pilot / rescue / capture type candidates:");
                foreach(var type in gameTypes)
                {
                    if(type==null||!Relevant(type.Name))continue;
                    if(discovered++>=35){output.AppendLine("  ... candidates truncated");break;}
                    DescribeType(output,type,15);
                }
                if(discovered==0)output.AppendLine("  None found by name; native pilot logic may live on a generic Unit component.");
            }
            catch(Exception ex)
            {
                output.AppendLine("Probe exception: "+ex.GetType().Name+": "+ex.Message);
            }
            return output.ToString();
        }
    }
}
