using System.IO;
using UnityEditor;
using UnityEditor.Rendering.Universal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Arena.EditorTools
{
    /// <summary>
    /// Creates the Universal Render Pipeline asset and assigns it.
    ///
    /// Installing the URP package does not switch the project to URP - it only makes the
    /// shaders available. Until a pipeline asset is assigned in Graphics Settings, every
    /// URP material renders as missing-shader magenta: the room, the enemies, and every
    /// UI panel. Nothing in the build log says a word about it, and the game runs
    /// perfectly happily, which is precisely why it survived several builds here before a
    /// screenshot caught it.
    ///
    ///   Unity.exe -batchmode -quit -executeMethod Arena.EditorTools.ArenaRenderPipelineSetup.Configure
    /// </summary>
    public static class ArenaRenderPipelineSetup
    {
        const string SettingsDir = "Assets/Settings";
        const string PipelinePath = SettingsDir + "/ArenaRenderPipeline.asset";
        const string RendererPath = SettingsDir + "/ArenaRenderer.asset";

        [MenuItem("Arena/Configure Render Pipeline")]
        public static void Configure()
        {
            Directory.CreateDirectory(SettingsDir);

            var renderer = LoadOrCreateRenderer();
            var pipeline = LoadOrCreatePipeline(renderer);

            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;

            // Every quality level, not just the active one: a build can select a
            // different level than the Editor was last using and silently fall back to
            // the built-in pipeline.
            int original = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, applyExpensiveChanges: false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(original, applyExpensiveChanges: false);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[Arena] Render pipeline assigned: " + AssetDatabase.GetAssetPath(pipeline));
        }

        static UniversalRendererData LoadOrCreateRenderer()
        {
            var existing = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (existing != null) return existing;

            var data = ScriptableObject.CreateInstance<UniversalRendererData>();
            data.name = "ArenaRenderer";

            AssetDatabase.CreateAsset(data, RendererPath);
            Debug.Log("[Arena] Created " + RendererPath);
            return data;
        }

        static UniversalRenderPipelineAsset LoadOrCreatePipeline(UniversalRendererData renderer)
        {
            var existing = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (existing != null) return existing;

            var pipeline = UniversalRenderPipelineAsset.Create(renderer);
            pipeline.name = "ArenaRenderPipeline";

            // Standalone-headset budget. No realtime shadow cascades, modest shadow
            // distance, MSAA for edge quality on thin emissive geometry.
            pipeline.msaaSampleCount = 4;
            pipeline.shadowDistance = 12f;
            pipeline.supportsCameraDepthTexture = true;   // the room occlusion pass needs it
            pipeline.supportsCameraOpaqueTexture = false;

            AssetDatabase.CreateAsset(pipeline, PipelinePath);
            Debug.Log("[Arena] Created " + PipelinePath);
            return pipeline;
        }
    }
}
