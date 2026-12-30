using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed class CommandMapGrid:MaskableGraphic
    {
        private Vector2 center;
        private float pixelsPerMeter, spacing;
        internal void Project(Vector2 origin,float pixels,float step)
        {
            center=origin;pixelsPerMeter=pixels;spacing=step;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            if(pixelsPerMeter<=0||spacing<=0)return;
            Rect rect=rectTransform.rect;
            float step=spacing*pixelsPerMeter;
            if(step<16)return;
            float left=Mathf.Repeat(-center.x*pixelsPerMeter-rect.xMin,step)+rect.xMin;
            float bottom=Mathf.Repeat(-center.y*pixelsPerMeter-rect.yMin,step)+rect.yMin;
            for(float x=left;x<rect.xMax;x+=step)
                Line(vertices,x-.5f,rect.yMin,x+.5f,rect.yMax);
            for(float y=bottom;y<rect.yMax;y+=step)
                Line(vertices,rect.xMin,y-.5f,rect.xMax,y+.5f);
        }

        private void Line(VertexHelper mesh,float left,float bottom,float right,float top)
        {
            int index=mesh.currentVertCount;
            mesh.AddVert(new Vector3(left,bottom),color,Vector2.zero);
            mesh.AddVert(new Vector3(left,top),color,Vector2.zero);
            mesh.AddVert(new Vector3(right,top),color,Vector2.zero);
            mesh.AddVert(new Vector3(right,bottom),color,Vector2.zero);
            mesh.AddTriangle(index,index+1,index+2);
            mesh.AddTriangle(index,index+2,index+3);
        }
    }

    internal sealed partial class CommandMapView
    {
        private CommandMapGrid referenceGrid;
        private RectTransform scaleCard,scaleBar;
        private TMP_Text scaleText;

        private void BuildReference()
        {
            var grid=NativeCargoView.Rect("Metric reference grid",Viewport);
            NativeCargoView.Stretch(grid);
            referenceGrid=grid.gameObject.AddComponent<CommandMapGrid>();
            referenceGrid.color=FlightStyle.WithAlpha(FlightStyle.Muted,.16f);
            referenceGrid.raycastTarget=false;

            scaleCard=NativeCargoView.Rect("Map distance scale",Viewport);
            NativeCargoView.Bottom(scaleCard,13,12,180,38);
            var background=scaleCard.gameObject.AddComponent<Image>();
            background.color=FlightStyle.WithAlpha(FlightStyle.Panel,.92f);
            background.raycastTarget=false;
            scaleText=factory.Text(scaleCard,"",15);
            scaleText.color=FlightStyle.Ink;
            NativeCargoView.Place(scaleText.rectTransform,8,-3,-8,-25);
            scaleBar=NativeCargoView.Rect("Scale rule",scaleCard);
            var image=scaleBar.gameObject.AddComponent<Image>();
            image.color=FlightStyle.Muted;
            image.raycastTarget=false;
        }

        private void PlaceReference()
        {
            if(referenceGrid==null)return;
            float wanted=110f/Scale;
            float magnitude=Mathf.Pow(10,Mathf.Floor(Mathf.Log10(wanted)));
            float ratio=wanted/magnitude;
            float distance=magnitude*(ratio>=5?5:ratio>=2?2:1);
            referenceGrid.Project(Center,Scale,distance);
            NativeCargoView.Bottom(scaleBar,8,7,distance*Scale,2);
            scaleText.text=distance>=1000?(distance/1000).ToString("0.#")+" km":distance.ToString("0")+" m";
            scaleCard.SetAsLastSibling();
        }
    }
}
