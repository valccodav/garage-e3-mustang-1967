using UnityEditor;
using UnityEngine;

namespace Studio
{
    /// <summary>As the garage is imported, gives the near level of every prop a second set of UVs for the lightmaps, unless the model brings its own.</summary>
    sealed class LightmapUVs : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith("Assets/Garage_E3/")) return;
            UnwrapParam.SetDefaults(out var rule);
            rule.hardAngle = 75; rule.packMargin = 1f / 256;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (filter.name.EndsWith("_LOD0") && mesh.uv2.Length == 0 && !Unwrapping.GenerateSecondaryUVSet(mesh, rule)) context.LogImportWarning($"{filter.name}: no lightmap UVs");
                Close(mesh);
            }
        }

        /// <summary>A mesh that scripts may read is held in memory twice; nothing reads these once they are imported.</summary>
        public static void Close(Mesh mesh)
        {
            var data = new SerializedObject(mesh);
            data.FindProperty("m_IsReadable").boolValue = false;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
