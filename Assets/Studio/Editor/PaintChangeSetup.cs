using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Studio
{
    /// <summary>Gives the car on the platform its change of paint: the component, the paints of the project and the dust, strewn evenly over what is painted.</summary>
    public static class PaintChangeSetup
    {
        const string Paints = "Assets/Car/Materials/Paints", DustMaterial = "Assets/Car/Materials/Paint_Dust.mat", Name = "Paint dust";
        const int Specks = 21000;      // with three corners each they still fit a mesh of 65535

        [MenuItem("Tools/Studio/Paint change for the car on the platform")]
        static void Menu() => Debug.Log("[Studio] " + Run());

        public static string Run()
        {
            var table = Object.FindAnyObjectByType<Turntable>();
            if (table == null || table.transform.childCount == 0) return "there is no car under the Turntable";
            var path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(table.transform.GetChild(0).gameObject);
            if (string.IsNullOrEmpty(path)) return "the car on the platform is not a prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var painted = root.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled && r.sharedMaterials.Any(PaintChange.IsPaint)).ToArray();
                if (painted.Length == 0) return $"nothing on {root.name} wears {PaintChange.ShaderName}";
                var old = root.transform.Find(Name); if (old != null) Object.DestroyImmediate(old.gameObject);
                var dust = new GameObject(Name); dust.transform.SetParent(root.transform, false);
                dust.AddComponent<MeshFilter>().sharedMesh = Strew(painted, root.transform, $"Assets/Car/Models/{root.name}_Dust.asset");
                var renderer = dust.AddComponent<MeshRenderer>(); renderer.sharedMaterial = Material(); renderer.enabled = false;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows = false; renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off; renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                var change = root.GetComponent<PaintChange>(); if (change == null) change = root.AddComponent<PaintChange>();
                var worn = painted.SelectMany(r => r.sharedMaterials).First(PaintChange.IsPaint);
                change.Set(AssetDatabase.FindAssets("t:Material", new[] { Paints }).Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).Prepend(worn).Distinct().ToArray(), renderer);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return $"{root.name}: {painted.Length} painted parts, {change.Paints.Length} paints, {Specks} specks of dust";
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static Material Material()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(DustMaterial);
            if (m == null) { m = new Material(Shader.Find("Car/PaintDust")) { name = "Paint_Dust", enableInstancing = false }; AssetDatabase.CreateAsset(m, DustMaterial); }
            return m;
        }

        /// <summary>One triangle a speck, all three corners at its place on the body, with the way out of the body and four numbers of chance.</summary>
        static Mesh Strew(MeshRenderer[] parts, Transform car, string path)
        {
            var faces = new List<(Vector3 a, Vector3 b, Vector3 c)>(); var sums = new List<float>(); var sum = 0f;
            foreach (var part in parts)
            {
                var mesh = part.GetComponent<MeshFilter>().sharedMesh; var to = car.worldToLocalMatrix * part.transform.localToWorldMatrix; var v = mesh.vertices.Select(to.MultiplyPoint3x4).ToArray();
                for (var s = 0; s < mesh.subMeshCount; s++)
                {
                    if (!PaintChange.IsPaint(part.sharedMaterials[Mathf.Min(s, part.sharedMaterials.Length - 1)])) continue;
                    var t = mesh.GetTriangles(s);
                    for (var i = 0; i < t.Length; i += 3) { var face = (v[t[i]], v[t[i + 1]], v[t[i + 2]]); sum += Vector3.Cross(face.Item2 - face.Item1, face.Item3 - face.Item1).magnitude; faces.Add(face); sums.Add(sum); }
                }
            }
            var random = new System.Random(7); float Chance() => (float)random.NextDouble();
            var points = new Vector3[Specks * 3]; var normals = new Vector3[Specks * 3]; var chances = new Color32[Specks * 3];
            for (var i = 0; i < Specks; i++)
            {
                // even steps along the summed area, a random place inside the face: no bare spots and no heaps
                var at = sums.BinarySearch((i + Chance()) / Specks * sum); if (at < 0) at = ~at; var (a, b, c) = faces[Mathf.Min(at, faces.Count - 1)];
                float x = Chance(), y = Chance(); if (x + y > 1) { x = 1 - x; y = 1 - y; }
                var p = a + (b - a) * x + (c - a) * y; var n = Vector3.Cross(b - a, c - a).normalized; var chance = new Color32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
                for (var k = 0; k < 3; k++) { points[i * 3 + k] = p; normals[i * 3 + k] = n; chances[i * 3 + k] = chance; }
            }
            var dust = AssetDatabase.LoadAssetAtPath<Mesh>(path); var fresh = dust == null; if (fresh) dust = new Mesh { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            dust.Clear(); dust.SetVertices(points); dust.SetNormals(normals); dust.SetColors(chances); dust.SetTriangles(Enumerable.Range(0, Specks * 3).ToArray(), 0);
            var box = dust.bounds; box.Expand(1.2f); dust.bounds = box; dust.UploadMeshData(false);
            if (fresh) AssetDatabase.CreateAsset(dust, path); else EditorUtility.SetDirty(dust);
            return dust;
        }
    }
}
