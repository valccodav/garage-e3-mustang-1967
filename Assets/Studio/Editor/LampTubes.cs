using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Studio
{
    /// <summary>
    /// Lays the texture of the ceiling lamps' tubes, T_E3_LampTube: along a tube from end to end and from its top down to its underside, both halves alike.
    /// The texture holds four tubes one over another, older and newer, so that neighbours differ. The model's file itself is not touched.
    /// </summary>
    sealed class LampTubes : AssetPostprocessor
    {
        const int Kinds = 4;

        public override uint GetVersion() => 1;
        public override int GetPostprocessOrder() => -10;       // before LightmapUVs, which closes the meshes

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith("Assets/Garage_E3/")) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>().Where(f => f.name.StartsWith("SM_E3_Lamps_")))
            {
                var part = System.Array.FindIndex(filter.GetComponent<MeshRenderer>().sharedMaterials, m => m != null && m.name.Contains("Glow"));
                if (part >= 0) Lay(filter.sharedMesh, part, filter.transform);
            }
        }

        static void Lay(Mesh mesh, int part, Transform way)
        {
            var points = mesh.vertices.Select(way.TransformPoint).ToArray(); var uv = mesh.uv; var corners = mesh.GetTriangles(part); var piece = MeshPieces.Of(points, new[] { corners });
            var tubes = corners.Distinct().GroupBy(i => piece[i]).OrderBy(t => points[t.First()].x).ThenBy(t => points[t.First()].z).ToArray();
            for (var n = 0; n < tubes.Length; n++)
            {
                var box = new Bounds(points[tubes[n].First()], Vector3.zero); foreach (var i in tubes[n]) box.Encapsulate(points[i]);
                foreach (var i in tubes[n])
                {
                    var from = points[i] - box.center; var down = Mathf.Acos(Mathf.Clamp(from.y / Mathf.Max(new Vector2(from.y, from.z).magnitude, 1e-5f), -1, 1)) / Mathf.PI;
                    uv[i] = new Vector2(Mathf.InverseLerp(box.min.x, box.max.x, points[i].x), 1 - (n % Kinds + Mathf.Lerp(.06f, .94f, down)) / Kinds);
                }
            }
            mesh.uv = uv;
        }
    }
}
