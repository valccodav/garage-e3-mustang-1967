using UnityEditor;

namespace Studio
{
    /// <summary>How the garage's textures and the models come in: one place, so that a fresh clone imports them the same way.</summary>
    sealed class ImportRules : AssetPostprocessor
    {
        const string Garage = "Assets/Garage_E3/";
        const string Car = "Assets/Car/";

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Garage + "Textures/")) return;
            var importer = (TextureImporter)assetImporter;
            var name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            importer.textureType = name.EndsWith("_Normal") ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = name.EndsWith("_BaseMap") || name.EndsWith("_Emissive");
            importer.alphaIsTransparency = false;
            importer.maxTextureSize = 4096;
            importer.anisoLevel = 8;
            // BC7: the mask maps carry four unrelated channels, which the cheaper format smears into each other
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
        }

        void OnPreprocessModel()
        {
            var garage = assetPath.StartsWith(Garage);
            if (!garage && !assetPath.StartsWith(Car)) return;
            var importer = (ModelImporter)assetImporter;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = garage ? ModelImporterTangents.Import : ModelImporterTangents.CalculateMikk;
            importer.preserveHierarchy = true;
            importer.isReadable = true;             // for RoundWheels and LightmapUVs, which close the meshes again
        }
    }
}
