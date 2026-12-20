using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class DronePallet
    {
        internal const int Capacity=12;
        internal const float DropInterval=.28f, TipSeconds=1.12f, TipDegrees=84f;
        private static readonly int[] ReleaseOrder={1,3,0,2,6,4,7,5,9,11,8,10};
        private readonly Transform[] inserts;
        internal Transform Frame { get; }

        internal DronePallet(Transform parent)
        {
            Frame=DroneModel.Part("Drone pallet frame",parent,Vector3.zero,"large pallet frame",DroneModel.Pallet);
            inserts=new Transform[Capacity];
            for(int i=0;i<inserts.Length;i++)
            {
                inserts[i]=DroneModel.Part("Packed drone "+(i+1),Frame,Cell(i)+Vector3.back*.16f,"packed pallet drone",DroneModel.PackedPalletDrone);
                inserts[i].localRotation=Quaternion.Euler(0,180,0);
            }
        }

        internal void Drop(int index)=>inserts[ReleaseOrder[index]].gameObject.SetActive(false);

        internal static Vector3 Cell(int index) => new Vector3((index%4-1.5f)*.475f,.49f+(index/4)*.405f,0);

        internal static Vector3 Outlet(int index) => Cell(ReleaseOrder[index])+Vector3.back*1.25f;
    }
}
