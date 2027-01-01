using System.Runtime.CompilerServices;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One finite stock ledger for ammunition and personnel. Only the server
    // can debit it. Replicas reconstruct the paid return from the health delta.
    internal static class SupplyCare
    {
        internal const float FullHeal=10f, Replacement=1000f;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Eligible(Member m)=>m!=null&&m.Part&&m.Model!=null&&!FieldOperators.Detached(m);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Treated(Member m)
        {
            SquadNet.Dirty=true;
            IdleMaintenance.Wake(m.Owner);
        }

        static void SetStation(Turret turret,Weapon weapon,bool live,bool ready)
        {
            if(turret)
            {
                turret.SetStowed(!ready);
                F.Set(turret,"disabled",!live);
                turret.enabled=live;
            }
            if(weapon)
            {
                if(!live&&weapon is Gun gun)F.Set(gun,"queuedBullets",0f);
                weapon.enabled=ready;
                if(!live)weapon.Rearmable=false;
            }
        }
        internal static void Suspend(Member m)
        {
            SetStation(m.Turret,m.Weapon,false,false);
            SetStation(m.SecondaryTurret,m.Secondary,false,false);
        }

        internal static void Return(Member m,float hp)
        {
            var s=m.Owner;
            var model=m.Model;
            if(!model.Dead||hp<=0)return;
            model.Dead=false;
            if(model.Fallen){model.Fallen.SetActive(false);Object.Destroy(model.Fallen);}
            model.Fallen=null;
            if(m.Part.TryGetComponent<SoldierAppearance>(out var appearance))appearance.ReturnedToDuty();
            m.Part.hitPoints=hp;
            bool walking=s.Mode==SquadMode.Ground;
            bool ready=walking&&(!Emplacements.CrewServed(s,m)||s.DugIn);
            Dismount.Visibility(m,walking);
            SetStation(m.Turret,m.Weapon,true,ready);
            SetStation(m.SecondaryTurret,m.Secondary,true,walking);
            m.CombatProne=false;
            IndividualCoverPose.Release(m);
            if(walking)MemberNavigation.Reseed(s,m.RuntimeIndex,m.Part.transform.position);
            InfantryTurretIndex.Register(m);
        }

        static bool Place(Squad s,Member anchor,Member m)
        {
            // Search near the actual patient receiving supplies, even if the
            // squad has moved far away from the original casualty location.
            var origin=anchor.Part.transform.position;
            for(int i=0;i<12;i++)
            {
                var point=origin+Quaternion.Euler(0,30*((i+m.RuntimeIndex)%12),0)*Vector3.forward*(i<6?1.35f:2.45f);
                if(!WalkSurface.GroundNear(point,s.Vehicle,null,0,1.3f,1.3f,out var foot)||!WalkSurface.Free(foot,s.Vehicle,null))continue;
                bool clear=true;
                foreach(var other in s.Members)
                    if(other!=m&&other.Part&&!other.Model.Dead&&(other.Part.transform.position-foot).sqrMagnitude<.64f){clear=false;break;}
                if(!clear)continue;
                m.Part.transform.position=foot;
                m.Part.transform.rotation=anchor.Part.transform.rotation;
                return true;
            }
            return false;
        }
        internal static bool Service(Squad s,Rearmer r)
        {
            if(!s||!s.Server||s.Vehicle.disabled||s.Passage!=null||s.ShelterSlots!=null||
               Motorbikes.Riding(s)||!SquadSupply.Reachable(s,r))return false;
            float initial=r.Capacity,stock=initial;
            if(!(stock>0)||float.IsInfinity(stock))return false;
            var centre=r.GetPosition().ToLocalPosition();
            Member anchor=null;
            foreach(var m in s.Members)
            {
                if(!Eligible(m)||m.Part.hitPoints<=0||m.Model.Dead)continue;
                if(anchor==null&&(m.Part.transform.position-centre).sqrMagnitude<=r.Range*r.Range)anchor=m;
            }
            if(anchor==null)return false;
            foreach(var m in s.Members)
            {
                if(!Eligible(m)||m.Model.Dead||m.Part.hitPoints<=0||m.Part.hitPoints>=100)continue;
                float cost=(100f-m.Part.hitPoints)*(FullHeal/100f);
                if(!(stock>=cost))continue;
                stock-=cost;
                m.Part.hitPoints=100;
                Treated(m);
            }
            if(stock>=Replacement)
            {
                foreach(var m in s.Members)
                {
                    if(!m.Model.Dead||!Eligible(m)||!m.Turret||!m.Weapon||!Place(s,anchor,m))continue;
                    stock-=Replacement;
                    Return(m,100);
                    Treated(m);
                    s.RefreshCasualties(false);
                    CombatIdleBudget.WakeNow(s);
                    break;
                }
            }
            if(stock>=initial)return false;
            r.SetCapacity(stock);
            r.attachedUnit.RpcUpdateRearmerCapacity(stock);
            return true;
        }
    }
}
