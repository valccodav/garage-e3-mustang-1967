using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Studio
{
    /// <summary>
    /// The chrome rings of the car's wheels come with thirty sides, which shows up close. As the car is imported they are divided further,
    /// each new point laid on the circle between its neighbours; the model's file itself is not touched.
    /// </summary>
    sealed class RoundWheels : AssetPostprocessor
    {
        const int Levels = 2;                       // 30 sides become 120

        public override uint GetVersion() => 3;

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith("Assets/Car/")) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
                if (filter.name.StartsWith("Wheel_") && filter.name.Contains("_Rim_Trim"))
                    for (var i = 0; i < Levels; i++) Divide(filter.sharedMesh);
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>()) LightmapUVs.Close(filter.sharedMesh);
        }

        struct Point { public Vector3 at, normal; public Vector2 uv; }

        static void Divide(Mesh mesh)
        {
            if (!mesh.isReadable) throw new InvalidOperationException(mesh.name + " cannot be read: see ImportRules");
            Vector3[] places = mesh.vertices, normals = mesh.normals; var uvs = mesh.uv;
            var axis = Axis(places); var u = Vector3.Normalize(Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right)); var v = Vector3.Cross(axis, u);
            var middle = Middle(places, u, v);

            var points = new List<Point>(places.Length * 4);
            for (var i = 0; i < places.Length; i++) points.Add(new Point { at = places[i], normal = normals[i], uv = uvs.Length > 0 ? uvs[i] : default });
            var made = new Dictionary<(int, int), int>();
            int Between(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (made.TryGetValue(key, out var index)) return index;
                points.Add(Halfway(points[key.Item1], points[key.Item2], middle, axis, u, v));
                return made[key] = points.Count - 1;
            }
            var parts = new List<int>[mesh.subMeshCount];
            for (var s = 0; s < parts.Length; s++)
            {
                var old = mesh.GetTriangles(s); var fresh = parts[s] = new List<int>(old.Length * 4);
                for (var i = 0; i < old.Length; i += 3)
                {
                    int a = old[i], b = old[i + 1], c = old[i + 2], ab = Between(a, b), bc = Between(b, c), ca = Between(c, a);
                    fresh.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
                }
            }

            mesh.Clear();
            mesh.indexFormat = points.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(points.ConvertAll(p => p.at)); mesh.SetNormals(points.ConvertAll(p => p.normal)); if (uvs.Length > 0) mesh.SetUVs(0, points.ConvertAll(p => p.uv));
            mesh.subMeshCount = parts.Length;
            for (var s = 0; s < parts.Length; s++) mesh.SetTriangles(parts[s], s);
            mesh.RecalculateBounds(); if (uvs.Length > 0) mesh.RecalculateTangents();
        }

        /// <summary>The middle of two points measured round the axle: by angle, by radius and along it, and the same for the normal.</summary>
        static Point Halfway(Point a, Point b, Vector3 middle, Vector3 axis, Vector3 u, Vector3 v)
        {
            var straight = new Point { at = (a.at + b.at) / 2, normal = (a.normal + b.normal).normalized, uv = (a.uv + b.uv) / 2 };
            Vector3 da = a.at - middle, db = b.at - middle;
            Vector2 pa = new Vector2(Vector3.Dot(da, u), Vector3.Dot(da, v)), pb = new Vector2(Vector3.Dot(db, u), Vector3.Dot(db, v));
            if (pa.sqrMagnitude < 1e-10f || pb.sqrMagnitude < 1e-10f) return straight;
            float ta = Mathf.Atan2(pa.y, pa.x), tb = Mathf.Atan2(pb.y, pb.x), turn = Mathf.DeltaAngle(ta * Mathf.Rad2Deg, tb * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            if (Mathf.Abs(turn) > 1f) return straight;
            var t = ta + turn / 2; var outward = Mathf.Cos(t) * u + Mathf.Sin(t) * v; var around = -Mathf.Sin(t) * u + Mathf.Cos(t) * v;
            straight.at = middle + outward * ((pa.magnitude + pb.magnitude) / 2) + axis * ((Vector3.Dot(da, axis) + Vector3.Dot(db, axis)) / 2);
            Vector3 Own(Vector3 n, float angle)
            {
                Vector3 o = Mathf.Cos(angle) * u + Mathf.Sin(angle) * v, r = -Mathf.Sin(angle) * u + Mathf.Cos(angle) * v;
                return new Vector3(Vector3.Dot(n, o), Vector3.Dot(n, r), Vector3.Dot(n, axis));
            }
            var own = Own(a.normal, ta) + Own(b.normal, tb);
            straight.normal = (outward * own.x + around * own.y + axis * own.z).normalized;
            return straight;
        }

        /// <summary>The direction in which the points of a ring spread least. The spread is taken in parts of the whole, as the model is in tiny units.</summary>
        static Vector3 Axis(Vector3[] points)
        {
            var mean = Vector3.zero; foreach (var p in points) mean += p; mean /= points.Length;
            float xx = 0, yy = 0, zz = 0, xy = 0, xz = 0, yz = 0;
            foreach (var p in points) { var d = p - mean; xx += d.x * d.x; yy += d.y * d.y; zz += d.z * d.z; xy += d.x * d.y; xz += d.x * d.z; yz += d.y * d.z; }
            var all = xx + yy + zz; xx /= all; yy /= all; zz /= all; xy /= all; xz /= all; yz /= all; all = 1; var way = new Vector3(.6f, .5f, .62f).normalized;
            for (var i = 0; i < 200; i++) way = new Vector3((all - xx) * way.x - xy * way.y - xz * way.z, -xy * way.x + (all - yy) * way.y - yz * way.z, -xz * way.x - yz * way.y + (all - zz) * way.z).normalized;
            return way;
        }

        static Vector3 Middle(Vector3[] points, Vector3 u, Vector3 v)
        {
            float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue; var mean = Vector3.zero;
            foreach (var p in points) { float a = Vector3.Dot(p, u), b = Vector3.Dot(p, v); u0 = Math.Min(u0, a); u1 = Math.Max(u1, a); v0 = Math.Min(v0, b); v1 = Math.Max(v1, b); mean += p; }
            mean /= points.Length; var axis = Vector3.Cross(u, v);
            return u * ((u0 + u1) / 2) + v * ((v0 + v1) / 2) + axis * Vector3.Dot(mean, axis);
        }
    }
}
