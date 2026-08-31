using System;

namespace Arena.Core.Room
{
    /// <summary>
    /// Supplies one <see cref="ArenaRoom"/>. The whole point of this interface is that
    /// gameplay never learns where the room came from: MRUK on a Quest, a procedural
    /// generator in the Editor, or a JSON capture replayed in a test all look identical.
    ///
    /// Callback-shaped rather than returning a value because loading scene data on device
    /// is genuinely asynchronous and may require a trip through system Space Setup.
    /// </summary>
    public interface IRoomSource
    {
        /// <summary>Human-readable, shown in the debug overlay so you know what you are playing.</summary>
        string SourceName { get; }

        /// <summary>
        /// Exactly one of the callbacks fires, exactly once. Implementations may call back
        /// synchronously, so callers must not assume a frame has passed.
        /// </summary>
        void BeginLoad(Action<ArenaRoom> onLoaded, Action<string> onFailed);
    }
}
