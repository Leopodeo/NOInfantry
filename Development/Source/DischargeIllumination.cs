using UnityEngine;

namespace NOInfantry.Squads
{
    // Scene-local, render-only additional lights for the existing flash effects.
    // Nothing here creates particles, colliders, audio or gameplay objects.
    internal sealed class DischargeIllumination : MonoBehaviour
    {
        internal const int MaximumLights=200;
        private const int CreatePerFrame=8;
        private static DischargeIllumination pool;
        private readonly Light[] lights=new Light[MaximumLights];
        private readonly GlobalPosition[] positions=new GlobalPosition[MaximumLights];
        private readonly float[] start=new float[MaximumLights], end=new float[MaximumLights], peak=new float[MaximumLights];
        private readonly int[] active=new int[MaximumLights], free=new int[MaximumLights], born=new int[MaximumLights];
        private int created,activeCount,freeCount,creationFrame=-1,createdThisFrame;
        internal int ActiveCount=>activeCount;
        internal int CreatedCount=>created;

        internal static void Pulse(Vector3 position,bool large,bool heavy)
        {
            if(pool==null)
                pool=new GameObject("NOInfantry pooled flash illumination").AddComponent<DischargeIllumination>();
            // Keep the brief emission visible whenever the existing nearby effect
            // is shown. Daylight naturally overwhelms its small light radius.
            pool.Show(position,large,heavy);
        }

        private bool Grow()
        {
            if(creationFrame!=Time.frameCount){creationFrame=Time.frameCount;createdThisFrame=0;}
            if(created>=MaximumLights||createdThisFrame>=CreatePerFrame)return false;
            var obj=new GameObject("Flash point light");
            obj.transform.SetParent(transform,false);
            var light=obj.AddComponent<Light>();
            light.enabled=false;
            light.type=LightType.Point;
            light.shadows=LightShadows.None;
            light.renderMode=LightRenderMode.Auto;
            light.color=new Color(1f,.66f,.31f);
            lights[created]=light;
            free[freeCount++]=created++;
            createdThisFrame++;
            return true;
        }

        private void Show(Vector3 position,bool large,bool heavy)
        {
            // Under overload leave the original flash untouched; simply skip an
            // additional light. The fixed pool never steals a still-visible pulse.
            if(freeCount==0&&!Grow())return;
            int i=free[--freeCount];
            active[activeCount++]=i;
            positions[i]=position.ToGlobalPosition();
            start[i]=Time.unscaledTime;
            end[i]=start[i]+(large?.075f:heavy?.06f:.045f);
            born[i]=Time.frameCount;
            peak[i]=large?3.2f:heavy?2.2f:1.55f;
            var light=lights[i];
            light.transform.position=position;
            light.range=large?8f:heavy?5.5f:3.75f;
            light.intensity=peak[i];
            light.enabled=true;
        }

        private void LateUpdate()
        {
            float now=Time.unscaledTime;
            for(int j=activeCount-1;j>=0;j--)
            {
                int i=active[j];
                var light=lights[i];
                // Ensure a pulse is rendered for at least its creation frame.
                if(now>=end[i]&&Time.frameCount!=born[i])
                {
                    light.enabled=false;
                    active[j]=active[--activeCount];
                    free[freeCount++]=i;
                    continue;
                }
                // Convert only a cosmetic world position; survive floating-origin shifts.
                light.transform.position=positions[i].ToLocalPosition();
                float age=Mathf.Clamp01((now-start[i])/(end[i]-start[i]));
                light.intensity=peak[i]*(1f-.9f*age);
            }
            // Spread warm-up over frames instead of instantiating 200 lights at once.
            while(Grow()){}
        }

        private void OnDestroy()
        {
            if(pool==this)pool=null;
        }
    }
}
