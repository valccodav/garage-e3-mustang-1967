using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Studio
{
    /// <summary>
    /// Points the shadow maps of the area lamps at the car. HDRP gives the map of a rectangle the lamp's own proportions, so at its usual 120 degrees
    /// a long card spreads the texels over the whole hall and the car hardly shades itself. The cone is closed here to what holds the car at any turn,
    /// and, for a lamp that hangs over the floor, the shade the car throws there: where the map ends the shade ends too, in a straight line.
    /// The near plane goes toward the car too: these maps are filtered by the statistics of the depth, and it has to change enough within a grille.
    /// </summary>
    static class ShadowCones
    {
        const float Narrowest = 10, Widest = 120, WidestDown = 140, Reach = 3.6f, Room = 1.05f, Nearest = .1f, Farthest = 1f, Leak = .3f;      // Reach: how far from the axis of the platform the camera sees the floor
        const int Turns = 24;

        public static int Fit(Turntable table, Transform car)
        {
            var points = Around(table, car); var count = 0;
            foreach (var lamp in Object.FindObjectsByType<HDAdditionalLightData>())
            {
                var light = lamp.GetComponent<Light>();
                if (light.type != LightType.Rectangle || light.shadows == LightShadows.None || light.lightmapBakeType == LightmapBakeType.Baked) continue;
                var down = light.transform.forward.y < -.5f && ((uint)lamp.lightlayersMask & CarSetup.Everything) != 0;
                var seen = (down ? points.Concat(points.Select(p => OnFloor(light.transform.position, p, table.transform.position))) : points).Select(p => light.transform.InverseTransformPoint(p)).Where(p => p.z > 0).ToArray();
                if (seen.Length == 0) continue;     // a lamp turned away from the car
                lamp.areaLightShadowCone = Cone(light.areaSize, seen, down ? WidestDown : Widest); lamp.shadowNearPlane = Mathf.Clamp(seen.Min(p => p.z) - Nearest, Nearest, Farthest);
                lamp.evsmLightLeakBias = Leak; EditorUtility.SetDirty(lamp); count++;
            }
            return count;
        }

        /// <summary>The corners of the car's parts, at every turn of the platform.</summary>
        static Vector3[] Around(Turntable table, Transform car)
        {
            var corners = car.GetComponentsInChildren<MeshRenderer>().Where(p => p.name != ContactShadow.Name && p.enabled).SelectMany(p => Enumerable.Range(0, 8).Select(i =>
            {
                var box = p.localBounds; var side = new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1);
                return table.transform.InverseTransformPoint(p.transform.TransformPoint(box.center + Vector3.Scale(box.extents, side)));
            })).ToArray();
            return Enumerable.Range(0, Turns).SelectMany(t => { var turn = Quaternion.Euler(0, 360f / Turns * t, 0); return corners.Select(c => table.transform.position + turn * Vector3.Scale(c, new Vector3(Room, 1, Room))); }).ToArray();
        }

        /// <summary>Where the shade of a point falls on the floor, no farther than anyone looks.</summary>
        static Vector3 OnFloor(Vector3 lamp, Vector3 point, Vector3 axis)
        {
            if (lamp.y - point.y < .1f) return point;
            var shade = point + (point - lamp) * ((point.y - axis.y) / (lamp.y - point.y)) - axis; shade.y = 0; return axis + Vector3.ClampMagnitude(shade, Reach);
        }

        static float Cone(Vector2 lamp, Vector3[] seen, float widest)
        {
            float less = Mathf.Min(lamp.x, lamp.y), across = Mathf.Max(lamp.x / lamp.y, 1), up = Mathf.Max(lamp.y / lamp.x, 1);
            // HDRP puts the map's eye behind the lamp, where the cone is as wide as the lamp's shorter side
            bool Holds(float cone)
            {
                var slope = Mathf.Tan(cone / 2 * Mathf.Deg2Rad); var back = less / slope;
                return seen.All(p => Mathf.Abs(p.x) <= (p.z + back) * slope * across && Mathf.Abs(p.y) <= (p.z + back) * slope * up);
            }
            if (Holds(Narrowest)) return Narrowest;
            float low = Narrowest, high = widest;
            while (high - low > .5f) { var middle = (low + high) / 2; if (Holds(middle)) high = middle; else low = middle; }
            return Mathf.Ceil(high);
        }
    }
}
