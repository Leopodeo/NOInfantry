using UnityEngine;

namespace NOInfantry.Squads
{
    // Squad.Update poses the occupants on the simulated deck. On a remote
    // aircraft the native SendTransformBatcher moves that deck again during
    // LateUpdate (order 0), but skips the kinematic infantry vehicle. Keep
    // the same local seats for CameraStateManager (+2) and the rigs (+500).
    [DefaultExecutionOrder(1)]
    internal sealed class CabinFrame : MonoBehaviour
    {
        private Squad team;
        private Aircraft aircraft;
        private Vector3 bayLocal;
        private int frame = -1;

        internal void Capture(Squad squad, Aircraft carrier, Vector3 bayWorld)
        {
            team = squad;
            aircraft = carrier;
            bayLocal = carrier.transform.InverseTransformPoint(bayWorld);
            frame = Time.frameCount;
            if (!enabled) enabled = true;
        }

        private void LateUpdate()
        {
            // A dismount, death or ownership change can arrive between Update
            // and presentation. Never replay a previous frame on the ground.
            if (frame != Time.frameCount || !team || !team.isActiveAndEnabled ||
                team.Mode != SquadMode.Carried || !team.Vehicle || team.Vehicle.disabled ||
                !aircraft || aircraft.disabled || aircraft.LocalSim ||
                aircraft.persistentID.Id != team.CarrierId)
            {
                enabled = false;
                return;
            }

            // Only the squad root moves. The native body, collision setup,
            // manifest, crew authority and member-local aisle poses stay intact.
            var deck = aircraft.transform;
            transform.SetPositionAndRotation(deck.TransformPoint(bayLocal), deck.rotation);
        }

        private void OnDisable()
        {
            frame = -1;
            team = null;
            aircraft = null;
        }
    }
}
