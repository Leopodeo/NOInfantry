using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class FieldPassengerLayout
    {
        internal float Bulkhead { get; }
        private readonly Vector3[] seats;
        internal int Count => seats.Length;
        internal Vector3 Seat(int index) => seats[index];
        private readonly int sideSeats;
        internal float Yaw(int index) => index>=sideSeats?180:index%2==0?90:270;

        internal FieldPassengerLayout(Aircraft aircraft,float bulkhead)
        {
            Bulkhead=bulkhead;
            var cabin=Cabin.For(aircraft);
            var positions=new List<Vector3>();
            // Face the aisle from the benches. Stagger the two sides to
            // leave standing room when a row gets up in the narrow bay.
            for(float z=bulkhead+.28f;z+.24f<=cabin.Front-.08f;z+=.58f)
            {
                float x=Mathf.Min(1.53f,cabin.HalfWidth-.36f);
                positions.Add(new Vector3(-x,cabin.Floor,z));
                positions.Add(new Vector3(x,cabin.Floor,z+.24f));
            }
            sideSeats=positions.Count;
            // Short inward rows face aft. Keep an open strip between the
            // two center seats and leave room in front of their knees.
            if(cabin.HalfWidth>2)
                for(float z=cabin.Front-.31f;z>=bulkhead+.71f;z-=.82f)
                {
                    positions.Add(new Vector3(-.49f,cabin.Floor,z));
                    positions.Add(new Vector3(.49f,cabin.Floor,z));
                }
            seats=positions.ToArray();
        }
    }
}
