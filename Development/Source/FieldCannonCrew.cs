using UnityEngine;

namespace NOInfantry.Squads
{
    // Crew stations for the standalone 23 mm. Contacts follow the native
    // traversing assembly and stay level when the barrels elevate.
    internal sealed class FieldCannonCrew : MonoBehaviour
    {
        public Transform Elevation;
        public Gun Gun;
        private static readonly Vector3 FeedHandle = new Vector3(.28f, .035f, -.16f);

        internal static FieldCannonCrew Create(Transform root, Gun gun, Transform elevation)
        {
            if (elevation == null) return null;
            var crew = root.gameObject.AddComponent<FieldCannonCrew>();
            crew.Elevation = elevation;
            crew.Gun = gun;
            ModelAssets.MeshObject("23 mm crew controls", elevation, Vector3.zero,
                ModelAssets.Get("23 mm crew controls", mesh =>
                {
                    // Leave the feed mechanism on the breech. The sight and hand
                    // controls mount to the level carriage and turn with the operator.
                    for(int i=0;i<7;i++)
                    {
                        var conduit=new Vector3(-.23f,-.11f,-.16f-i*.031f);
                        mesh.Cylinder(conduit,conduit+Vector3.left*.054f,.022f,2,9);
                    }
                    mesh.Box(FeedHandle - Vector3.up * .07f, new Vector3(.20f, .12f, .24f), 1);
                    mesh.Cylinder(FeedHandle - Vector3.forward * .065f, FeedHandle + Vector3.forward * .065f,
                        .017f, 2, 10);
                    var rail = FeedHandle + new Vector3(.105f, -.07f, -.12f);
                    mesh.Beam(FeedHandle - Vector3.up * .07f, rail, .027f, 2);
                    mesh.Cylinder(rail - Vector3.forward * .16f, rail + Vector3.forward * .12f, .017f, 2, 10);
                }));
            return crew;
        }

        private Vector3 Forward => Vector3.Cross(Elevation.right, transform.up).normalized;
        private Vector3 TraverseRight => Vector3.Cross(transform.up, Forward).normalized;

        private Vector3 Station(Vector3 offset)
        {
            var pivot = transform.position;
            pivot += Vector3.ProjectOnPlane(Elevation.position - pivot, transform.up);
            return pivot + TraverseRight * offset.x + transform.up * offset.y + Forward * offset.z;
        }

        internal Vector3 Slot(int index) => Station(index == 0
            ? new Vector3(-.24f, 0, -.99f) : new Vector3(.88f, 0, -.38f));

        // A shared station in the level traverse frame for both 23 mm models.
        internal static Vector3 SightSeat=>new Vector3(-.225f,.116f,-1.279f);
        internal Vector3 Seat(int index)=>index==0?Station(SightSeat):
            Slot(index)+TraverseRight*.279f-Forward*.346f+transform.up*.116f;
        internal Vector3 Facing(int index) => index == 0 ? Forward : (-TraverseRight + Forward * .25f).normalized;

        internal float LoadingReach
        {
            get
            {
                if (Gun.GetAmmoLoaded() > 0) return 0f;
                float remaining = Gun.GetReloadProgress();
                if (remaining <= 0f) return 0f;
                float progress = 1f - remaining;
                return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.08f, .36f, progress)) *
                    (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.68f, .96f, progress)));
            }
        }

        internal Vector3 Control(int index, int hand, float loading)
        {
            return Seat(index)+Quaternion.LookRotation(Facing(index),transform.up)*
                CrewStationView.Contact(hand,1.034f,.405f,index,loading);
        }
    }
}
