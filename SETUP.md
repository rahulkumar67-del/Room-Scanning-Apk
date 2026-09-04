# Setup, content, and the graphics ceiling

Everything needed to get this running, everything you plug into Unity, how to put
your own characters and props in, and an honest account of how far the visuals
can go.

For how the code fits together, see **[ARCHITECTURE.md](ARCHITECTURE.md)**.

---

# Part 1 — Getting it running

## What to install

| | Version | Notes |
|---|---|---|
| **Unity** | **6000.0.68f1** | Exact version. The Meta SDK requires ≥ 6000.0.66f2 |
| **Android Build Support** | with **SDK + NDK + OpenJDK** | Tick all three sub-items in Unity Hub. Without them there is no APK |
| Node.js | any recent | Only for the test-result parser |
| Git Bash | — | For `Tools/*.sh`. PowerShell equivalents provided |

### Installing the Android module

Unity Hub → Installs → the ⚙ on `6000.0.68f1` → **Add modules** → tick:

- Android Build Support
  - OpenJDK
  - Android SDK & NDK Tools

The two sub-items are collapsed under the parent and easy to miss. Skip them and
the Editor opens fine while the APK build fails minutes in.

## What resolves automatically

Nothing below needs an Asset Store login or Package Manager clicking — it is all
declared in `Packages/manifest.json`:

| Package | Version | Why |
|---|---|---|
| `com.meta.xr.sdk.core` | 205.0.0 | OVRCameraRig, passthrough, controllers, haptics |
| `com.meta.xr.mrutilitykit` | 205.0.0 | The room scan (MRUK) |
| `com.meta.xr.sdk.interaction.ovr` | 205.0.0 | Pulled in by the SDK |
| `com.meta.xr.sdk.platform` | 205.0.0 | Entitlement; needed later for co-op |
| `com.unity.render-pipelines.universal` | 17.0.4 | URP |
| `com.unity.xr.oculus` | 4.5.1 | The XR loader. **Without it the app runs flat inside the headset** |
| `com.unity.ugui` | built-in | uGUI + TextMeshPro |
| `com.unity.inputsystem`, `com.unity.xr.management`, `com.unity.test-framework` | | |

Meta's packages come from their own registry, `https://npm.developer.oculus.com`,
already configured as a scoped registry. First resolve downloads ~1 GB — it looks
like a hang, it isn't.

## From a clean clone

```bash
git clone https://github.com/rahulkumar67-del/Room-Scanning-Apk
cd Room-Scanning-Apk

UNITY="C:/Program Files/Unity/Hub/Editor/6000.0.68f1/Editor/Unity.exe"

# 1. Resolve packages (slow first time)
"$UNITY" -projectPath . -batchmode -quit -nographics -logFile Logs/resolve.log

# 2. Render pipeline.  WITHOUT THIS EVERYTHING IS MAGENTA — see below
"$UNITY" -projectPath . -batchmode -quit -nographics \
  -executeMethod Arena.EditorTools.ArenaRenderPipelineSetup.Configure

# 3. Quest settings: XR loader, scene permission, passthrough, target devices
"$UNITY" -projectPath . -batchmode -quit -nographics \
  -executeMethod Arena.EditorTools.ArenaProjectSetup.Configure

# 4. Generate all three scenes from code
"$UNITY" -projectPath . -batchmode -quit -nographics \
  -executeMethod Arena.EditorTools.ArenaSceneBuilder.BuildAll
```

With the Editor open, the **Arena** menu has all four as menu items.

> ### ⚠ The magenta trap
> Installing the URP package makes its shaders *available*; it does **not** switch
> the project to URP. Until a pipeline asset is assigned in Graphics Settings,
> every URP material renders as missing-shader magenta — the room, the enemies,
> every UI panel. Nothing in any build log mentions it and the game runs happily.
> This project shipped five builds in that state before a screenshot caught it.
> **Step 2 is not optional.**

If `Assets/TextMesh Pro` is ever missing, run `Tools/import-tmp.sh`. TMP's font
atlas lives in a `.unitypackage` Unity normally offers through a first-run dialog;
both its importer and `AssetDatabase.ImportPackage` are asynchronous, so a
headless run exits before writing anything and cheerfully reports success having
imported nothing. The script unpacks it directly.

