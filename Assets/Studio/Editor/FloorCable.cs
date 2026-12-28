using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Studio
{
    /// <summary>
    /// Lays the lead that runs from the socket to the coil by the rack. In the model it is as taut as a string, and some 60 cm of it dip into the floor; a cord hangs
    /// from its plug by its own weight and lies loosely on the floor. Its cross-sections move onto such a way one after another, so the lead keeps its thickness and its
    /// triangles. The model's file itself is not touched.
    /// </summary>
    sealed class FloorCable : AssetPostprocessor
    {
        // metres, in the model: the middle of the lead from the plug to the coil, as a cord comes to rest; the points are closer where it bends, and the cross-sections with them
        static readonly Vector3[] Way =
        {
            new(-.564f, 1.198f, -4.729f), new(-.576f, 1.12f, -4.672f), new(-.581f, .958f, -4.648f), new(-.576f, .583f, -4.672f), new(-.574f, .291f, -4.679f), new(-.585f, .145f, -4.635f),
            new(-.605f, .058f, -4.559f), new(-.636f, .013f, -4.447f), new(-.708f, .0075f, -4.232f), new(-.826f, .0065f, -4.058f), new(-1.01f, .0065f, -3.912f), new(-1.237f, .0065f, -3.818f),
            new(-1.446f, .0065f, -3.8f), new(-1.707f, .0065f, -3.856f), new(-1.988f, .0065f, -3.993f), new(-2.304f, .0065f, -4.139f), new(-2.519f, .0065f, -4.179f), new(-2.741f, .0065f, -4.152f),
            new(-2.923f, .0065f, -4.061f), new(-3.136f, .0065f, -3.871f), new(-3.337f, .0065f, -3.633f), new(-3.586f, .0065f, -3.438f), new(-3.881f, .0065f, -3.281f), new(-4.22f, .0065f, -3.152f),
            new(-4.489f, .0065f, -3.111f), new(-4.712f, .0065f, -3.129f), new(-4.808f, .0065f, -3.176f), new(-4.862f, .0065f, -3.265f),
        };

        // metres: no two points of a cross-section are farther apart, and the next cross-section is
        const float Across = .014f;

        public override uint GetVersion() => 3;
        public override int GetPostprocessOrder() => -10;       // before LightmapUVs, which closes the meshes

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith("Assets/Garage_E3/")) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>().Where(f => f.name.StartsWith("SM_E3_Wiring_"))) Lay(filter.sharedMesh, filter.transform);
        }

        void Lay(Mesh mesh, Transform part)
        {
            var points = mesh.vertices.Select(part.TransformPoint).ToArray(); var normals = mesh.normals; var tangents = mesh.tangents;
            var piece = MeshPieces.Of(points, Enumerable.Range(0, mesh.subMeshCount).Select(s => mesh.GetTriangles(s)).ToArray());
            var lead = Enumerable.Range(0, points.Length).GroupBy(i => piece[i]).FirstOrDefault(p => p.Min(i => points[i].y) < .02f && p.Max(i => points[i].y) > 1);
            if (lead == null) { context.LogImportWarning($"{mesh.name}: no lead from the socket to the floor"); return; }

            var sections = Sections(points, lead); var middles = sections.Select(s => Middle(points, s)).ToArray(); var last = sections.Count - 1;
            for (var n = 0; n <= last; n++)
            {
                var along = (float)n / last * (Way.Length - 1); var turn = Quaternion.FromToRotation(middles[Mathf.Min(n + 1, last)] - middles[Mathf.Max(n - 1, 0)], At(along + .01f) - At(along - .01f));
                Vector3 Turned(Vector3 way) => part.InverseTransformDirection(turn * part.TransformDirection(way));
                foreach (var i in sections[n])
                {
                    points[i] = At(along) + turn * (points[i] - middles[n]); normals[i] = Turned(normals[i]);
                    if (tangents.Length > 0) { var t = Turned(tangents[i]); tangents[i] = new Vector4(t.x, t.y, t.z, tangents[i].w); }
                }
            }
            mesh.vertices = points.Select(part.InverseTransformPoint).ToArray(); mesh.normals = normals; mesh.tangents = tangents; mesh.RecalculateBounds();
        }

        /// <summary>The cross-sections of the lead one after another, from the plug, its highest place, on.</summary>
        static List<int[]> Sections(Vector3[] points, IEnumerable<int> lead)
        {
            var sections = new List<int[]>(); var rest = lead.OrderByDescending(i => points[i].y).ToList(); var from = points[rest[0]];
            while (rest.Count > 0)
            {
                var next = points[rest.OrderBy(i => (points[i] - from).sqrMagnitude).First()]; var section = rest.Where(i => (points[i] - next).sqrMagnitude < Across * Across).ToArray();
                sections.Add(section); from = Middle(points, section); rest = rest.Except(section).ToList();
            }
            return sections;
        }

        static Vector3 Middle(Vector3[] points, int[] section)
        {
            var box = new Bounds(points[section[0]], Vector3.zero); foreach (var i in section) box.Encapsulate(points[i]);
            return box.center;
        }

        /// <summary>A smooth line through the points of the way: 0 is the first of them, 1 the second.</summary>
        static Vector3 At(float t)
        {
            var i = Mathf.Clamp(Mathf.FloorToInt(t), 0, Way.Length - 2); t -= i;
            Vector3 a = Way[Mathf.Max(i - 1, 0)], b = Way[i], c = Way[i + 1], d = Way[Mathf.Min(i + 2, Way.Length - 1)];
            return .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * (t * t) + (3 * b - a - 3 * c + d) * (t * t * t));
        }
    }
}
