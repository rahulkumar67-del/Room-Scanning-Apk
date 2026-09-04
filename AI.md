# The enemy AI

How the invaders think, what separates Medium from Hard, and why the design
choices are what they are.

---

## The problem being solved

Enemies all running "walk toward the player" produce a queue. They arrive one at
a time along the same line and die one at a time, and every fight feels the same
regardless of the room. Making them tougher does not fix this; it just makes the
queue longer.

Three systems fix it, and each one is pure logic sitting in `Arena.Core/AI` with
no scene dependencies, so a whole engagement can be asserted in a unit test.

```
EnemyPerception ─┐
TacticalPositions├─▶ EnemyAgent  (state machine, executes decisions)
SquadBrain ──────┘
```

---

## Perception — what one enemy knows

`Core/AI/EnemyPerception.cs`

| | |
|---|---|
| **Sight cone** | 100° on Medium, 140° on Hard. Approaching from behind works |
| **Reaction delay** | 0.75 s / 0.28 s between seeing you and being allowed to act |
| **Memory** | 3 s / 8 s of hunting your last known position after losing sight |
| **Hearing** | 6 m / 12 m. Your gunshots give you away through walls |
| **Being shot** | Always reveals the shooter's direction |

**Memory is the load-bearing part.** Without it, breaking line of sight teleports
you to safety and cover becomes an on/off switch. With it, ducking behind the
sofa buys you seconds while something walks around to look — which is a far
better reason to keep moving than "cover is safe".

The same mechanism means shooting from behind cover has a cost: the noise is
heard even when you cannot be seen, so a hiding spot is not a free firing
platform.

An enemy that has lost you aims at where you *were*, not where you are. That
makes a miss read as the enemy being wrong rather than the game being unfair.

---

## Squad — how the group behaves

`Core/AI/SquadBrain.cs`

Each arrival is assigned a **bearing** around the player and a **role**.

| Role | Job |
|---|---|
| **Assault** | Close directly. The pressure that stops you standing still |
| **Flanker** | Take a wide route to a different bearing and attack from there |
| **Suppressor** | Hold at range and pin you in cover so a flanker can move |

Roles are **rationed, not rolled independently**:

- at most one suppressor, so you are never permanently pinned
- flankers capped below half the squad
- the first arrival is always an Assault
- a Crawler is never asked to suppress — it has no ranged attack

Independent rolls produce three flankers circling an empty room. The rationing is
what makes a squad read as a squad.

Bearings are chosen to maximise angular separation from bearings already claimed,
scaled by the difficulty's coordination value. On Medium the spread is loose and
you can back into a corner; on Hard they genuinely surround you. When one dies its
bearing is released, or the squad slowly runs out of directions to attack from.

`LargestUncoveredArc()` exposes the widest gap between attackers — the tests use
it to assert that coordination actually spreads them out rather than trusting that
it does.

---

## Tactics — using the real room

`Core/AI/TacticalPositions.cs`

Every "where should I stand" question is answered from the cover map and the
walkable grid derived from the player's actual scan. **This half of the AI is
impossible without the room scan** — it is what makes the tactics specific to the
room being fought in rather than generic.

| Query | Used for |
|---|---|
| `TryFindFiringPosition` | Somewhere with a shot at you and cover on the approach |
| `TryFindPositionOnBearing` | Realising a squad assignment, degrading gracefully in a bad room |
| `TryFindConcealment` | Breaking off when hurt, to somewhere genuinely hidden |
| `SuppressionPoint` | The edge of *your* cover, to walk sparks along it |

Two details worth knowing:

**Firing positions sit at the *edge* of furniture**, not behind its centre, so
there is a firing line past it instead of a wall of sofa.

**Concealment samples an arc and verifies the sightline is actually blocked.**
The obvious implementation — one point directly opposite the player — fails in
every real room, because furniture is pushed back against walls and that point
lands outside the room. Sampling ±75° finds the usable spot beside it.

---

## Difficulty

`Core/AI/DifficultyProfile.cs`

