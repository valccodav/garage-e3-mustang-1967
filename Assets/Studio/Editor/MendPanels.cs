using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Studio
{
    /// <summary>
    /// The tail panel of the Mustang came with a slit over the left lamps: a triangle of it had been folded into a line. As the car is imported
    /// the slit is closed with the points around it; the model's file itself is not touched.
    /// </summary>
    sealed class MendPanels : AssetPostprocessor
    {
        const string Panel = "Exterior_Rear_Panel_05";
        const float Near = .0015f;

        // round the slit, in the space of the model, metres
        static readonly Vector3[] Slit =
        {
            new Vector3(-.5272f, .6645f, -2.2308f), new Vector3(-.4538f, .6745f, -2.2373f), new Vector3(-.6297f, .6654f, -2.2312f), new Vector3(-.6148f, .6587f, -2.2268f),
            new Vector3(-.5879f, .6587f, -2.2269f), new Vector3(-.5824f, .6594f, -2.2274f), new Vector3(-.5739f, .6596f, -2.2275f), new Vector3(-.5635f, .6596f, -2.2276f)
        };

        public override uint GetVersion() => 1;
        public override int GetPostprocessOrder() => -10;       // before RoundWheels, which closes the meshes

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith("Assets/Car/")) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>().Where(f => f.name == Panel)) Close(filter, root.transform);
        }

        static void Close(MeshFilter filter, Transform root)
        {
            var mesh = filter.sharedMesh; var points = mesh.vertices.Select(p => root.InverseTransformPoint(filter.transform.TransformPoint(p))).ToArray(); var normals = mesh.normals.Select(n => filter.transform.TransformDirection(n)).ToArray();
            // of the points that share a place, the one that looks back like the panel itself
            var ring = Slit.Select(s => Enumerable.Range(0, points.Length).Where(i => (points[i] - s).sqrMagnitude < Near * Near).OrderBy(i => normals[i].z).DefaultIfEmpty(-1).First()).ToArray();
            if (ring.Contains(-1)) return;      // another model
            var triangles = new List<int>(mesh.GetTriangles(0));
            for (var i = 0; i < ring.Length; i++)
            {
                int a = ring[2], b = ring[i], c = ring[(i + 1) % ring.Length]; if (a == b || a == c) continue;      // a fan from the slit's outer end
                var back = Vector3.Cross(points[b] - points[a], points[c] - points[a]).z < 0; triangles.AddRange(back ? new[] { a, b, c } : new[] { a, c, b });
            }
            mesh.SetTriangles(triangles, 0);
        }
    }
}
