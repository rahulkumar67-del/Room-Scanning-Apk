using System.IO;
using Arena.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Arena.EditorTools
{
    /// <summary>
    /// Generates the project's scenes from code.
    ///
    /// Unity scenes are opaque binary-ish YAML that cannot be reviewed in a diff or
    /// rebuilt reliably by hand. Generating them means the scene is reproducible, the
    /// definition of it is readable C#, and a broken scene is fixed by re-running a
    /// command rather than by clicking around the hierarchy.
    ///
    /// Run from the menu, or headlessly:
    ///   Unity.exe -batchmode -quit -executeMethod Arena.EditorTools.ArenaSceneBuilder.BuildAll
    /// </summary>
    public static class ArenaSceneBuilder
    {
        const string SceneDir = "Assets/Arena/Scenes";
        const string MaterialDir = "Assets/Arena/Materials";
        const string SurfaceMaterialPath = MaterialDir + "/RoomSurface.mat";
        public const string SimScenePath = SceneDir + "/Arena_Sim.unity";

        [MenuItem("Arena/Rebuild All Scenes")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(SceneDir);
            Directory.CreateDirectory(MaterialDir);
            EnsureSurfaceMaterial();
            BuildSimScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Arena] Scene rebuild complete.");
        }

        /// <summary>
        /// Creates the material the room visualiser clones, as a real asset.
        ///
        /// This must be an asset the scene references. A material built at runtime from
        /// Shader.Find works in the Editor and silently returns null in a player, because
        /// URP shaders nothing references are stripped from the build.
        /// </summary>
        static Material EnsureSurfaceMaterial()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(SurfaceMaterialPath);
            if (existing != null) return existing;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                Debug.LogError("[Arena] URP Lit shader not found - is the render pipeline configured?");
                return null;
            }

            var mat = new Material(shader) { name = "RoomSurface" };
            Directory.CreateDirectory(MaterialDir);
            AssetDatabase.CreateAsset(mat, SurfaceMaterialPath);
            Debug.Log("[Arena] Created " + SurfaceMaterialPath);
            return mat;
        }

        /// <summary>
        /// Unlit material for enemies and pickups. Unlit on purpose: in passthrough these
        /// read against a real room whose lighting we do not control, and a lit shader
        /// makes them look like they are sitting under someone else's sun.
        /// </summary>
        static Material EnsureUnlitMaterial(string name)
        {
            string path = MaterialDir + "/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            var shader = Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                Debug.LogError("[Arena] No URP shader found for " + name);
                return null;
            }

            var mat = new Material(shader) { name = name };
            Directory.CreateDirectory(MaterialDir);
            AssetDatabase.CreateAsset(mat, path);
            Debug.Log("[Arena] Created " + path);
            return mat;
        }

        [MenuItem("Arena/Rebuild Simulator Scene")]
        public static void BuildSimScene()
        {
            Directory.CreateDirectory(SceneDir);

            var scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene, NewSceneMode.Single);

            CreateLighting();
            var rig = CreatePlayerRig();
            CreateBootstrap();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, SimScenePath);

            RegisterInBuildSettings(SimScenePath);
            Debug.Log("[Arena] Built " + SimScenePath + " (player rig at " + rig.transform.position + ")");
        }

        static void CreateLighting()
        {
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            // Flat, bright ambient so the stand-in room reads clearly without baking.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.45f, 0.52f);
            RenderSettings.ambientEquatorColor = new Color(0.30f, 0.32f, 0.36f);
            RenderSettings.ambientGroundColor = new Color(0.16f, 0.16f, 0.18f);
        }

        static GameObject CreatePlayerRig()
        {
            var rigGo = new GameObject("PlayerRig");
            rigGo.transform.position = new Vector3(0f, 0.05f, 0f);

            var cc = rigGo.AddComponent<CharacterController>();
            cc.height = 1.7f;
            cc.radius = 0.22f;
            cc.center = new Vector3(0f, 0.85f, 0f);
            cc.skinWidth = 0.02f;
            cc.stepOffset = 0.15f;

            var eyeGo = new GameObject("Eye");
            eyeGo.transform.SetParent(rigGo.transform, false);
            eyeGo.transform.localPosition = new Vector3(0f, 1.65f, 0f);

            var cam = eyeGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 60f;
            cam.fieldOfView = 75f;
            eyeGo.tag = "MainCamera";
            eyeGo.AddComponent<AudioListener>();

            rigGo.AddComponent<DesktopRig>();
            return rigGo;
        }

        static void CreateBootstrap()
        {
            var go = new GameObject("ArenaSim");
            var boot = go.AddComponent<ArenaSimBootstrap>();
            boot.Preset = SimRoomPreset.LivingRoom;
            boot.ShowOverlay = true;
            boot.ShowHud = true;

            var visGo = new GameObject("RoomVisualizer");
            visGo.transform.SetParent(go.transform, false);
            var vis = visGo.AddComponent<RoomVisualizer>();
            vis.SurfaceMaterial = EnsureSurfaceMaterial();

            var matchGo = new GameObject("Match");
            matchGo.transform.SetParent(go.transform, false);
            var match = matchGo.AddComponent<Arena.Game.MatchRunner>();
            match.EnemyMaterial = EnsureUnlitMaterial("EnemySurface");
            match.SupplyMaterial = EnsureUnlitMaterial("SupplySurface");
            match.SoloRun = true;
        }

        /// <summary>Adds the scene to Build Settings if it is not already there.</summary>
        static void RegisterInBuildSettings(string path)
        {
            var existing = EditorBuildSettings.scenes;
            foreach (var s in existing)
                if (s.path == path) return;

            var updated = new EditorBuildSettingsScene[existing.Length + 1];
            existing.CopyTo(updated, 0);
            updated[existing.Length] = new EditorBuildSettingsScene(path, true);
            EditorBuildSettings.scenes = updated;
        }
    }
}
