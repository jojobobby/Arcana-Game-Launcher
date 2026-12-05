using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;

namespace GameLauncher.Platform.Windows
{
    /// <summary>
    /// A session-local named mutex and named events, as every Windows launcher since 1.0.10 uses them. The mutex has the
    /// name installer/ArcanaLauncher.iss gives AppMutex, so setup and uninstall wait until the launcher is closed, and the
    /// event names are the ones an older launcher waits on while it updates itself into this one. Mutex ownership belongs
    /// to the thread that took it: take and dispose it on the UI thread.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class WindowsInstanceGuard : IInstanceGuard
    {
        private const int AsfwAny = -1;

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);

        private readonly string _mutexName;

        public WindowsInstanceGuard(string mutexName = null)
        {
            _mutexName = mutexName ?? LauncherInfo.MutexName;
        }

        public IDisposable TryAcquire(TimeSpan wait)
        {
            var mutex = new Mutex(false, _mutexName);
            bool owned;
            try
            {
                owned = mutex.WaitOne(wait);
            }
            catch (AbandonedMutexException)
            {
                // A launcher that crashed still held it: it is ours now.
                owned = true;
            }
            if (owned) return new Held(mutex);
            mutex.Dispose();
            return null;
        }

        public IDisposable Listen(string name, Action onSignal)
        {
            var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
            var wait = ThreadPool.RegisterWaitForSingleObject(handle, (state, timedOut) => onSignal(), null, Timeout.Infinite, false);
            return new Listening(handle, wait);
        }

        public bool Signal(string name)
        {
            // Lets the woken launcher take the foreground (Windows refuses it to a process the user did not just click).
            AllowSetForegroundWindow(AsfwAny);
            if (!EventWaitHandle.TryOpenExisting(name, out var handle)) return false;
            using (handle)
                handle.Set();
            return true;
        }

        /// <summary>Releases and closes the mutex so it no longer exists (setup's AppMutex check looks for existence).</summary>
        private sealed class Held : IDisposable
        {
            private Mutex _mutex;

            public Held(Mutex mutex)
            {
                _mutex = mutex;
            }

            public void Dispose()
            {
                if (_mutex == null) return;
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch (ApplicationException ex)
                {
                    Log.Warn("The launcher mutex was not held by this thread when it was let go.", ex);
                }
                _mutex.Dispose();
                _mutex = null;
            }
        }

        private sealed class Listening : IDisposable
        {
            private readonly EventWaitHandle _handle;
            private readonly RegisteredWaitHandle _wait;

            public Listening(EventWaitHandle handle, RegisteredWaitHandle wait)
            {
                _handle = handle;
                _wait = wait;
            }

            public void Dispose()
            {
                _wait.Unregister(null);
                _handle.Dispose();
            }
        }
    }
}
