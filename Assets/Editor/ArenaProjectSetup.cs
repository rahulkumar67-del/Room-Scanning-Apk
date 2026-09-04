using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.XR.Management;

namespace Arena.EditorTools
{
    /// <summary>
    /// Configures the Meta-specific project settings the Quest build needs.
    ///
    /// Done in code rather than clicked into inspectors so a fresh clone produces a
    /// working APK without a setup checklist, and so the settings are reviewable in a
    /// diff. Without scene support declared here the app builds and installs happily and
    /// then cannot read the user's room at runtime - a failure that only shows up on the
    /// headset, which is the worst place to discover it.
    ///
    ///   Unity.exe -batchmode -quit -executeMethod Arena.EditorTools.ArenaProjectSetup.Configure
    /// </summary>
    public static class ArenaProjectSetup
    {
        const string OculusLoader = "Unity.XR.Oculus.OculusLoader";

        [MenuItem("Arena/Configure Quest Project Settings")]
        public static void Configure()
        {
            ImportTextMeshProEssentials();
            ConfigureXrLoader();
            ConfigureMetaFeatures();
        }

        /// <summary>
        /// Imports the TextMeshPro runtime resources.
        ///
        /// TMP ships its default font atlas and shaders inside a .unitypackage that the
        /// Editor normally offers to import through a dialog on first use. In a headless
        /// build that dialog never appears, so every TMP label renders as nothing at all -
        /// a blank UI with no error. Importing it here keeps the whole setup one command.
        /// </summary>
        [MenuItem("Arena/Import TextMeshPro Essentials")]
        public static void ImportTextMeshProEssentials()
        {
            if (AssetDatabase.IsValidFolder("Assets/TextMesh Pro"))
            {
                Debug.Log("[Arena] TextMeshPro essentials already present.");
                return;
            }

            // Both AssetDatabase.ImportPackage and TMP's own ImportResources are
            // asynchronous: they return immediately and a batch process with -quit exits
            // before a single asset is written, having cheerfully reported success. The
            // resources are therefore committed to the repository, and Tools/import-tmp.sh
            // rebuilds them from the package if they ever go missing.
            Debug.LogError(
                "[Arena] TextMeshPro essentials are missing from Assets/TextMesh Pro. " +
                "Run Tools/import-tmp.sh (or restore them from git) - every UI label " +
                "renders blank without them.");
        }

        /// <summary>
        /// Enables the Oculus XR loader for Android.
        ///
        /// Without this the APK builds and installs perfectly and then runs as a flat
        /// phone app inside the headset - no stereo, no tracking, no passthrough. It is
        /// a silent failure with no error anywhere in the build log, so it is set here
        /// rather than left to a checkbox someone has to remember.
        /// </summary>
        static void ConfigureXrLoader()
        {
            var settings = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(
                BuildTargetGroup.Android);

            if (settings == null)
            {
                // No per-target settings exist yet; create them.
                EditorBuildSettings.TryGetConfigObject(
                    XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);

                if (perTarget == null)
                {
                    Debug.LogWarning(
                        "[Arena] XR Management has no settings object yet. Open " +
                        "Project Settings > XR Plug-in Management once, then re-run this.");
                    return;
                }

                perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
                settings = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(
                    BuildTargetGroup.Android);
            }

            if (settings == null || settings.Manager == null)
            {
                Debug.LogError("[Arena] Could not create Android XR settings.");
                return;
            }

            settings.InitManagerOnStart = true;

            if (XRPackageMetadataStore.IsLoaderAssigned(OculusLoader, BuildTargetGroup.Android))
            {
                Debug.Log("[Arena] Oculus XR loader already assigned for Android.");
                return;
            }

            if (XRPackageMetadataStore.AssignLoader(settings.Manager, OculusLoader, BuildTargetGroup.Android))
                Debug.Log("[Arena] Assigned Oculus XR loader for Android.");
            else
                Debug.LogError("[Arena] Failed to assign the Oculus XR loader - is com.unity.xr.oculus installed?");
        }

        static void ConfigureMetaFeatures()
        {
#if ARENA_HAS_META_CORE
            var config = OVRProjectConfig.CachedProjectConfig;
            if (config == null)
            {
                Debug.LogError("[Arena] No OVRProjectConfig found.");
                return;
            }

            // Quest 3 and 3S only: colour passthrough, scene mesh and depth all assumed.
            config.targetDeviceTypes = new System.Collections.Generic.List<OVRProjectConfig.DeviceType>
            {
                OVRProjectConfig.DeviceType.Quest3,
                OVRProjectConfig.DeviceType.Quest3S,
            };

            // Required, not Supported: without a room scan there is no game, so the app
            // should say so up front rather than launch into an empty arena.
            config.sceneSupport = OVRProjectConfig.FeatureSupport.Required;
            config.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;

            // Passthrough is the whole point - the room must be visible.
            config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
            config.insightPassthroughEnabled = true;

            // Controllers only. Hand tracking loses fast motion to blur and occlusion at
            // exactly the moment a punch lands, and it cannot deliver impact haptics.
            config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersOnly;

            config.focusAware = true;

            OVRProjectConfig.CommitProjectConfig(config);
            Debug.Log("[Arena] OVRProjectConfig set: Quest3/3S, scene Required, " +
                      "anchors on, passthrough Required, controllers only.");
#else
            Debug.LogWarning("[Arena] Meta XR Core SDK not present; skipping Quest configuration.");
#endif
            AssetDatabase.SaveAssets();
        }
    }
}
