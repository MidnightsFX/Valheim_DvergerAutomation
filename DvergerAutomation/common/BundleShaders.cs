using Jotunn.Managers;
using UnityEngine;

namespace DvergerAutomation {
    /// <summary>
    /// Puts the game's own shaders on the bundle's materials. The bundle only carries placeholders: a shader is
    /// compiled for the graphics APIs of the platform its bundle was built for, so one shipped in it would not draw
    /// on a Mac or under Vulkan.
    /// </summary>
    internal static class BundleShaders {
        private const string MockPrefix = "JVLmock_";

        /// <summary>
        /// Jotunn makes the same swap just after this runs, but setting a shader drops the material's own render
        /// queue and Jotunn does not put it back: see-through particles then draw among the solid objects, and cut
        /// holes in each other.
        /// </summary>
        internal static void UseGameShaders() {
            PrefabManager.OnVanillaPrefabsAvailable -= UseGameShaders;
            if (GUIManager.IsHeadless()) { return; }
            foreach (GameObject prefab in DvergerAutomation.EmbeddedResourceBundle.LoadAllAssets<GameObject>()) {
                foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(includeInactive: true)) {
                    foreach (Material material in renderer.sharedMaterials) { UseGameShader(material); }
                }
            }
        }

        private static void UseGameShader(Material material) {
            // A material that is itself a placeholder is replaced whole by Jotunn.
            if (material == null || material.name.StartsWith(MockPrefix) || !material.shader.name.StartsWith(MockPrefix)) { return; }
            string name = material.shader.name.Substring(MockPrefix.Length);
            Shader shader = PrefabManager.Cache.GetPrefab<Shader>(name);
            if (shader == null) {
                Logger.LogWarning($"{material.name}: the game has no shader file '{name}'; it will not look right.");
                return;
            }
            int queue = material.rawRenderQueue;
            material.shader = shader;
            material.renderQueue = queue;
        }
    }
}
