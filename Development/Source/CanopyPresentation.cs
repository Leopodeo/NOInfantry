using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class CanopyPresentation : MonoBehaviour
    {
        private const int MaxDetached = 36;
        private static int detachedCount;
        internal static int DetachedCount => detachedCount;

        private Quaternion restRotation;
        private Vector3 restPosition,restScale,flightVelocity;
        private Vector3 lastHeading;
        private float bank,pitch;
        private bool released;
        private GlobalPosition location;
        private Vector3 fallVelocity;
        private Vector3 groundNormal=Vector3.up;
        private float expires,collapseAt=-1f;
        private float nextGroundProbe;
        private GlobalPosition ground;
        private bool foundGround;
        private bool nativeRound;
        private RamAirSuspension suspension;
        private RoundCanopySuspension roundSuspension;
        private Vector3 leftControl,rightControl;
        private bool hasControls;
        private int controlsFrame;
        internal float BankAngle=>bank;
        private Mesh fabric;
        private Vector3[] flatFabric,foldedFabric;
        private float nextFold;

        private void Awake()
        {
            restRotation=transform.localRotation;
            nativeRound=transform.Find("Parafoil fabric")==null;
            suspension=GetComponent<RamAirSuspension>();
            roundSuspension=GetComponent<RoundCanopySuspension>();
            restPosition=transform.localPosition;
            restScale=transform.localScale;
            enabled=false;
        }

        internal void Bank(Vector3 velocity)
        {
            flightVelocity=velocity;
            var flat=ParaFlight.Horizontal(velocity);
            float targetBank=0f;
            if (flat.sqrMagnitude>.25f)
            {
                var heading=flat.normalized;
                if (lastHeading.sqrMagnitude>.1f)
                    targetBank=Mathf.Clamp(Vector3.SignedAngle(lastHeading,heading,Vector3.up)/
                        Mathf.Max(.014f,Time.deltaTime)*-.32f,-24f,24f);
                lastHeading=heading;
            }
            bank=Mathf.Lerp(bank,targetBank,1-Mathf.Exp(-5f*Time.deltaTime));
            pitch=Mathf.Lerp(pitch,Mathf.Clamp((Mathf.Atan2(Mathf.Max(0,-velocity.y),Mathf.Max(1f,flat.magnitude))*Mathf.Rad2Deg-12f)*.48f,-4f,28f),1-Mathf.Exp(-4f*Time.deltaTime));
            transform.localRotation=Quaternion.Euler(pitch,0,bank)*restRotation;
            if (transform.parent!=null)
            {
                var body=transform.parent;
                transform.localPosition=restPosition-body.InverseTransformDirection(flat)*.027f;
                if(roundSuspension!=null) roundSuspension.PinHarness();
                if(suspension!=null&&(!hasControls||Time.frameCount-controlsFrame>1))
                    suspension.UpdateLines(
                        body.TransformPoint(hasControls?leftControl:new Vector3(-.33f,1.62f,.14f)),
                        body.TransformPoint(hasControls?rightControl:new Vector3(.33f,1.62f,.14f)));
            }
        }

        internal void Controls(Vector3 left,Vector3 right)
        {
            if(suspension==null||transform.parent==null)return;
            var body=transform.parent;
            leftControl=body.InverseTransformPoint(left);
            rightControl=body.InverseTransformPoint(right);
            hasControls=true;
            controlsFrame=Time.frameCount;
            suspension.UpdateLines(left,right);
        }

        internal void Release()
        {
            if (released) return;
            if (detachedCount>=MaxDetached)
            {
                Destroy(gameObject);
                return;
            }
            released=true;
            detachedCount++;
            var lines=transform.Find("Canopy suspension");
            if (lines!=null) lines.gameObject.SetActive(false);
            var fabricRoot=transform.Find("Parafoil fabric");
            var filter=fabricRoot==null ? null : fabricRoot.GetComponent<MeshFilter>();
            if (filter!=null && filter.sharedMesh!=null && filter.sharedMesh.isReadable)
            {
                fabric=Instantiate(filter.sharedMesh);
                fabric.MarkDynamic();
                filter.sharedMesh=fabric;
                flatFabric=fabric.vertices;
                foldedFabric=new Vector3[flatFabric.Length];
            }
            foreach (var line in GetComponentsInChildren<LineRenderer>(true)) line.enabled=false;
            transform.SetParent(null,true);
            restScale=transform.localScale;
            location=transform.position.ToGlobalPosition();
            fallVelocity=ParaFlight.Horizontal(flightVelocity)*.45f+Vector3.down*1.3f;
            expires=Time.time+4.4f;
            enabled=true;
        }

        private void Update()
        {
            if (!released) return;
            if (Time.time>=expires)
            {
                Destroy(gameObject);
                return;
            }
            float dt=Mathf.Min(Time.deltaTime,.05f);
            var position=location.ToLocalPosition();
            if (Time.time>=nextGroundProbe)
            {
                nextGroundProbe=Time.time+.09f;
                foundGround=Physics.Raycast(position+Vector3.up*.5f,Vector3.down,out var hit,24f,
                    PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore);
                if (foundGround)
                {
                    ground=hit.point.ToGlobalPosition();
                    groundNormal=hit.normal;
                }
            }

            if (collapseAt<0f)
            {
                fallVelocity=(fallVelocity+Vector3.down*(7.5f*dt))*Mathf.Exp(-1.35f*dt);
                position+=fallVelocity*dt;
                if (foundGround && position.y<ground.ToLocalPosition().y+.13f)
                {
                    position.y=ground.ToLocalPosition().y+.13f;
                    collapseAt=Time.time;
                }
                transform.Rotate(13f*dt,9f*dt,24f*dt,Space.World);
                ApplyFold(.25f);
            }
            else
            {
                float t=Mathf.SmoothStep(0f,1f,Mathf.Clamp01((Time.time-collapseAt)/.72f));
                var normal=foundGround ? groundNormal : Vector3.up;
                var forward=Vector3.ProjectOnPlane(lastHeading.sqrMagnitude>.1f ? lastHeading : Vector3.forward,normal);
                if (forward.sqrMagnitude<.01f) forward=Vector3.ProjectOnPlane(Vector3.forward,normal);
                if (forward.sqrMagnitude>.01f)
                    transform.rotation=Quaternion.Slerp(transform.rotation,Quaternion.LookRotation(forward,normal)*restRotation,dt*8f);
                ApplyFold(Mathf.Lerp(.25f,1f,t));
                if (foundGround) position.y=ground.ToLocalPosition().y+Mathf.Lerp(.13f,.045f,t);
            }
            location=position.ToGlobalPosition();
            transform.position=position;
        }

        private void ApplyFold(float amount)
        {
            float wide=Mathf.Lerp(1f,.40f,amount);
            float tall=Mathf.Lerp(.86f,.065f,amount);
            float deep=Mathf.Lerp(1f,.48f,amount);
            transform.localScale=Vector3.Scale(restScale,nativeRound ? new Vector3(wide,deep,tall) : new Vector3(wide,tall,deep));
            if (fabric==null || Time.time<nextFold) return;
            nextFold=Time.time+.055f;
            for (int i=0;i<flatFabric.Length;i++)
            {
                var vertex=flatFabric[i];
                float edge=Mathf.Clamp01(Mathf.Abs(vertex.x)/2.15f);
                vertex.y-=edge*edge*(.45f+.10f*Mathf.Sin(Time.time*7f+vertex.z*4f))*amount;
                vertex.z+=.13f*Mathf.Sin(vertex.x*4.7f)*amount;
                foldedFabric[i]=vertex;
            }
            fabric.vertices=foldedFabric;
            fabric.RecalculateBounds();
        }

        private void OnDestroy()
        {
            if (fabric!=null) Destroy(fabric);
            if (released) detachedCount=Mathf.Max(0,detachedCount-1);
        }
    }

    // The rim moves with the canopy. The lower ends must stay on the
    // rendered soldier when the canopy banks or shifts behind the body.
    internal sealed class RoundCanopySuspension : MonoBehaviour
    {
        private readonly LineRenderer[] lines=new LineRenderer[8];
        private Transform soldier;

        internal void Initialize(Transform body)
        {
            soldier=body;
            for(int i=0;i<lines.Length;i++)
            {
                float a=i*Mathf.PI/4f;
                var line=new GameObject("Infantry chute line").AddComponent<LineRenderer>();
                line.transform.SetParent(transform,false);
                line.useWorldSpace=false;
                line.positionCount=2;
                var rim=new Vector3(Mathf.Cos(a)*1.65f,5.9f,Mathf.Sin(a)*1.65f);
                line.SetPosition(0,transform.InverseTransformPoint(body.TransformPoint(rim)));
                line.startWidth=line.endWidth=.009f;
                line.sharedMaterial=ModelAssets.Material;
                lines[i]=line;
            }
            PinHarness();
        }

        internal void PinHarness()
        {
            if(soldier==null)return;
            var anchor=transform.InverseTransformPoint(soldier.TransformPoint(new Vector3(0f,1.3f,0f)));
            for(int i=0;i<lines.Length;i++)
                if(lines[i]!=null) lines[i].SetPosition(1,anchor);
        }
    }
}
