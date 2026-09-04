# The Living Room Arena

A Quest 3 mixed-reality wave-defence game played inside your own scanned room.
Invaders breach your real walls; your real furniture is the only cover you get,
and it burns through.

Built on Unity 6000.0.68f1, URP, Meta XR SDK 205.0.0.

**[SETUP.md](SETUP.md)** — install, build, sideload, and how to add your own
characters, props and audio.  
**[ARCHITECTURE.md](ARCHITECTURE.md)** — every file, what it does, how they connect.  
**[AI.md](AI.md)** — how the enemies think, and what separates Medium from Hard.

---

## The one idea worth knowing

**The room is an interface, not an SDK type.**

Every gameplay system reads an engine-agnostic `ArenaRoom` snapshot. Exactly one
file in the repo touches Meta's types.

```
IRoomSource ──▶ ArenaRoom ──▶ RoomAnalysis ──▶ all gameplay
   ├─ MrukRoomSource        device scan   (the only file that sees Meta types)
   ├─ SyntheticRoomSource   procedural    (Editor, tests, desktop simulator)
   └─ SerializedRoomSource  captured JSON (replay a real room on a desktop)
```

This is why the whole game can be built, played and balanced with no headset,
why the analysis is covered by fast headless tests, and why an SDK API change
has a one-file blast radius.

---

## Running it

### Desktop simulator — no headset needed

```bash
Builds/Windows/LivingRoomArena.exe
```

| | |
|---|---|
| `WASD` | walk |
| mouse | look |
| `LMB` | shoot |
| `Ctrl` | **crouch** — this is a real mechanic, not a convenience |
| `F` / `R` | punch (left / right) |
| `E` | grab from a supply cache |
| `Space` | start / restart a match |
| `Tab` | switch difficulty (Medium / Hard) |
| `1`–`9` | hot-swap room preset |

The presets include the awkward rooms deliberately — a corridor, a cupboard, a
low ceiling, an L-shape, a room with nothing to hide behind. Cycling them is the
fastest way to see how the analysis and the validation gate cope with a space
nobody designed for.

### Quest 3

```bash
Tools/build-apk.ps1          # or: Arena > Build > Quest APK
Tools/install-apk.ps1        # adb install -r
```

The headset build reads the room you scanned in the system Space Setup flow. If
you have never scanned, it sends you there and picks up the result on return.

---

## Building from the command line

Everything is driven headlessly; no Editor clicking required.

```bash
UNITY="C:/Program Files/Unity/Hub/Editor/6000.0.68f1/Editor/Unity.exe"

# Regenerate both scenes from C#
"$UNITY" -projectPath . -batchmode -quit \
  -executeMethod Arena.EditorTools.ArenaSceneBuilder.BuildAll

# Configure the Quest-specific project settings
"$UNITY" -projectPath . -batchmode -quit \
  -executeMethod Arena.EditorTools.ArenaProjectSetup.Configure

# Tests
"$UNITY" -projectPath . -batchmode -runTests -testPlatform EditMode \
  -testResults results.xml
node Tools/parse-tests.cjs results.xml

# Players
"$UNITY" -projectPath . -batchmode -executeMethod Arena.EditorTools.ArenaBuild.Windows
"$UNITY" -projectPath . -batchmode -executeMethod Arena.EditorTools.ArenaBuild.Android
```

Scenes are **generated from code** (`ArenaSceneBuilder`), not hand-authored. A
broken scene is fixed by re-running a command rather than by clicking around a
hierarchy, and the definition of the scene is reviewable C#.

---

## Verifying it

```bash
# 169 headless EditMode tests
"$UNITY" -projectPath . -batchmode -runTests -testPlatform EditMode -testResults r.xml

# Unattended run of the real build: spawns waves, fights, dies, reports
Builds/Windows/LivingRoomArena.exe -arena-soak -logFile soak.log
```

```bash
# Walk every screen and write a PNG of each
Builds/Windows/LivingRoomArena.exe -arena-shots ./shots

# The same, but for the HEADSET layout - wrist HUD and world-space menu panel,
# mounted on the desktop rig so it can be looked at without a Quest
Builds/Windows/LivingRoomArena.exe -arena-vrpreview -arena-shots ./vrshots
```

That second one matters: tests and soak runs prove the game does not crash, and
say nothing about whether anything is legible or correctly coloured. Every visual
bug found so far was caught by looking at a captured frame, not by reading a log.

The soak run matters more than it looks. It drives the built player with an
autopilot and prints the match state every few seconds, which is how the loop
gets verified end to end rather than merely compiled. A healthy run looks like:

```
[Soak] Wave 1 began
[Soak] w1 Clearing alive=0 kills=4 score=690 acc=40%
[Soak] Wave 2 began
[Soak] w2 Active  hp=67  ammo=2     <- max health ratcheted 100 -> 67
[Soak] w2 Clearing hp=3  ammo=0     <- ran dry, never walked to a cache
[Soak] Finished. Waves survived 1 | Score 1,765
```

