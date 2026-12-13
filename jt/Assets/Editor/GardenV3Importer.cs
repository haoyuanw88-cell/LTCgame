using UnityEditor;
using UnityEngine;

public sealed class GardenV3Importer : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if(!assetPath.StartsWith("Assets/Resources/GardenV3/") && !assetPath.StartsWith("Assets/new LTC/遊戲素材/花園UI素材庫/"))return;
        var importer=(TextureImporter)assetImporter;
        importer.textureType=TextureImporterType.Sprite;
        importer.spriteImportMode=SpriteImportMode.Single;
        importer.alphaIsTransparency=true;
        importer.mipmapEnabled=false;
        importer.maxTextureSize=4096;
        importer.textureCompression=TextureImporterCompression.Uncompressed;
        importer.spritePixelsPerUnit=100;
    }
    [MenuItem("LTC/Garden/Reimport UI assets")]
    static void Reimport()
    {
        foreach(string name in new[]{"cream","green","ball","panel"})
            AssetDatabase.ImportAsset("Assets/Resources/GardenV3/"+name+".png",ImportAssetOptions.ForceUpdate);
    }
}