## Project settings that matter

All set in code by `ArenaProjectSetup` and `ArenaBuild`, so a fresh clone is
correct without a checklist. Listed so you know what to check if something breaks:

| Setting | Value | Consequence if wrong |
|---|---|---|
| XR Plug-in Management → Android → **Oculus** | ticked | App runs as a flat window inside the headset |
| OVRProjectConfig → Target devices | Quest 3, Quest 3S | Refuses to install |
| OVRProjectConfig → **Scene Support** | **Required** | Cannot read the room; no game |
| OVRProjectConfig → Anchor Support | Enabled | Scene anchors unavailable |
| OVRProjectConfig → **Passthrough** | **Required** | Black void instead of your room |
| OVRProjectConfig → Hand Tracking | Controllers Only | Deliberate — see Part 3 |
| Player → Scripting Backend | IL2CPP | ARM64 unavailable |
| Player → Target Architecture | ARM64 | Quest refuses the APK |
| Player → Graphics API | Vulkan | Works but slower on GLES |
| Player → Minimum API Level | 32 | Quest 3 requires it |
| Player → Splash Screen | off | An unskippable black screen in VR |
| Graphics → Render Pipeline | `ArenaRenderPipeline` | Magenta |

## Building and running

```bash
# Desktop simulator — no headset
"$UNITY" -projectPath . -batchmode -executeMethod Arena.EditorTools.ArenaBuild.Windows
Builds/Windows/LivingRoomArena.exe

# Quest APK  (~3 min on a warm IL2CPP cache, ~15 cold)
./Tools/build-apk.ps1
./Tools/install-apk.ps1
```

## Getting it onto the Quest

1. Quest → Settings → System → **Developer** → Developer Mode **on**.
   Needs a free Meta developer account at `developer.oculus.com`, and you must
   create an "organisation" once before the toggle appears at all.
2. Plug in by USB-C.
3. **Put the headset on** — there is an *Allow USB debugging* prompt inside it
   that nothing on the PC tells you about.
4. `./Tools/install-apk.ps1`
5. Headset → Library → **Unknown Sources** → Living Room Arena

**Before first launch**, scan your room: Quest → Settings → Physical Space →
Space Setup, and **label the furniture** (sofa, table, storage). Unlabelled
furniture is invisible to the game — no cover, no ammo caches.

## Controls

**Desktop** — `WASD` walk · mouse look · `LMB` shoot · `Ctrl` crouch ·
`F`/`R` punch left/right · `E` grab cache · `Space` start · `Tab` difficulty ·
`1`–`9` swap room · `Esc` release cursor

**Quest** — walk in your real room · right trigger shoot · swing a controller to
punch · reach out and hold on a cache to restock · grip toggles difficulty at the
menu. No stick locomotion of any kind, deliberately.

## Verifying

```bash
# 169 headless tests, ~2 seconds
"$UNITY" -projectPath . -batchmode -runTests -testPlatform EditMode -testResults r.xml
node Tools/parse-tests.cjs r.xml

# Play the loop unattended and print what happened
Builds/Windows/LivingRoomArena.exe -arena-soak -logFile soak.log

# Capture a PNG of every screen
Builds/Windows/LivingRoomArena.exe -arena-shots ./shots

# The same for the HEADSET layout, without a headset
Builds/Windows/LivingRoomArena.exe -arena-vrpreview -arena-shots ./vrshots
```

The VR preview mounts the identical wrist and head canvases on the desktop rig's
stand-in hand and eye transforms. It previews the *layout*, not the passthrough:
it will not tell you how the panel reads against a real sofa, but it does tell you
whether the wrist readout is the right size and whether anything is drawing at all.

Tests and soak runs prove the game does not crash. They say nothing about whether
anything is legible or correctly coloured. **Every visual bug in this project so
far was found by looking at a captured frame, not by reading a log** — including
one where the entire game rendered magenta through five builds.

## Pulling your real room onto the PC

Play once on the headset, then:

