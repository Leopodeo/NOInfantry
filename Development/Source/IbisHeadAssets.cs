using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    internal static class IbisHeadAssets
    {
        private const int SoldierSubmesh = 2;
        private const string NativeMount = "Troopsx8_UtilityHelo1_F";
        private static bool attempted;
        private static Mesh headMesh, seatedBody;
        internal static int SeatedBodySurfaceVertices { get; private set; }

        internal static bool TryGetSeatedBody(out Mesh mesh,out Material material)
        {
            EnsureLoaded();
            mesh=seatedBody;
            material=headMaterial;
            return mesh!=null&&material!=null;
        }
        private static Material headMaterial;

        internal static bool TryAttach(GameObject visual, Mesh headless,float heightOffset=.032f,float scale=.9f)
        {
            if (headless == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return false;
            var body = visual.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var head = body?.bones.FirstOrDefault(bone => bone != null && bone.name == "Head");
            if (head == null || body.sharedMesh == null || body.sharedMesh.bindposes.Length != headless.bindposes.Length) return false;

            EnsureLoaded();
            if (headMesh == null || headMaterial == null) return false;

            var model = new GameObject("Ibis soldier head");
            model.layer = body.gameObject.layer;
            model.transform.SetParent(visual.transform, false);
            model.transform.position = head.position + visual.transform.up * heightOffset;
            model.transform.localScale = Vector3.one * scale;
            model.transform.SetParent(head, true);
            model.AddComponent<MeshFilter>().sharedMesh = headMesh;
            model.AddComponent<MeshRenderer>().sharedMaterial = headMaterial;
            body.sharedMesh = headless;
            return true;
        }

        private static void EnsureLoaded()
        {
            if (attempted || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            attempted = true;
            try
            {
                ReadNativeHead();
                if (headMesh == null) Plugin.Log.LogWarning("Ibis cargo mesh did not match the known head geometry.");
            }
            catch (Exception error) { Plugin.Log.LogWarning("Ibis geometry unavailable: " + error.Message); }
        }

        private sealed class Island
        {
            internal Bounds Bounds;
            internal readonly List<int> Triangles = new List<int>();
        }

        private static void ReadNativeHead()
        {
            var mount = Encyclopedia.i.weaponMounts.FirstOrDefault(m => m != null && m.name == NativeMount);
            var filter = mount?.prefab?.GetComponentsInChildren<MeshFilter>(true)
                .FirstOrDefault(candidate => candidate.name == "soldiersx8");
            var source = filter?.sharedMesh;
            var materials = filter?.GetComponent<MeshRenderer>()?.sharedMaterials;
            // Keep the authored model if a game update changes the geometry or layout.
            if (source == null || source.vertexCount != 53874 || source.subMeshCount != 3 ||
                source.indexFormat != IndexFormat.UInt16 || source.GetVertexBufferStride(0) != 52 ||
                source.GetVertexAttributeOffset(VertexAttribute.Position) != 0 ||
                source.GetVertexAttributeOffset(VertexAttribute.Normal) != 12 ||
                source.GetVertexAttributeOffset(VertexAttribute.Tangent) != 24 ||
                source.GetVertexAttributeOffset(VertexAttribute.Color) != 40 ||
                source.GetVertexAttributeOffset(VertexAttribute.TexCoord0) != 44 ||
                materials == null || materials.Length <= SoldierSubmesh || materials[SoldierSubmesh] == null)
                return;

            int stride = source.GetVertexBufferStride(0);
            byte[] data = new byte[source.vertexCount * stride], indices;
            using (var buffer = source.GetVertexBuffer(0)) buffer.GetData(data);
            using (var buffer = source.GetIndexBuffer())
            {
                indices = new byte[buffer.count * buffer.stride];
                buffer.GetData(indices);
            }

            var positions = new Vector3[source.vertexCount];
            var parents = new int[positions.Length];
            var welded = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < positions.Length; i++)
            {
                positions[i] = VectorAt(data, i * stride);
                var cell = Vector3Int.RoundToInt(positions[i] * 10000f);
                if (!welded.TryGetValue(cell, out parents[i])) welded[cell] = parents[i] = i;
            }

            int Root(int n)
            {
                while (parents[n] != n) { parents[n] = parents[parents[n]]; n = parents[n]; }
                return n;
            }

            var section = source.GetSubMesh(SoldierSubmesh);
            int Index(int n) => BitConverter.ToUInt16(indices, 2 * n) + section.baseVertex;
            for (int i = section.indexStart; i < section.indexStart + section.indexCount; i += 3)
            {
                int root = Root(Index(i));
                parents[Root(Index(i + 1))] = root;
                parents[Root(Index(i + 2))] = root;
            }

            var islands = new Dictionary<int, Island>();
            for (int i = section.indexStart; i < section.indexStart + section.indexCount; i += 3)
            {
                int first = Index(i);
                int root = Root(first);
                if (!islands.TryGetValue(root, out var island))
                    islands[root] = island = new Island { Bounds = new Bounds(positions[first], Vector3.zero) };
                for (int j = 0; j < 3; j++)
                {
                    int vertex = Index(i + j);
                    island.Bounds.Encapsulate(positions[vertex]);
                    island.Triangles.Add(vertex);
                }
            }

            // This end seat's head faces almost straight out from the rack.
            var expected = new Vector3(.8494f, 1.3586f, -.1721f);
            var head = islands.Values.SingleOrDefault(island => island.Triangles.Count == 904 * 3 &&
                (island.Bounds.center - expected).sqrMagnitude < .01f * .01f);
            if (head == null) return;

            var headRegion = head.Bounds;
            headRegion.Expand(.045f);
            var selected = islands.Values.Where(island => island == head ||
                island.Bounds.min.y > 1.26f && headRegion.Contains(island.Bounds.center) &&
                island.Bounds.size.magnitude < .18f);
            var pivot = new Vector3(head.Bounds.center.x, head.Bounds.min.y - .012f, head.Bounds.center.z + .017f);
            headMesh = BuildMesh(data, stride, positions, selected, pivot, Quaternion.Euler(0, 245f, 0), "Ibis native soldier head (runtime)");
            headMesh.UploadMeshData(true);
            headMaterial = materials[SoldierSubmesh];

            // The body and its clothing form one island. Keep the matching vest
            // and belt pieces but exclude the detached weapon, seat, and other crew.
            var expectedBody = new Vector3(.2922f, .6850f, -.2524f);
            var bodies = islands.Values.Where(island => island.Triangles.Count >= 4974 * 3).ToArray();
            var body = bodies.SingleOrDefault(island => (island.Bounds.center - expectedBody).sqrMagnitude < .01f * .01f);
            if (body != null)
            {
                var pieces = new[]{body}.Concat(islands.Values.Where(island => island!=body&&IsEquipmentFor(island, body, bodies)));
                SeatedBodySurfaceVertices=body.Triangles.Distinct().Count();
                seatedBody = BuildMesh(data, stride, positions, pieces,
                    new Vector3(body.Bounds.center.x, 0, body.Bounds.center.z), Quaternion.Euler(0, 180f, 0), "Ibis native seated body");
            }
        }

        private static bool IsEquipmentFor(Island island, Island body, Island[] bodies)
        {
            var bounds = island.Bounds;
            if (island.Triangles.Count > 180 * 3 || bounds.min.y < .67f || bounds.max.y > 1.275f ||
                bounds.size.magnitude > .30f || Math.Abs(bounds.center.x - body.Bounds.center.x) > .27f)
                return false;

            var point = new Vector2(bounds.center.x, bounds.center.z);
            var own = new Vector2(body.Bounds.center.x, body.Bounds.center.z);
            var distance = (point - own).sqrMagnitude;
            return bodies.All(other => other == body ||
                distance < (point - new Vector2(other.Bounds.center.x, other.Bounds.center.z)).sqrMagnitude);
        }

        private static Vector3 VectorAt(byte[] data, int at) =>
            new Vector3(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8));

        private static Mesh BuildMesh(byte[] data, int stride, Vector3[] source, IEnumerable<Island> selected,
            Vector3 pivot,Quaternion facing,string name)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var colors = new List<Color32>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            var remapped = new Dictionary<int, int>();
            foreach (int vertex in selected.SelectMany(island => island.Triangles))
            {
                if (!remapped.TryGetValue(vertex, out int index))
                {
                    remapped[vertex] = index = vertices.Count;
                    int at = vertex * stride;
                    vertices.Add(facing * (source[vertex] - pivot));
                    normals.Add(facing * VectorAt(data, at + 12));
                    var tangent = facing * VectorAt(data, at + 24);
                    tangents.Add(new Vector4(tangent.x, tangent.y, tangent.z, BitConverter.ToSingle(data, at + 36)));
                    colors.Add(new Color32(data[at + 40], data[at + 41], data[at + 42], data[at + 43]));
                    uv.Add(new Vector2(BitConverter.ToSingle(data, at + 44), BitConverter.ToSingle(data, at + 48)));
                }
                triangles.Add(index);
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);

            return mesh;
        }
    }
}