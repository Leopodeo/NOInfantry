using NuclearOption.Networking;using System.Linq;using UnityEngine;using UnityEngine.UI;
namespace NOInfantry.Squads{
internal static class NativeTempoSlider{
private static Image Graphic(Transform parent,string name,Image source,Color tone){
 var image=NativeCargoView.Rect(name,parent).gameObject.AddComponent<Image>();image.color=tone;
 if(source!=null){image.sprite=source.sprite;image.type=source.type;}
 return image;
}
internal static Slider Build(RectTransform parent){
 var donor=GameAssets.i.settingsMenu.GetComponentsInChildren<Slider>(true).FirstOrDefault();var rect=NativeCargoView.Rect("Deployment tempo slider",parent);var slider=rect.gameObject.AddComponent<Slider>();slider.minValue=.5f;slider.maxValue=2f;slider.direction=Slider.Direction.LeftToRight;
 var track=Graphic(rect,"Track",donor==null?null:donor.GetComponentInChildren<Image>(),FlightStyle.Key);NativeCargoView.Place(track.rectTransform,10,-12,-10,-22);
 var fill=Graphic(track.transform,"Fill",donor==null||donor.fillRect==null?null:donor.fillRect.GetComponent<Image>(),FlightStyle.Accent);NativeCargoView.Stretch(fill.rectTransform);slider.fillRect=fill.rectTransform;
 var area=NativeCargoView.Rect("Handle travel",rect);NativeCargoView.Stretch(area);area.offsetMin=new Vector2(10,0);area.offsetMax=new Vector2(-10,0);
 var handle=Graphic(area,"Handle",donor==null||donor.handleRect==null?null:donor.handleRect.GetComponent<Image>(),Color.white);handle.rectTransform.anchorMin=handle.rectTransform.anchorMax=new Vector2(0,.5f);handle.rectTransform.anchoredPosition=Vector2.zero;handle.rectTransform.sizeDelta=new Vector2(18,30);slider.handleRect=handle.rectTransform;slider.targetGraphic=handle;
 var colors=slider.colors;colors.normalColor=colors.selectedColor=FlightStyle.Muted;colors.highlightedColor=FlightStyle.Ink;
 colors.pressedColor=FlightStyle.Accent;colors.disabledColor=FlightStyle.Line;colors.fadeDuration=.065f;slider.colors=colors;
 slider.SetValueWithoutNotify(DeploymentTempo.Value);
 slider.onValueChanged.AddListener(value=>{if(NetworkManagerNuclearOption.IsLoaded&&NetworkManagerNuclearOption.i.Server.Active)Plugin.DeploymentTempo.Value=Mathf.Round(value*100)/100f;});return slider;
}
}
}
