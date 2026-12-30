using System;
using System.IO;
using Mono.Cecil;

namespace NOInfantry.Squads
{
    // Match the exact member contracts the compiler emitted. Don't pin a build
    // number, token or hash. A new core can add and reorder members freely.
    public static class VcsCompatibility
    {
        static bool Same(TypeReference a,TypeReference b) =>
            a is GenericParameter ga && b is GenericParameter gb
                ? ga.Position==gb.Position && ga.Type==gb.Type : a.FullName==b.FullName;
        static bool Matches(MethodReference use,MethodDefinition def)
        {
            if(use.Name!=def.Name||use.HasThis!=def.HasThis||
                use.GenericParameters.Count!=def.GenericParameters.Count||
                use.Parameters.Count!=def.Parameters.Count||!Same(use.ReturnType,def.ReturnType))return false;
            for(int i=0;i<use.Parameters.Count;i++)
                if(!Same(use.Parameters[i].ParameterType,def.Parameters[i].ParameterType))return false;
            return true;
        }
        public static int Check(string addonPath,string corePath)
        {
            using var self=AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(addonPath)));
            using var stock=AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(corePath)));
            if(stock.Name.Name!="NOInfantry")throw new InvalidDataException("Expected NOInfantry.dll");
            int count=0;
            foreach(var t in self.MainModule.GetTypeReferences())
                if(t.Scope.Name=="NOInfantry" && stock.MainModule.GetType(t.FullName)==null)
                    throw new MissingMemberException("NOInfantry type changed: "+t.FullName);
            foreach(var m in self.MainModule.GetMemberReferences())
            {
                if(m.DeclaringType?.Scope?.Name!="NOInfantry")continue;
                var type=stock.MainModule.GetType(m.DeclaringType.FullName);
                bool found=false;
                if(type!=null && m is MethodReference method)
                {
                    foreach(var other in type.Methods)
                        if(Matches(method,other)){found=true;break;}
                }
                else if(type!=null && m is FieldReference field)
                {
                    foreach(var other in type.Fields)
                        if(other.Name==field.Name&&other.FullName==field.FullName){found=true;break;}
                }
                if(!found)throw new MissingMemberException("NOInfantry member changed: "+m.FullName);
                count++;
            }
            if(count==0)throw new InvalidDataException("Missing NOInfantry references.");
            return count;
        }
    }
}
