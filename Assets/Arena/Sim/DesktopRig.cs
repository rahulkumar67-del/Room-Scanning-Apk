using System;
using Arena.Game;
using UnityEngine;

namespace Arena.Sim
{
    /// <summary>
    /// A keyboard-and-mouse stand-in for a headset.
    ///
    /// This is not a convenience. Room-scale MR has no artificial locomotion, so the rig
    /// deliberately mimics what a body can do in a real living room: walk at human pace,
    /// crouch, and look around - and nothing else. Crouching matters because ducking below
    /// the top of a real sofa is the mechanic the whole concept rests on, and it has to be
    /// exercisable without putting a headset on.
    ///
    /// Controls: WASD move, mouse look, Ctrl crouch, Esc release cursor.
    /// </summary>
    public sealed class DesktopRig : MonoBehaviour, IArenaPlayer
    {
        [Header("Body")]
        public float StandingEyeHeight = 1.65f;
        public float CrouchEyeHeight = 0.85f;
        public float WalkSpeed = 1.6f;
        public float CrouchSpeed = 0.8f;
        public float CrouchLerp = 12f;

        [Header("Look")]
        public float MouseSensitivity = 2.2f;
        public float PitchLimit = 85f;

        /// <summary>
        /// Stand-in controller transforms. Real transforms rather than computed points
        /// so the VR preview can mount a wrist canvas on one, exactly as the headset
        /// build mounts it on a tracked controller.
        /// </summary>
        public Transform LeftHand { get; private set; }
        public Transform RightHand { get; private set; }

        public Camera Eye { get; private set; }
        public bool IsCrouching { get; private set; }
        /// <summary>Metres walked. One of the end-screen brag stats.</summary>
        public float DistanceWalked { get; private set; }

        float _yaw;
        float _pitch;
        float _eyeHeight;
        CharacterController _controller;
        bool _cursorLocked;

        void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (_controller == null)
            {
                _controller = gameObject.AddComponent<CharacterController>();
                _controller.height = 1.7f;
                _controller.radius = 0.22f;
                _controller.center = new Vector3(0f, 0.85f, 0f);
            }

            Eye = GetComponentInChildren<Camera>();
            if (Eye == null)
            {
                var camGo = new GameObject("Eye");
                camGo.transform.SetParent(transform, false);
                Eye = camGo.AddComponent<Camera>();
                Eye.nearClipPlane = 0.02f;
            }

            LeftHand = EnsureHand("LeftHand");
            RightHand = EnsureHand("RightHand");

            _eyeHeight = StandingEyeHeight;
            _yaw = transform.eulerAngles.y;
            LockCursor(true);
        }

        Transform EnsureHand(string name)
        {
            var existing = transform.Find(name);
            if (existing != null) return existing;
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        void Update()
        {
            HandleCursor();
            if (_cursorLocked) HandleLook();
            HandleCrouch();
            HandleMove();

            Eye.transform.localPosition = new Vector3(0f, _eyeHeight, 0f);
            PlaceHands();
        }

        void HandleCursor()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) LockCursor(false);
            else if (Input.GetMouseButtonDown(0) && !_cursorLocked) LockCursor(true);
        }

        void LockCursor(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void HandleLook()
        {
            _yaw += Input.GetAxisRaw("Mouse X") * MouseSensitivity;
            _pitch -= Input.GetAxisRaw("Mouse Y") * MouseSensitivity;
            _pitch = Mathf.Clamp(_pitch, -PitchLimit, PitchLimit);

            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            Eye.transform.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }

        void HandleCrouch()
        {
            IsCrouching = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            float target = IsCrouching ? CrouchEyeHeight : StandingEyeHeight;
            _eyeHeight = Mathf.Lerp(_eyeHeight, target, Time.deltaTime * CrouchLerp);
        }

        void HandleMove()
        {
            float x = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
            float z = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);

            var wish = transform.right * x + transform.forward * z;
            if (wish.sqrMagnitude > 1f) wish.Normalize();

            float speed = IsCrouching ? CrouchSpeed : WalkSpeed;
            var before = transform.position;

            // Constant downward bias keeps the controller grounded on the floor slab.
            _controller.Move((wish * speed + Vector3.down * 2f) * Time.deltaTime);

            var delta = transform.position - before;
            float moved = new Vector2(delta.x, delta.z).magnitude;
            DistanceWalked += moved;
            _distanceAccumulator += moved;
        }

        /// <summary>World position of the player's eyes - the "head" every cover check uses.</summary>
        public Vector3 HeadPosition => Eye != null ? Eye.transform.position : transform.position;

        // ---- IArenaPlayer ------------------------------------------------------
        //
        // Maps mouse and keyboard onto the same surface a headset presents. The match
        // loop cannot tell the difference, which is what lets the whole game be built
        // and demonstrated before anyone puts a headset on.

        /// <summary>
        /// Lets an automated pilot drive aim and trigger for unattended soak runs, so the
        /// shooting path - raycasts, kills, scoring, wave progression - is exercised
        /// without a human at the controls.
        /// </summary>
        [NonSerialized] public bool BotControlled;
        [NonSerialized] public Vector3 BotAimDirection = Vector3.forward;
        [NonSerialized] public bool BotFire;

        public Vector3 AimOrigin => Eye != null ? Eye.transform.position : transform.position;

        public Vector3 AimDirection =>
            BotControlled ? BotAimDirection
            : Eye != null ? Eye.transform.forward
            : transform.forward;

        public bool FireHeld => BotControlled ? BotFire : (_cursorLocked && Input.GetMouseButton(0));
        public bool GripHeld => Input.GetKey(KeyCode.E);

        /// <summary>
        /// The desktop stand-in for a swung controller. Holding F simulates a committed
        /// punch, so the melee path is exercisable without a headset - it is not a
        /// substitute for feeling one, but it does keep the code path honest.
        /// </summary>
        public float LeftHandSpeed => Input.GetKey(KeyCode.F) ? Core.Combat.Gauntlet.MaxSpeed : 0f;
        public float RightHandSpeed => Input.GetKey(KeyCode.R) ? Core.Combat.Gauntlet.MaxSpeed : 0f;

        /// <summary>Hands sit where a reaching arm would put them: forward and a little down.</summary>
        public Vector3 LeftHandPosition => LeftHand != null ? LeftHand.position : HandPoint(-0.18f);
        public Vector3 RightHandPosition => RightHand != null ? RightHand.position : HandPoint(0.18f);

        /// <summary>Puts the stand-in hands where a held controller would be.</summary>
        void PlaceHands()
        {
            if (LeftHand != null)
            {
                LeftHand.position = HandPoint(-0.18f);
                LeftHand.rotation = Quaternion.LookRotation(AimDirection, Vector3.up);
            }
            if (RightHand != null)
            {
                RightHand.position = HandPoint(0.18f);
                RightHand.rotation = Quaternion.LookRotation(AimDirection, Vector3.up);
            }
        }

        Vector3 HandPoint(float lateral)
        {
            var origin = AimOrigin;
            var fwd = AimDirection;
            return origin + fwd * 0.45f + transform.right * lateral - Vector3.up * 0.25f;
        }

        float _distanceAccumulator;

        public float ConsumeDistanceMoved()
        {
            float d = _distanceAccumulator;
            _distanceAccumulator = 0f;
            return d;
        }

        public void Haptic(bool leftHand, float amplitude, float duration)
        {
            // No haptics on a desktop. Left deliberately empty rather than absent, so the
            // MR implementation is a drop-in and the call sites never branch.
        }
    }
}