```bash
./Tools/export-room.ps1        # adb pull scanned-room.json
```

Paste the contents into `ArenaSimBootstrap → Captured Room Json` and set
`Preset = CapturedJson`. You can now tune waves against the room you will
actually be demoing in, from a desktop.

---

# Part 2 — Adding characters, props and content

The project ships with placeholder cubes and capsules. Here is how to replace
them. **None of this requires editing code.**

## The principle: rig and visual are separate

Every enemy is built as two things:

```
Crawler (root)                  ← we build this, always
├── CapsuleCollider             ← what your shots hit
├── Rigidbody
├── Head          (empty)       ← headshot reference point
└── Visual                      ← YOUR MODEL GOES HERE (else a placeholder capsule)
```

The collider, `Head` marker and Rigidbody are constructed in code every spawn and
never come from an artist's file. Your model is purely cosmetic and parented
underneath. **A bought character therefore cannot break hit detection**, and does
not have to have been authored to any convention of ours.

Colliders that ship inside your prefab are stripped on spawn — otherwise the
player's raycast has several competing targets and the headshot test picks the
wrong one.

## Adding an enemy character — step by step

1. **Get a model.** Asset Store, Sketchfab, Mixamo (free, and rigged). FBX or
   glTF. Drag the folder into `Assets/Art/Enemies/`.

2. **Set the import settings.** Select the model → Inspector:
   - *Model* tab → Scale Factor: adjust to roughly the right size (table below)
   - *Rig* tab → Animation Type: **Humanoid** if rigged, else None
   - *Materials* tab → Material Creation Mode: Standard, Location: **Use External
     Materials**, then set every material's shader to **Universal Render
     Pipeline/Lit**. URP will not render Built-in shaders — they go magenta.

3. **Make a prefab.** Drag the model into an empty scene, add whatever you want
   on it, drag it back into `Assets/Art/Enemies/`. Delete it from the scene.

4. **Plug it in.** Open a scene, select **Arena → Match**, and in the Inspector:

   ```
   Match Runner
   └── Art (optional - leave empty for placeholder cubes)
       └── Enemy Prefabs        Size: 3
           ├── Element 0   Archetype: Crawler   Prefab: [your model]
           │               Scale: 1   Offset: (0,0,0)   Rotation Offset: (0,0,0)
           ├── Element 1   Archetype: Striker   Prefab: [your model]
           └── Element 2   Archetype: Wisp      Prefab: [your model]
   ```

5. **Fix the alignment.** Bought models arrive in every convention there is:
   - Sunk into the floor or floating → **Offset** (a small ±Y)
   - Facing backwards → **Rotation Offset** Y = 180
   - Wrong size → **Scale**

6. **Do not re-run the scene builder afterwards.** `ArenaSceneBuilder.BuildAll`
   regenerates the scenes from scratch and will wipe your assignments. Either
   assign prefabs and stop running the builder, or put the assignments into
   `ArenaSceneBuilder.cs` so they survive a rebuild. **The second is the durable
   option** and I can wire it for you.

### Target sizes

Match these or the game reads wrongly — a Crawler the size of a person is not a
Crawler.

| Archetype | Height | Notes |
|---|---|---|
| **Crawler** | ~0.35 m | Low, scuttling. Reads at ankle height |
| **Striker** | ~1.05 m | Upright, roughly a crouching human. It takes cover behind your sofa, so it must be shorter than one |
| **Wisp** | ~0.35 m | Hovers at 1.6–2.2 m. No legs — it never touches the floor |

Collider heights are fixed at 1.05 m (Striker) and 0.5 m (others), so a model much
taller than its collider will have shots pass through its head.

## Adding animation

If your model is rigged (Mixamo, or Humanoid-configured):

1. Add an **Animator** with a controller to your prefab
2. The agent states to drive from are `Emerging / Manoeuvring / Attacking /
   Suppressing / Retreating / Searching`, exposed on `EnemyAgent.DebugState`
3. **Currently nothing drives an Animator.** The placeholder shapes are moved by
   transform only. Ask me and I will add the parameter plumbing — roughly 30
   lines — but it has to exist before an Animator does anything.

