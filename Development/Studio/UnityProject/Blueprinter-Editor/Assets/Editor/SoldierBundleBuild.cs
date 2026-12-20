using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;

public static class SoldierBundleBuild
{
    const string Mod = "Assets/Blueprinter/Mods/NOInfantryVisuals";
    const string Version = "0.8.35";
    static readonly string[] Roles = {"Rifle","MachineGun","AntiTank","Manpads","Sniper"};
    static readonly string[] Launchers = {"RPG","LightRPG","MANPADS","AT145"};
    static readonly string[] Clips = {"Idle","Walk","Run","Dismount","Aim","Fire","Crouch","Death","Freefall",
        "Parachute","Land","Sit","StandUp","Board","FastRope","TurnLeft","TurnRight","CombatCrouch","LowReady","Shoulder","Reload","CrewAim","CrewLoad","GoProne","Prone","ProneDeath","ClimbIn","StepOut","SeatDown","BraceLand"};
    static readonly string[] OneShots = {"GoProne","Death","ProneDeath","Land","Fire","StandUp","SeatDown","BraceLand","TurnLeft","TurnRight","Reload"};

    static Material Atlas()
    {
        var path = Mod+"/Materials/InfantryAtlas.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material,path);
        }
        var palette = AssetDatabase.LoadAssetAtPath<Texture2D>(Mod+"/InfantryPalette.png");
        if (palette == null) throw new InvalidOperationException("Missing infantry palette.");
        material.SetTexture("_BaseMap",palette);
        material.SetColor("_BaseColor",Color.white);
        material.SetFloat("_Smoothness",.15f);
        material.enableInstancing = true;
        EditorUtility.SetDirty(material);
        return material;
    }

    static GameObject Instantiate(string asset,string name,bool staticMesh=false)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Mod+"/"+asset+".fbx");
        if (source == null) throw new InvalidOperationException("Missing authored FBX "+asset);
        var root = new GameObject(name);
        var model = UnityEngine.Object.Instantiate(source,root.transform,false);
        var imported=model.transform.localRotation;
        model.transform.localRotation = Quaternion.Euler(0,180,0)*(staticMesh ? imported : Quaternion.identity);
        if (staticMesh)
        {
            var mesh=model.GetComponentInChildren<MeshFilter>();
            if (mesh==null || mesh.sharedMesh==null) throw new InvalidOperationException(asset+" missing launcher mesh");
            var bounds=mesh.sharedMesh.bounds;
            int axis=bounds.size.x>bounds.size.y ? (bounds.size.x>bounds.size.z ? 0 : 2) :
                (bounds.size.y>bounds.size.z ? 1 : 2);
            var bore=Vector3.zero;
            bore[axis]=bounds.center[axis]>0 ? -1 : 1;
            var importedBore=mesh.transform.TransformDirection(bore);
            model.transform.rotation=Quaternion.FromToRotation(importedBore,Vector3.forward)*model.transform.rotation;
        }
        return root;
    }

    // CopySerialized can copy the new indices while retaining the previous
    // vertex streams in Unity 2022. Write directly to the asset that owns the
    // stream. Keep its file identity so existing prefab references survive.
    static Mesh BeginLayer(string name)
    {
        var path=Mod+"/"+name+".asset";
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(mesh==null)mesh=new Mesh{name=name};
        else mesh.Clear(false);
        return mesh;
    }
    static void SaveLayer(Mesh mesh,int expected)
    {
        if(mesh.vertexCount!=expected||mesh.triangles.Any(i=>i<0||i>=expected))
            throw new InvalidOperationException("Bad mesh data for "+mesh.name);
        if(!AssetDatabase.Contains(mesh))AssetDatabase.CreateAsset(mesh,Mod+"/"+mesh.name+".asset");
        else EditorUtility.SetDirty(mesh);
    }

    static void BuildVisualVariant(string role,SkinnedMeshRenderer renderer,bool weaponsOnly,bool trim=false)
    {
        var source=renderer.sharedMesh;
        int head=Array.FindIndex(renderer.bones,bone=>bone!=null&&bone.name=="Head");
        if(head<0) throw new InvalidOperationException(role+" has no Head bone");
        int weapon=Array.FindIndex(renderer.bones,bone=>bone!=null&&bone.name=="Weapon");
        int magazine=Array.FindIndex(renderer.bones,bone=>bone!=null&&bone.name=="Magazine");
        int kit=Array.FindIndex(renderer.bones,bone=>bone!=null&&bone.name=="Kit");
        if(weapon<0||magazine<0||kit<0) throw new InvalidOperationException(role+" has an incomplete weapon rig");
        var weights=source.boneWeights;
        // Generate compact weighted layers so hidden body/weapon vertices never get skinned.
        var bones=renderer.bones;
        var trimBones=Array.ConvertAll(bones,t=>t!=null&&t.name.StartsWith("RigTrim_",StringComparison.Ordinal));
        var indexRemap=Enumerable.Repeat(-1,weights.Length).ToArray();
        var used=new System.Collections.Generic.List<int>();
        var subsets=new int[source.subMeshCount][];
        int Remap(int v)
        {
            if(indexRemap[v]<0){indexRemap[v]=used.Count; used.Add(v);}
            return indexRemap[v];
        }
        var copy=BeginLayer(role+(trim?"_IbisTrim":weaponsOnly?"_IbisWeapons":"_IbisHeadless"));
        var removed=0;
        bool Keep(int vertex)
        {
            var weight=weights[vertex];
            if(trim)return trimBones[weight.boneIndex0];
            return weaponsOnly
                ? weight.boneIndex0==weapon||weight.boneIndex0==magazine
                : weight.boneIndex0!=head||weight.weight0<=.99f;
        }
        for(int sub=0;sub<source.subMeshCount;sub++)
        {
            var triangles=source.GetTriangles(sub);
            var kept=new System.Collections.Generic.List<int>(triangles.Length);
            for(int i=0;i<triangles.Length;i+=3)
            {
                bool a=Keep(triangles[i]),b=Keep(triangles[i+1]),c=Keep(triangles[i+2]);
                if(weaponsOnly?!(a&&b&&c):!(a||b||c)){removed++;continue;}
                kept.Add(Remap(triangles[i]));kept.Add(Remap(triangles[i+1]));kept.Add(Remap(triangles[i+2]));
            }
            subsets[sub]=kept.ToArray();
        }
        var vs=source.vertices; var ns=source.normals; var uv=source.uv; var ts=source.tangents;
        copy.vertices=used.Select(i=>vs[i]).ToArray();
        if(ns.Length==vs.Length)copy.normals=used.Select(i=>ns[i]).ToArray();
        if(ts.Length==vs.Length)copy.tangents=used.Select(i=>ts[i]).ToArray();
        copy.uv=used.Select(i=>uv[i]).ToArray();
        copy.bindposes=source.bindposes;
        copy.boneWeights=used.Select(i=>weights[i]).ToArray();
        copy.subMeshCount=subsets.Length;
        for(int sub=0;sub<subsets.Length;sub++)copy.SetTriangles(subsets[sub],sub,false);
        copy.RecalculateBounds();
        Debug.Log("IBIS LAYER "+copy.name+" vertices="+used.Count+" bone count="+copy.bindposes.Length);
        if(removed<50||copy.GetIndexCount(0)<300)
            throw new InvalidOperationException(role+" could not create "+copy.name);
        SaveLayer(copy,used.Count);
        Debug.Log("IBIS COMPATIBLE "+role+" removed triangles="+removed+" weaponsOnly="+weaponsOnly);
    }

    static void BuildIbisKit(string role,SkinnedMeshRenderer renderer)
    {
        var source=renderer.sharedMesh;
        int kit=Array.FindIndex(renderer.bones,bone=>bone!=null&&bone.name=="Kit");
        if(kit<0)throw new InvalidOperationException(role+" has no Kit bone");
        var weights=source.boneWeights;
        var points=source.vertices;
        var normals=source.normals;
        var uv=source.uv;
        var meshToKit=source.bindposes[kit];
        var normalToKit=meshToKit.inverse.transpose;
        var vertices=new System.Collections.Generic.List<Vector3>();
        var directions=new System.Collections.Generic.List<Vector3>();
        var texture=new System.Collections.Generic.List<Vector2>();
        var indices=new System.Collections.Generic.List<int>();
        var remap=new System.Collections.Generic.Dictionary<int,int>();
        var triangles=source.triangles;
        for(int i=0;i<triangles.Length;i+=3)
        {
            if(weights[triangles[i]].boneIndex0!=kit||weights[triangles[i+1]].boneIndex0!=kit||
                weights[triangles[i+2]].boneIndex0!=kit)continue;
            for(int j=0;j<3;j++)
            {
                int old=triangles[i+j];
                if(!remap.TryGetValue(old,out int index))
                {
                    remap.Add(old,index=vertices.Count);
                    vertices.Add(meshToKit.MultiplyPoint3x4(points[old]));
                    directions.Add(normalToKit.MultiplyVector(normals[old]).normalized);
                    texture.Add(uv[old]);
                }
                indices.Add(index);
            }
        }
        if(indices.Count<36)throw new InvalidOperationException(role+" kit has no geometry");
        var copy=BeginLayer(role+"_IbisKit");
        copy.SetVertices(vertices);
        copy.SetNormals(directions);
        copy.SetUVs(0,texture);
        copy.SetTriangles(indices,0);
        copy.RecalculateTangents();
        SaveLayer(copy,vertices.Count);
    }

    static void Soldier(string role,Material atlas)
    {
        var path = Mod+"/"+role+".fbx";
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        importer.animationType = ModelImporterAnimationType.Legacy;
        importer.importAnimation = true;
        importer.optimizeGameObjects = false;
        var takes = importer.defaultClipAnimations;
        foreach (var take in takes)
        {
            string name = Clips.OrderByDescending(c=>c.Length).FirstOrDefault(c=>take.name.EndsWith(c,StringComparison.OrdinalIgnoreCase));
            if (name == null) throw new InvalidOperationException("Unexpected take "+take.name);
            take.name = name;
            take.loopTime = !OneShots.Contains(name);
        }
        importer.clipAnimations = takes;
        importer.SaveAndReimport();
        var nameOfPrefab = "NOInfantrySoldier_"+role;
        var root = Instantiate(role,nameOfPrefab);
        var model = root.transform.GetChild(0).gameObject;
        var animation = model.GetComponent<Animation>() ?? model.AddComponent<Animation>();
        animation.playAutomatically = false;
        foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c=>!c.name.StartsWith("__preview__")))
        {
            clip.wrapMode = OneShots.Contains(clip.name) ? WrapMode.ClampForever : WrapMode.Loop;
            animation.AddClip(clip,clip.name);
        }
        foreach (var clip in Clips) if (animation[clip] == null) throw new InvalidOperationException(role+" missing "+clip);
        var names = root.GetComponentsInChildren<Transform>(true).Select(t=>t.name).ToArray();
        foreach (var anchor in new[]{"Grip_L","Grip_R","MuzzleVisual","Sling","ButtStock","BoreRear","ShoulderPocket","Palm_L","Palm_R"})
            if (!names.Contains(anchor)) throw new InvalidOperationException(role+" missing "+anchor);
        var meshes = root.GetComponentsInChildren<SkinnedMeshRenderer>();
        if (meshes.Length != 1) throw new InvalidOperationException(role+" should have one skinned mesh");
        foreach (var mesh in meshes)
        {
            BuildVisualVariant(role,mesh,false);
            BuildVisualVariant(role,mesh,true);
            BuildVisualVariant(role,mesh,true,true);
            BuildIbisKit(role,mesh);
            mesh.updateWhenOffscreen = false;
            mesh.sharedMaterials = new[]{atlas};
            Debug.Log("SOLDIER MESH "+role+" triangles="+mesh.sharedMesh.triangles.Length/3+" bones="+mesh.bones.Length);
        }
        animation.clip = animation["Idle"].clip;
        PrefabUtility.SaveAsPrefabAsset(root,Mod+"/"+nameOfPrefab+".prefab");
        UnityEngine.Object.DestroyImmediate(root);
    }

    static void Launcher(string role,Material atlas)
    {
        var name = "NOInfantryLauncher_"+role;
        var root = Instantiate("Launcher_"+role,name,true);
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            renderer.sharedMaterials = new[]{atlas};
        float trigger = role=="LightRPG" ? .44f : role=="RPG" ? .52f : role=="MANPADS" ? .61f : .59f;
        float radius = role=="AT145" ? .064f : role=="MANPADS" ? .053f : .037f;
        Anchor(root,"Grip_R",new Vector3(0,-.115f,-trigger));
        Anchor(root,"Grip_L",new Vector3(0,-radius-.027f,-trigger+.15f));
        Anchor(root,"ShoulderRest",new Vector3(0,-radius-.008f,-trigger-.075f));
        Anchor(root,"MuzzleVisual",Vector3.zero);
        PrefabUtility.SaveAsPrefabAsset(root,Mod+"/"+name+".prefab");
        UnityEngine.Object.DestroyImmediate(root);
    }

    static void Anchor(GameObject root,string name,Vector3 position)
    {
        var node = new GameObject(name).transform;
        node.SetParent(root.transform,false);
        node.localPosition = position;
    }

    public static void Build()
    {
        try
        {
            Directory.CreateDirectory(Mod+"/Materials");
            var atlas = Atlas();
            foreach (string role in Roles) Soldier(role,atlas);
            foreach (string role in Launchers) Launcher(role,atlas);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var output = Path.GetFullPath("../../Build/Visuals");
            Directory.CreateDirectory(output);
            Blueprinter.ModInfo.Save("NOInfantryVisuals","NOInfantryVisuals",Version);
            Blueprinter.ModBuilder.Build("NOInfantryVisuals","NOInfantryVisuals",Version,output);
            var bundle = Path.Combine(output,"NOInfantryVisuals_"+Version+".nobp");
            if (!File.Exists(bundle)) throw new InvalidOperationException("Missing exported bundle "+bundle);
            Debug.Log("BLUEPRINTER SOLDIER BUILD PASS: "+bundle);
            EditorApplication.Exit(0);
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorApplication.Exit(2);
        }
    }
}
