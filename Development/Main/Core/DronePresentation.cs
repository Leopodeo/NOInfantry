using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class DronePresentation
    {
        private readonly Transform root, left, right, leftTail, rightTail, propeller, leftBlade, rightBlade, booster, optics;
        private readonly DroneLaunchEffects effects;
        private float propellerAngle, previousAge;
        internal const float BoosterTime=.86f, UnfoldTime=1.46f;
        private static Sprite icon;

        internal static Sprite Icon
        {
            get
            {
                if (icon != null) return icon;
                var texture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
                var pixels = new Color[32 * 32];
                for (int y = 3; y < 29; y++)
                for (int x = 3; x < 29; x++)
                {
                    float side = Mathf.Abs(x - 15.5f);
                    bool shape = (side < 2.5f && y >= 8) ||
                        (side < 13.5f && Mathf.Abs(y - (18.5f - side * .43f)) < 1.8f) ||
                        (side < 5.5f && Mathf.Abs(y - (7 - side * .25f)) < 1.6f);
                    if (shape) pixels[y * 32 + x] = Color.white;
                }
                texture.SetPixels(pixels);
                texture.Apply(false, true);
                icon = Sprite.Create(texture, new Rect(0, 0, 32, 32), Vector2.one * .5f);
                return icon;
            }
        }

        internal static Vector3 TubeOffset(int index) => index == 2 ? new Vector3(0, -.47f, 0) :
            new Vector3(index == 0 ? -.18f : .18f, -.18f, 0);

        internal static void BuildRack(Transform parent)
        {
            DroneModel.Part("Three-tube launcher",parent,Vector3.zero,"launcher",DroneModel.Rack);
            var display=parent.gameObject.AddComponent<DroneRackDisplay>();
            var inserts=new Transform[ReconDroneRack.Capacity];
            for(int i=0;i<inserts.Length;i++)
                inserts[i]=DroneModel.Part("Loaded tube "+(i+1),parent,TubeOffset(i),"tube insert",DroneModel.TubeInsert);
            display.Inserts=inserts;
        }

        internal DronePresentation(uint id,Transform parent,bool preview=false)
        {
            root = new GameObject("Recon Drone " + id).transform;
            root.SetParent(parent,false);
            DroneModel.Part("Composite fuselage",root,Vector3.zero,"fuselage",DroneModel.Hull);
            optics=DroneModel.Part("Dual optical gimbal",root,new Vector3(0,-.123f,.442f),"optics",DroneModel.Optics);
            left=DroneModel.Part("Port wing",root,new Vector3(-.128f,.014f,.158f),"port wing",m=>DroneModel.Wing(m,-1));
            right=DroneModel.Part("Starboard wing",root,new Vector3(.128f,.014f,.158f),"starboard wing",m=>DroneModel.Wing(m,1));
            leftTail=DroneModel.Part("Port folding tail",root,new Vector3(-.057f,.014f,-.527f),"port tail",m=>DroneModel.Tail(m,-1));
            rightTail=DroneModel.Part("Starboard folding tail",root,new Vector3(.057f,.014f,-.527f),"starboard tail",m=>DroneModel.Tail(m,1));
            propeller=DroneModel.Part("Pusher hub",root,new Vector3(0,.002f,-.763f),"motor hub",m=>
                m.Cylinder(Vector3.forward*.013f,Vector3.back*.029f,.030f,4,16));
            leftBlade=DroneModel.Part("Port propeller blade",propeller,Vector3.left*.018f,"port propeller",m=>DroneModel.Blade(m,-1));
            rightBlade=DroneModel.Part("Starboard propeller blade",propeller,Vector3.right*.018f,"starboard propeller",m=>DroneModel.Blade(m,1));
            booster=DroneModel.Part("Booster flame",root,Vector3.back*.80f,"booster flare",DroneModel.LaunchCore);
            booster.GetComponent<MeshRenderer>().sharedMaterial=DroneModel.BoosterMaterial();
            booster.gameObject.SetActive(false);
            if(!preview)effects=new DroneLaunchEffects(root);
            else root.name=ReconDroneAirframe.PreviewName;
            Pose(preview?UnfoldTime:0,0,false);
        }

        internal bool Cruising => Visible && booster != null && left != null && right != null && !booster.gameObject.activeSelf &&
            Quaternion.Angle(left.localRotation,Quaternion.identity)<1f && Quaternion.Angle(right.localRotation,Quaternion.identity)<1f;
        internal bool Visible => root != null && root.gameObject.activeInHierarchy;
        internal Transform Root=>root;
        internal DroneLaunchEffects Effects=>effects;

        internal void Animate(float age,float pitch,float speed,bool powered,bool assembled=false)
        {
            if (root == null) return;
            // Presentation may be temporarily inactive during pooling or scene teardown.
            if (root.gameObject.activeInHierarchy) Pose(age,pitch,powered,assembled);
            // Give the audio state a chance to release its playback request while inactive.
            effects?.Update(age,speed,powered);
        }

        private void Pose(float age,float pitch,bool powered,bool assembled=false)
        {
            float sweep=assembled?1f:Mathf.SmoothStep(0,1,Mathf.InverseLerp(.27f,1.11f,age));
            float feather=assembled?1f:Mathf.SmoothStep(0,1,Mathf.InverseLerp(.46f,UnfoldTime,age));
            if (left != null) left.localRotation=Quaternion.Euler(0,-86f*(1-sweep),0)*Quaternion.Euler(69f*(1-feather),0,0);
            if (right != null) right.localRotation=Quaternion.Euler(0,86f*(1-sweep),0)*Quaternion.Euler(-69f*(1-feather),0,0);
            float tail=assembled?1f:Mathf.SmoothStep(0,1,Mathf.InverseLerp(.14f,.87f,age));
            if (leftTail != null) leftTail.localRotation=Quaternion.Euler(-pitch*.18f*tail,-59f*(1-tail),-43f*tail);
            if (rightTail != null) rightTail.localRotation=Quaternion.Euler(-pitch*.18f*tail,59f*(1-tail),43f*tail);
            float blade=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.57f,1.26f,age));
            if (leftBlade != null) leftBlade.localRotation=Quaternion.Euler(-38f,-78f*(1-blade),0);
            if (rightBlade != null) rightBlade.localRotation=Quaternion.Euler(38f,78f*(1-blade),0);
            float elapsed=Mathf.Clamp(age-previousAge,0,.08f);
            propellerAngle=Mathf.Repeat(propellerAngle+elapsed*Mathf.Lerp(240,3200,blade),360);
            previousAge=age;
            if (propeller != null) propeller.localRotation=Quaternion.Euler(0,0,propellerAngle);
            if (optics != null) optics.localRotation=Quaternion.Euler(8f+pitch*.38f,0,0);
            bool boost=powered&&age>0&&age<BoosterTime;
            if (booster == null) return;
            if(booster.gameObject.activeSelf!=boost)booster.gameObject.SetActive(boost);
            if(boost)booster.localScale=new Vector3(1,1,Mathf.Lerp(1.1f,.68f,age/BoosterTime)+Mathf.Sin(age*117f)*.13f);
        }

        internal void Clean()
        {
            if (root != null) Object.Destroy(root.gameObject);
        }
    }

    internal sealed class DroneRackDisplay : MonoBehaviour
    {
        [SerializeField] internal Transform[] Inserts;
        private ReconDroneRack rack;
        private int shown=-1;

        private void LateUpdate()
        {
            if(rack==null)rack=GetComponent<ReconDroneRack>();
            if(rack==null||Inserts==null||shown==rack.ammo)return;
            shown=rack.ammo;
            int fired=rack.GetFullAmmo()-shown;
            for(int i=0;i<Inserts.Length;i++)
                if (Inserts[i] != null) Inserts[i].gameObject.SetActive(rack.Style==DroneReleaseStyle.Tube?i>=fired:shown>0);
        }
    }
}
