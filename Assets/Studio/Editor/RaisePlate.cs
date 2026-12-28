using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Studio
{
    /// <summary>
    /// In the model the platform's tread plate and the smooth ring round it lie at one height, and only the texture parts them. As the garage is imported the
    /// plate becomes a sheet of steel that lies on the ring: it is raised and gets a cut edge with a rounded corner. The model's file itself is not touched.
    /// </summary>
    sealed class RaisePlate : AssetPostprocessor
    {
        // metres: how much the plate rises; where it ends, how high the model has it, how round the corner of the cut is
        const float Step = .01f, Radius = 2.416f, Top = .004f, Corner = .005f, Near = .0005f;

        // the cut from above down: how far from the axis, how high, how much it looks up. The round corner keeps the texture of the plate's bright rim and
        // catches the light; the side has a strip of its own in the corner of the texture, half a metre long, laid there and back round the plate
        static readonly (float radius, float height, float up, float texture)[] Cut =
        {
            Round(0), Round(30), Round(60), Round(90), (Radius, Top + Step - Corner, 0, 0), (Radius, Top - .001f, 0, 1),
        };
        static (float, float, float, float) Round(float turn)
        {
            float up = Mathf.Cos(turn * Mathf.Deg2Rad), out_ = Mathf.Sin(turn * Mathf.Deg2Rad);
            return (Radius - Corner * (1 - out_), Top + Step - Corner * (1 - up), up, Radius - Corner + (Corner - .0008f) * turn / 90);
        }
        static readonly Rect Strip = new Rect(12f / 4096, 1 - 36f / 4096, 388f / 4096, 24f / 4096);
        const int Laid = 32;

        public override uint GetVersion() => 3;
        public override int GetPostprocessOrder() => -10;       // before LightmapUVs, which closes the meshes

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith("Assets/Garage_E3/")) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>().Where(f => f.name.StartsWith("SM_E3_Deck_")))
                if (!Raise(filter.sharedMesh, filter.transform)) context.LogImportWarning($"{filter.name}: no plate of the size and height RaisePlate knows, it stays as it is in the model", filter);
        }

        static float FromAxis(Vector3 p) => new Vector2(p.x, p.z).magnitude;

        static bool Raise(Mesh mesh, Transform way)
        {
            var points = mesh.vertices.Select(way.TransformPoint).ToList(); var normals = mesh.normals.Select(way.TransformDirection).ToList(); var tangents = mesh.tangents.ToList(); var uv = mesh.uv.ToList(); var all = mesh.triangles;
            var middle = uv[Enumerable.Range(0, points.Count).OrderBy(i => FromAxis(points[i])).First()]; Vector2 Texture(Vector2 at, float from, float to) => middle + (at - middle) * (to / from);

            // the plate's own side goes, the new cut takes its place
            var triangles = new List<int>(); var plate = new HashSet<int>();
            for (var i = 0; i < all.Length; i += 3)
            {
                var corners = new[] { all[i], all[i + 1], all[i + 2] }; var inside = corners.All(c => FromAxis(points[c]) < Radius + Near);
                if (inside && corners.All(c => FromAxis(points[c]) > Radius - Near && Mathf.Abs(normals[c].y) < .5f)) continue;
                triangles.AddRange(corners); if (inside) plate.UnionWith(corners);
            }
            var edge = plate.Where(i => FromAxis(points[i]) > Radius - Near && Mathf.Abs(points[i].y - Top) < Near && normals[i].y > .5f).ToArray(); if (edge.Length == 0) return false;      // another model, with a plate of its own height
            foreach (var i in plate) if (points[i].y > Top - Near) points[i] += Vector3.up * Step;

            var ring = edge.GroupBy(i => Mathf.RoundToInt(Mathf.Atan2(points[i].z, points[i].x) * 1e4f)).OrderBy(g => g.Key).Select(g => g.First()).ToArray();
            var rows = Cut.Select(c => ring.Select(i =>
            {
                var out_ = new Vector3(points[i].x, 0, points[i].z).normalized; var normal = out_ * Mathf.Sqrt(1 - c.up * c.up) + Vector3.up * c.up; var along = Vector3.Cross(Vector3.up, out_);
                var turn = Mathf.Atan2(points[i].z, points[i].x) / (2 * Mathf.PI) + .5f;
                points.Add(out_ * c.radius + Vector3.up * c.height); normals.Add(normal);
                uv.Add(c.texture > 1 ? Texture(uv[i], Radius, c.texture) : new Vector2(Mathf.Lerp(Strip.xMin, Strip.xMax, Mathf.PingPong(turn * Laid, 1)), Mathf.Lerp(Strip.yMax, Strip.yMin, c.texture)));
                var tangent = way.InverseTransformDirection(along).normalized; tangents.Add(new Vector4(tangent.x, tangent.y, tangent.z, tangents[i].w)); return points.Count - 1;
            }).ToArray()).ToArray();
            foreach (var row in new[] { 0, 1, 2, 4 })
                for (var i = 0; i < ring.Length; i++)
                {
                    int a = rows[row][i], b = rows[row][(i + 1) % ring.Length], c = rows[row + 1][i], d = rows[row + 1][(i + 1) % ring.Length];
                    var faces = Vector3.Dot(Vector3.Cross(points[b] - points[a], points[c] - points[a]), normals[c]) > 0; triangles.AddRange(faces ? new[] { a, b, c, b, d, c } : new[] { a, c, b, b, c, d });
                }
            foreach (var i in edge) { uv[i] = Texture(uv[i], Radius, Radius - Corner); points[i] = new Vector3(points[i].x * (Radius - Corner) / Radius, points[i].y, points[i].z * (Radius - Corner) / Radius); }

            mesh.Clear(); mesh.SetVertices(points.Select(way.InverseTransformPoint).ToList()); mesh.SetNormals(normals.Select(way.InverseTransformDirection).ToList()); mesh.SetTangents(tangents); mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds(); return true;
        }
    }
}
