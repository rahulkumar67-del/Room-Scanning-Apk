# Setup, and what I can do about graphics

Two things in one document: everything needed to get this running from a clean
clone, and an honest account of how far the visuals can go — what I can build
myself, what needs you to buy or make something, and what is simply not worth
doing yet.

---

## Part 1 — Setup

### What you need installed

| | Version | Notes |
|---|---|---|
| Unity | **6000.0.68f1** | Exact version matters; the Meta SDK requires ≥ 6000.0.66f2 |
| Unity Android module | with SDK + NDK + OpenJDK | Tick all three in Unity Hub when adding the module |
| Node.js | any recent | Only for the test-result parser in `Tools/` |
| Git Bash | — | For `Tools/*.sh`. PowerShell scripts are provided too |

Everything else — Meta XR SDK, URP, TextMeshPro, the Oculus XR plugin — resolves
automatically from `Packages/manifest.json`. Meta's packages come from their own
registry (`npm.developer.oculus.com`), already configured as a scoped registry.
No Asset Store login, no Package Manager clicking.

### From a clean clone

```bash
git clone https://github.com/rahulkumar67-del/Room-Scanning-Apk
cd Room-Scanning-Apk

UNITY="C:/Program Files/Unity/Hub/Editor/6000.0.68f1/Editor/Unity.exe"

# 1. Let Unity resolve packages (first run downloads ~1 GB of Meta SDK, be patient)
"$UNITY" -projectPath . -batchmode -quit -nographics -logFile Logs/resolve.log

# 2. Render pipeline. WITHOUT THIS EVERYTHING RENDERS MAGENTA - see the note below
"$UNITY" -projectPath . -batchmode -quit -nographics \
  -executeMethod Arena.EditorTools.ArenaRenderPipelineSetup.Configure

# 3. Quest settings: XR loader, scene permission, passthrough, target devices
"$UNITY" -projectPath . -batchmode -quit -nographics \
  -executeMethod Arena.EditorTools.ArenaProjectSetup.Configure

# 4. Generate all three scenes from code (simulator, VR preview, headset)
"$UNITY" -projectPath . -batchmode -quit -nographics \
  -executeMethod Arena.EditorTools.ArenaSceneBuilder.BuildAll
```

> **The magenta trap.** Installing the URP package makes its shaders available;
> it does **not** switch the project to URP. Until a pipeline asset is assigned in
> Graphics Settings, every URP material renders as missing-shader magenta — the
> room, the enemies, all UI panels. Nothing in any build log mentions it and the
> game runs perfectly happily. This project shipped five builds in that state
> before a screenshot caught it. Step 2 is not optional.

If `Assets/TextMesh Pro` is ever missing, run `Tools/import-tmp.sh`. TMP's font
atlas lives in a `.unitypackage` that Unity normally offers through a first-run
dialog; both its importer and `AssetDatabase.ImportPackage` are asynchronous, so
a headless run exits before writing anything and reports success having imported
nothing. The script unpacks it directly.

### Build and run

```bash
# Desktop simulator - no headset required
"$UNITY" -projectPath . -batchmode -executeMethod Arena.EditorTools.ArenaBuild.Windows
Builds/Windows/LivingRoomArena.exe

# Quest APK  (~6 min on a warm IL2CPP cache, ~15 cold)
./Tools/build-apk.ps1
./Tools/install-apk.ps1
```

### Controls

**Desktop** — `WASD` walk · mouse look · `LMB` shoot · `Ctrl` crouch ·
`F`/`R` punch · `E` grab cache · `Space` start · `Tab` difficulty · `1`–`9` room

**Quest** — walk in your actual room · right trigger shoot · swing a controller
to punch · reach out and hold on a cache to restock. No stick locomotion of any
kind, deliberately.

### Verifying

```bash
# 169 headless tests
"$UNITY" -projectPath . -batchmode -runTests -testPlatform EditMode -testResults r.xml
node Tools/parse-tests.cjs r.xml

# Play the whole loop unattended and print what happened
Builds/Windows/LivingRoomArena.exe -arena-soak -logFile soak.log

# Walk every screen and capture a PNG of each
Builds/Windows/LivingRoomArena.exe -arena-shots ./shots

# The headset layout, previewed without a headset
Builds/Windows/LivingRoomArena.exe -arena-vrpreview -arena-shots ./vrshots
```

The VR preview mounts the identical wrist and head canvases on the desktop rig's
stand-in hand and eye transforms. It previews the *layout*, not the passthrough:
it will not tell you how the panel reads against a real sofa, but it does tell you
whether the wrist readout is the right size and whether anything is drawing at
all. Every headset UI bug so far was found this way.

That last one matters more than it sounds. Tests and soak runs prove the game
does not crash; they say nothing about whether anything is legible or correctly
coloured. Every visual bug in this project so far was found by looking at a
captured frame, not by reading a log.

