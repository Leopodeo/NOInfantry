#Requires -Version 7.0
$ErrorActionPreference='Stop'
$rules = [IO.File]::ReadAllText("$PSScriptRoot/../../Source/TacticalRules.cs")
Add-Type -TypeDefinition ($rules + @'
namespace NOInfantry.Squads
{
    public static class MedicalOrderChecks
    {
        public static int Run()
        {
            int count=0;
            void Expect(byte[] frame,bool accepted,string name)
            {
                if(TacticalRules.ValidOrder(frame)!=accepted)throw new Exception("Order failed: "+name);
                count++;
            }
            var order=new byte[TacticalRules.OrderSize];
            order[0]=1;order[4]=100;order[5]=77;order[9]=21;order[13]=84;
            order[18]=(byte)TacticalTask.BuyEvac;
            Expect(order,false,"no quote");
            order[19]=9;order[22]=128;
            Expect(order,true,"full unsigned quote");
            foreach(int pos in new[]{0,4,5})
            {
                var invalid=(byte[])order.Clone();
                invalid[pos]=0;
                Expect(invalid,false,"missing order, channel or lease");
            }
            for(int i=23;i<order.Length;i++)
            {
                var invalid=(byte[])order.Clone();
                invalid[i]=1;
                Expect(invalid,false,"unexpected payload at byte "+i);
            }
            for(int length=0;length<=TacticalRules.OrderSize+8*TacticalRules.MaxStrikeTracks+1;length++)
            {
                if(length==order.Length)continue;
                var packet=(byte[])order.Clone();
                Array.Resize(ref packet,length);
                Expect(packet,false,"length "+length);
            }
            foreach(var kind in new[]{TacticalTask.CancelStrike,TacticalTask.CancelEvac,TacticalTask.Evacuate})
            {
                var ordinary=(byte[])order.Clone();ordinary[18]=(byte)kind;
                Expect(ordinary,true,"existing "+kind);
            }
            var strike=(byte[])order.Clone();
            strike[18]=(byte)TacticalTask.Strike;
            Array.Resize(ref strike,strike.Length+8);
            Expect(strike,true,"multi-track strike");
            return count;
        }
    }
}
'@)
$checks=[NOInfantry.Squads.MedicalOrderChecks]::Run()
Write-Output "Passed $checks tactical order format checks"
