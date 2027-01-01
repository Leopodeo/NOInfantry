public static class NumberingChecks
{
    static int checks;
    static void Check(bool value,string label)
    {
        checks++;
        if(!value)throw new InvalidOperationException(label);
    }
    static void Layout(Member m,params byte[] expected)
    {
        var table=VcsKit.Numbers(m);
        Check(table.Count==expected.Length,"Issued inventory count");
        for(int i=0;i<expected.Length;i++)
        {
            var slot=expected[i];
            Check(VcsKit.KeyNumber(m,slot)==i+1&&VcsKit.KeyLabel(m,slot)==(i+1).ToString(),"Equipment order and displayed label disagree");
            Check(table.SlotAt(i+1)==slot,"Equipment key would dispatch the wrong internal ID");
        }
    }
    public static string Run()
    {
        checks=0;
        // Every possible subset of the eight wire slots and virtual receiver.
        for(int mask=0;mask<512;mask++)
        {
            var table=new KitNumbers(mask);
            int found=0;
            foreach(byte slot in new byte[]{0,2,1,3,4,5,6,7,8})
            {
                bool present=(mask&(1<<slot))!=0;
                if(present)found++;
                Check(table.Number(slot)==(present?found:0),"Mask numbering");
                Check(table.Label(slot)==(present?found.ToString():""),"Hidden slot label");
                if(present)Check(table.SlotAt(found)==slot,"Round trip");
            }
            Check(table.Count==found&&table.SlotAt(-1)==255&&table.SlotAt(10)==255,"Out-of-bounds slot");
            foreach(var row in new[]{KeyCode.Alpha0,KeyCode.Keypad0})
            for(int key=0;key<=9;key++)
            {
                Input.Edge=row+key;
                var selected=table.Selection();
                Check(selected==table.SlotAt(key),"Number row and numpad mismatch");
                Check(selected==255||table.Number(selected)==key,"Inactive or sparse equipment shortcut");
                Check(KitNumbers.Matches(Input.Edge,table.Number(8))==(selected==8),"UAS shortcut mismatch");
            }
        }
        var team=VcsLink.Local=new Squad();
        var primary=new Member{Owner=team};
        var recon=new Member{Owner=team,Role=Role.Recon};
        var gunner=new Member{Owner=team,Crew=true,Launcher=true,Role=Role.Mortar};
        team.Members=new[]{primary,recon,gunner};
        VcsLink.Index=0;
        Layout(primary,0,3,6,7);
        Layout(new Member{Owner=team,Launcher=true},0,1,3,6,7);
        Layout(new Member{Owner=team,Secondary=new DemolitionWeapon()},0,1,3,6,7);
        Layout(new Member{Owner=team,Role=Role.Sniper},0,3,4,6,7);
        Layout(gunner,2,1,3,4,6,7);
        Layout(new Member{Owner=team,Crew=true},2,3,6,7);
        Layout(new Member{Owner=team,Crew=true,Role=Role.Mortar},2,3,4,6,7);
        team.Spec.Key="ENGINEER";Time.frameCount++;Layout(primary,0,3,5,6,7);
        team.Spec.Key="FPV_TEAM";team.Scout=true;Time.frameCount++;
        Layout(primary,0,3,6,7,8);
        Check(VcsKit.DroneKey=="5","Receiver key for rifleman");
        Input.Edge=KeyCode.Alpha0+5;
        Check(VcsKit.DronePressed,"Drone receiver opens");
        VcsLink.Index=1;
        Check(VcsKit.DroneKey=="6"&&!VcsKit.DronePressed,"New operator must not inherit previous drone shortcut");
        Layout(recon,0,3,4,6,7,8);
        Input.Edge=KeyCode.Keypad0+6;
        Check(VcsKit.DroneBinding(Input.Edge)&&VcsKit.DronePressed,"Numpad drone receiver and input consumption");
        Layout(new Member{Owner=team,Launcher=true},0,1,3,6,7,8);
        recon.Detached=true;Time.frameCount++;
        Layout(recon,2);
        Check(VcsKit.DroneKey==""&&!VcsKit.DronePressed,"Detached gunner retains station inputs");
        recon.Detached=false;Time.frameCount++;
        Layout(recon,0,3,4,6,7,8);
        VcsLink.Index=-1;
        Check(!VcsKit.DronePressed&&VcsKit.DroneKey=="","Released soldier leaked a hotkey");
        VcsLink.Local=null;
        Check(!VcsKit.DroneBinding(KeyCode.Alpha0),"Unassigned operative captured zero");
        return "PASS "+checks+" checks across 512 equipment masks, both keyboard rows and operator transitions.";
    }
}
