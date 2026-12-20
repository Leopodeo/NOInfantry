using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    // Thin house outline using normal clipped UI geometry. There is no backing rectangle.
    internal sealed class OccupiedMapBadge : MaskableGraphic
    {
        internal static OccupiedMapBadge Create(RectTransform parent)
        {
            var go=new GameObject("Sheltered infantry",typeof(RectTransform));
            var badge=go.AddComponent<OccupiedMapBadge>();
            badge.raycastTarget=false;
            badge.rectTransform.SetParent(parent,false);
            badge.rectTransform.anchorMin=badge.rectTransform.anchorMax=Vector2.one;
            badge.rectTransform.pivot=new Vector2(.27f,.27f);
            badge.rectTransform.anchoredPosition=Vector2.zero;
            return badge;
        }

        internal void Place(RectTransform marker, Color ink, bool upright)
        {
            var dimensions=marker.rect.size;
            float size=Mathf.Max(0f,Mathf.Min(dimensions.x,dimensions.y))*.48f;
            rectTransform.sizeDelta=Vector2.one*size;
            // The marker's transform already applies map and canvas zoom.
            if(upright&&marker.parent!=null)rectTransform.rotation=marker.parent.rotation;
            var tint=Color.Lerp(ink,Color.white,.25f);
            tint.a=ink.a;
            color=tint;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect=rectTransform.rect;
            if(rect.width<=0f||rect.height<=0f)return;
            float stroke=rect.width*.12f;
            Vector2 Point(float x,float y)=>new Vector2(rect.xMin+rect.width*x,rect.yMin+rect.height*y);
            void Line(Vector2 a,Vector2 b)
            {
                var delta=b-a;
                var normal=new Vector2(-delta.y,delta.x).normalized*stroke*.5f;
                int first=mesh.currentVertCount;
                mesh.AddVert(a-normal,color,Vector2.zero);
                mesh.AddVert(a+normal,color,Vector2.zero);
                mesh.AddVert(b+normal,color,Vector2.zero);
                mesh.AddVert(b-normal,color,Vector2.zero);
                mesh.AddTriangle(first,first+1,first+2);
                mesh.AddTriangle(first,first+2,first+3);
            }
            Line(Point(.10f,.55f),Point(.50f,.89f));
            Line(Point(.50f,.89f),Point(.90f,.55f));
            Line(Point(.23f,.65f),Point(.23f,.15f));
            Line(Point(.23f,.15f),Point(.77f,.15f));
            Line(Point(.77f,.15f),Point(.77f,.65f));
        }
    }
}
