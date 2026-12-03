using UnityEditor;

// FBX meshes from the ducksmashmesh repo: readable (outline flags are read at runtime), no materials (game uses the Toon shader)
public class MeshImportSettings : AssetPostprocessor
{
    static bool Ours(string p) => p.StartsWith("Assets/Resources/DuckMeshes/") || p.StartsWith("Assets/Resources/PropMeshes/")
                                  || p.StartsWith("Assets/Resources/BoardMeshes/") || p.StartsWith("Assets/Resources/ExtraMeshes/");
    void OnPreprocessModel()
    {
        if (!Ours(assetPath)) return;
        var mi = (ModelImporter)assetImporter;
        mi.isReadable = true;
        mi.materialImportMode = ModelImporterMaterialImportMode.None;
        mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None;
        mi.importCameras = false; mi.importLights = false;
    }
}
