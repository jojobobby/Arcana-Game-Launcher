using System;
using System.IO;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GameLauncher.Platform.Unix
{
    /// <summary>
    /// macOS and Linux have no named events, and a .NET named mutex there lives in a /tmp folder every user shares. So:
    ///   the lock   an exclusive lock on "launcher.lock" in the launcher's own data folder (.NET takes flock(LOCK_EX) for
    ///              FileShare.None); the OS lets go when the process ends, even when it crashes;
    ///   a signal   a Unix domain socket in a folder only this user can use ($XDG_RUNTIME_DIR on Linux, the per-user
    ///              $TMPDIR on macOS), made readable by this user only. A connection is one signal.
    /// The socket name is a hash of the data folder and the signal name: short enough for the 104-byte socket path
    /// limit, and different for a local build, whose data folder differs.
    /// </summary>
    [UnsupportedOSPlatform("windows")]
    internal sealed class UnixInstanceGuard : IInstanceGuard
    {
        public const string LockFileName = "launcher.lock";
        private static readonly TimeSpan LockPoll = TimeSpan.FromMilliseconds(100);

        private readonly string _dataDir;
        private readonly string _socketDir;

        public UnixInstanceGuard(string dataDir, string socketDir)
        {
            _dataDir = dataDir;
            _socketDir = socketDir;
        }

        public IDisposable TryAcquire(TimeSpan wait)
        {
            Directory.CreateDirectory(_dataDir);
            var path = Path.Combine(_dataDir, LockFileName);
            var deadline = DateTime.UtcNow + wait;
            while (true)
            {
                try
                {
                    return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None);
                }
                catch (IOException) when (DateTime.UtcNow < deadline)
                {
                    Thread.Sleep(LockPoll);
                }
                catch (IOException ex)
                {
                    Log.Info($"{path} is locked by another launcher ({ex.Message}).");
                    return null;
                }
            }
        }

        public string SocketPath(string name)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(_dataDir + "\n" + name));
            return Path.Combine(_socketDir, "arcana-launcher-" + Convert.ToHexString(hash, 0, 8).ToLowerInvariant() + ".sock");
        }

        public IDisposable Listen(string name, Action onSignal)
        {
            var path = SocketPath(name);
            // Only one listener per name can be alive (it holds the lock, or the name carries its process id), so a file
            // already there is left by a launcher that died.
            File.Delete(path);
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                socket.Bind(new UnixDomainSocketEndPoint(path));
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                socket.Listen(4);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
            var listening = new Listening(socket, path);
            _ = listening.AcceptAsync(onSignal);
            return listening;
        }

        public bool Signal(string name)
        {
            var path = SocketPath(name);
            if (!File.Exists(path)) return false;
            using (var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified))
            {
                try
                {
                    socket.Connect(new UnixDomainSocketEndPoint(path));
                    socket.Send(new byte[] { 1 });
                    return true;
                }
                catch (SocketException ex)
                {
                    // A socket file nobody listens on: the launcher that made it is gone.
                    Log.Info($"Nothing listens on {path} ({ex.SocketErrorCode}).");
                    return false;
                }
            }
        }

        private sealed class Listening : IDisposable
        {
            private readonly Socket _socket;
            private readonly string _path;
            private readonly CancellationTokenSource _stop = new CancellationTokenSource();

            public Listening(Socket socket, string path)
            {
                _socket = socket;
                _path = path;
            }

            public async Task AcceptAsync(Action onSignal)
            {
                while (!_stop.IsCancellationRequested)
                {
                    try
                    {
                        using (var client = await _socket.AcceptAsync(_stop.Token).ConfigureAwait(false))
                        {
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    catch (ObjectDisposedException)
                    {
                        return;
                    }
                    catch (SocketException ex)
                    {
                        Log.Warn($"Stopped listening on {_path}.", ex);
                        return;
                    }
                    onSignal();
                }
            }

            public void Dispose()
            {
                _stop.Cancel();
                _socket.Dispose();
                try
                {
                    File.Delete(_path);
                }
                catch (IOException ex)
                {
                    Log.Warn($"Could not remove {_path}.", ex);
                }
                _stop.Dispose();
            }
        }
    }
}
