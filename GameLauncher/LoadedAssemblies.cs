using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace GameLauncher
{
    /// <summary>
    /// Loads every assembly the launcher references, directly or through others, before a self-update puts another
    /// launcher at this one's path. A single-file launcher reads each assembly out of its own file, by path, the first
    /// time it is used; after the swap that path holds the new release (or a broken one), so a first use would read the
    /// wrong file. On Linux the process then dies of SIGBUS reading past the end of a smaller file (seen in the Linux
    /// end-to-end run with a broken release). An assembly already loaded stays mapped from the old file, which the rename
    /// keeps alive, so the old launcher can still roll back, show its dialog and close.
    /// </summary>
    internal static class LoadedAssemblies
    {
        public static void LoadAll()
        {
            var clock = Stopwatch.StartNew();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Queue<Assembly>();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                seen.Add(assembly.FullName);
                pending.Enqueue(assembly);
            }
            var loaded = 0;
            var missing = 0;
            while (pending.Count > 0)
            {
                foreach (var reference in pending.Dequeue().GetReferencedAssemblies())
                {
                    if (!seen.Add(reference.FullName)) continue;
                    try
                    {
                        pending.Enqueue(Assembly.Load(reference));
                        loaded++;
                    }
                    catch (Exception ex) when (ex is FileNotFoundException || ex is FileLoadException || ex is BadImageFormatException)
                    {
                        // A reference the build left out (another platform's): this launcher never uses it.
                        missing++;
                        Log.Info($"Not loading {reference.Name} before the swap: {ex.GetType().Name}.");
                    }
                }
            }
            Log.Info($"Loaded {loaded} more assemblies before the swap in {clock.ElapsedMilliseconds} ms" +
                     (missing > 0 ? $" ({missing} not in this build)." : "."));
        }
    }
}
