using System;

namespace GameLauncher.Platform
{
    /// <summary>
    /// One Arcana Launcher per user session: two would download into and swap the same folders. A second start wakes the
    /// first (which comes to the front) and exits; a launcher that just updated itself tells the old one its window is up.
    /// Signals are named (<see cref="LauncherInfo.ShowEventName"/>, LauncherSelfUpdate.StartedSignal) and per user.
    /// </summary>
    internal interface IInstanceGuard
    {
        /// <summary>
        /// Takes the one-launcher lock, waiting up to <paramref name="wait"/> (a launcher that just updated waits for the
        /// old one to let go). Null when another launcher holds it. Disposing lets go; do it on the thread that took it.
        /// </summary>
        IDisposable TryAcquire(TimeSpan wait);

        /// <summary>Calls <paramref name="onSignal"/> (on a pool thread) each time another process signals <paramref name="name"/>.</summary>
        IDisposable Listen(string name, Action onSignal);

        /// <summary>Wakes the process listening on <paramref name="name"/>. False when nothing listens.</summary>
        bool Signal(string name);
    }
}
