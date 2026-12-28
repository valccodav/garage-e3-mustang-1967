using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering.HighDefinition;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace Studio
{
    /// <summary>
    /// Bakes the still light of the open hall: lightmaps for what stands, the probe volume for what moves, then the reflection probe,
    /// which has to see the finished lightmaps. Needed after a change to a lamp, to the garage or to its materials.
    /// </summary>
    public static class Baking
    {
        const int ReflectionSize = 1024;

        [MenuItem("Tools/Studio/Bake the light")]
        static void Menu() => Debug.Log("[Studio] " + Run());

        public static string Run()
        {
            var scene = EditorSceneManager.GetActiveScene(); var folder = System.IO.Path.ChangeExtension(scene.path, null); var watch = System.Diagnostics.Stopwatch.StartNew();
            if (!Lightmapping.Bake()) return "the light is NOT baked, see the console";
            var probe = Object.FindAnyObjectByType<HDAdditionalReflectionData>(); var reflection = "no reflection probe";
            if (probe != null)
            {
                var size = new LightmappingHDRP.BakeProbeOptions.TextureSize { mode = LightmappingHDRP.BakeProbeOptions.TextureSize.Mode.CustomValue, customValue = ReflectionSize };
                var show = HideCar(); Exception wrong;
                try { wrong = LightmappingHDRP.BakeProbe(probe, $"{folder}/Reflection_Hall.exr", new LightmappingHDRP.BakeProbeOptions { textureSize = size }); }
                finally { show(); }
                AssetDatabase.DeleteAsset($"{folder}/ReflectionProbe-0.exr");      // the baker's own copy, taken before the lightmaps were ready
                reflection = wrong == null ? $"reflection {probe.bakedTexture.width}" : "reflection NOT baked: " + wrong.Message;
            }
            EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            return $"{scene.name}: {LightmapSettings.lightmaps.Length} lightmap, {reflection}, {watch.Elapsed.TotalSeconds:0} s";
        }

        /// <summary>
        /// While the reflection is taken, the car throws its shadow and is not seen itself: its chrome and its lower sides then mirror a platform
        /// as dark as the one they stand on. Gives back what puts everything as it was.
        /// </summary>
        static Action HideCar()
        {
            var table = Object.FindAnyObjectByType<Turntable>(); if (table == null) return () => { };
            var parts = table.GetComponentsInChildren<MeshRenderer>().Select(p => (part: p, flags: GameObjectUtility.GetStaticEditorFlags(p.gameObject), shadows: p.shadowCastingMode)).ToArray();
            var lamps = table.GetComponentsInChildren<Light>().Where(l => l.enabled).ToArray(); foreach (var lamp in lamps) lamp.enabled = false;      // its headlights would leave a pool on the mirrored floor that never turns
            foreach (var (part, _, shadows) in parts)
            {
                GameObjectUtility.SetStaticEditorFlags(part.gameObject, StaticEditorFlags.ReflectionProbeStatic);     // the baker looks at nothing else
                if (part.name == ContactShadow.Name) continue;
                if (shadows == ShadowCastingMode.Off) part.forceRenderingOff = true; else part.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
            Redraw();
            return () =>
            {
                foreach (var (part, flags, shadows) in parts)
                {
                    GameObjectUtility.SetStaticEditorFlags(part.gameObject, flags); part.shadowCastingMode = shadows; part.forceRenderingOff = false;
                    // an import during the bake writes the passing values down as overrides: told the old ones first, or the first Forget would bring the passing ones back
                    PrefabUtility.RecordPrefabInstancePropertyModifications(part.gameObject); PrefabUtility.RecordPrefabInstancePropertyModifications(part);
                }
                foreach (var (part, _, _) in parts) { Forget(part.gameObject, "m_StaticEditorFlags"); Forget(part, "m_CastShadows"); }
                foreach (var lamp in lamps) { lamp.enabled = true; PrefabUtility.RecordPrefabInstancePropertyModifications(lamp); Forget(lamp, "m_Enabled"); }
                Redraw();
            };
        }

        /// <summary>What was changed and set back would stay in the scene file as an override of the prefab with the prefab's own value.</summary>
        static void Forget(Object what, string name)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(what); var here = new SerializedObject(what).FindProperty(name);
            if (source != null && here.prefabOverride && SerializedProperty.DataEquals(here, new SerializedObject(source).FindProperty(name))) PrefabUtility.RevertPropertyOverride(here, InteractionMode.AutomatedAction);
        }

        static void Redraw() { foreach (var lamp in Object.FindObjectsByType<HDAdditionalLightData>()) lamp.RequestShadowMapRendering(); }
    }
}
