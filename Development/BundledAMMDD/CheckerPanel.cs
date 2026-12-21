using System;
using UnityEngine;
namespace MissionModChecker {
public sealed partial class Checker {
    readonly EditorDraft draft=new EditorDraft();
    bool catalogTab, unsavedDialog, nommDetails;
    Requirement expanded;
    string search="";
    void ResetAuthorUi(){
        draft.Load(Array.Empty<Requirement>());catalogTab=false;unsavedDialog=false;expanded=null;search="";
    }
    void ClosePanel(){
        visible=false;nommDetails=false;UnlockPicker();DestroyNative();
    }
    void AddRow(Requirement suggestion){
        var row=draft.Add(suggestion);
        if(row==null){notice="This mod is already listed, or the mission has reached the "+Manifest.Limit+"-mod limit.";return;}
        expanded=row;catalogTab=false;notice=null;
    }
    static bool Matches(string query,string name,string id){
        return String.IsNullOrWhiteSpace(query)||(name??"").IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||
            (id??"").IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;
    }
}
}

