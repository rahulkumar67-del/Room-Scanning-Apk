using Arena.Core.Room;
using UnityEngine;

namespace Arena.Game
{
    /// <summary>
    /// An ammunition cache sitting on a real horizontal surface.
    ///
    /// You collect it by physically reaching out and holding a hand on it, not by walking
    /// over a trigger. That is the point: the reload is a trip across the room to your own
    /// coffee table, and it is the shot the concept is built around.
    /// </summary>
    public sealed class SupplyCache : MonoBehaviour
    {
        public const int RoundsPerCache = 12;
        public const float GrabRadius = 0.28f;
        /// <summary>Brief hold so a hand swinging past does not hoover it up by accident.</summary>
        public const float ChannelDuration = 0.4f;

        public SurfaceKind Surface { get; private set; }
        public float ChannelProgress => Mathf.Clamp01(_channel / ChannelDuration);

        float _channel;
        float _bob;
        Transform _box;

        public void Initialize(SupplySite site)
        {
            Surface = site.Kind;
            _box = transform.Find("Box");
        }

        /// <summary>Returns true on the frame the cache is collected.</summary>
        public bool Tick(float deltaTime, Vector3 leftHand, Vector3 rightHand)
        {
            // A slow bob makes it legible as a pickup rather than scenery.
            _bob += deltaTime;
            if (_box != null)
                _box.localPosition = Vector3.up * (0.10f + Mathf.Sin(_bob * 2.2f) * 0.02f);

            bool touching =
                Vector3.Distance(leftHand, transform.position) <= GrabRadius ||
                Vector3.Distance(rightHand, transform.position) <= GrabRadius;

            if (!touching)
            {
                // Decay rather than reset, so a shaky hand does not have to start over.
                _channel = Mathf.Max(0f, _channel - deltaTime * 2f);
                return false;
            }

            _channel += deltaTime;
            return _channel >= ChannelDuration;
        }
    }
}
