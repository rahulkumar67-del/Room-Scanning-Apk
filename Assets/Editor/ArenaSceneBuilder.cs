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
        public const string MrScenePath = SceneDir + "/Arena_MR.unity";
        public const string VrPreviewScenePath = SceneDir + "/Arena_VrPreview.unity";

        [MenuItem("Arena/Rebuild All Scenes")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(SceneDir);
            Directory.CreateDirectory(MaterialDir);
            EnsureSurfaceMaterial();
            BuildSimScene();
            BuildVrPreviewScene();
            BuildMrScene();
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

        /// <summary>
        /// The headset UI, mounted on a desktop body so it can be looked at.
        ///
        /// The wrist and head canvases are the ones that cannot be judged from the
        /// simulator's screen layout, and they are precisely the ones I cannot put on a
        /// headset to check. This scene mounts the identical VR canvases on the desktop
        /// rig's stand-in hand and eye transforms, so the composition, type sizes and
        /// legibility are all inspectable - and screenshotable - without hardware.
        ///
        /// It is a preview of the layout, not of the passthrough: it will not tell me how
        /// the panel reads against a real sofa. It does tell me whether the wrist readout
        /// is the right size and whether the head cues sit where they should.
        /// </summary>
        [MenuItem("Arena/Rebuild VR Preview Scene")]
        public static void BuildVrPreviewScene()
        {
            Directory.CreateDirectory(SceneDir);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            CreateLighting();
            var rigGo = CreatePlayerRig();
            var rig = rigGo.GetComponent<DesktopRig>();

            // The rig builds its hand transforms in Awake, so create them here too or
            // there is nothing to parent the wrist canvas to at edit time.
            var leftHand = new GameObject("LeftHand");
            leftHand.transform.SetParent(rigGo.transform, false);
            var rightHand = new GameObject("RightHand");
            rightHand.transform.SetParent(rigGo.transform, false);

            var eye = rigGo.transform.Find("Eye");

            var go = new GameObject("ArenaSim");
            var boot = go.AddComponent<ArenaSimBootstrap>();
            boot.Preset = SimRoomPreset.OpenPlan;
            boot.ShowOverlay = false;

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

            // Identical construction to the MR scene, on stand-in transforms.
            var panel = Arena.Ui.UiBuilder.WorldCanvas("UI", null, new Vector2(1.6f, 1.1f));
            panel.transform.position = new Vector3(0f, 1.35f, 1.6f);
            var ui = panel.gameObject.AddComponent<Arena.Ui.ArenaUiRoot>();
            ui.Match = match;
            ui.Layout = Arena.Ui.HudLayout.Vr;
            ui.StartHint = "PULL A TRIGGER TO BEGIN";
            ui.RestartHint = "PULL A TRIGGER TO RUN IT AGAIN";

            var wrist = Arena.Ui.UiBuilder.WorldCanvas(
                "WristHud", leftHand.transform, new Vector2(0.19f, 0.15f), pixelsPerMetre: 2200f);
            wrist.transform.localPosition = new Vector3(0.02f, 0.03f, -0.04f);
            wrist.transform.localRotation = Quaternion.Euler(50f, 12f, 0f);
            ui.WristCanvas = wrist.transform;

            var headCues = Arena.Ui.UiBuilder.WorldCanvas(
                "HeadCues", eye, new Vector2(2.2f, 1.4f), pixelsPerMetre: 620f);
            headCues.transform.localPosition = new Vector3(0f, 0f, 2.0f);
            headCues.transform.localRotation = Quaternion.identity;
            ui.HeadCanvas = headCues.transform;

            go.AddComponent<ScreenshotAgent>();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, VrPreviewScenePath);
            RegisterInBuildSettings(VrPreviewScenePath);

            Debug.Log("[Arena] Built " + VrPreviewScenePath);
        }

        /// <summary>
        /// Builds the headset scene. Structurally the twin of the simulator scene: same
        /// MatchRunner, same materials, different body and a real room instead of a
        /// procedural one.
        /// </summary>
        [MenuItem("Arena/Rebuild MR Scene")]
        public static void BuildMrScene()
        {
            Directory.CreateDirectory(SceneDir);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Passthrough supplies the room's light; a directional lamp only makes the
            // virtual pieces look like they belong to a different building.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.57f, 0.62f);

            var rigGo = BuildOvrRig(out var rig);

            var arena = new GameObject("Arena");

            var matchGo = new GameObject("Match");
            matchGo.transform.SetParent(arena.transform, false);
            var match = matchGo.AddComponent<Arena.Game.MatchRunner>();
            match.EnemyMaterial = EnsureUnlitMaterial("EnemySurface");
            match.SupplyMaterial = EnsureUnlitMaterial("SupplySurface");
            match.SoloRun = true;

            var meshGo = new GameObject("RoomCollision");
            meshGo.transform.SetParent(arena.transform, false);
            var mesh = meshGo.AddComponent<Arena.XR.Meta.RoomEffectMesh>();
            mesh.OcclusionMaterial = EnsureOcclusionMaterial();

            // A world-space panel rather than a screen overlay. A canvas locked to the
            // face is genuinely uncomfortable to read in a headset and permanently
            // occludes part of the room the player needs to see and move around in.
            var canvas = Arena.Ui.UiBuilder.WorldCanvas("UI", null, new Vector2(1.6f, 1.1f));
            canvas.transform.position = new Vector3(0f, 1.35f, 1.6f);
            var ui = canvas.gameObject.AddComponent<Arena.Ui.ArenaUiRoot>();
            ui.Match = match;
            ui.Layout = Arena.Ui.HudLayout.Vr;
            ui.StartHint = "PULL A TRIGGER TO BEGIN";
            ui.RestartHint = "PULL A TRIGGER TO RUN IT AGAIN";

            // The readout rides on the off hand, so it is always with the player rather
            // than stranded on a panel they have walked away from. A high pixel density
            // keeps the type crisp on a panel this physically small.
            var wrist = Arena.Ui.UiBuilder.WorldCanvas(
                "WristHud", rig.LeftHand, new Vector2(0.19f, 0.15f), pixelsPerMetre: 2200f);
            wrist.transform.localPosition = new Vector3(0.02f, 0.03f, -0.04f);
            wrist.transform.localRotation = Quaternion.Euler(50f, 12f, 0f);
            ui.WristCanvas = wrist.transform;

            // Head-referenced, and empty almost all the time: only the cover cue, the
            // damage direction and a score toast are allowed this close to the eyes.
            var headCues = Arena.Ui.UiBuilder.WorldCanvas(
                "HeadCues", rig.CenterEye, new Vector2(2.2f, 1.4f), pixelsPerMetre: 620f);
            headCues.transform.localPosition = new Vector3(0f, 0f, 2.0f);
            headCues.transform.localRotation = Quaternion.identity;
            ui.HeadCanvas = headCues.transform;

            var bootGo = new GameObject("MrBootstrap");
            bootGo.transform.SetParent(arena.transform, false);
            var boot = bootGo.AddComponent<Arena.XR.Meta.ArenaMrBootstrap>();
            boot.Rig = rig;
            boot.Match = match;
            boot.EffectMesh = mesh;
            boot.Ui = ui;
            boot.UiPanel = canvas.transform;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, MrScenePath);
            RegisterInBuildSettings(MrScenePath);

            Debug.Log("[Arena] Built " + MrScenePath +
                      (rig.CenterEye != null ? " (OVRCameraRig wired)" : " (plain camera fallback)"));
        }

        /// <summary>
        /// Adds Meta's camera rig if the SDK is present, and falls back to a plain camera
        /// if not, so the scene can still be generated and opened on a machine without the
        /// XR packages resolved.
        /// </summary>
        static GameObject BuildOvrRig(out Arena.XR.Meta.MetaPlayerRig rig)
        {
            var root = new GameObject("PlayerRig");
            rig = root.AddComponent<Arena.XR.Meta.MetaPlayerRig>();

            var ovrType = System.Type.GetType("OVRCameraRig, Oculus.VR");
            if (ovrType != null)
            {
                var ovrGo = new GameObject("OVRCameraRig");
                ovrGo.transform.SetParent(root.transform, false);
                var ovrRig = ovrGo.AddComponent(ovrType);

                // OVRManager owns passthrough and the tracking origin.
                var managerType = System.Type.GetType("OVRManager, Oculus.VR");
                if (managerType != null) ovrGo.AddComponent(managerType);

                // OVRCameraRig builds its anchors in Awake, which has not run in the
                // Editor, so the transforms are created here to be wired now.
                var tracking = new GameObject("TrackingSpace");
                tracking.transform.SetParent(ovrGo.transform, false);

                var eye = new GameObject("CenterEyeAnchor");
                eye.transform.SetParent(tracking.transform, false);
                eye.transform.localPosition = Vector3.up * 1.6f;
                var cam = eye.AddComponent<Camera>();
                cam.nearClipPlane = 0.02f;
                cam.farClipPlane = 60f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.clear;   // let passthrough show through
                eye.tag = "MainCamera";
                eye.AddComponent<AudioListener>();

                var left = new GameObject("LeftHandAnchor");
                left.transform.SetParent(tracking.transform, false);
                var right = new GameObject("RightHandAnchor");
                right.transform.SetParent(tracking.transform, false);

                rig.CenterEye = eye.transform;
                rig.LeftHand = left.transform;
                rig.RightHand = right.transform;

                if (ovrRig != null) { /* anchors are resolved by OVRCameraRig at runtime */ }
                return root;
            }

            var fallbackEye = new GameObject("CenterEyeAnchor");
            fallbackEye.transform.SetParent(root.transform, false);
            fallbackEye.transform.localPosition = Vector3.up * 1.6f;
            var fallbackCam = fallbackEye.AddComponent<Camera>();
            fallbackCam.nearClipPlane = 0.02f;
            fallbackEye.tag = "MainCamera";
            fallbackEye.AddComponent<AudioListener>();
            rig.CenterEye = fallbackEye.transform;
            return root;
        }

        /// <summary>
        /// Depth-only material: writes depth, paints no colour. That is what makes a
        /// virtual enemy disappear correctly behind a real sofa while the passthrough
        /// image of the sofa stays untouched.
        /// </summary>
        static Material EnsureOcclusionMaterial()
        {
            const string path = MaterialDir + "/RoomOcclusion.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            var shader = Shader.Find("Arena/DepthOnly");
            if (shader == null)
            {
                Debug.LogWarning("[Arena] Arena/DepthOnly shader missing; room will not occlude.");
                return null;
            }

            var mat = new Material(shader) { name = "RoomOcclusion" };
            Directory.CreateDirectory(MaterialDir);
            AssetDatabase.CreateAsset(mat, path);
            Debug.Log("[Arena] Created " + path);
            return mat;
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

            // Screen-space UI on the desktop. On a headset this becomes a world panel;
            // the screens themselves are identical.
            var canvas = Arena.Ui.UiBuilder.ScreenCanvas("UI", null);
            var ui = canvas.gameObject.AddComponent<Arena.Ui.ArenaUiRoot>();
            ui.Match = match;
            ui.StartHint = "PRESS SPACE TO BEGIN";
            ui.RestartHint = "PRESS SPACE TO RUN IT AGAIN";

            // Capture harness, inert unless -arena-shots is passed.
            go.AddComponent<ScreenshotAgent>();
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