|  | Medium | Hard |
|---|---|---|
| Reaction time | 0.75 s | **0.28 s** |
| Memory | 3 s | **8 s** |
| Field of view | 100° | **140°** |
| Hearing | 6 m | **12 m** |
| Accuracy | 55% | **88%** |
| Leads your movement | no | **yes** |
| Flank chance | 25% | **70%** |
| Suppression | no | **yes** |
| Coordination | 0.35 | **1.0** |
| Health / damage / speed | ×1.0 | ×1.25 / ×1.35 / ×1.15 |
| Wave budget | ×1.0 | ×1.4 |

### Difficulty is behavioural, not statistical

The health and damage multipliers are deliberately mild, and a test asserts they
stay at or below 1.5. Inflating enemy health makes a fight *longer*, not harder,
and it reads as spongy — you notice that your gun got worse, not that the enemy
got smarter.

What actually raises the pressure is reacting sooner, remembering longer,
spreading out, flanking rather than queueing, and pinning you while someone else
moves. Hard sends **more** enemies rather than tougher ones, for the same reason.

### The room still has the final say

`ConcurrencyCap` is clamped by the room's physical size regardless of difficulty,
and there is a test for it: **a tight room on Hard never exceeds a large room on
Medium.** Difficulty must not be able to cram eight invaders into a cupboard.

---

## The three archetypes

Each exists to punish one way of standing still. Together they form the pressure
loop. A fourth would be content; these three are the mechanic.

| | Counters | Behaviour |
|---|---|---|
| **Crawler** | standing still | Fast floor melee, follows the flow field around your sofa |
| **Striker** | standing in the open | Ranged, takes cover behind *your* furniture, suppresses |
| **Wisp** | hiding | Hovers near the ceiling, ignores floor cover entirely |

Waves 1–3 introduce one each, so the game teaches its own counters: wave 1 learn
to move, wave 2 learn to take cover, wave 3 learn that cover is not free.

---

## Agent state machine

`Game/EnemyAgent.cs`

```
Emerging ──▶ Manoeuvring ──┬──▶ Attacking ──┐
                           ├──▶ Suppressing ─┤
                           ├──▶ Retreating ──┤
                           └──▶ Searching ───┘
                                     │
                                     └──▶ back to Manoeuvring
```

- **Emerging** — walks out of the breached wall first, so you see it arrive
  rather than have it appear mid-room
- **Manoeuvring** — moves to its assigned tactical position, decides what next
- **Attacking** — telegraphed wind-up, then fires. The telegraph is what makes
  the fight readable
- **Suppressing** — fires at the edge of your cover. **Deals no damage** — it
  wears the cover down and tells you that you are pinned. Being killed through
  your own sofa would read as a bug
- **Retreating** — hurt, breaking off to find concealment
- **Searching** — lost you, hunting your last known position

Ground units navigate the floor flow field, so they walk *around* real furniture.
Wisps ignore it entirely — that is the point of them.

---

## Cover, and how it wears out

Four layers, and the last is what makes the room load-bearing rather than
decorative:

1. Real furniture blocks enemy fire
2. A **shielded cue** on the HUD — players do not otherwise notice their sofa is
   doing something, so it has to be said out loud
3. Strikers **suppress the cover edge**, so the furniture is visibly in the fight
4. **Cover burns through** after enough hits and Strikers reposition to flank it,
   pushing you to relocate to different real furniture

Applying the concept's own test — *would this still work in an empty box?* —
items 1, 3 and 4 all fail without the scan.

---

## Testing it

43 of the 169 tests cover the AI directly. The ones that matter most are the
behavioural assertions rather than the arithmetic:

| Test | Asserts |
|---|---|
| `CoordinationSpreadsAttackersAroundThePlayer` | Hard genuinely surrounds where Medium queues |
| `OnlyOneSuppressorAtATime` | You are never permanently pinned |
| `FlankersNeverOutnumberTheRest` | The squad never circles an empty room |
| `BreakingLineOfSightLeavesThemSearchingNotBlind` | Hiding is a delay, not an escape |
| `StatInflationStaysMild` | Hard cannot drift into bullet sponges |
| `DifficultyNeverOverridesTheRoomsPhysicalLimit` | No cupboard swarms |
| `ConcealmentIsAlwaysGenuineWhereverItIsFound` | Never claims a hiding place that is outside the room, unreachable, or not actually hidden |

To watch it behave, run the simulator, press `Tab` for Hard, `9` for the
open-plan room — the one with free-standing furniture, which gives the AI real
geometry to manoeuvre around — and `Space` to start.
