using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class NativeInfantryPage
    {
        private NativeInfantrySwarmRing swarmRing;

        private void RefreshSwarmPreview()
        {
            var map=DynamicMap.i;
            if(tool!=MapTool.Swarm||!Visible||map==null||BlocksScreenPoint(Input.mousePosition)||
                !map.TryGetCursorCoordinates(out var point))
            {
                if(swarmRing!=null)swarmRing.gameObject.SetActive(false);
                return;
            }
            var image=F.Get<GameObject>(map,"mapImage");
            if(image==null)return;
            if(swarmRing==null||swarmRing.transform.parent!=image.transform)
            {
                if(swarmRing!=null)Destroy(swarmRing.gameObject);
                var rect=NativeCargoView.Rect("Swarm area preview",image.transform);
                swarmRing=rect.gameObject.AddComponent<NativeInfantrySwarmRing>();
                swarmRing.raycastTarget=false;
                swarmRing.color=new Color(1f,.40f,.25f,.9f);
            }
            float factor=F.Get<float>(map,"mapDisplayFactor");
            swarmRing.rectTransform.localPosition=new Vector3(point.x*factor,point.z*factor,0f);
            swarmRing.rectTransform.sizeDelta=Vector2.one*(2f*swarmRadius*Mathf.Abs(factor));
            swarmRing.gameObject.SetActive(true);
        }
    }

    internal sealed class NativeInfantrySwarmRing : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float radius=rectTransform.rect.width*.5f;
            float inner=radius*.965f;
            const int segments=64;
            for(int i=0;i<segments;i++)
            {
                float angle=i*(2f*Mathf.PI/segments);
                var direction=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                mesh.AddVert(direction*radius,color,Vector2.zero);
                mesh.AddVert(direction*inner,color,Vector2.zero);
            }
            for(int i=0;i<segments;i++)
            {
                int first=2*i,next=2*((i+1)%segments);
                mesh.AddTriangle(first,next,first+1);
                mesh.AddTriangle(next,next+1,first+1);
            }
        }
    }
}
