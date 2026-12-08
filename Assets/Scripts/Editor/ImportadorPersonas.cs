#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Configura la importación de los modelos de personas (Assets/Resources/Personas/*.fbx):
/// animación Legacy (la reproduce <see cref="PersonaAnimada"/> sin Animator Controller),
/// escala 1 = 1 metro y ejes de Blender convertidos.
/// </summary>
public class ImportadorPersonas : AssetPostprocessor
{
    const string Carpeta = "Resources/Personas/";

    static bool EsPersona(string ruta) => ruta.Replace(System.IO.Path.DirectorySeparatorChar, '/').Contains(Carpeta) && ruta.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase);

    void OnPreprocessModel()
    {
        if (!EsPersona(assetPath)) return;
        ModelImporter mi = (ModelImporter)assetImporter;
        mi.globalScale = 1f;
        mi.useFileScale = true;
        mi.bakeAxisConversion = true;
        mi.importBlendShapes = false;
        mi.importCameras = false;
        mi.importLights = false;
        mi.isReadable = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        mi.animationType = ModelImporterAnimationType.Legacy;
        mi.generateAnimations = ModelImporterGenerateAnimations.GenerateAnimations;
        mi.importAnimation = true;
        mi.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
    }

    [MenuItem("FICCT/Reimportar modelos de personas")]
    static void Reimportar()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Resources/Personas" }))
        {
            string ruta = AssetDatabase.GUIDToAssetPath(guid);
            AssetDatabase.ImportAsset(ruta, ImportAssetOptions.ForceUpdate);
            Debug.Log("Reimportado: " + ruta);
        }
    }

    // Si los FBX se importaron antes de que este script existiera, se reimportan una vez.
    [InitializeOnLoadMethod]
    static void RevisarAlCargar()
    {
        EditorApplication.delayCall += () =>
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Resources/Personas" }))
            {
                string ruta = AssetDatabase.GUIDToAssetPath(guid);
                ModelImporter mi = AssetImporter.GetAtPath(ruta) as ModelImporter;
                if (mi != null && mi.animationType != ModelImporterAnimationType.Legacy)
                {
                    AssetDatabase.ImportAsset(ruta, ImportAssetOptions.ForceUpdate);
                    Debug.Log("ImportadorPersonas: reimportado como Legacy " + ruta);
                }
            }
        };
    }
}
#endif
