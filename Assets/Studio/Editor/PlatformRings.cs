using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Studio
{
    /// <summary>
    /// In the model all of the platform lies at one height: the tread plate, the grey ring that turns with it and the black ring that stands round them. As the
    /// garage is imported both rings rise a little over the floor and get edges that catch the light, the plate stays at the floor's height, and the joint
    /// between the ring that turns and the ring that stands opens into a narrow gap with a dark bottom. The model's file itself is not touched.
    /// </summary>
    sealed class PlatformRings : AssetPostprocessor
    {
        // metres, as the model has them: where the plate ends and the grey ring begins, where that ends, where the black one begins and ends, how high the plate is
        const float Plate = 2.416f, Grey = 2.49f, Black = 2.494f, End = 2.6f, Top = .004f, Near = .0006f;
        // what is made of it: how much the rings rise, from where to where the joint between them goes, how round the grey ring's edges are, how broad the black one's bevel at the joint;
        // to the floor the black ring slopes down: how far in the slope begins and how high it ends
        const float Rise = .01f, JointFrom = 2.484f, JointTo = 2.498f, Corner = .003f, Bevel = .004f, Slope = .022f, Lip = .006f;

        // the grey ring cut across, from the plate to the joint: how far from the axis, how high, where it looks (0 to the axis, 90 up, 180 away), and which texture it wears:
        // its own, seen from above (-1), or one of two strips that lie in the corner of the texture: a light line on the flat, bare steel on the round, shade at the foot. A strip is
        // half a metre long and goes there and back round the ring
        const float Inner = Plate + .0005f, Line = .005f, Flat = .05f;
        static readonly (float radius, float height, float looks, int strip, float at)[] Cut =
        {
            (Inner, Top - .001f, 0, 0, 1), Round(Inner + Corner, 0, 0, .42f), Round(Inner + Corner, 30, 0, .33f), Round(Inner + Corner, 60, 0, .24f), Round(Inner + Corner, 90, 0, .15f),
            (Inner + Corner, Top + Rise, 90, 0, Flat), (Inner + Corner + Line, Top + Rise, 90, 0, Flat),
            (Inner + Corner + Line, Top + Rise, 90, -1, 0), (JointFrom - Corner - Line, Top + Rise, 90, -1, 0),
            (JointFrom - Corner - Line, Top + Rise, 90, 1, Flat), (JointFrom - Corner, Top + Rise, 90, 1, Flat),
            Round(JointFrom - Corner, 90, 1, .15f), Round(JointFrom - Corner, 120, 1, .24f), Round(JointFrom - Corner, 150, 1, .33f), Round(JointFrom - Corner, 180, 1, .42f), (JointFrom, .001f, 180, 1, 1),
        };
        static readonly int[] Closed = { 0, 1, 2, 3, 5, 7, 9, 11, 12, 13, 14 };      // the rows that a band of triangles leads on from
        static (float, float, float, int, float) Round(float middle, float turn, int strip, float at) => (middle - Corner * Mathf.Cos(turn * Mathf.Deg2Rad), Top + Rise - Corner * (1 - Mathf.Sin(turn * Mathf.Deg2Rad)), turn, strip, at);
        static Rect Strip(int which) => new Rect(12f / 4096, 1 - (44f + 60 * which) / 4096, 388f / 4096, 32f / 4096);
        const int Laid = 32;

        public override uint GetVersion() => 6;
        public override int GetPostprocessOrder() => -10;       // before LightmapUVs, which closes the meshes

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith("Assets/Garage_E3/")) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var known = filter.name.StartsWith("SM_E3_Deck_") ? RaiseGrey(filter.sharedMesh, filter.transform) : !filter.name.StartsWith("SM_E3_Rim_") || RaiseBlack(filter.sharedMesh, filter.transform);
                if (!known) context.LogImportWarning($"{filter.name}: not the ring that PlatformRings knows, it stays as it is in the model", filter);
            }
        }

        static float FromAxis(Vector3 p) => new Vector2(p.x, p.z).magnitude;
        static bool Is(float a, float b) => Mathf.Abs(a - b) < Near;

        static bool RaiseGrey(Mesh mesh, Transform way)
        {
            var points = mesh.vertices.Select(way.TransformPoint).ToList(); var normals = mesh.normals.Select(way.TransformDirection).ToList(); var tangents = mesh.tangents.ToList(); var uv = mesh.uv.ToList(); var all = mesh.triangles;
            var round = Enumerable.Range(0, points.Count).Where(i => Is(FromAxis(points[i]), Plate) && Is(points[i].y, Top) && normals[i].y > .5f).GroupBy(i => Mathf.RoundToInt(Mathf.Atan2(points[i].z, points[i].x) * 1e4f)).OrderBy(g => g.Key).Select(g => g.First()).ToArray();
            if (round.Length == 0) return false;
            var middle = uv[Enumerable.Range(0, points.Count).OrderBy(i => FromAxis(points[i])).First()];

            // the ring's own flat top, its side and the loose band on it go, the bolts rise
            var triangles = new List<int>();
            for (var i = 0; i < all.Length; i += 3)
            {
                var corners = new[] { all[i], all[i + 1], all[i + 2] };
                if (!corners.All(c => normals[c].y > -.5f && (Is(FromAxis(points[c]), Plate) || Is(FromAxis(points[c]), Grey))) && !corners.All(c => FromAxis(points[c]) > Grey - .01f && points[c].y > Top - Near)) triangles.AddRange(corners);
            }
            for (var i = 0; i < points.Count; i++) if (FromAxis(points[i]) is var r && r > Plate + .01f && r < Grey - .002f && points[i].y > Top - Near) points[i] += Vector3.up * Rise;

            var rows = Cut.Select(c => round.Select(i =>
            {
                var away = new Vector3(points[i].x, 0, points[i].z).normalized; var along = way.InverseTransformDirection(Vector3.Cross(Vector3.up, away)).normalized; var turn = Mathf.Atan2(points[i].z, points[i].x) / (2 * Mathf.PI) + .5f; var strip = Strip(Mathf.Max(c.strip, 0));
                points.Add(away * c.radius + Vector3.up * c.height); normals.Add(Vector3.up * Mathf.Sin(c.looks * Mathf.Deg2Rad) - away * Mathf.Cos(c.looks * Mathf.Deg2Rad)); tangents.Add(new Vector4(along.x, along.y, along.z, tangents[i].w));
                uv.Add(c.strip < 0 ? middle + (uv[i] - middle) * (c.radius / Plate) : new Vector2(Mathf.Lerp(strip.xMin, strip.xMax, Mathf.PingPong(turn * Laid, 1)), Mathf.Lerp(strip.yMax, strip.yMin, c.at))); return points.Count - 1;
            }).ToArray()).ToArray();
            foreach (var row in Closed)
                for (var i = 0; i < round.Length; i++)
                {
                    int a = rows[row][i], b = rows[row][(i + 1) % round.Length], c = rows[row + 1][i], d = rows[row + 1][(i + 1) % round.Length];
                    triangles.AddRange(Vector3.Dot(Vector3.Cross(points[b] - points[a], points[c] - points[a]), normals[a] + normals[c]) > 0 ? new[] { a, b, c, b, d, c } : new[] { a, c, b, b, c, d });
                }

            mesh.Clear(); mesh.SetVertices(points.Select(way.InverseTransformPoint).ToList()); mesh.SetNormals(normals.Select(way.InverseTransformDirection).ToList()); mesh.SetTangents(tangents); mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds(); return true;
        }

        /// <summary>Twelve pieces of iron on a thin black tray: the pieces grow thicker and slope down to the floor, the tray reaches in under the grey ring and is the bottom of the joint.</summary>
        static bool RaiseBlack(Mesh mesh, Transform way)
        {
            var points = mesh.vertices.Select(way.TransformPoint).ToArray(); var normals = mesh.normals.Select(way.TransformDirection).ToArray(); var uv = mesh.uv; const float top = .005f, foot = .001f;
            if (!points.Any(p => Is(FromAxis(p), Black) && Is(p.y, top - .001f)) || !points.Any(p => Is(FromAxis(p), End - .001f) && Is(p.y, top))) return false;
            var away = new Vector2(top + Rise - Lip, Slope).normalized; var smooth = new Vector2(0.4233f, 0.2817f);      // where the slope looks: out and up; a smooth spot of the iron's texture
            var bands = new bool[points.Length]; var parts = Enumerable.Range(0, mesh.subMeshCount).Select(s => mesh.GetTriangles(s)).ToArray(); var iron = System.Array.FindIndex(parts, p => p.Any(i => Is(FromAxis(points[i]), Black + .001f) && points[i].y > top - Near));
            for (var i = 0; i < points.Length; i++)
            {
                float r = FromAxis(points[i]), y = points[i].y, to = r, up = 0, along = 0;
                if (y < .003f) to = r < Black - Near ? JointFrom - .02f : !Is(r, Black) ? r : Mathf.Abs(y - foot) < .0004f ? JointTo : JointTo + .002f;
                else if (y < top - Near && (Is(r, Black) || Is(r, End))) { up = Is(r, Black) ? Rise + .001f - Bevel : Lip - y; to = Is(r, Black) ? JointTo : r; }
                else
                {
                    up = Rise; var band = r > End - .0086f && r < End - .0034f; to = Is(r, Black + .001f) ? JointTo + Bevel : Is(r, End - .001f) ? End - Slope : band ? r - Slope + .003f : r;      // the thin band goes along the edge of the slope
                    if (band) { uv[i] = smooth; normals[i] = Vector3.up; bands[i] = true; } else if (Is(r, End - .001f)) along = Slope;      // the band is a line on the flat: with sides of its own, a third of a millimetre high, it would break into dashes
                }
                points[i] = new Vector3(points[i].x * to / r, y + up, points[i].z * to / r); if (Mathf.Abs(normals[i].y) < .75f) uv[i].y += (up + along) * 2;      // the texture of iron repeats every half a metre
                if (r > End - .0016f && normals[i].y > .5f && normals[i].y < .9f) normals[i] = new Vector3(points[i].x, 0, points[i].z).normalized * away.x + Vector3.up * away.y;
            }
            // the band was of bright steel; on the slope's edge that looks like a third ring, so it wears the ring's own iron and only just shows
            var moved = parts.SelectMany((p, s) => s == iron ? new int[0] : Of(p, true)).ToArray(); for (var s = 0; s < parts.Length; s++) mesh.SetTriangles(s == iron ? parts[s].Concat(moved).ToArray() : Of(parts[s], false).ToArray(), s);
            IEnumerable<int> Of(int[] p, bool band) => Enumerable.Range(0, p.Length / 3).Where(t => bands[p[t * 3]] == band).SelectMany(t => new[] { p[t * 3], p[t * 3 + 1], p[t * 3 + 2] });
            mesh.vertices = points.Select(way.InverseTransformPoint).ToArray(); mesh.normals = normals.Select(way.InverseTransformDirection).ToArray(); mesh.uv = uv; mesh.RecalculateBounds(); return true;
        }
    }
}
