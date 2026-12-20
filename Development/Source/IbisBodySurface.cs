using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class IbisBodySurface
    {
        // The extracted mesh duplicates vertices at material and UV seams.
        // Weld them for fitting, then preserve the original render topology.
        internal static void FitFabric(Vector3[] source, Vector3[] fitted, Quaternion[] rotations, int[] triangles,
            Vector3[] normals, Vector4[] tangents)
        {
            var vertexNodes = new int[source.Length];
            var nodeByPosition = new Dictionary<Vector3Int, int>();
            var points = new List<Vector3>();
            var anchors = new List<Vector3>();
            var frames = new List<Quaternion>();
            for (int vertex = 0; vertex < source.Length; vertex++)
            {
                var cell = Vector3Int.RoundToInt(source[vertex] * 10000f);
                if (!nodeByPosition.TryGetValue(cell, out int node))
                {
                    nodeByPosition.Add(cell, node = points.Count);
                    points.Add(source[vertex]);
                    anchors.Add(fitted[vertex]);
                    frames.Add(rotations[vertex]);
                }
                vertexNodes[vertex] = node;
            }

            var edges = new HashSet<int>[points.Count];
            for (int i = 0; i < edges.Length; i++) edges[i] = new HashSet<int>();
            void Connect(int a, int b)
            {
                if (a == b) return;
                edges[a].Add(b);
                edges[b].Add(a);
            }
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = vertexNodes[triangles[i]], b = vertexNodes[triangles[i + 1]], c = vertexNodes[triangles[i + 2]];
                Connect(a, b);
                Connect(b, c);
                Connect(c, a);
            }

            // Solve for edges with the original garment's local proportions.
            // The fitted joint positions anchor the solve while the differential
            // terms keep adjacent panels from folding or pulling across a joint.
            var rhs = new Vector3[points.Count];
            var inverseDiagonal = new float[points.Count];
            var neighbors = new int[points.Count][];
            var current = anchors.ToArray();
            var next = new Vector3[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                neighbors[i] = new int[edges[i].Count];
                edges[i].CopyTo(neighbors[i]);
                const float anchorWeight = .28f;
                rhs[i] = anchors[i] * anchorWeight;
                foreach (int j in neighbors[i])
                {
                    var edge = points[i] - points[j];
                    var rotation = Quaternion.Slerp(frames[i], frames[j], .5f);
                    rhs[i] += rotation * edge;
                }
                inverseDiagonal[i] = 1f / (anchorWeight + neighbors[i].Length);
            }
            for (int step = 0; step < 70; step++)
            {
                for (int i = 0; i < current.Length; i++)
                {
                    var sum = rhs[i];
                    foreach (int j in neighbors[i]) sum += current[j];
                    next[i] = sum * inverseDiagonal[i];
                }
                var scratch = current;
                current = next;
                next = scratch;
            }

            // Transport the original shading with the surface after fitting,
            // retaining its authored hard edges and tangent-space material.
            var before = new Vector3[points.Count];
            var after = new Vector3[points.Count];
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = vertexNodes[triangles[i]], b = vertexNodes[triangles[i + 1]], c = vertexNodes[triangles[i + 2]];
                var originalFace = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
                var fittedFace = Vector3.Cross(current[b] - current[a], current[c] - current[a]);
                before[a] += originalFace; before[b] += originalFace; before[c] += originalFace;
                after[a] += fittedFace; after[b] += fittedFace; after[c] += fittedFace;
            }
            for (int node = 0; node < points.Count; node++)
            {
                var frame = frames[node];
                if (before[node].sqrMagnitude <= 1e-12f || after[node].sqrMagnitude <= 1e-12f) continue;
                var correction = Quaternion.FromToRotation(frame * before[node], after[node]);
                frames[node] = Quaternion.RotateTowards(Quaternion.identity, correction, 45f) * frame;
            }
            for (int vertex = 0; vertex < fitted.Length; vertex++)
            {
                int node = vertexNodes[vertex];
                fitted[vertex] = current[node];
                var frame = frames[node];
                normals[vertex] = frame * normals[vertex];
                var tangent = tangents[vertex];
                var along = frame * new Vector3(tangent.x, tangent.y, tangent.z);
                tangents[vertex] = new Vector4(along.x, along.y, along.z, tangent.w);
            }
        }
    }
}
