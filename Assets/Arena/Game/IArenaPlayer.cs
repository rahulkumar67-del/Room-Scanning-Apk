using UnityEngine;

namespace Arena.Game
{
    /// <summary>
    /// Everything the match needs to know about a player's body, with no opinion on
    /// whether that body is a headset and two controllers or a mouse and keyboard.
    ///
    /// This is what lets the entire game loop - waves, cover, melee, supply pickups - be
    /// developed and played on a desktop and then run unchanged on a Quest. The MR rig and
    /// the desktop rig are two implementations of this and nothing else differs.
    /// </summary>
    public interface IArenaPlayer
    {
        /// <summary>Eye position. Every cover and line-of-sight check uses this.</summary>
        Vector3 HeadPosition { get; }

        /// <summary>Where a shot starts - the muzzle, not the eye.</summary>
        Vector3 AimOrigin { get; }
        Vector3 AimDirection { get; }

        /// <summary>True on the frame the trigger is pulled, and while it is held.</summary>
        bool FireHeld { get; }

        Vector3 LeftHandPosition { get; }
        Vector3 RightHandPosition { get; }
        /// <summary>Controller speed in m/s. What arms a punch.</summary>
        float LeftHandSpeed { get; }
        float RightHandSpeed { get; }

        /// <summary>Held to revive a downed teammate, and to grab from a supply cache.</summary>
        bool GripHeld { get; }

        /// <summary>Metres moved since the previous frame. Feeds the distance-walked stat.</summary>
        float ConsumeDistanceMoved();

        /// <summary>No-op on a desktop; a real pulse on a controller.</summary>
        void Haptic(bool leftHand, float amplitude, float duration);
    }
}
