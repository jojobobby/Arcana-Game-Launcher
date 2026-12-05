using System;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Text;
using GameLauncher.Platform;
using GameLauncher.Platform.Unix;
using GameLauncher.Platform.Windows;

namespace GameLauncher.Tests
{
    /// <summary>The platform pieces the tests share. Formats are plain objects, so every OS's is tested on every OS.</summary>
    internal static class TestPlatforms
    {
        public static readonly IGameClientFormat Windows = new WindowsGameFormat();
        public static readonly IGameClientFormat Linux = new LinuxGameFormat();
        public static readonly IGameClientFormat Mac = new MacGameFormat();

        /// <summary>How this OS keeps the access code: DPAPI on Windows, a 0600 file elsewhere.</summary>
        public static ISecretStore Secrets
        {
            get
            {
                if (OperatingSystem.IsWindows()) return new DpapiSecretStore();
                return new PrivateFileSecretStore();
            }
        }

        /// <summary>
        /// Where the tests' Unix sockets go: the temp folder itself, as on macOS in use. A folder inside it would pass the
        /// 104-byte socket path limit under macOS's long per-user temp folder. Names are hashed per data folder, so each
        /// test's are its own.
        /// </summary>
        public static string SocketDir => Path.GetTempPath();

        /// <summary>An installer used only for the URLs it asks.</summary>
        public static ClientInstaller Installer(LauncherChannel channel, IGameClientFormat format = null) =>
            new ClientInstaller(new FakeServer().Client(), channel, format ?? Windows, Path.GetTempPath(), Path.GetTempPath(),
                volumeOf: path => "/");

        /// <summary>A folder of its own under the temp folder, made empty.</summary>
        public static string NewFolder(string prefix)
        {
            var folder = Path.Combine(Path.GetTempPath(), prefix + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }
    }

    /// <summary>tar.gz packages built the way the release scripts build them (GNU/pax tar), plus the entries they must never hold.</summary>
    internal static class TestPackages
    {
        public const UnixFileMode Regular = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

        public static TarEntry File(string name, string body, UnixFileMode mode = Regular)
        {
            var entry = new PaxTarEntry(TarEntryType.RegularFile, name)
            {
                Mode = mode,
                DataStream = new MemoryStream(Encoding.UTF8.GetBytes(body)),
            };
            return entry;
        }

        public static TarEntry Folder(string name) =>
            new PaxTarEntry(TarEntryType.Directory, name) { Mode = UnixFiles.Executable };

        public static TarEntry Link(string name, string target, TarEntryType kind = TarEntryType.SymbolicLink) =>
            new PaxTarEntry(kind, name) { LinkName = target };

        public static byte[] TarGz(params TarEntry[] entries)
        {
            using (var memory = new MemoryStream())
            {
                using (var gzip = new GZipStream(memory, CompressionLevel.Fastest, leaveOpen: true))
                using (var writer = new TarWriter(gzip, TarEntryFormat.Pax, leaveOpen: true))
                    foreach (var entry in entries)
                        writer.WriteEntry(entry);
                return memory.ToArray();
            }
        }

        /// <summary>Writes <paramref name="bytes"/> to a new file in <paramref name="folder"/>; returns its path.</summary>
        public static string Save(string folder, byte[] bytes, string name = "package.tar.gz")
        {
            var path = Path.Combine(folder, name);
            System.IO.File.WriteAllBytes(path, bytes);
            return path;
        }
    }
}
