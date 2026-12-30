function New-InfantryReference([string]$GamePath,[string]$InfantryPath) {
    $cecil=Join-Path $GamePath 'BepInEx/core/Mono.Cecil.dll'
    Add-Type -Path $cecil
    if(!('VcsBuild.Reference' -as [type])){
        Add-Type -ReferencedAssemblies $cecil,'System.Collections','mscorlib','System.IO' -TypeDefinition @"
using System.IO;
using Mono.Cecil;
namespace VcsBuild {
    public static class Reference {
        public static MemoryStream Make(string path,string game) {
            var stream=new MemoryStream();
            var resolver=new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(Path.Combine(game,"NuclearOption_Data/Managed"));
            resolver.AddSearchDirectory(Path.Combine(game,"BepInEx/core"));
            using(var assembly=AssemblyDefinition.ReadAssembly(path,new ReaderParameters{AssemblyResolver=resolver})) {
                if(assembly.Name.Name!="NOInfantry")throw new InvalidDataException("Expected stock NOInfantry.dll");
                foreach(var t in assembly.MainModule.GetTypes()) {
                    if(t.Name=="<Module>")continue;
                    if(t.IsNested)t.IsNestedPublic=true;else t.IsPublic=true;
                    foreach(var f in t.Fields)f.IsPublic=true;
                    foreach(var m in t.Methods)m.IsPublic=true;
                }
                assembly.Write(stream);
            }
            stream.Position=0;
            return stream;
        }
    }
}
"@
    }
    $stream=[VcsBuild.Reference]::Make((Resolve-Path -LiteralPath $InfantryPath).Path,$GamePath)
    try { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromStream($stream) } finally { $stream.Dispose() }
}

