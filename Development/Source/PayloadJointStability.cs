using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Improve constraint convergence for large troop loads. Native joint break
    // force/torque, collision damage and passenger weight are never increased/removed.
    internal sealed class PayloadJointStability:MonoBehaviour
    {
        private sealed class Saved{internal Rigidbody Body;internal int Position,Velocity;}
        private readonly List<Saved> bodies=new List<Saved>();private Aircraft aircraft;private bool active;
        internal static void Set(Aircraft a,bool occupied)
        {
            if(!PayloadStructure.Tarantula(a))return;var s=a.GetComponent<PayloadJointStability>();
            if(s==null&&!occupied)return;if(s==null)s=a.gameObject.AddComponent<PayloadJointStability>();s.aircraft=a;
            if(!occupied||!a.LocalSim){s.Restore();return;}
            s.active=true;
            foreach(var body in a.GetAllParts().Where(p=>p!=null&&!p.IsDetached()&&p.rb!=null).Select(p=>p.rb).Concat(new[]{a.rb}).Distinct())
                if(body!=null&&!s.bodies.Any(b=>b.Body==body))s.bodies.Add(new Saved{Body=body,Position=body.solverIterations,Velocity=body.solverVelocityIterations});
            s.Apply();
        }
        private void FixedUpdate(){if(active){if(aircraft==null||aircraft.disabled||!aircraft.LocalSim){Restore();return;}Apply();}}
        private void Apply(){foreach(var p in bodies)if(p.Body!=null){p.Body.solverIterations=Mathf.Max(p.Position,24);p.Body.solverVelocityIterations=Mathf.Max(p.Velocity,8);}}
        private void Restore(){active=false;foreach(var p in bodies)if(p.Body!=null){p.Body.solverIterations=p.Position;p.Body.solverVelocityIterations=p.Velocity;}bodies.Clear();}
        private void OnDestroy(){Restore();}
    }
}
