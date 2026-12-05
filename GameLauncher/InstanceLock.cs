using System;
using System.IO;
using System.Net.Sockets;
using GameLauncher.Platform;

namespace GameLauncher
{
    /// <summary>
    /// This process's hold on the one-launcher lock, and its ear for a second start (<see cref="ShowRequested"/>). Let go
    /// before starting another launcher or the installer (which must not see this one as running), and taken again when
    /// that fails.
    /// </summary>
    internal sealed class InstanceLock
    {
        private readonly IInstanceGuard _guard;
        private IDisposable _held;
        private IDisposable _listening;

        public InstanceLock(IInstanceGuard guard)
        {
            _guard = guard;
        }

        /// <summary>Raised on a pool thread when a second launcher starts.</summary>
        public event Action ShowRequested;

        /// <summary>Takes the lock (again, after a failed self-update). False when another launcher has it.</summary>
        public bool Acquire(TimeSpan wait)
        {
            if (_held != null) return true;
            _held = _guard.TryAcquire(wait);
            if (_held == null) return false;
            try
            {
                _listening = _guard.Listen(LauncherInfo.ShowEventName, () => ShowRequested?.Invoke());
            }
            catch (Exception ex) when (ex is IOException || ex is SocketException || ex is UnauthorizedAccessException)
            {
                // Not fatal: this launcher works, a second start just cannot bring it to the front.
                Log.Warn("Could not listen for a second launcher start; it will not bring this window to the front.", ex);
            }
            return true;
        }

        public void Release()
        {
            _listening?.Dispose();
            _listening = null;
            _held?.Dispose();
            _held = null;
        }
    }
}
