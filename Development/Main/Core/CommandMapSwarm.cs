using System;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class CommandMapView
    {
        internal Action<float> ResizeSwarm;
        private float swarmRadius;
        private RectTransform swarmCircle;
        private Sprite swarmSprite;

        internal void SwarmPreview(float radius)
        {
            swarmRadius=radius;
            if(radius<=0&&swarmCircle!=null)swarmCircle.gameObject.SetActive(false);
            if(radius>0&&swarmCircle==null)BuildSwarmCircle();
        }

        private void BuildSwarmCircle()
        {
            swarmCircle=NativeCargoView.Rect("Swarm target radius",Viewport);
            swarmCircle.anchorMin=swarmCircle.anchorMax=new Vector2(.5f,.5f);
            var image=swarmCircle.gameObject.AddComponent<Image>();
            image.raycastTarget=false;
            var texture=new Texture2D(128,128,TextureFormat.RGBA32,false);
            texture.wrapMode=TextureWrapMode.Clamp;
            var pixels=new Color32[128*128];
            for(int y=0;y<128;y++)
            for(int x=0;x<128;x++)
            {
                float dx=x-63.5f,dy=y-63.5f;
                float distance=dx*dx+dy*dy;
                if(distance<63f*63f)pixels[y*128+x]=new Color32(255,50,55,
                    distance>60f*60f?(byte)210:(byte)54);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false,true);
            swarmSprite=Sprite.Create(texture,new Rect(0,0,128,128),Vector2.one*.5f);
            image.sprite=swarmSprite;
            swarmCircle.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            UpdateUnitHover();
            if(swarmRadius<=0||swarmCircle==null)return;
            var point=Local(Input.mousePosition,null);
            bool inside=Viewport.rect.Contains(point);
            swarmCircle.gameObject.SetActive(inside);
            if(!inside)return;
            swarmCircle.anchoredPosition=point;
            swarmCircle.sizeDelta=Vector2.one*(2f*swarmRadius*Scale);
            if(swarmCircle.GetSiblingIndex()!=Viewport.childCount-1)swarmCircle.SetAsLastSibling();
        }

        private void OnDestroy()
        {
            if(swarmSprite==null)return;
            Destroy(swarmSprite.texture);
            Destroy(swarmSprite);
        }
    }
}
