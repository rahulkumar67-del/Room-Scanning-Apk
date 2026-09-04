# Architecture — every file, what it does, how it connects

A map of the codebase. 47 source files, ~10,400 lines, of which ~2,200 are tests.

If you read one thing, read [The spine](#the-spine).

---

## The spine

Two decisions explain the whole layout.

**1. The room is an interface, not an SDK type.**

```
IRoomSource ──▶ ArenaRoom ──▶ RoomAnalysis ──▶ everything else
```

`ArenaRoom` is a plain data snapshot: a floor polygon, some planes, some boxes.
Three things produce one — a headset scan, a procedural generator, a JSON file —
and nothing downstream can tell which. Exactly one file in the repo
(`MrukRoomSource.cs`) touches Meta's types.

**2. The player is an interface, not a rig.**

```
IArenaPlayer ──▶ MatchRunner ──▶ the game
```

`DesktopRig` implements it with a mouse; `MetaPlayerRig` implements it with a
headset and two controllers. The match loop cannot tell which, so the same
gameplay code runs in both builds.

Everything else follows from those two. It is why the game can be built and
balanced with no hardware, why the logic is covered by fast headless tests, and
why a Meta SDK API change has a one-file blast radius.

---

## Assemblies

Compilation is deliberately layered. If the Meta packages fail to resolve, the
project still opens, still compiles, and the desktop simulator still plays.

| Assembly | References | Guarded by |
|---|---|---|
| `Arena.Core` | *nothing* | — |
| `Arena.Game` | Core | — |
| `Arena.Ui` | Core, Game, TMP, uGUI | — |
| `Arena.Sim` | Core, Game, Ui | — |
| `Arena.Room.Mruk` | Core, MRUK, Oculus.VR | `versionDefines` → `ARENA_HAS_MRUK` |
| `Arena.XR.Meta` | Core, Game, Ui, Room.Mruk, Meta SDK | `versionDefines` → `ARENA_HAS_META_CORE` |
| `Arena.Editor` | all of the above, editor-only | — |
| `Arena.Tests.EditMode` | Core, Sim | `UNITY_INCLUDE_TESTS` |

`Arena.Core` having **zero** external references is the load-bearing constraint.
It is what makes 169 tests run in under two seconds with no scene, no headset and
no Meta SDK.

---

## Runtime flow

What happens between launching and shooting something.

```
                    ┌─────────────────────────────────────────┐
  DESKTOP           │              HEADSET                    │
  ArenaSimBootstrap │              ArenaMrBootstrap           │
        │           │                    │                    │
        │  picks a  │                    │  passthrough on,   │
        │  preset   │                    │  MRUK scan load    │
        ▼           │                    ▼                    │
  SyntheticRoomSource                MrukRoomSource           │
        └───────────┬────────────────────┘                    │
                    ▼                                          │
                ArenaRoom          ← RoomJson can also load one│
                    ▼                                          │
              RoomAnalysis   (cover map, breaches, supply,      │
                    │         floor grid, inscribed circle)     │
                    ├──────────▶ ValidationGate → playable?     │
                    │                                           │
                    ▼                                           │
              MatchRunner.Begin(analysis, player, validation)    │
                    │                                           │
      ┌─────────────┼───────────────┬──────────────┐            │
      ▼             ▼               ▼              ▼            │
  WaveDirector  EnemyAgent×N   SupplyCache×N   Health/Sidearm/   │
      │          (SquadBrain,                  Gauntlet/Score    │
      │           Perception,                                    │
      │           Tactical)                                      │
      └──────────────────▶ ArenaUiRoot ─── HomeScreen / PlayHud /│
                                            ResultsScreen        │
```

---

## Assets/Arena/Core — pure logic, no scene, no SDK

Everything here is deterministic and unit-tested. No `MonoBehaviour`, no
`Time.deltaTime` (clocks are injected), no `Find`.

### Core/Room — what a room is and what it affords

| File | Lines | What it does |
|---|---|---|
| `SurfaceKind.cs` | 41 | Our own semantic labels (Floor, WallFace, Couch, Table…). Deliberately not Meta's enum, so gameplay never references an SDK type. Extension methods answer "is this cover?", "does this occupy floor?" |
| `ArenaRoom.cs` | 187 | The snapshot. Floor polygon, `RoomPlane[]` (walls), `RoomVolume[]` (furniture, yaw-only OBBs). `FloorObstacles` filters to furniture that actually rests on the floor — a wall-mounted TV must not eat floor space |
| `RoomGeometry.cs` | 204 | Polygon maths: area, point-in-polygon, distance-to-boundary, clear floor area by sampling, largest inscribed circle. All static, all tested |
| `FloorGrid.cs` | 187 | 0.15 m occupancy grid + BFS flow fields. Replaces a runtime NavMesh bake: deterministic, testable, and many agents share one field |
| `RoomAnalysis.cs` | 347 | **The heart.** Turns a room into cover spots (classed Low/Mid/High), breach sites (scored on wall area and clearance), supply points, a floor grid and a size class. Also `CoverProtecting()` — the line-of-sight test the whole cover mechanic rests on |
| `ValidationGate.cs` | 154 | Decides playability. Every failure carries a player-readable sentence *and* a separate debug detail, so the UI never shows raw metrics |
| `RoomJson.cs` | 203 | Serialise/deserialise via a hand-rolled DTO. Two jobs: export a real scan off a headset for tuning, and (later) send the host's room to a co-op guest |
| `IRoomSource.cs` | 24 | The seam. Callback-shaped because loading on device is genuinely async |

### Core/AI — how the enemies think

| File | Lines | What it does |
|---|---|---|
| `DifficultyProfile.cs` | 169 | Every number separating Medium from Hard. Mostly perception and tactics; health/damage multipliers are held ≤1.35 and a test enforces it |
| `EnemyPerception.cs` | 141 | Sight cone, reaction delay, memory of last-known position, hearing. Memory is what makes hiding a delay rather than an escape |
| `SquadBrain.cs` | 208 | Assigns each arrival a bearing and a role (Assault/Flanker/Suppressor). Roles are rationed, not rolled — the reason a group reads as a squad instead of a queue |
| `TacticalPositions.cs` | 237 | Firing positions, flank bearings, concealment, suppression points — all answered from the player's real furniture. This half of the AI is impossible without the scan |

### Core/Waves and Core/Combat

| File | Lines | What it does |
|---|---|---|
| `EnemyArchetype.cs` | 85 | Three archetypes and their stats. Each counters one player habit |
| `WaveDirector.cs` | 270 | Budget, concurrency cap, archetype weighting, breach selection, phase machine (Active → Clearing → Breathing). Injected clock and RNG, so a full wave simulates in a millisecond |
| `Health.cs` | 136 | Three segments, regen to the current ceiling, one segment burned per wave. Downed/bleed-out/revive |
| `Weapons.cs` | 110 | `Sidearm` (12 rounds, no auto-reload, capped carry) and `Gauntlet` (velocity→damage, per-hand cooldown) |
| `ScoreKeeper.cs` | 113 | Combo chaining, multipliers, flawless-wave bonus, and the two MR-specific brag stats: distance walked, times in cover |

---

## Assets/Arena/Game — the match, no XR dependency

| File | Lines | What it does |
|---|---|---|
| `IArenaPlayer.cs` | 40 | The player seam: head, aim, trigger, hand positions and speeds, grip, haptics, distance moved |
| `MatchRunner.cs` | 579 | The loop. Drives the director, spawns and reaps enemies, resolves shots, tracks cover, rebuilds caches each wave, ends the run. Also owns enemy/cache **construction**, including the prefab hooks |
| `EnemyAgent.cs` | 480 | One invader. State machine (Emerging → Manoeuvring → Attacking/Suppressing/Retreating/Searching) driven by Perception, SquadBrain and TacticalPositions |
| `SupplyCache.cs` | 56 | Reach-and-hold pickup on a real surface. Channelled, with decay so a shaky hand does not restart |

**Key detail in `MatchRunner`:** enemies are built as a *gameplay rig we always
own* (collider, `Head` marker, Rigidbody) plus a *swappable visual*. Dropping in
a bought character cannot break hit detection.

---

## Assets/Arena/Ui — the design system and three screens

| File | Lines | What it does |
|---|---|---|
| `ArenaTheme.cs` | 134 | Every colour, type size and spacing value. Near-black surfaces, one accent, 8-unit spacing scale. `Figures()` wraps numbers in tabular spacing with the run properly closed |
| `UiBuilder.cs` | 340 | Code-first construction: canvases (screen and world), panels, rules, labels, stat tiles, segment bars, option chips. `MakeDrawOnTop()` makes a world canvas ignore depth so a menu is not clipped by a wall |
| `ArenaUiRoot.cs` | 237 | Owns the three screens, decides which is up, places the world panel in front of the player (clamped inside the room, scaled to keep angular size) |
| `HomeScreen.cs` | 252 | Title, room readout, difficulty chips, start prompt. Separate paths for "room rejected" and "room unreadable" — different problems needing different actions |
| `PlayHud.cs` | 429 | Two layouts sharing all binding logic: screen corners on desktop, wrist plate + head cues in VR |
| `ResultsScreen.cs` | 118 | End of run. Gives distance walked and times in cover the same weight as score |

Screens are **built at runtime**, not baked into scenes — they cache dozens of
references to their own labels, and edit-time construction would serialize the
hierarchy while leaving every one of those null.

---

## Assets/Arena/Sim — the no-headset harness

| File | Lines | What it does |
|---|---|---|
| `SyntheticRoomSource.cs` | 268 | Nine procedural rooms. Six are deliberately awkward — corridor, cupboard, low ceiling, empty box, one-surface, L-shaped — because the demo will be tried in rooms nobody has seen |
| `DesktopRig.cs` | 225 | `IArenaPlayer` on mouse and keyboard. Models only what a body can do in a room: walk, crouch, look. Has real hand transforms so the VR preview can mount a wrist canvas on one |
| `RoomVisualizer.cs` | 229 | Stand-in geometry for passthrough, plus gizmo overlays for cover/breaches/supply |
| `ArenaSimBootstrap.cs` | 284 | Boots the simulator, hot-swaps rooms on number keys, and runs the **soak** autopilot |
| `ScreenshotAgent.cs` | 153 | Walks the game through every screen and captures a PNG of each, with canvas diagnostics |

---

## Assets/Arena/Room.Mruk and XR.Meta — the headset half

| File | Lines | What it does |
|---|---|---|
| `MrukRoomSource.cs` | 225 | **The only file in the repo that references Meta room types.** Loads scene data, converts MRUK anchors into `ArenaRoom`, maps their labels onto ours, translates every failure into a player-readable sentence |
| `MetaPlayerRig.cs` | 149 | `IArenaPlayer` on a headset. Melee speed comes from the runtime's tracked controller velocity, not differenced positions, because the runtime value is smoothed against the dropped frames a fast punch causes |
| `ArenaMrBootstrap.cs` | 200 | Passthrough on, MRUK load, validation, panel placement, controller input, room export to JSON |
| `RoomEffectMesh.cs` | 124 | Gives the real room a physical body from *our* `ArenaRoom`, not MRUK's EffectMesh — so simulator and headset share identical collision |
| `Shaders/DepthOnly.shader` | — | Writes depth, no colour. What makes a real sofa hide a virtual enemy while the passthrough image of the sofa is untouched |

---

## Assets/Editor — everything is generated

| File | Lines | What it does |
|---|---|---|
| `ArenaSceneBuilder.cs` | 447 | Generates all three scenes from C#. Scenes are reproducible and reviewable; a broken one is fixed by re-running a command |
| `ArenaBuild.cs` | 133 | Headless Windows and Android builds, with Quest player settings set in code |
| `ArenaProjectSetup.cs` | 153 | Oculus XR loader, OVRProjectConfig (scene Required, passthrough Required, Quest 3/3S), TMP resource check |
| `ArenaRenderPipelineSetup.cs` | 89 | Creates and assigns the URP asset. **Without this everything renders magenta** |

---

## Assets/Tests/EditMode — 169 tests, ~2 seconds

| File | Tests roughly |
|---|---|
| `RoomGeometryTests.cs` | Polygon maths, inscribed circle, clear floor area |
| `RoomAnalysisTests.cs` | Cover classification, breach scoring and spread, supply placement, LOS through rotated boxes |
| `FloorGridTests.cs` | Walkability, flow fields, pathing around real furniture, JSON round-trip |
| `ValidationGateTests.cs` | Every gate, plus a robustness sweep over all nine room presets |
| `WaveDirectorTests.cs` | Budgets, concurrency caps, teaching waves, spawn placement, determinism |
| `CombatTests.cs` | Health ratchet, ammo scarcity, melee bands, scoring and combos |
| `AiTests.cs` | Perception, squad coordination, tactical positions, difficulty invariants |

The behavioural assertions are the valuable ones — `CoordinationSpreadsAttackersAroundThePlayer`,
`StatInflationStaysMild`, `DifficultyNeverOverridesTheRoomsPhysicalLimit`,
`ConcealmentIsAlwaysGenuineWhereverItIsFound`.

---

## Connection map — who calls whom

Reading it as "X is used by Y":

```
RoomGeometry ──────▶ RoomAnalysis, FloorGrid, ArenaRoom
FloorGrid ─────────▶ RoomAnalysis, EnemyAgent (flow fields)
RoomAnalysis ──────▶ ValidationGate, WaveDirector, TacticalPositions,
                     MatchRunner, EnemyAgent, RoomEffectMesh, HomeScreen
DifficultyProfile ─▶ EnemyPerception, SquadBrain, WaveDirector, EnemyAgent,
                     MatchRunner, HomeScreen, ResultsScreen
SquadBrain ────────▶ EnemyAgent (via EnemyContext)
EnemyStats ────────▶ WaveDirector, EnemyAgent, ScoreKeeper
IArenaPlayer ──────▶ MatchRunner   ◀── DesktopRig, MetaPlayerRig
MatchRunner ───────▶ ArenaUiRoot, PlayHud, ResultsScreen
ArenaTheme ────────▶ UiBuilder and all three screens
```

Nothing in `Core` references anything outside `Core`. Nothing in `Game`
references `Ui`, `Sim` or XR. That direction is enforced by the asmdefs, not by
convention.

---

## The three scenes

All generated by `ArenaSceneBuilder`. Never edit them by hand — re-run the
builder.

| Scene | Rig | UI layout | Room source |
|---|---|---|---|
| `Arena_Sim.unity` | `DesktopRig` | Screen overlay | Procedural presets |
| `Arena_VrPreview.unity` | `DesktopRig` + hand transforms | **VR** (wrist + head) | Procedural presets |
| `Arena_MR.unity` | `OVRCameraRig` + `MetaPlayerRig` | **VR** (wrist + head) | MRUK device scan |

`Arena_VrPreview` exists so the headset UI can be inspected without a headset. It
previews the *layout*, not the passthrough.

---

## Where things deliberately are not

- **No `Update()` in Core.** Clocks are passed in, so a twenty-minute run
  simulates in a millisecond under test.
- **No singletons.** `MatchRunner` receives its analysis and player; agents
  receive an `EnemyContext`. Nothing reaches for a global.
- **No prefab assets for gameplay objects.** Enemies and caches are constructed
  in code so the gameplay rig is guaranteed correct; art attaches to it.
- **No hand-authored scenes.** See above.
- **No `Resources.Load` except the TMP font**, which is cached once.