That the stationary autopilot dies of ammo starvation with three untouched
caches sitting on the furniture is the supply loop working, not a bug.

---

## Repository layout

```
Assets/Arena/
  Core/          Room model, analysis, waves, combat  — no external dependencies
    Room/        ArenaRoom, RoomAnalysis, FloorGrid, ValidationGate, RoomJson
    Waves/       WaveDirector, EnemyArchetype
    Combat/      Health, Weapons, ScoreKeeper
  Game/          Match loop and enemies — runtime, no XR dependency
  Sim/           Procedural rooms, desktop rig, visualiser
  Room.Mruk/     MrukRoomSource — the ONLY file that touches Meta room types
  XR.Meta/       Headset rig, passthrough, room collision
  Shaders/       DepthOnly — makes real furniture occlude virtual enemies
Assets/Editor/   Scene generation, builds, Quest project configuration
Assets/Tests/    Headless EditMode tests
Tools/           Build and test helper scripts
```

### Assemblies compile independently

| Assembly | Depends on | Guard |
|---|---|---|
| `Arena.Core` | nothing | always |
| `Arena.Game` | Core | always |
| `Arena.Sim` | Core, Game | always |
| `Arena.Room.Mruk` | + MRUK | `versionDefines` |
| `Arena.XR.Meta` | + Meta Core | `versionDefines` |

If the Meta packages fail to resolve, the project still opens, still compiles,
and the desktop simulator still plays. There is no half-broken state.

---

## Gameplay

**Three enemies, each punishing one habit.** Adding a fourth would be content;
these three are the mechanic.

| | Counters | Behaviour |
|---|---|---|
| **Crawler** | standing still | Fast floor melee, follows the flow field around your sofa |
| **Striker** | standing in the open | Ranged, actively takes cover behind *your* furniture |
| **Wisp** | hiding | Hovers near the ceiling, ignores floor cover entirely |

**Cover is four layers deep**, and the last one is what makes the room
load-bearing rather than decorative:

1. Real furniture blocks enemy fire
2. A "shielded" cue, because players do not otherwise notice their sofa working
3. Strikers suppress the cover edge, so the furniture is visibly in the fight
4. **Cover burns through** and Strikers reposition, pushing you to relocate to
   different real furniture

Applying the concept's own test — *would this still work in an empty box?* —
items 1, 3 and 4 all fail without the scan.

**Ammunition only comes from the room.** Twelve rounds, no automatic reload.
Caches spawn on real horizontal surfaces and move each wave, so you keep walking
to different real furniture. A melee kill pays back one round: risk for resource.

**Health ratchets down.** Three segments; regen after a lull, but only to the
current segment's ceiling, and one segment is burned per wave. Turtling buys the
wave, never the run.

---

## The validation gate

The demo will be tried in rooms nobody has seen. Every gate has a readable
failure rather than a broken match.

| Check | Threshold | Result |
|---|---|---|
| Clear floor | ≥ 6 m² | block |
| Ceiling | ≥ 2.0 m | block |
| Usable walls | ≥ 2 | block |
| Restock surfaces | ≥ 1 | block |
| Clear floor < 8 m² | — | warn, tight-space mode |
| Co-op | ≥ 10 m² | solo only below |
| Melee | clear circle radius ≥ 1.0 m | melee disabled below |

The melee radius is derived, not guessed: arm plus controller reaches about
0.9 m, so a 2 m clear circle lets the player fully extend. It is a coarse
whole-room gate — the runtime furniture-proximity monitor does the real safety
work, because whether you can swing safely depends on where you are standing.

---

## Status

| Phase | | |
|---|---|---|
| 0 | Project, Meta SDK, assembly guards | done |
| 1 | Room model, analysis, validation, simulator | done |
| 2 | Combat, health, scoring | done |
| 3 | Enemies, wave director, match loop | done |
| 4 | MR integration — rig, passthrough, occlusion, APK | done |
| — | Tactical AI, difficulty, designed UI | done |
| 5 | On-device pass, room export, performance | not started |
| 6 | Colocated co-op — Fusion 2, Shared Spatial Anchors | not started |
| 7 | Capture mode and polish | not started |

**Verified on hardware: nothing yet.** Everything above is verified by headless
tests and by running the real desktop build. The Quest path compiles and builds
but has not been run on a headset.

### What you need to provide

| | For |
|---|---|
| Quest 3 in developer mode | Phase 4 onward |
| A room scanned in Space Setup, furniture labelled | Phase 4 onward |
| Meta developer account, app on the dashboard, Shared Spatial Anchors enabled | Phase 6 |
| Photon Fusion 2 account and App ID | Phase 6 |
| A second Quest 3 | To actually validate Phase 6 |
