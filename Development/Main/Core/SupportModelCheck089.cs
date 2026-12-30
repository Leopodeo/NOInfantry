using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class SupportModelCheck089
    {
        internal static async UniTask Run(FactionHQ faction,float height,Renderer floor)
        {
            EquipmentChecks088.StyleFloor(floor);
            var mortarType=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="GROUND_MORTAR");
            var engineerType=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="ENGINEER");
            var mortar=IndirectChecks068.Spawn(mortarType,new Vector3(0,height+.10f,0),faction);
            var engineers=IndirectChecks068.Spawn(engineerType,new Vector3(7,height+.10f,0),faction);
            mortar.SetDugIn(true);
            await UniTask.Delay(350);

            var mount=mortar.Members.First(member=>member.Role==Role.Mortar).Model.Tripod.transform;
            var tube=mount.Find("Mortar elevating tube");
            RequireModel(mount,"Infantry mortar emplacement");
            RequireModel(tube.Find("Mortar barrel and sight"),"Articulated mortar tube");
            RequireModel(mount.Find("Articulated mortar support 0"),"mortar support rod");
            RequireModel(mount.Find("Articulated mortar support 1"),"mortar support rod");
            EquipmentChecks088.Capture("models089-mortar.png",mount.position+new Vector3(0,.58f,.15f),
                new Vector3(1.65f,1.14f,1.86f),40);

            var pack=engineers.Members[0].Part.transform.Find("Support supply pack");
            RequireModel(pack,"support backpack");
            var kit=new GameObject("Support kit review").transform;
            kit.position=new Vector3(13,height+.03f,0);
            Display(InfantryProjectiles.Mortar,"Custom 81 mm mortar bomb","custom mortar bomb",kit,new Vector3(-.35f,.058f,.27f),105);
            Display(InfantryProjectiles.HeavyMortar,"Custom 120 mm mortar bomb","custom mortar bomb",kit,new Vector3(.26f,.069f,.19f),75);
            Display(InfantryProjectiles.Charge,"Charge case","infantry charge case",kit,new Vector3(.35f,.081f,-.23f),175);
            var bag=ModelAssets.MeshObject("Support pack for review",kit,new Vector3(-.36f,.114f,-.24f),pack.GetComponent<MeshFilter>().sharedMesh);
            bag.transform.localRotation=Quaternion.Euler(90,15,0);
            EquipmentChecks088.Capture("models089-kit.png",kit.position+Vector3.left*.03f,new Vector3(.10f,1.21f,-1.13f),40);

            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"models089.txt"),
                "PASS: deployed mortar, moving mount's support visuals, and equipped engineer pack loaded in Nuclear Option. Both native mortar projectile prefabs and the demolition charge supplied the exact meshes shown in the support kit capture."+Environment.NewLine);
        }

        private static Mesh RequireModel(Transform part,string key)
        {
            var mesh=part?.GetComponent<MeshFilter>()?.sharedMesh;
            if(mesh==null||mesh.name!="NOInfantry_"+key||!part.gameObject.activeSelf
                ||part.GetComponent<MeshRenderer>()?.enabled!=true)
                throw new InvalidOperationException("Support equipment mesh unavailable: "+key);
            return mesh;
        }

        private static void Display(MissileDefinition definition,string name,string key,Transform kit,Vector3 position,float heading)
        {
            var part=definition.unitPrefab.transform.Find(name);
            var display=ModelAssets.MeshObject(name,kit,position,RequireModel(part,key));
            display.transform.localRotation=Quaternion.Euler(0,heading,0);
            display.transform.localScale=part.lossyScale;
        }
    }
}
