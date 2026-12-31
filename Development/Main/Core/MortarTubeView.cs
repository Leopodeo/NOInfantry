using System.Linq;using UnityEngine;
namespace NOInfantry.Squads{
internal sealed class MortarTubeView:MonoBehaviour{
Member member;Transform load;void LateUpdate(){if(member==null){var s=GetComponentInParent<Squad>();if(s!=null&&s.Members!=null)member=s.Members.FirstOrDefault(m=>m.Role==Role.Mortar&&transform.IsChildOf(m.Part.transform));}if(member==null)return;var gun=member.Weapon as Gun;if(gun==null)return;if(Crockett.Is(member.Owner)){if(!load)load=transform.Find("DC loaded round");if(load&&load.gameObject.activeSelf!=(gun.GetAmmoTotal()>0))load.gameObject.SetActive(gun.GetAmmoTotal()>0);}var muzzles=F.Get<Transform[]>(gun,"muzzles");if((member.Turret.GetTarget()!=null||MortarOrders.HasMission(member.Owner))&&muzzles!=null&&muzzles.Length>0)transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(muzzles[0].forward),100*Time.deltaTime);}
}}
