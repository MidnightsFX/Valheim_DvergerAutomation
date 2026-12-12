using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// Builds the "automation" asset bundle into AssetBundles/StandaloneWindows, where the mod's PreBuild
/// step copies it from - the same output the AssetBundle Browser produces, with its default standard
/// (LZMA) compression. A menu item, and callable from the command line:
///
///   Unity.exe -batchmode -quit -projectPath DvergerAutomationUnity -executeMethod BuildAutomationBundle.Build
/// </summary>
public static class BuildAutomationBundle {
    private const string OutputDir = "AssetBundles/StandaloneWindows";
    private const string MockPrefix = "JVLmock_";

    [MenuItem("DvergerAutomation/Build Asset Bundle")]
    public static void Build() {
        CheckShaders();
        Directory.CreateDirectory(OutputDir);
        AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(OutputDir, BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows);
        if (manifest == null) {
            Debug.LogError("[Bundle] build failed - see the log above.");
            return;
        }
        foreach (string bundle in manifest.GetAllAssetBundles()) {
            Debug.Log("[Bundle] built " + Path.Combine(OutputDir, bundle));
        }
    }

    // A real shader in the bundle is compiled for Windows' Direct3D only: it looks right here and wrong on a Mac or
    // under Vulkan. Every material has to use a placeholder, which the mod swaps for the game's own shader.
    private static void CheckShaders() {
        foreach (string bundle in AssetDatabase.GetAllAssetBundleNames()) {
            foreach (string path in AssetDatabase.GetAssetPathsFromAssetBundle(bundle)) {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) { continue; }
                foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true)) {
                    foreach (Material material in renderer.sharedMaterials) {
                        if (material == null || material.name.StartsWith(MockPrefix) || material.shader.name.StartsWith(MockPrefix)) { continue; }
                        throw new BuildFailedException($"[Bundle] {path}: '{renderer.name}' uses {material.name}, whose shader '{material.shader.name}' is not a {MockPrefix} placeholder.");
                    }
                }
            }
        }
    }
}
