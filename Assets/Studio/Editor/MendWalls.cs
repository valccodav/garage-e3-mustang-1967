using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Studio
{
    /// <summary>
    /// Two strips run across the panels of the walls, five millimetres high and one deep. That is less than a texel of the lightmap: they took the light
    /// of whatever lies beside them in it and showed as a bright seam. As the garage is imported they are left out; the model's file itself is not touched.
    /// </summary>
    sealed class MendWalls : AssetPostprocessor
    {
        static readonly string[] Walls = { "SM_E3_BackWall", "SM_E3_WorkshopWall", "SM_E3_Entrance", "SM_E3_CameraCutaway" };
        const float High = .008f, Deep = .002f, Long = .5f;     // metres: lower and thinner than this, and longer

        public override uint GetVersion() => 2;
        public override int GetPostprocessOrder() => -10;       // before LightmapUVs, which lays out what is left and closes the meshes

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith("Assets/Garage_E3/")) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>().Where(f => Walls.Any(f.name.StartsWith))) Clear(filter);
        }

        static void Clear(MeshFilter filter)
        {
            var mesh = filter.sharedMesh; var points = mesh.vertices.Select(filter.transform.TransformPoint).ToArray();

            // corners that share a place belong together, and so do the corners of a triangle: what hangs together is a piece
            var piece = new int[points.Length]; var places = new Dictionary<Vector3Int, int>();
            for (var i = 0; i < piece.Length; i++) { var place = Vector3Int.RoundToInt(points[i] * 20000); if (!places.TryGetValue(place, out piece[i])) places[place] = piece[i] = i; }
            int Of(int i) { while (piece[i] != i) i = piece[i] = piece[piece[i]]; return i; }
            foreach (var t in Enumerable.Range(0, mesh.subMeshCount).Select(mesh.GetTriangles)) for (var i = 0; i < t.Length; i += 3) { piece[Of(t[i])] = Of(t[i + 1]); piece[Of(t[i])] = Of(t[i + 2]); }

            var strips = new HashSet<int>(Enumerable.Range(0, points.Length).GroupBy(Of).Where(g => Strip(g.Select(i => points[i]))).Select(g => g.Key));
            if (strips.Count > 0) Keep(mesh, Enumerable.Range(0, points.Length).Where(i => !strips.Contains(Of(i))).ToArray());
        }

        static bool Strip(IEnumerable<Vector3> points)
        {
            var box = new Bounds(points.First(), Vector3.zero); foreach (var p in points) box.Encapsulate(p);
            return box.size.y < High && Mathf.Min(box.size.x, box.size.z) < Deep && Mathf.Max(box.size.x, box.size.z) > Long;
        }

        static void Keep(Mesh mesh, int[] corners)
        {
            var at = new Dictionary<int, int>(); for (var i = 0; i < corners.Length; i++) at[corners[i]] = i;
            T[] Of<T>(T[] all) => all.Length == 0 ? all : corners.Select(i => all[i]).ToArray();
            var triangles = Enumerable.Range(0, mesh.subMeshCount).Select(s => mesh.GetTriangles(s).Where(at.ContainsKey).Select(i => at[i]).ToArray()).ToArray();      // a piece goes whole, so triangles stay whole
            Vector3[] vertices = Of(mesh.vertices), normals = Of(mesh.normals); var tangents = Of(mesh.tangents); var colours = Of(mesh.colors32); Vector2[] uv = Of(mesh.uv), uv2 = Of(mesh.uv2);
            mesh.Clear(); mesh.vertices = vertices; mesh.normals = normals; mesh.tangents = tangents; mesh.colors32 = colours; mesh.uv = uv; mesh.uv2 = uv2; mesh.subMeshCount = triangles.Length;
            for (var s = 0; s < triangles.Length; s++) mesh.SetTriangles(triangles[s], s);
        }
    }
}
