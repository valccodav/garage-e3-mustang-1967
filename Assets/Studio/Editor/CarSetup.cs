using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Studio
{
    /// <summary>
    /// Gets the car on the platform ready for the studio's light. Some lamps shine on one kind of surface only, as a photographer's cards do:
    /// the parts are sorted by their materials, so a car that wears the materials of Assets/Car/Materials is lit like the first one.
    /// </summary>
    public static class CarSetup
    {
        // the rendering layers, by their names in Project Settings > Tags and Layers
        public const uint Everything = 1u << 0, Tyres = 1u << 1, Rims = 1u << 2, Floor = 1u << 3, Body = 1u << 4, Paint = 1u << 5, Chrome = 1u << 6, Glass = 1u << 7;

        [MenuItem("Tools/Studio/Set up the car on the platform")]
        static void Menu() => Debug.Log("[Studio] " + Run());

        public static string Run()
        {
            var table = Object.FindAnyObjectByType<Turntable>();
            if (table == null || table.transform.childCount == 0) return "there is no car under the Turntable";
            var car = table.transform.GetChild(0); var parts = car.GetComponentsInChildren<MeshRenderer>().Where(p => p.name != ContactShadow.Name).ToArray();
            foreach (var part in parts) { part.renderingLayerMask = Groups(part); EditorUtility.SetDirty(part); }
            var shadow = ContactShadow.Bake(table, car); var lamps = ShadowCones.Fit(table, car);
            foreach (var shadows in Object.FindObjectsByType<LampShadows>()) shadows.Watch(table);      // the car may have brought headlights of its own
            EditorSceneManager.MarkSceneDirty(car.gameObject.scene);
            return $"{car.name}: {parts.Length} parts sorted, {shadow}, the shadows of {lamps} area lamps fitted";
        }

        static uint Groups(Renderer part)
        {
            bool Wears(string word) => part.sharedMaterials.Any(m => m != null && m.name.Contains(word));
            if (Wears("Glass_Clear")) return Glass;       // a window only mirrors: the lamps of the hall would turn it milky
            var groups = Everything;
            if (!Wears("Interior_")) groups |= Body;
            if (part.sharedMaterials.Any(m => m != null && m.shader.name == "Car/CarPaint") || Wears("_Red")) groups |= Paint;      // red glass is lit like the panel it sits in
            if (Wears("Chrome") || Wears("Glass_Headlight")) groups |= Chrome;
            if (Wears("Tyre_")) groups |= Tyres;
            else if (part.name.StartsWith("Wheel_") || Wears("Wheel_") || Wears("Chrome_Emblem")) groups |= Rims;      // what stands low mirrors the platform
            return groups;
        }
    }
}
