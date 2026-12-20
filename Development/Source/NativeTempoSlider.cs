using NuclearOption.Networking;using System.Linq;using UnityEngine;using UnityEngine.UI;
namespace NOInfantry.Squads{
internal static class NativeTempoSlider{
private static Image Graphic(Transform parent,string name,Image source,Color fallback){var rect=NativeCargoView.Rect(name,parent);var image=rect.gameObject.AddComponent<Image>();image.color=source==null?fallback:source.color;if(source!=null){image.sprite=source.sprite;image.type=source.type;NativeCargoView.CopyStyle<NuclearOption.UIStyleSystem.ImageStyleApplier>(source,rect.gameObject);}return image;}
internal static Slider Build(RectTransform parent){
 var donor=GameAssets.i.settingsMenu.GetComponentsInChildren<Slider>(true).FirstOrDefault();var rect=NativeCargoView.Rect("Deployment tempo slider",parent);var slider=rect.gameObject.AddComponent<Slider>();slider.minValue=.5f;slider.maxValue=2f;slider.direction=Slider.Direction.LeftToRight;
 var track=Graphic(rect,"Track",donor==null?null:donor.GetComponentInChildren<Image>(),new Color(.15f,.2f,.24f));NativeCargoView.Place(track.rectTransform,10,-12,-10,-22);
 var fill=Graphic(track.transform,"Fill",donor==null||donor.fillRect==null?null:donor.fillRect.GetComponent<Image>(),new Color(.45f,.7f,.65f));NativeCargoView.Stretch(fill.rectTransform);slider.fillRect=fill.rectTransform;
 var area=NativeCargoView.Rect("Handle travel",rect);NativeCargoView.Stretch(area);area.offsetMin=new Vector2(10,0);area.offsetMax=new Vector2(-10,0);
 var handle=Graphic(area,"Handle",donor==null||donor.handleRect==null?null:donor.handleRect.GetComponent<Image>(),new Color(.75f,.85f,.85f));handle.rectTransform.anchorMin=handle.rectTransform.anchorMax=new Vector2(0,.5f);handle.rectTransform.anchoredPosition=Vector2.zero;handle.rectTransform.sizeDelta=new Vector2(18,30);slider.handleRect=handle.rectTransform;slider.targetGraphic=handle;
 if(donor!=null){slider.colors=donor.colors;slider.transition=donor.transition;slider.spriteState=donor.spriteState;}slider.SetValueWithoutNotify(DeploymentTempo.Value);
 slider.onValueChanged.AddListener(value=>{if(NetworkManagerNuclearOption.IsLoaded&&NetworkManagerNuclearOption.i.Server.Active)Plugin.DeploymentTempo.Value=Mathf.Round(value*100)/100f;});return slider;
}
}
}
