using System;
using System.Collections.Generic;
using Arena.Core.AI;
using Arena.Core.Combat;
using Arena.Core.Room;
using Arena.Core.Waves;
using UnityEngine;

namespace Arena.Game
{
    public enum MatchState { Waiting, Playing, Over }

    /// <summary>
    /// A model to use in place of the placeholder shape for one enemy archetype.
    ///
    /// Offset, rotation and scale are here because bought models arrive in every
    /// convention there is: feet at the origin or centred on it, Z-forward or
    /// Z-backward, authored in centimetres. Correcting that in the inspector is far
    /// easier than asking every model to have been made the way this project expects.
    /// </summary>
    [System.Serializable]
    public sealed class EnemyVisual
    {
        public EnemyArchetype Archetype;
        public GameObject Prefab;

        [Tooltip("Uniform scale applied to the model. A Crawler reads at roughly 0.35 m tall.")]
        public float Scale = 1f;

        [Tooltip("Nudge the model so its feet sit on the root, not its waist.")]
        public Vector3 Offset;

        [Tooltip("Yaw 180 here if the model faces backwards.")]
        public Vector3 RotationOffset;
    }

    /// <summary>
    /// The match loop: drives the wave director, spawns and reaps enemies, resolves the
    /// player's shots, tracks cover, and ends the run.
    ///
    /// Deliberately knows nothing about XR. It talks to an <see cref="IArenaPlayer"/> and
    /// a <see cref="RoomAnalysis"/>, both of which are satisfied equally by the desktop
    /// simulator and by a headset, so this same component runs the real game in both.
    /// </summary>
    public sealed class MatchRunner : MonoBehaviour
    {
        [Header("Placeholder materials")]
        [Tooltip("Used only when no prefab is supplied for an enemy or cache.")]
        public Material EnemyMaterial;
        public Material SupplyMaterial;

        [Header("Art (optional - leave empty for placeholder cubes)")]
        [Tooltip("Drop a model prefab in here per archetype to replace the placeholder " +
                 "shape. The collider, Head marker and AI are unaffected.")]
        public EnemyVisual[] EnemyPrefabs = System.Array.Empty<EnemyVisual>();

        [Tooltip("Replaces the green box and beacon. Keep it under ~0.3 m or it will " +
                 "swallow the surface it sits on.")]
        public GameObject SupplyCachePrefab;

        [Header("Setup")]
        public bool AllowMelee = true;
        public bool SoloRun = true;
        public int Seed;
        public Difficulty Difficulty = Difficulty.Medium;

        public MatchState State { get; private set; } = MatchState.Waiting;
        public Health Health { get; } = new Health();
        public Sidearm Sidearm { get; } = new Sidearm();
        public Gauntlet Gauntlet { get; } = new Gauntlet();
        public ScoreKeeper Score { get; } = new ScoreKeeper();
        public WaveDirector Director { get; private set; }
        public RoomAnalysis Analysis { get; private set; }

        /// <summary>True while the player's head is shielded from the nearest threat.</summary>
        public bool InCover { get; private set; }
        public string LastEvent { get; private set; } = "";

        public DifficultyProfile Profile { get; private set; } = DifficultyProfile.Medium();
        public SquadBrain Squad { get; private set; }

        /// <summary>Where the last suppressing shot struck, so the HUD can spark the cover.</summary>
        public Vector3 LastSuppressionPoint { get; private set; }
        public float LastSuppressionTime { get; private set; } = -99f;

        IArenaPlayer _player;
        EnemyContext _context;
        int _nextAgentId;
        Vector3 _lastPlayerPos;
        Vector3 _playerVelocity;
        readonly List<EnemyAgent> _enemies = new List<EnemyAgent>();
        readonly List<SupplyCache> _caches = new List<SupplyCache>();
        Transform _enemyRoot;
        Transform _cacheRoot;
        bool _wasInCover;
        int _lastWaveSeen;

        public IReadOnlyList<EnemyAgent> Enemies => _enemies;
        public IReadOnlyList<SupplyCache> Caches => _caches;

