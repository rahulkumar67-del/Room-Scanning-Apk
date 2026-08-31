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
    public sealed class DesktopRig : MonoBehaviour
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

            _eyeHeight = StandingEyeHeight;
            _yaw = transform.eulerAngles.y;
            LockCursor(true);
        }

        void Update()
        {
            HandleCursor();
            if (_cursorLocked) HandleLook();
            HandleCrouch();
            HandleMove();

            Eye.transform.localPosition = new Vector3(0f, _eyeHeight, 0f);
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
            DistanceWalked += new Vector2(delta.x, delta.z).magnitude;
        }

        /// <summary>World position of the player's eyes - the "head" every cover check uses.</summary>
        public Vector3 HeadPosition => Eye != null ? Eye.transform.position : transform.position;
    }
}
