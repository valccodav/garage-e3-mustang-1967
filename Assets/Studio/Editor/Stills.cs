using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace Studio
{
    /// <summary>Draws a camera of the open scene into a PNG, as the program shows it or path traced: Tools > Studio > Stills.</summary>
    public sealed class Stills : EditorWindow
    {
        [Serializable]
        public sealed class Settings
        {
            [Tooltip("The size of the main screen is 2924 x 1548.")] public int width = 2924, height = 1548;
            [Tooltip("Path tracing needs a graphics card with ray tracing; without it the picture is the one the program shows.")] public bool pathTraced;
            [Range(1, 4096), Tooltip("Rays through every pixel when path traced: 60 for a look, 400 for a finished picture. In real time the picture settles in 64 frames, more are not drawn.")] public int samples = 400;
            [Range(2, 12), Tooltip("How often a ray may bounce.")] public int bounces = 6;
            [Range(1, 2), Tooltip("Draws the picture this many times larger and averages it down: cleaner edges on bright chrome. Path traced, 1.5 fits a card with 8 GB, 2 wants 12 or more.")] public float oversize = 1;
            [Tooltip("The brightest a single path may be: lower hides sparks, higher keeps the glints of the lamps.")] public float brightestPath = 12;
        }

        const int Margin = 28;      // the path tracer spoils the last rows of a picture, so it is drawn a little larger and cut
        const int Settled = 64;     // frames after which a real-time picture no longer changes

        [SerializeField] string _camera = "Main", _folder = "Frames";
        [SerializeField] Settings _settings = new Settings();

        [MenuItem("Tools/Studio/Stills")]
        static void Open() => GetWindow<Stills>("Stills").minSize = new Vector2(340, 260);

        void OnGUI()
        {
            var cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include).Select(c => c.name).OrderBy(n => n).ToArray();
            if (cameras.Length == 0) { EditorGUILayout.HelpBox("The scene has no camera.", MessageType.Info); return; }
            _camera = cameras[EditorGUILayout.Popup("Camera", Mathf.Max(0, Array.IndexOf(cameras, _camera)), cameras)];
            var window = new SerializedObject(this); var settings = window.FindProperty(nameof(_settings)); settings.isExpanded = true;
            EditorGUILayout.PropertyField(settings, true); EditorGUILayout.PropertyField(window.FindProperty(nameof(_folder))); window.ApplyModifiedProperties();
            if (!GUILayout.Button("Take the still", GUILayout.Height(30))) return;
            var path = $"{_folder}/{_camera}_{DateTime.Now:yyyy-MM-dd_HH-mm}.png";
            Take(Object.FindObjectsByType<Camera>(FindObjectsInactive.Include).First(c => c.name == _camera), _settings, path);
            Debug.Log($"[Studio] {path}"); EditorUtility.RevealInFinder(path);
            GUIUtility.ExitGUI();
        }

        public static void Take(Camera camera, Settings settings, string path)
        {
            int across = Mathf.RoundToInt(settings.width * settings.oversize), down = Mathf.RoundToInt(settings.height * settings.oversize), wide = Round(across + Margin * 2), high = Round(down + Margin * 2);
            var lens = camera.focalLength; var shift = camera.lensShift; var before = camera.targetTexture; var active = RenderTexture.active;
            var target = new RenderTexture(wide, high, GraphicsFormat.R8G8B8A8_SRGB, GraphicsFormat.D32_SFloat_S8_UInt) { name = "Still" };
            var picture = new Texture2D(across, down, TextureFormat.RGB24, false);
            var tracing = Tracing(settings); var frames = settings.pathTraced ? settings.samples : Mathf.Min(settings.samples, Settled);
            var later = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;     // in a fresh project the first rays would hit stand-ins
            try
            {
                // the margin widens the view, so that its middle is the picture as the camera frames it
                camera.focalLength = lens * across / wide; camera.lensShift = new Vector2(shift.x * across / wide, shift.y * down / high); camera.targetTexture = target;
                for (var i = 0; i < frames; i++)
                {
                    camera.Render();
                    if (i % 16 != 15) continue;
                    AsyncGPUReadback.Request(target, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();      // lets the card catch up, or its queue grows without end
                    if (!Application.isBatchMode && EditorUtility.DisplayCancelableProgressBar("Still", $"{i + 1} of {frames} {(settings.pathTraced ? "rays a pixel" : "frames")}", (i + 1f) / frames)) return;
                }
                RenderTexture.active = target; picture.ReadPixels(new Rect((wide - across) / 2, (high - down) / 2, across, down), 0, 0);
                if (across != settings.width || down != settings.height) picture = Average(picture, settings.width, settings.height);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))); File.WriteAllBytes(path, picture.EncodeToPNG());
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = later;
                camera.targetTexture = before; camera.focalLength = lens; camera.lensShift = shift; RenderTexture.active = active;
                target.Release(); Object.DestroyImmediate(target); Object.DestroyImmediate(picture);
                Object.DestroyImmediate(tracing.sharedProfile); Object.DestroyImmediate(tracing.gameObject); EditorUtility.ClearProgressBar();
            }
        }

        static int Round(int size) => (size + 7) / 8 * 8;

        /// <summary>A volume over all others that lives as long as the still is drawn: the scene itself knows nothing of path tracing.</summary>
        static Volume Tracing(Settings settings)
        {
            var profile = CreateInstance<VolumeProfile>(); profile.hideFlags = HideFlags.HideAndDontSave;
            var part = profile.Add<PathTracing>(); part.enable.Override(settings.pathTraced && SystemInfo.supportsRayTracing);
            part.maximumSamples.Override(settings.samples); part.maximumDepth.Override(settings.bounces); part.maximumIntensity.Override(settings.brightestPath);
            var volume = new GameObject("Still") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<Volume>();
            volume.isGlobal = true; volume.priority = 1000; volume.sharedProfile = profile;
            return volume;
        }

        /// <summary>Every pixel is the mean of the finished pixels it covers. Averaged before the tone curve, a glint many times brighter than white would leave stairs along its edge.</summary>
        static Texture2D Average(Texture2D large, int width, int height)
        {
            var from = large.GetRawTextureData(); var to = new byte[width * height * 3]; int row = large.width * 3; var columns = Cover(large.width, width); var rows = Cover(large.height, height);
            System.Threading.Tasks.Parallel.For(0, height, y =>
            {
                for (var x = 0; x < width; x++)
                    for (var c = 0; c < 3; c++)
                    {
                        var sum = 0f;
                        foreach (var (j, tall) in rows[y]) foreach (var (i, wide) in columns[x]) sum += from[j * row + i * 3 + c] * tall * wide;
                        to[(y * width + x) * 3 + c] = (byte)(sum + .5f);
                    }
            });
            Object.DestroyImmediate(large);
            var small = new Texture2D(width, height, TextureFormat.RGB24, false); small.LoadRawTextureData(to); return small;
        }

        /// <summary>For each of a line's small pixels, the large ones under it and the share of each.</summary>
        static (int at, float share)[][] Cover(int large, int small)
        {
            var step = large / (double)small;
            return Enumerable.Range(0, small).Select(n =>
            {
                double from = n * step, to = from + step; var first = (int)from; var last = Math.Min(large, (int)Math.Ceiling(to - 1e-6));
                return Enumerable.Range(first, last - first).Select(i => (i, (float)((Math.Min(to, i + 1) - Math.Max(from, i)) / step))).ToArray();
            }).ToArray();
        }
    }
}