        public void Begin(RoomAnalysis analysis, IArenaPlayer player, ValidationResult validation)
        {
            Analysis = analysis ?? throw new ArgumentNullException(nameof(analysis));
            _player = player ?? throw new ArgumentNullException(nameof(player));

            AllowMelee = validation == null || validation.MeleeAllowed;

            ClearSpawned();
            Health.Reset();
            Health.AllowDownedState = !SoloRun;
            Score.Reset();
            Sidearm.Refill();

            Profile = DifficultyProfile.For(Difficulty);
            Squad = new SquadBrain(Profile, Seed);
            _nextAgentId = 0;
            _lastPlayerPos = player.HeadPosition;
            _playerVelocity = Vector3.zero;

            // One context, shared by every agent, so an enemy never reaches into the
            // scene for anything and the whole brain stays testable.
            _context = new EnemyContext
            {
                Analysis = analysis,
                Profile = Profile,
                Squad = Squad,
                PlayerPosition = () => _player.HeadPosition,
                PlayerVelocity = () => _playerVelocity,
                PlayerCoverFrom = from => Analysis.CoverProtecting(_player.HeadPosition, from),
                DealDamage = OnEnemyAttack,
                SuppressCover = OnCoverSuppressed,
            };

            Director = new WaveDirector(analysis, playerCount: 1, seed: Seed, profile: Profile);
            Director.StartWave(1, player.HeadPosition);
            _lastWaveSeen = 1;

            RebuildCaches();
            State = MatchState.Playing;
            LastEvent = "Wave 1";
        }

        /// <summary>
        /// Stops a match and returns to the pre-match state, e.g. when the room is
        /// swapped underneath it. Deliberately not <see cref="MatchState.Over"/>: that
        /// state means the player died and drives the end-of-run screen, so using it here
        /// would show a results screen for a run that never happened.
        /// </summary>
        public void Abandon()
        {
            State = MatchState.Waiting;
            ClearSpawned();
        }

        void Update()
        {
            if (State != MatchState.Playing || _player == null) return;

            float dt = Time.deltaTime;
            var head = _player.HeadPosition;

            // Velocity is measured here rather than asked of the rig, because a headset
            // and a desktop report movement differently and the AI must not be able to
            // tell which one it is fighting.
            if (dt > 1e-5f) _playerVelocity = (head - _lastPlayerPos) / dt;
            _lastPlayerPos = head;

            Health.Tick(dt);
            Sidearm.Tick(dt);
            Gauntlet.Tick(dt);
            Score.Tick(dt, _player.ConsumeDistanceMoved());

            if (Health.State == LifeState.Dead)
            {
                State = MatchState.Over;
                LastEvent = "Run over";
                return;
            }

            UpdateCover(head);
            UpdateWaves(dt, head);
            UpdateCaches(dt);
            UpdateWeapons(dt);
        }

        // ---- Waves -------------------------------------------------------------

        void UpdateWaves(float dt, Vector3 head)
        {
            var request = Director.Tick(dt, head);
            if (request.HasValue) SpawnEnemy(request.Value);

            if (Director.Wave != _lastWaveSeen)
            {
                // A new wave started: bank the last one and ratchet health down.
                int bonus = Score.CompleteWave(_lastWaveSeen);
                Health.BurnSegment();
                RebuildCaches();
                _lastWaveSeen = Director.Wave;
                LastEvent = $"Wave {Director.Wave}   +{bonus}";
            }
        }

        void SpawnEnemy(SpawnRequest req)
        {
            if (_enemyRoot == null)
            {
                _enemyRoot = new GameObject("Enemies").transform;
                _enemyRoot.SetParent(transform, false);
            }

            var go = BuildEnemyBody(req.Archetype);
            go.transform.SetParent(_enemyRoot, worldPositionStays: true);
            go.transform.SetPositionAndRotation(
                req.Position, Quaternion.LookRotation(req.Facing, Vector3.up));

            var agent = go.AddComponent<EnemyAgent>();
            agent.Initialize(_context, req.Archetype, _nextAgentId++, Seed + _nextAgentId);
            agent.OnKilled += OnEnemyKilled;
            _enemies.Add(agent);
        }