## Adding a supply-cache prop

Same pattern, simpler:

```
Match Runner → Art → Supply Cache Prefab: [your model]
```

Keep it **under about 0.3 m**. Caches sit on real coffee tables and shelves; a
large prop swallows the surface it stands on. The pickup radius is 0.28 m
regardless of the visual, so an oversized model looks wrong when collected from
what appears to be inside it.

The placeholder includes a tall thin beacon so it can be found across a room. If
your prop has no equivalent, players will lose it — keep a beacon of some kind.

## Replacing materials and colours

| What | Where |
|---|---|
| Enemy placeholder tint | `MatchRunner.AttachPlaceholderVisual` — colour per archetype |
| Cache colour | `MatchRunner.BuildCacheBody` |
| Simulator room colours | `RoomVisualizer` — floor / wall / furniture, deliberately separated in value |
| **All UI colour and type** | `Assets/Arena/Ui/ArenaTheme.cs` — one file, everything |
| Room occlusion | `Assets/Arena/Materials/RoomOcclusion.mat` (depth-only) |

`ArenaTheme.cs` is the single place to restyle the whole interface. Change
`Accent` and every focus state, selected chip and cover cue changes with it.

## Adding audio

There is currently **no audio at all**. To add it:

1. Drop clips into `Assets/Audio/`
2. Set each to **3D** (Spatial Blend 1.0) — 2D audio in VR is disorienting
3. Hook points, all in `MatchRunner`:

| Moment | Method |
|---|---|
| Shot fired | `FireSidearm()` |
| Enemy hit / killed | `OnEnemyKilled()` |
| Melee impact | `TryMeleeHand()` |
| Player damaged | `OnEnemyAttack()` |
| Cache collected | `UpdateCaches()` |
| Wave start / clear | `UpdateWaves()` |

The melee one matters most. Impact needs haptic **and** sound **and** hitstop
landing together; the haptic is there and the other two are not, which is exactly
why punching currently feels thin.

## Adding a new room preset

`Assets/Arena/Sim/SyntheticRoomSource.cs`:

```csharp
public static ArenaRoom MyRoom()
{
    var room = Box("my-room", width: 5f, depth: 4f, height: 2.6f);
    room.Volumes = new[]
    {
        Volume(SurfaceKind.Couch,   new Vector3(-0.6f, 0.42f, -1.55f), new Vector3(2.1f, 0.84f, 0.9f)),
        Volume(SurfaceKind.Table,   new Vector3(-0.5f, 0.21f, -0.35f), new Vector3(1.1f, 0.42f, 0.6f)),
        Volume(SurfaceKind.Storage, new Vector3(2.05f, 0.6f,  0.9f),   new Vector3(0.4f, 1.2f, 1.6f)),
    };
    return room;
}
```

Then add it to `AllPresets()` and to the `SimRoomPreset` enum. Volumes are centre
plus *full* size, so a 0.84 m sofa has its centre at y = 0.42.

## Tuning the game

All in `Assets/Arena/Core`, all covered by tests that will tell you if you break
an invariant:

| Want to change | File |
|---|---|
| Enemy health, speed, damage, score | `Waves/EnemyArchetype.cs` |
| Wave size, pacing, concurrency | `Waves/WaveDirector.cs` |
| Medium vs Hard behaviour | `AI/DifficultyProfile.cs` |
| Ammo, damage, melee bands | `Combat/Weapons.cs` |
| Health segments and regen | `Combat/Health.cs` |
| Scoring and combos | `Combat/ScoreKeeper.cs` |
| Room size limits, melee gate | `Room/ValidationGate.cs` |

Run the tests after any change. Several encode deliberate design invariants: two
headshots kill a Crawler, a Striker survives more than three body shots so cover
keeps mattering, and Hard cannot drift into bullet-sponge territory.

---

# Part 3 — Graphics: what I can and cannot do

You said simple cubes are fine for now. They are, and the current build uses them.
This is so you know where the ceiling is.

## The short version

I can build **anything procedural or code-defined** to a high standard.
I cannot **author asset files** — models, textures, rigs, animation, audio —
because those are made in Blender, Substance and a DAW.

