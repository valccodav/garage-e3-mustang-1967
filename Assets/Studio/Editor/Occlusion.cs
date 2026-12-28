using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Studio
{
    /// <summary>
    /// How much of what lies before a flat surface is closed off by the things near it, found by rays, in the editor only.
    /// The shadow under the car and the contact shadows of the hall are made with it.
    /// </summary>
    public sealed class Occlusion : IDisposable
    {
        const int Layer = 31, Ground = 30, Batch = 8192;
        static readonly QueryParameters Things = new QueryParameters(1 << Layer, false, QueryTriggerInteraction.Ignore, true);
        readonly GameObject[] _copies;

        /// <summary>The things throw shade; the ground they stand on or hang from does not, it is only there to be found by Behind.</summary>
        public Occlusion(IEnumerable<MeshFilter> things, IEnumerable<MeshFilter> ground = null)
        {
            _copies = things.Select(p => Solid(p, Layer)).Concat((ground ?? Enumerable.Empty<MeshFilter>()).Select(p => Solid(p, Ground))).ToArray(); Physics.SyncTransforms();
        }

        public void Dispose() { foreach (var copy in _copies) Object.DestroyImmediate(copy); }

        /// <summary>
        /// For every point 0 in the open, 1 closed in. With fading a thing counts the less the farther away it is, down to nothing at the end of the reach.
        /// Lean says how much more the light from above counts than the light from below, 0 to 1: at 1 a pipe on a wall throws its shade downward only.
        /// </summary>
        public float[] At(Vector3[] points, Vector3 away, int rays, float reach, bool fading, float lean = 0)
        {
            var result = new float[points.Length]; var turn = Quaternion.FromToRotation(Vector3.up, away); var ways = new NativeArray<Vector3>(rays, Allocator.TempJob);
            // more rays go straight away from the surface than along it, as light counts by the cosine
            for (var i = 0; i < rays; i++) { var a = 2 * Mathf.PI * Mathf.Repeat(i * .618034f, 1); var r = Mathf.Sqrt((i + .5f) / rays); ways[i] = new Vector3(r * Mathf.Cos(a), Mathf.Sqrt(1 - r * r), r * Mathf.Sin(a)); }
            var commands = new NativeArray<RaycastCommand>(Batch * rays, Allocator.TempJob); var hits = new NativeArray<RaycastHit>(Batch * rays, Allocator.TempJob);
            var from = new NativeArray<Vector3>(Batch, Allocator.TempJob); var closed = new NativeArray<float>(Batch, Allocator.TempJob);
            try
            {
                for (var start = 0; start < points.Length; start += Batch)
                {
                    var count = Mathf.Min(Batch, points.Length - start); NativeArray<Vector3>.Copy(points, start, from, 0, count);
                    var aim = new Aim { From = from, Ways = ways, Turn = turn, Reach = reach, Scene = Physics.defaultPhysicsScene, Things = Things, Commands = commands }.Schedule(count, 64);
                    var cast = RaycastCommand.ScheduleBatch(commands.GetSubArray(0, count * rays), hits.GetSubArray(0, count * rays), 512, aim);
                    new Count { Hits = hits, Commands = commands, Rays = rays, Reach = fading ? reach : float.PositiveInfinity, Lean = lean, Closed = closed }.Schedule(count, 64, cast).Complete();
                    NativeArray<float>.Copy(closed, 0, result, start, count);
                }
            }
            finally { ways.Dispose(); commands.Dispose(); hits.Dispose(); from.Dispose(); closed.Dispose(); }
            return result;
        }

        /// <summary>Whether anything stands within the reach of a square piece of the surface.</summary>
        public static bool Near(Vector3 middle, Vector3 away, float half, float reach) =>
            Physics.CheckBox(middle + away * (reach / 2 + .001f), new Vector3(half + reach, reach / 2, half + reach), Quaternion.FromToRotation(Vector3.up, away), 1 << Layer);

        /// <summary>Whether the surface is really there, close behind a point that floats over it. Its narrow joints count as surface: the ball does not fall into them.
        /// By a pipe that is one mesh with its wall the ball starts inside that mesh and finds nothing, there a ray does.</summary>
        public static bool Behind(Vector3 point, Vector3 away, float reach) =>
            Physics.SphereCast(point + away * .01f, .01f, -away, out _, reach, 1 << Layer | 1 << Ground) || Physics.Raycast(point, -away, reach, 1 << Layer | 1 << Ground);

        /// <summary>Takes the grain of the rays out.</summary>
        public static float[] Blur(float[] v, int width, int height)
        {
            float At(int x, int y) => v[Mathf.Clamp(y, 0, height - 1) * width + Mathf.Clamp(x, 0, width - 1)];
            var result = new float[v.Length];
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    result[y * width + x] = (At(x, y) * 4 + 2 * (At(x - 1, y) + At(x + 1, y) + At(x, y - 1) + At(x, y + 1)) + At(x - 1, y - 1) + At(x + 1, y - 1) + At(x - 1, y + 1) + At(x + 1, y + 1)) / 16;
            return result;
        }

        static GameObject Solid(MeshFilter part, int layer)
        {
            var copy = new GameObject(part.name) { layer = layer, hideFlags = HideFlags.HideAndDontSave };
            copy.transform.SetPositionAndRotation(part.transform.position, part.transform.rotation); copy.transform.localScale = part.transform.lossyScale;
            copy.AddComponent<MeshCollider>().sharedMesh = part.sharedMesh;
            return copy;
        }

        struct Aim : IJobParallelFor
        {
            [ReadOnly] public NativeArray<Vector3> From, Ways; public Quaternion Turn; public float Reach; public PhysicsScene Scene; public QueryParameters Things;
            [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<RaycastCommand> Commands;

            public void Execute(int i)
            {
                // every point turns the fan of its rays its own way, or the rays would draw their pattern
                var spin = Turn * Quaternion.AngleAxis(360 * Mathf.Repeat(i * .754877f, 1), Vector3.up);
                for (var r = 0; r < Ways.Length; r++) Commands[i * Ways.Length + r] = new RaycastCommand(Scene, From[i], spin * Ways[r], Things, Reach);
            }
        }

        struct Count : IJobParallelFor
        {
            [ReadOnly] public NativeArray<RaycastHit> Hits; [ReadOnly] public NativeArray<RaycastCommand> Commands; public int Rays; public float Reach, Lean; [WriteOnly] public NativeArray<float> Closed;

            public void Execute(int i)
            {
                float closed = 0, all = 0;
                for (var r = i * Rays; r < (i + 1) * Rays; r++)
                {
                    var counts = 1 + Lean * Commands[r].direction.y; counts *= counts; all += counts;
                    if (Hits[r].colliderEntityId != EntityId.None) closed += counts * (1 - Hits[r].distance / Reach);
                }
                Closed[i] = closed / all;
            }
        }
    }
}