        void OnEnemyAttack(EnemyAgent agent, float damage, Vector3 from)
        {
            // Real furniture stops enemy fire. This is the baseline that makes the room
            // load-bearing rather than decorative.
            var head = _player.HeadPosition;
            var blocking = Analysis.CoverProtecting(head, from);
            if (blocking != null)
            {
                blocking.HitsTaken++;   // cover wears out and eventually stops working
                return;
            }

            Health.ApplyDamage(damage, from);
            Score.NoteTookDamage();
            _player.Haptic(false, 0.35f, 0.06f);
        }

        /// <summary>
        /// A suppressing shot: deliberately harmless, but it wears the cover down and
        /// tells the player they are pinned. Being killed through your own sofa would
        /// read as a bug, so suppression never deals damage.
        /// </summary>
        void OnCoverSuppressed(CoverSpot cover, Vector3 point)
        {
            cover.HitsTaken++;
            LastSuppressionPoint = point;
            LastSuppressionTime = Time.time;
            _player.Haptic(true, 0.15f, 0.03f);
        }

        void OnEnemyKilled(EnemyAgent agent, bool melee, bool headshot)
        {
            int points = Score.AwardKill(agent.Archetype, headshot, melee);
            LastEvent = $"+{points}";

            if (melee) Sidearm.AddAmmo(Gauntlet.AmmoRewardPerKill);

            // Release the bearing so the next arrival can claim it, or the squad slowly
            // runs out of directions to attack from.
            Squad.Leave(agent.AgentId);

            Director.NotifyEnemyRemoved();
            _enemies.Remove(agent);
            if (agent != null) Destroy(agent.gameObject);
        }

        // ---- Cover -------------------------------------------------------------

        void UpdateCover(Vector3 head)
        {
            var threat = NearestEnemyPosition(head);
            InCover = threat.HasValue && Analysis.CoverProtecting(head, threat.Value) != null;

            // Count a distinct occasion, not every frame - this is a brag stat, not a timer.
            if (InCover && !_wasInCover) Score.NoteTookCover();
            _wasInCover = InCover;
        }

        Vector3? NearestEnemyPosition(Vector3 from)
        {
            Vector3? best = null;
            float bestDist = float.MaxValue;
            foreach (var e in _enemies)
            {
                if (e == null || !e.IsAlive) continue;
                float d = Vector3.SqrMagnitude(e.transform.position - from);
                if (d < bestDist) { bestDist = d; best = e.transform.position; }
            }
            return best;
        }

        // ---- Weapons -----------------------------------------------------------

        void UpdateWeapons(float dt)
        {
            if (Health.State != LifeState.Alive) return;

            if (_player.FireHeld && Sidearm.IsReady) FireSidearm();
            if (AllowMelee) TryMelee();
        }

        void FireSidearm()
        {
            if (!Sidearm.TryFire()) return;
            Score.NoteShotFired();
            _player.Haptic(false, 0.25f, 0.04f);

            var origin = _player.AimOrigin;
            var dir = _player.AimDirection;

            // A gunshot is loud. Enemies who cannot see the player still learn roughly
            // where they are, so shooting from behind cover has a cost.
            foreach (var e in _enemies)
                if (e != null && e.IsAlive) e.HearNoise(origin);

            var hit = RaycastEnemies(origin, dir, out var point, out bool blockedByRoom);
            if (blockedByRoom || hit == null) return;

            Score.NoteShotHit();
            bool headshot = hit.IsHeadshot(point);
            hit.ApplyDamage(Sidearm.DamageFor(headshot), melee: false, headshot: headshot, from: origin);
        }

        /// <summary>
        /// Shoots against enemies and the room. The room test matters: a shot that would
        /// pass through the player's real wall must not connect.
        /// </summary>
        EnemyAgent RaycastEnemies(Vector3 origin, Vector3 dir, out Vector3 point, out bool blockedByRoom)
        {
            point = origin;
            blockedByRoom = false;

            EnemyAgent best = null;
            float bestT = float.MaxValue;
            var end = origin + dir * 25f;

            foreach (var e in _enemies)
            {
                if (e == null || !e.IsAlive) continue;
                var col = e.GetComponent<Collider>();
                if (col == null) continue;

                if (!col.bounds.IntersectRay(new Ray(origin, dir), out float t)) continue;
                if (t >= bestT) continue;
                bestT = t;
                best = e;
            }

            if (best != null) point = origin + dir * bestT;

            // Did unburned cover or a wall get in the way first?
            var stopAt = best != null ? point : end;
            foreach (var c in Analysis.Cover)
            {
                if (RoomAnalysis.SegmentIntersectsVolume(origin, stopAt, c.Volume))
                {
                    blockedByRoom = true;
                    return null;
                }
            }
            return best;
        }

