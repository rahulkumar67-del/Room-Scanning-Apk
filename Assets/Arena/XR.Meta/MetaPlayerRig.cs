using Arena.Game;
using UnityEngine;

namespace Arena.XR.Meta
{
    /// <summary>
    /// The headset implementation of <see cref="IArenaPlayer"/>.
    ///
    /// This is the entire difference between the desktop build and the Quest build. The
    /// match loop, the wave director, the cover logic and the scoring are all shared and
    /// unchanged - only the body swaps. If something plays correctly in the simulator it
    /// plays correctly here, which is what makes a headset-only bug rare rather than
    /// routine.
    ///
    /// There is no locomotion of any kind, deliberately. The player moves by walking in
    /// their actual room, which is both the concept and the safety rule.
    /// </summary>
    public sealed class MetaPlayerRig : MonoBehaviour, IArenaPlayer
    {
        [Tooltip("Assigned by the scene builder from the OVRCameraRig.")]
        public Transform CenterEye;
        public Transform LeftHand;
        public Transform RightHand;

        [Tooltip("Controller vibration is capped so a long burst cannot become unpleasant.")]
        public float MaxHapticDuration = 0.2f;

        Vector3 _lastFlatPosition;
        float _distanceAccumulator;
        bool _hasLastPosition;

#if ARENA_HAS_META_CORE
        float _leftHapticUntil;
        float _rightHapticUntil;
#endif

        void Update()
        {
            TrackDistance();
            TickHaptics();
        }

        /// <summary>
        /// Accumulates real walked distance from head movement, ignoring the vertical
        /// axis so crouching does not register as travel.
        /// </summary>
        void TrackDistance()
        {
            var flat = new Vector3(HeadPosition.x, 0f, HeadPosition.z);
            if (_hasLastPosition)
            {
                float moved = Vector3.Distance(flat, _lastFlatPosition);
                // Reject teleport-sized jumps from tracking recovery or a recentre.
                if (moved < 0.5f) _distanceAccumulator += moved;
            }
            _lastFlatPosition = flat;
            _hasLastPosition = true;
        }

        void TickHaptics()
        {
#if ARENA_HAS_META_CORE
            if (_leftHapticUntil > 0f && Time.time >= _leftHapticUntil)
            {
                _leftHapticUntil = 0f;
                OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.LTouch);
            }
            if (_rightHapticUntil > 0f && Time.time >= _rightHapticUntil)
            {
                _rightHapticUntil = 0f;
                OVRInput.SetControllerVibration(0f, 0f, OVRInput.Controller.RTouch);
            }
#endif
        }

        // ---- IArenaPlayer ------------------------------------------------------

        public Vector3 HeadPosition =>
            CenterEye != null ? CenterEye.position : transform.position;

        /// <summary>Shots leave the controller, not the eye - the gun is in your hand.</summary>
        public Vector3 AimOrigin =>
            RightHand != null ? RightHand.position : HeadPosition;

        public Vector3 AimDirection =>
            RightHand != null ? RightHand.forward
            : CenterEye != null ? CenterEye.forward
            : transform.forward;

        public Vector3 LeftHandPosition =>
            LeftHand != null ? LeftHand.position : HeadPosition;

        public Vector3 RightHandPosition =>
            RightHand != null ? RightHand.position : HeadPosition;

#if ARENA_HAS_META_CORE
        public bool FireHeld =>
            OVRInput.Get(OVRInput.Axis1D.SecondaryIndexTrigger) > 0.55f ||
            OVRInput.Get(OVRInput.Axis1D.PrimaryIndexTrigger) > 0.55f;

        public bool GripHeld =>
            OVRInput.Get(OVRInput.Axis1D.SecondaryHandTrigger) > 0.5f ||
            OVRInput.Get(OVRInput.Axis1D.PrimaryHandTrigger) > 0.5f;

        /// <summary>
        /// Controller speed drives melee damage. Taken from the tracked velocity rather
        /// than differencing positions, because the runtime's value is smoothed against
        /// the dropped frames that happen during exactly the fast motion we care about.
        /// </summary>
        public float LeftHandSpeed =>
            OVRInput.GetLocalControllerVelocity(OVRInput.Controller.LTouch).magnitude;

        public float RightHandSpeed =>
            OVRInput.GetLocalControllerVelocity(OVRInput.Controller.RTouch).magnitude;

        public void Haptic(bool leftHand, float amplitude, float duration)
        {
            float amp = Mathf.Clamp01(amplitude);
            float until = Time.time + Mathf.Min(duration, MaxHapticDuration);

            if (leftHand)
            {
                OVRInput.SetControllerVibration(1f, amp, OVRInput.Controller.LTouch);
                _leftHapticUntil = until;
            }
            else
            {
                OVRInput.SetControllerVibration(1f, amp, OVRInput.Controller.RTouch);
                _rightHapticUntil = until;
            }
        }
#else
        // Without the Meta SDK the rig still compiles, so the project opens and the
        // desktop simulator runs on a machine with no XR packages installed.
        public bool FireHeld => false;
        public bool GripHeld => false;
        public float LeftHandSpeed => 0f;
        public float RightHandSpeed => 0f;
        public void Haptic(bool leftHand, float amplitude, float duration) { }
#endif

        public float ConsumeDistanceMoved()
        {
            float d = _distanceAccumulator;
            _distanceAccumulator = 0f;
            return d;
        }
    }
}
