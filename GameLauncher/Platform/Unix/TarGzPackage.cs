using System;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;

namespace GameLauncher.Platform.Unix
{
    /// <summary>
    /// Unpacks a .tar.gz (the macOS and Linux game packages, and the launcher's own) into an empty folder:
    ///   - regular files and directories only: a symlink, hard link, device or anything else fails the whole package;
    ///   - every path relative and inside the folder (ManifestEntry.SafePath), each written once;
    ///   - a file keeps its Unix permission bits (rwx for user, group, other; never setuid, setgid or sticky).
    /// Directories get the default mode. Nothing is followed or overwritten, so a package cannot write outside the folder.
    /// </summary>
    internal static class TarGzPackage
    {
        private const UnixFileMode PermissionBits =
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
            UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
            UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

        public static void Unpack(string package, string folder)
        {
            Directory.CreateDirectory(folder);
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
            using (var file = File.OpenRead(package))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            using (var reader = new TarReader(gzip))
            {
                TarEntry entry;
                while ((entry = reader.GetNextEntry()) != null)
                {
                    var kind = entry.EntryType;
                    // A pax global header carries defaults for the entries after it, not a file.
                    if (kind == TarEntryType.GlobalExtendedAttributes) continue;
                    var isFile = kind == TarEntryType.RegularFile || kind == TarEntryType.V7RegularFile;
                    if (!isFile && kind != TarEntryType.Directory)
                        throw new InvalidDataException($"{entry.Name} is a {kind}; the package may hold only files and folders.");

                    var name = entry.Name.Replace('\\', '/');
                    while (name.StartsWith("./", StringComparison.Ordinal)) name = name.Substring(2);
                    name = name.TrimEnd('/');
                    if (name.Length == 0 || name == ".")
                    {
                        if (isFile) throw new InvalidDataException("The package holds a file without a name.");
                        continue;
                    }
                    var relative = ManifestEntry.SafePath(name);
                    var target = relative == null ? null : Path.GetFullPath(Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar)));
                    if (target == null || !target.StartsWith(root, StringComparison.Ordinal))
                        throw new InvalidDataException($"{entry.Name} would land outside the game folder.");

                    if (!isFile)
                    {
                        Directory.CreateDirectory(target);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (File.Exists(target) || Directory.Exists(target))
                        throw new InvalidDataException($"{entry.Name} is in the package twice.");
                    using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        entry.DataStream?.CopyTo(output);
                    UnixFiles.SetMode(target, entry.Mode & PermissionBits);
                }
            }
        }
    }
}