        void TryMelee()
        {
            TryMeleeHand(true, _player.LeftHandPosition, _player.LeftHandSpeed);
            TryMeleeHand(false, _player.RightHandPosition, _player.RightHandSpeed);
        }

        void TryMeleeHand(bool leftHand, Vector3 handPos, float speed)
        {
            if (!Gauntlet.CanStrike(leftHand, speed)) return;

            foreach (var e in _enemies)
            {
                if (e == null || !e.IsAlive) continue;
                if (Vector3.Distance(e.transform.position, handPos) > 0.55f) continue;

                float dmg = Gauntlet.Strike(leftHand, speed);
                if (dmg <= 0f) return;

                // The impact triple: haptic, and the caller supplies sound and hitstop.
                _player.Haptic(leftHand, 0.8f, 0.08f);
                e.ApplyDamage(dmg, melee: true, headshot: false, from: handPos);
                return;
            }
        }

        // ---- Supply ------------------------------------------------------------

        void RebuildCaches()
        {
            foreach (var c in _caches)
                if (c != null) Destroy(c.gameObject);
            _caches.Clear();

            if (_cacheRoot == null)
            {
                _cacheRoot = new GameObject("Caches").transform;
                _cacheRoot.SetParent(transform, false);
            }

            // Rotate through the room's surfaces so the player walks to different real
            // furniture each wave rather than camping one table.
            int count = Mathf.Min(3, Analysis.Supplies.Count);
            if (count == 0) return;

            int offset = Director != null ? Director.Wave : 0;
            for (int i = 0; i < count; i++)
            {
                var site = Analysis.Supplies[(i + offset) % Analysis.Supplies.Count];
                var go = BuildCacheBody();
                go.transform.SetParent(_cacheRoot, worldPositionStays: true);
                go.transform.position = site.Position;

                var cache = go.AddComponent<SupplyCache>();
                cache.Initialize(site);
                _caches.Add(cache);
            }
        }

        void UpdateCaches(float dt)
        {
            for (int i = _caches.Count - 1; i >= 0; i--)
            {
                var c = _caches[i];
                if (c == null) { _caches.RemoveAt(i); continue; }

                if (!c.Tick(dt, _player.LeftHandPosition, _player.RightHandPosition)) continue;

                int taken = Sidearm.AddAmmo(SupplyCache.RoundsPerCache);
                LastEvent = taken > 0 ? $"+{taken} rounds" : "Ammo full";
                _player.Haptic(false, 0.5f, 0.05f);

                _caches.RemoveAt(i);
                Destroy(c.gameObject);
            }
        }

        // ---- Body construction -------------------------------------------------

        /// <summary>
        /// Builds one enemy: a gameplay rig we always own, plus a visual that can be
        /// swapped for a real model.
        ///
        /// The split matters. The collider, the Head marker and the Rigidbody are what
        /// the raycasts, headshot test and AI read, so they are constructed here every
        /// time and never come from an artist's file. The visual is purely cosmetic and
        /// is either the placeholder primitive or an instantiated prefab. Dropping in a
        /// bought character therefore cannot break hit detection, and does not require
        /// the model to have been authored to any convention of ours.
        /// </summary>
        GameObject BuildEnemyBody(EnemyArchetype archetype)
        {
            var stats = EnemyStats.For(archetype);
            var go = new GameObject(archetype.ToString());

            // The gameplay rig: identical whatever the visual is.
            var head = new GameObject("Head");
            head.transform.SetParent(go.transform, false);
            head.transform.localPosition = Vector3.up * (stats.IsGroundBound ? 0.32f : 0.12f);

            // One capsule collider on the root so a shot has a single clean target.
            var col = go.AddComponent<CapsuleCollider>();
            col.height = archetype == EnemyArchetype.Striker ? 1.05f : 0.5f;
            col.radius = 0.2f;
            col.center = Vector3.up * (col.height * 0.35f);
            go.AddComponent<Rigidbody>();

            var custom = VisualFor(archetype);
            if (custom != null && custom.Prefab != null) AttachPrefabVisual(go, custom);
            else AttachPlaceholderVisual(go, archetype);

            return go;
        }