### What you still need to provide

| | For |
|---|---|
| Quest 3 in developer mode, USB debugging authorised | Running on hardware |
| A room scanned in Space Setup with furniture labelled | Running on hardware |
| Meta dev account, app on the dashboard, Shared Spatial Anchors enabled | Co-op (Phase 6) |
| Photon Fusion 2 account + App ID | Co-op (Phase 6) |
| A second Quest 3 | Actually validating co-op |

---

## Part 2 — Graphics: what I can and cannot do

You said simple cubes are fine for now. They are, and the current build uses
them. This section is so you know where the ceiling is when you want more.

### The short version

I can do **anything procedural or code-defined** to a genuinely high standard.
I cannot **author asset files** — models, textures, animations, audio — because
those are made in Blender, Substance and a DAW, not written.

That line is not about effort. It is about which things are text.

### What I can build well

| | Examples | Quality ceiling |
|---|---|---|
| **Shaders** | The depth-only occlusion shader already in the project. Dissolves, holograms, scanlines, force fields, glowing breach portals, silhouette-through-walls | High. HLSL is code |
| **Procedural geometry** | Generating meshes in C# — portals, debris, wireframe rooms, extruded floor outlines, tessellated shells | High |
| **VFX from primitives** | Muzzle flashes, tracers, impact sparks, breach cracks spreading across a wall, scorch decals. Particle systems configured in code | High |
| **Lighting and post** | URP volume profiles, bloom, vignette, colour grading, tone mapping, light cookies, muzzle flashes that light the room | High |
| **UI and typography** | The home/HUD/results screens. Layout, type scale, colour systems, motion | High — this is where design effort pays best |
| **Material and colour design** | Palettes, emissive schemes, anything readable against passthrough | High |
| **Animation by code** | Easing, procedural motion, shader-driven movement, hitstop, camera shake | Good |

### What I cannot do

| | Why | What to do instead |
|---|---|---|
| **3D models** | Made in Blender/Maya. I can generate primitives and procedural meshes, not sculpt a character | Buy from the Asset Store, or commission. I wire them in |
| **Textures** | Painted in Substance/Photoshop. I can write shaders that generate patterns procedurally | Buy, or use procedural shaders |
| **Rigged characters and animation clips** | Requires a rig and keyframes authored in a DAW | Mixamo is free and fine. I wire up the Animator |
| **Audio** | Sound design and recording | Freesound / Asset Store. I wire up the mixer, spatialisation and triggers |
| **Concept art** | Not code | — |

If you buy or commission assets, I integrate them: import settings, materials,
LODs, animator controllers, prefab wiring, performance budgets. The gap is
authoring the file, not using it.

### Where I would actually spend effort

Ranked by what changes the footage most per hour, for a concept piece meant for
social media:

1. **The breach effect.** A glowing crack spreading across the player's real wall
   before it shatters into a portal. Pure shader and procedural mesh work, no
   assets needed, and it is the single most shareable shot in the concept.
2. **Muzzle flash lighting the real room.** A one-frame point light. Trivially
   cheap, disproportionately convincing in passthrough.
3. **Bullet decals and scorch marks accumulating on real walls.** Projector-based,
   code-driven. Makes the room visibly carry the fight.
4. **Enemy silhouettes with emissive seams.** Low-poly forms I can generate, with
   a shader that reads cleanly against any living room. Avoids the uncanny scale
   problem realistic figures have in a real space.
5. **Post-processing pass.** Bloom on emissives, subtle grade. An hour of work,
   lifts everything.

Items 1–5 need no purchased assets and would take the visuals from "clearly a
prototype" to "clearly deliberate". Realistic enemy models are further down the
list than they feel, because in passthrough a stylised emissive form reads better
than a detailed one anyway — and it is much kinder to a 72 Hz standalone budget.

### The current look, and why

Cubes and capsules, unlit, colour-coded by role: red Crawler, magenta Striker,
blue Wisp. Rooms are flat-shaded boxes separated by value so cover reads at a
glance.

This is a deliberate placeholder, not a shrug. It costs nothing to render, so all
the frame budget is available for the mechanics; it is unambiguous when watching a
soak run whether an enemy is behind cover; and none of it needs replacing when
real art arrives, because everything is spawned through one factory and one
material.

### Performance budget for the Quest

Whatever the art becomes, the standalone headset sets these limits:

| | Target |
|---|---|
| Frame rate | 72 Hz (90 stretch) |
| Draw calls | < 120 |
| Triangles | < 150 k |
| Realtime lights | 1 directional + brief muzzle flashes |
| Shadows | Blob projectors, not shadow maps |
| Texture format | ASTC |
| Rendering | Single-pass instanced, MSAA 4×, foveated rendering level 2 |

The current build is far inside all of these. A purchased character pack is the
thing most likely to break them, so send me anything before it goes in and I will
check the budget rather than discovering it on device.
