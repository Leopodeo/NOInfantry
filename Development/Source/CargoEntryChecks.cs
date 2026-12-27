using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static partial class CargoStyleChecks
    {
        // Use the populated native selector (including inactive stores) without
        // letting a second aircraft menu change the live test's loadout.
        private static async UniTask CheckEntry(Transform host,NativeCargoView view,string aircraft,string output)
        {
            var root=new GameObject("Loadout measurements",typeof(RectTransform),typeof(Canvas));
            root.SetActive(false);
            var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            var tab=Object.Instantiate((RectTransform)host,root.transform,false);
            var slot=tab.Find(view.EntrySlot.name) as RectTransform;
            Check(slot!=null,"Missing cloned entry");
            // Unity clones private, non-serialized layout bindings as null.
            Object.DestroyImmediate(slot.gameObject);
            foreach(var script in tab.GetComponentsInChildren<MonoBehaviour>(true))
                if(!(script is UnityEngine.EventSystems.UIBehaviour))script.enabled=false;
            int order=view.EntrySlot.GetSiblingIndex();
            view.EntrySlot.SetParent(tab,false);view.EntrySlot.SetSiblingIndex(order);
            tab.anchorMin=tab.anchorMax=tab.pivot=new Vector2(.5f,.5f);
            tab.anchoredPosition=Vector2.zero;
            tab.gameObject.SetActive(true);
            root.SetActive(true);
            try
            {
                foreach(var test in new[]{new Vector3(1280,720,1.25f),new Vector3(1920,1080,1),new Vector3(2560,1440,1.5f),new Vector3(1024,768,1.5f),new Vector3(3440,1440,.85f)})
                {
                    float scale=test.z*test.y/1080f;
                    tab.localScale=new Vector3(scale,scale,1);
                    tab.sizeDelta=new Vector2(test.x/scale-40,80);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(tab);
                    Canvas.ForceUpdateCanvases();
                    var entry=(RectTransform)view.Entry.transform;
                    var corners=new Vector3[4];
                    void Inside(RectTransform child,RectTransform parent)
                    {
                        child.GetWorldCorners(corners);
                        foreach(var p in corners){
                            var q=parent.InverseTransformPoint(p);
                            var r=parent.rect;
                            Check(q.x>=r.xMin-.05f&&q.y>=r.yMin-.05f&&q.x<=r.xMax+.05f&&q.y<=r.yMax+.05f,
                                aircraft+" "+child.name+" outside "+parent.name+" "+test+" "+q+" "+r);
                        }
                    }
                    Inside(entry,tab);Inside(entry,view.EntrySlot);
                    Check(entry.rect.height>0&&entry.rect.width>0&&entry.rect.height<=40.01f,"Invalid entry bounds");
                    foreach(var text in view.EntrySlot.GetComponentsInChildren<TMP_Text>()){
                        if(!text.enabled)continue;
                        text.ForceMeshUpdate();
                        Inside(text.rectTransform,tab);
                        Check(!text.isTextTruncated,aircraft+" truncated "+text.text+" "+test+" "+text.rectTransform.rect);
                    }
                    File.AppendAllText(output,aircraft+" "+test+" siblings="+tab.childCount+" button="+entry.rect+" PASS bounds and labels.\n");
                    if(test.x==1920||test.x==1024)
                        await Capture(canvas,"loadout-strip-"+aircraft+"-"+test.x+".png",(int)test.x,240);
                }
            }
            finally
            {
                root.SetActive(false);view.EntrySlot.SetParent(host,false);
                view.EntrySlot.SetSiblingIndex(order);
                Object.Destroy(root);
            }
        }
    }
}