        EnemyVisual VisualFor(EnemyArchetype archetype)
        {
            if (EnemyPrefabs == null) return null;
            foreach (var v in EnemyPrefabs)
                if (v != null && v.Archetype == archetype) return v;
            return null;
        }

        void AttachPrefabVisual(GameObject root, EnemyVisual visual)
        {
            var art = Instantiate(visual.Prefab, root.transform);
            art.name = "Visual";
            art.transform.localPosition = visual.Offset;
            art.transform.localRotation = Quaternion.Euler(visual.RotationOffset);
            art.transform.localScale = Vector3.one * Mathf.Max(0.01f, visual.Scale);

            // A bought model usually ships with its own colliders, which would give the
            // player's raycast several competing targets and break the headshot test.
            foreach (var c in art.GetComponentsInChildren<Collider>(includeInactive: true))
                Destroy(c);
        }

        void AttachPlaceholderVisual(GameObject root, EnemyArchetype archetype)
        {
            var shape = archetype == EnemyArchetype.Wisp ? PrimitiveType.Sphere : PrimitiveType.Capsule;
            var body = GameObject.CreatePrimitive(shape);
            body.name = "Visual";
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = archetype switch
            {
                EnemyArchetype.Crawler => new Vector3(0.34f, 0.24f, 0.34f),
                EnemyArchetype.Striker => new Vector3(0.36f, 0.52f, 0.36f),
                _ => Vector3.one * 0.34f,
            };

            // Colour by role so the player can read the threat at a glance.
            var colour = archetype switch
            {
                EnemyArchetype.Crawler => new Color(0.85f, 0.35f, 0.25f),
                EnemyArchetype.Striker => new Color(0.90f, 0.20f, 0.45f),
                _ => new Color(0.35f, 0.65f, 0.95f),
            };
            Paint(body, EnemyMaterial, colour);
            Destroy(body.GetComponent<Collider>());
        }

        GameObject BuildCacheBody()
        {
            var go = new GameObject("SupplyCache");

            if (SupplyCachePrefab != null)
            {
                var art = Instantiate(SupplyCachePrefab, go.transform);
                art.name = "Box";
                foreach (var c in art.GetComponentsInChildren<Collider>(includeInactive: true))
                    Destroy(c);
                return go;
            }

            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Box";
            box.transform.SetParent(go.transform, false);
            box.transform.localScale = Vector3.one * 0.16f;
            Paint(box, SupplyMaterial, new Color(0.30f, 0.85f, 0.55f));
            Destroy(box.GetComponent<Collider>());

            // A tall thin shaft so the cache can be found from across the room.
            var shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shaft.name = "Beacon";
            shaft.transform.SetParent(go.transform, false);
            shaft.transform.localPosition = Vector3.up * 0.6f;
            shaft.transform.localScale = new Vector3(0.03f, 0.6f, 0.03f);
            Paint(shaft, SupplyMaterial, new Color(0.30f, 0.85f, 0.55f, 0.5f));
            Destroy(shaft.GetComponent<Collider>());

            return go;
        }

        static void Paint(GameObject go, Material basis, Color colour)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;

            // Materials must come in as assets: Shader.Find cannot reach stripped URP
            // shaders in a player build.
            if (basis == null) return;
            r.sharedMaterial = new Material(basis) { color = colour };
        }

        void ClearSpawned()
        {
            foreach (var e in _enemies)
                if (e != null) Destroy(e.gameObject);
            _enemies.Clear();

            foreach (var c in _caches)
                if (c != null) Destroy(c.gameObject);
            _caches.Clear();
        }
    }
}
