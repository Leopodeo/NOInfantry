using System;
using System.Reflection;
using System.Runtime.CompilerServices;
[assembly: AssemblyTitle("NOInfantry: BattleSpace")]
[assembly: AssemblyProduct("NOInfantry: BattleSpace")]
[module: System.Security.UnverifiableCode]
[assembly: IgnoresAccessChecksTo("NOInfantry")]
[assembly: System.Security.Permissions.SecurityPermission(System.Security.Permissions.SecurityAction.RequestMinimum,SkipVerification=true)]
namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Assembly,AllowMultiple=true)]
    internal sealed class IgnoresAccessChecksToAttribute:Attribute
    {
        public string AssemblyName{get;}
        public IgnoresAccessChecksToAttribute(string name){AssemblyName=name;}
    }
}
