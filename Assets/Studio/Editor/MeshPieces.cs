using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Studio
{
    /// <summary>What of a mesh hangs together: corners that share a place belong to one piece, and so do the corners of a triangle.</summary>
    static class MeshPieces
    {
        /// <summary>For every point the number of its piece. The points are in metres.</summary>
        public static int[] Of(Vector3[] points, IEnumerable<int[]> triangles)
        {
            var piece = new int[points.Length]; var places = new Dictionary<Vector3Int, int>();
            for (var i = 0; i < piece.Length; i++) { var place = Vector3Int.RoundToInt(points[i] * 20000); if (!places.TryGetValue(place, out piece[i])) places[place] = piece[i] = i; }
            int Root(int i) { while (piece[i] != i) i = piece[i] = piece[piece[i]]; return i; }
            foreach (var t in triangles) for (var i = 0; i < t.Length; i += 3) { piece[Root(t[i])] = Root(t[i + 1]); piece[Root(t[i])] = Root(t[i + 2]); }
            return Enumerable.Range(0, piece.Length).Select(Root).ToArray();
        }
    }
}
