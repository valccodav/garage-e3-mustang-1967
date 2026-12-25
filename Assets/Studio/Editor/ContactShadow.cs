using System.IO;
using System.Linq;
using Unity.Collections;
using Unity.Jobs;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Studio
{
    /// <summary>
    /// The soft dark patch under the car. Baked light and the reflection probe know nothing of a car that turns, so the platform under it would shine.
    /// The patch is worked out from the car's own shape, so CarSetup makes one for any car.
    /// </summary>
    public static class ContactShadow
    {
        public const string Name = "Contact shadow";
        const string Folder = "Assets/Car/Shadow";
        const int Long = 256, Short = 128, Rays = 256, Layer = 31;
        const float Margin = .45f, Lift = .014f, Reach = 4f;

        public static string Bake(Turntable table, Transform car)
        {
            var angle = table.Angle; table.Angle = 0;
            var parts = car.GetComponentsInChildren<MeshFilter>().Where(f => f.name != Name && f.sharedMesh && f.TryGetComponent<MeshRenderer>(out var r) && r.enabled).ToArray();
            var box = parts.Select(p => p.GetComponent<MeshRenderer>().bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            box.Expand(new Vector3(Margin * 2, 0, Margin * 2));
            var alongZ = box.size.z > box.size.x; var width = alongZ ? Short : Long; var height = alongZ ? Long : Short;

            var copies = parts.Select(Solid).ToArray(); Physics.SyncTransforms();
            var dark = Blur(Occlusion(box, width, height), width, height);
            foreach (var copy in copies) Object.DestroyImmediate(copy);

            var picture = Save(dark, width, height, car.name); var patch = Patch(car, box, Paint(picture, car.name));
            table.Angle = angle;
            EditorUtility.SetDirty(patch);
            return $"a contact shadow of {box.size.x:0.0} x {box.size.z:0.0} m";
        }

        static GameObject Solid(MeshFilter part)
        {
            var copy = new GameObject(part.name) { layer = Layer, hideFlags = HideFlags.HideAndDontSave };
            copy.transform.SetPositionAndRotation(part.transform.position, part.transform.rotation); copy.transform.localScale = part.transform.lossyScale;
            copy.AddComponent<MeshCollider>().sharedMesh = part.sharedMesh;
            return copy;
        }

        /// <summary>How much of the hall each point of the platform does not see because of the car: 0 in the open, 1 closed in.</summary>
        static float[] Occlusion(Bounds box, int width, int height)
        {
            var result = new float[width * height]; var query = new QueryParameters(1 << Layer, false, QueryTriggerInteraction.Ignore, true);
            using var rays = new NativeArray<RaycastCommand>(width * Rays, Allocator.TempJob); using var hits = new NativeArray<RaycastHit>(width * Rays, Allocator.TempJob);
            var commands = rays; var random = new System.Random(1);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var point = new Vector3(Mathf.Lerp(box.min.x, box.max.x, (x + .5f) / width), Lift, Mathf.Lerp(box.min.z, box.max.z, (y + .5f) / height)); var spin = (float)random.NextDouble();
                    for (var i = 0; i < Rays; i++)
                    {
                        // more rays go up than along the floor, as light counts by the cosine
                        var turn = 2 * Mathf.PI * Mathf.Repeat(i * .618034f + spin, 1); var r = Mathf.Sqrt((i + .5f) / Rays);
                        commands[x * Rays + i] = new RaycastCommand(point, new Vector3(r * Mathf.Cos(turn), Mathf.Sqrt(1 - r * r), r * Mathf.Sin(turn)), query, Reach);
                    }
                }
                RaycastCommand.ScheduleBatch(rays, hits, 256).Complete();
                for (var x = 0; x < width; x++) { var closed = 0; for (var i = 0; i < Rays; i++) if (hits[x * Rays + i].colliderEntityId != EntityId.None) closed++; result[y * width + x] = closed / (float)Rays; }
            }
            return result;
        }

        static float[] Blur(float[] v, int width, int height)
        {
            float At(int x, int y) => v[Mathf.Clamp(y, 0, height - 1) * width + Mathf.Clamp(x, 0, width - 1)];
            var result = new float[v.Length];
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    result[y * width + x] = (At(x, y) * 4 + 2 * (At(x - 1, y) + At(x + 1, y) + At(x, y - 1) + At(x, y + 1)) + At(x - 1, y - 1) + At(x + 1, y - 1) + At(x - 1, y + 1) + At(x + 1, y + 1)) / 16;
            return result;
        }

        static Texture2D Save(float[] dark, int width, int height, string car)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(Path.GetDirectoryName(Folder).Replace('\\', '/'), Path.GetFileName(Folder));
            // only the shade under the car: beside it the lamps' own shadows do the work
            var pixels = dark.Select((d, i) => new Color(0, 0, 0, i % width == 0 || i % width == width - 1 || i < width || i >= width * (height - 1) ? 0 : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.35f, .95f, d)))).ToArray();
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false); texture.SetPixels(pixels); texture.Apply();
            var path = $"{Folder}/Contact_{car}.png"; File.WriteAllBytes(path, texture.EncodeToPNG()); Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.wrapMode = TextureWrapMode.Clamp; importer.alphaIsTransparency = false; importer.alphaSource = TextureImporterAlphaSource.FromInput; importer.sRGBTexture = false; importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.CompressedHQ; importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material Paint(Texture2D picture, string car)
        {
            var path = $"{Folder}/Contact_{car}.mat"; var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material) { material = new Material(Shader.Find("HDRP/Unlit")); AssetDatabase.CreateAsset(material, path); }
            material.SetColor("_UnlitColor", new Color(0, 0, 0, 1)); material.SetTexture("_UnlitColorMap", picture);
            material.SetFloat("_SurfaceType", 1); material.SetFloat("_BlendMode", 0); material.SetFloat("_EnableFogOnTransparent", 0); material.SetFloat("_TransparentSortPriority", -50);
            HDMaterial.ValidateMaterial(material); EditorUtility.SetDirty(material);
            return material;
        }

        static GameObject Patch(Transform car, Bounds box, Material material)
        {
            var patch = car.Find(Name) ? car.Find(Name).gameObject : GameObject.CreatePrimitive(PrimitiveType.Quad);
            if (patch.name != Name) { patch.name = Name; Object.DestroyImmediate(patch.GetComponent<Collider>()); patch.transform.SetParent(car, true); }
            patch.transform.SetPositionAndRotation(new Vector3(box.center.x, Lift, box.center.z), Quaternion.Euler(90, 0, 0));
            var scale = car.lossyScale; patch.transform.localScale = new Vector3(box.size.x / scale.x, box.size.z / scale.z, 1);
            var part = patch.GetComponent<MeshRenderer>(); part.sharedMaterial = material; part.shadowCastingMode = ShadowCastingMode.Off; part.receiveShadows = false;
            part.lightProbeUsage = LightProbeUsage.Off; part.reflectionProbeUsage = ReflectionProbeUsage.Off;
            part.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;     // the path tracer finds this shade by itself
            return patch;
        }
    }
}
