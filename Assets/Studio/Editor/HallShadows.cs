using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Studio
{
    /// <summary>
    /// The soft shade where things stand on the floor, on the bench and on the shelves, and where they hang on the walls. The lightmap holds only the light
    /// that goes round the room; the lamps' own light is live, and their shadow maps are too coarse for a hose or a pipe. The hall stands still, so this shade
    /// is worked out once from its shapes, into one texture that lies over those surfaces. Needed again when something is moved in the garage's prefab.
    /// </summary>
    public static class HallShadows
    {
        const string Hall = "Assets/Garage_E3/Garage_E3.prefab", Name = "Contact shadows";
        const string Picture = "Assets/Garage_E3/Textures/T_E3_ContactShadows.png", Paint = "Assets/Garage_E3/Materials/M_E3_ContactShadows.mat", Shape = "Assets/Garage_E3/Models/SM_E3_ContactShadows.asset";
        const int Size = 4096, Rays = 128, Block = 16, Cell = 64, Gap = 8;
        const float Reach = .35f, Strength = 1.35f, Darkest = .6f, Lean = 1;
        static readonly string[] Shell = { "Floor", "BackWall", "WorkshopWall", "Entrance", "EntranceFront", "CameraCutaway" }, Stands = { "Bench", "SideCart", "OpenRack", "Tires" };

        sealed class Side
        {
            public Vector3 Corner, Along, Up, Away; public float Wide, High; public RectInt Place;
            public Vector3 At(float x, float y) => Corner + Along * (x * Wide) + Up * (y * High);
        }

        [MenuItem("Tools/Studio/Bake the contact shadows of the hall")]
        static void Menu() => Debug.Log("[Studio] " + Run());

        public static string Run()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew(); var root = PrefabUtility.LoadPrefabContents(Hall);
            try
            {
                var parts = root.GetComponentsInChildren<MeshFilter>().Where(f => f.name != Name && f.sharedMesh && f.TryGetComponent<MeshRenderer>(out var r) && r.enabled && !f.name.EndsWith("_LOD1") && !f.name.EndsWith("_LOD2")).ToArray();
                MeshFilter Part(string name) => parts.First(p => p.name.StartsWith($"SM_E3_{name}_"));
                var shell = Shell.Select(Part).ToArray(); var room = shell[0].GetComponent<MeshRenderer>().bounds; room.Encapsulate(room.center + Vector3.up * 3.3f);
                var walls = shell.Select(p => Sheet(p, room)).ToArray(); var boards = Stands.Select(Part).SelectMany(Boards).ToArray(); var sides = walls.Concat(boards).ToArray();
                var scale = Pack(sides); var dark = new float[Size * Size]; var looked = 0;
                // what moves, the gate and the platform, is lit by the probes and must leave no shade behind; the corners of the room are the lightmap's work, so a wall
                // is shaded by the pipe that is a part of itself, but not by the next wall
                bool Still(MeshFilter p) => p.GetComponent<MeshRenderer>().receiveGI == ReceiveGI.Lightmaps && !shell.Contains(p) && !p.name.StartsWith("SM_E3_Roof_") && !p.name.StartsWith("SM_E3_Trusses_") && !p.name.StartsWith("SM_E3_BrandWall");
                var still = parts.Where(Still).ToArray();
                for (var i = 0; i < shell.Length; i++) using (var things = new Occlusion(still.Append(shell[i]), shell.Where(w => w != shell[i]))) looked += Shade(things, walls[i], dark);
                using (var things = new Occlusion(still, shell)) foreach (var board in boards) looked += Shade(things, board, dark);
                var mesh = Cover(sides, dark); Hang(root, mesh, Painted(Save(dark)));
                PrefabUtility.SaveAsPrefabAsset(root, Hall);
                return $"contact shadows of {sides.Length} surfaces, {1000 / scale:0.0} mm a texel, {looked / 1e6:0.0} million points looked at, {mesh.triangles.Length / 3} triangles, {watch.Elapsed.TotalSeconds:0} s";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>A flat sheet a little before a wall or over the floor: before the wall's paint and stripes, under the platform's ring.</summary>
        static Side Sheet(MeshFilter part, Bounds room)
        {
            var b = part.GetComponent<MeshRenderer>().bounds; var s = b.size; if (s.y < s.x && s.y < s.z) return Lay(Vector3.up, .003f, b.min, b.max);      // the floor's own height is 0
            var away = s.x < s.z ? new Vector3(Mathf.Sign(room.center.x - b.center.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(room.center.z - b.center.z));
            var face = Faces(part, away).OrderByDescending(f => f.Value.area).First().Key / 1000f; return Lay(away, face + .0105f, b.min, new Vector3(b.max.x, Mathf.Min(b.max.y, room.max.y), b.max.z));
        }

        /// <summary>A sheet over every board that things stand on: a flat top of at least a fifth of a square metre.</summary>
        static IEnumerable<Side> Boards(MeshFilter part) => Faces(part, Vector3.up).Where(f => f.Value.area > .2f).Select(f => Lay(Vector3.up, f.Key / 1000f + .0015f, f.Value.box.min, f.Value.box.max));

        static Side Lay(Vector3 away, float face, Vector3 min, Vector3 max)
        {
            var up = away == Vector3.up ? Vector3.forward : Vector3.up; var along = Vector3.Cross(up, -away);
            float From(Vector3 way) => Mathf.Min(Vector3.Dot(min, way), Vector3.Dot(max, way)); float Span(Vector3 way) => Mathf.Abs(Vector3.Dot(max - min, way));
            return new Side { Away = away, Along = along, Up = up, Wide = Span(along), High = Span(up), Corner = along * From(along) + up * From(up) + away * face };
        }

        /// <summary>The flat faces of a part that look one way: how far out they lie, in millimetres, how large they are and where.</summary>
        static Dictionary<int, (float area, Bounds box)> Faces(MeshFilter part, Vector3 away)
        {
            var v = part.sharedMesh.vertices.Select(part.transform.TransformPoint).ToArray(); var t = part.sharedMesh.triangles; var faces = new Dictionary<int, (float area, Bounds box)>();
            for (var i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]]; var n = Vector3.Cross(b - a, c - a); if (Vector3.Dot(n.normalized, away) < .98f) continue;
                var out_ = Mathf.RoundToInt(Vector3.Dot(a, away) * 1000); var had = faces.TryGetValue(out_, out var f) ? f : (0, new Bounds(a, Vector3.zero)); had.Item2.Encapsulate(a); had.Item2.Encapsulate(b); had.Item2.Encapsulate(c); faces[out_] = (had.Item1 + n.magnitude / 2, had.Item2);
            }
            return faces;
        }

        /// <summary>Lays the sheets out on one texture in rows, at the finest scale at which all of them fit. Gives back the texels a metre.</summary>
        static float Pack(Side[] sides)
        {
            for (var scale = 400f; scale > 50; scale -= 1)
            {
                int x = 0, y = 0, row = 0; var fits = true;
                foreach (var side in sides.OrderByDescending(s => s.High))
                {
                    var w = Mathf.CeilToInt(side.Wide * scale) + Gap; var h = Mathf.CeilToInt(side.High * scale) + Gap;
                    if (x + w > Size) { x = 0; y += row; row = 0; }
                    side.Place = new RectInt(x + Gap / 2, y + Gap / 2, w - Gap, h - Gap); x += w; row = Mathf.Max(row, h); fits &= w <= Size && y + h <= Size;
                }
                if (fits) return scale;
            }
            throw new InvalidOperationException("the floor and the walls do not fit on one texture");
        }

        /// <summary>Darkens one sheet's place on the texture. Blocks with nothing near them are left out.</summary>
        static int Shade(Occlusion things, Side side, float[] dark)
        {
            var w = side.Place.width; var h = side.Place.height; var texels = new List<int>(); var points = new List<Vector3>(); var half = Block / 2f * side.Wide / w;
            for (var by = 0; by < h; by += Block)
                for (var bx = 0; bx < w; bx += Block)
                {
                    if (!Occlusion.Near(side.At((bx + Block / 2f) / w, (by + Block / 2f) / h), side.Away, half, Reach)) continue;
                    for (var y = by; y < Mathf.Min(by + Block, h); y++)
                        for (var x = bx; x < Mathf.Min(bx + Block, w); x++) { var p = side.At((x + .5f) / w, (y + .5f) / h); if (Occlusion.Behind(p, side.Away, .03f)) { texels.Add(y * w + x); points.Add(p + side.Away * .0005f); } }
                }
            var closed = things.At(points.ToArray(), side.Away, Rays, Reach, true, side.Away == Vector3.up ? 0 : Lean); var own = new float[w * h]; for (var i = 0; i < closed.Length; i++) own[texels[i]] = closed[i];
            own = Occlusion.Blur(own, w, h);
            for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) dark[(side.Place.y + y) * Size + side.Place.x + x] = x == 0 || y == 0 || x == w - 1 || y == h - 1 ? 0 : Mathf.Min(Darkest, own[y * w + x] * Strength);
            return points.Count;
        }

        /// <summary>The sheets cut into cells, without the cells that hold no shade: what is not there costs nothing to draw.</summary>
        static Mesh Cover(Side[] sides, float[] dark)
        {
            var points = new List<Vector3>(); var uv = new List<Vector2>(); var normals = new List<Vector3>(); var triangles = new List<int>();
            foreach (var side in sides)
            {
                int w = side.Place.width, h = side.Place.height;
                bool Shaded(int cx, int cy) { for (var y = cy; y < Mathf.Min(cy + Cell, h); y++) for (var x = cx; x < Mathf.Min(cx + Cell, w); x++) if (dark[(side.Place.y + y) * Size + side.Place.x + x] > .006f) return true; return false; }
                for (var cy = 0; cy < h; cy += Cell)
                    for (var cx = 0; cx < w;)
                    {
                        var end = cx; while (end < w && Shaded(end, cy)) end += Cell; if (end == cx) { cx += Cell; continue; }
                        int x1 = Mathf.Min(end, w), y1 = Mathf.Min(cy + Cell, h), first = points.Count;
                        foreach (var (x, y) in new[] { (cx, cy), (cx, y1), (x1, y1), (x1, cy) }) { points.Add(side.At((float)x / w, (float)y / h)); uv.Add(new Vector2((side.Place.x + x) / (float)Size, (side.Place.y + y) / (float)Size)); normals.Add(side.Away); }
                        triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 }); cx = end;
                    }
            }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Shape); var fresh = !mesh; if (fresh) mesh = new Mesh(); else mesh.Clear();
            mesh.name = Path.GetFileNameWithoutExtension(Shape); mesh.indexFormat = points.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16; mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
            if (fresh) AssetDatabase.CreateAsset(mesh, Shape); EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static Texture2D Save(float[] dark)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false); texture.SetPixels32(dark.Select(d => new Color32(0, 0, 0, (byte)Mathf.RoundToInt(d * 255))).ToArray()); texture.Apply();
            File.WriteAllBytes(Picture, texture.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(texture); AssetDatabase.ImportAsset(Picture);
            var importer = (TextureImporter)AssetImporter.GetAtPath(Picture);
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; importer.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(Picture);
        }

        static Material Painted(Texture2D picture)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(Paint);
            if (!material) { material = new Material(Shader.Find("HDRP/Unlit")); material.SetColor("_UnlitColor", new Color(0, 0, 0, 1)); AssetDatabase.CreateAsset(material, Paint); }      // its alpha is the strength, set by hand
            material.SetTexture("_UnlitColorMap", picture);
            material.SetFloat("_SurfaceType", 1); material.SetFloat("_BlendMode", 0); material.SetFloat("_EnableFogOnTransparent", 0); material.SetFloat("_TransparentSortPriority", -60);
            HDMaterial.ValidateMaterial(material); EditorUtility.SetDirty(material); AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        static void Hang(GameObject root, Mesh mesh, Material material)
        {
            var sheet = root.transform.Find(Name) is { } had ? had.gameObject : new GameObject(Name, typeof(MeshFilter), typeof(MeshRenderer)); sheet.transform.SetParent(root.transform, false);
            sheet.GetComponent<MeshFilter>().sharedMesh = mesh; var part = sheet.GetComponent<MeshRenderer>(); part.sharedMaterial = material;
            part.shadowCastingMode = ShadowCastingMode.Off; part.receiveShadows = false; part.lightProbeUsage = LightProbeUsage.Off; part.reflectionProbeUsage = ReflectionProbeUsage.Off;
            part.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;      // the path tracer finds this shade by itself
            GameObjectUtility.SetStaticEditorFlags(sheet, StaticEditorFlags.ReflectionProbeStatic);
        }
    }
}
