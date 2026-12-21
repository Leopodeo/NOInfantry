using UnityEngine;
using UnityEngine.EventSystems;

namespace MissionModChecker {
public sealed partial class Checker {
    MissionPicker lockedPicker;
    CanvasGroup pickerGroup;
    bool createdGroup, wasInteractive, wasReceivingClicks;
    bool PickerLocked(MissionPicker picker) => picker!=null && lockedPicker==picker;
    void LockPicker(MissionPicker picker) {
        if(picker==null)return;
        if(!PickerLocked(picker)){
            UnlockPicker();
            lockedPicker=picker;
            CapturePicker(picker);
            pickerGroup=picker.GetComponent<CanvasGroup>();
            createdGroup=pickerGroup==null;
            if(createdGroup)pickerGroup=picker.gameObject.AddComponent<CanvasGroup>();
            wasInteractive=pickerGroup.interactable;
            wasReceivingClicks=pickerGroup.blocksRaycasts;
            pickerGroup.interactable=false;
            pickerGroup.blocksRaycasts=false;
        }
        // Build now, not on the next Update: the triggering click must not leak to another native control.
        EnsureShield();
        if(EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(null);
    }
    void UnlockPicker(){
        if(pickerGroup!=null){
            pickerGroup.interactable=wasInteractive;
            pickerGroup.blocksRaycasts=wasReceivingClicks;
            if(createdGroup)Destroy(pickerGroup);
        }
        pickerGroup=null;lockedPicker=null;createdGroup=false;
    }
}
}