That line is not about effort. It is about which things are text.

## What I can build well

| | Examples |
|---|---|
| **Shaders** | The depth-only occlusion shader already here. Dissolves, holograms, scanlines, force fields, glowing breach portals, see-through-wall silhouettes. HLSL is code |
| **Procedural geometry** | Meshes generated in C# — portals, debris, wireframe rooms, extruded floor outlines |
| **VFX from primitives** | Muzzle flashes, tracers, sparks, cracks spreading across a wall, scorch decals. Particle systems configured in code |
| **Lighting and post** | URP volumes, bloom, vignette, colour grading, muzzle flashes that light the real room |
| **UI and typography** | The three screens. Layout, type scale, colour systems, motion |
| **Material and colour design** | Palettes and emissive schemes readable against passthrough |
| **Animation by code** | Easing, procedural motion, shader-driven movement, hitstop, camera shake |

## What I cannot do

| | What to do instead |
|---|---|
| **3D models** | Buy (Asset Store, Sketchfab) or commission. I wire them in |
| **Textures** | Buy, or I write a procedural shader instead |
| **Rigged characters and animation clips** | Mixamo is free and good. I wire up the Animator |
| **Audio** | Freesound / Asset Store. I wire up mixer, spatialisation and triggers |
| **Concept art** | — |

Integration is not the gap: import settings, materials, LODs, animator
controllers, prefab wiring and performance budgets are all things I do. Authoring
the file is the gap.

## Where I would actually spend effort

Ranked by change-in-footage per hour, for a concept piece meant for social media:

1. **The breach effect.** A glowing crack spreading across your real wall before
   it shatters into a portal. Pure shader and procedural mesh, no assets needed,
   and the single most shareable shot in the concept.
2. **Muzzle flash lighting the real room.** A one-frame point light. Trivial,
   disproportionately convincing in passthrough.
3. **Decals accumulating on real walls.** Projector-based, code-driven. Makes the
   room visibly carry the fight.
4. **Enemy silhouettes with emissive seams.** Low-poly forms I can generate, with
   a shader that reads against any living room.
5. **A post-processing pass.** Bloom on emissives, subtle grade. An hour, lifts
   everything.

All five need no purchased assets. Realistic enemy models are further down this
list than they feel: in passthrough a stylised emissive form reads *better* than
a detailed one, and it is far kinder to a 72 Hz standalone budget.

## The current look, and why

Cubes and capsules, colour-coded by role: red Crawler, magenta Striker, blue Wisp.
Rooms are flat-shaded boxes separated in value so cover reads at a glance.

Deliberate placeholder, not a shrug. It costs nothing to render, so the whole
frame budget is available for mechanics; it is unambiguous in a soak run whether
an enemy is behind cover; and none of it needs rewriting when real art arrives,
because everything spawns through one factory with a swappable visual.

## Performance budget

Whatever the art becomes, the standalone headset sets these:

| | Target |
|---|---|
| Frame rate | 72 Hz (90 stretch) |
| Draw calls | < 120 |
| Triangles | < 150 k total, < 8 k per enemy |
| Realtime lights | 1 directional + brief muzzle flashes |
| Shadows | Blob projectors, not shadow maps |
| Texture format | ASTC, ≤ 1024² per character |
| Rendering | Single-pass instanced, MSAA 4×, foveated level 2 |

The current build is far inside all of these. **A purchased character pack is the
thing most likely to break them** — a typical Asset Store "realistic" character is
40–80 k triangles with 4 k textures, roughly 10× the per-enemy budget. Send me
anything before it goes in and I will check it rather than us discovering it on
device.

---

# What you still need to provide

| | For |
|---|---|
| Quest 3 in developer mode, USB debugging authorised | Running on hardware |
| A room scanned in Space Setup, **furniture labelled** | Running on hardware |
| Meta dev account, app on the dashboard, Shared Spatial Anchors enabled | Co-op |
| Photon Fusion 2 account + App ID | Co-op |
| A second Quest 3 | Actually validating co-op |
| Models / audio, if you want them | Replacing the placeholders |
