using System;
using System.Collections.Generic;

namespace BlockbusterAndy.VersionControl
{
    internal enum LoreChangeKind
    {
        Changed,
        Added,
        Deleted,
        Moved,
    }

    /// <summary>
    /// One row in the window: an asset together with its .meta file, so the two are always committed together.
    /// </summary>
    internal sealed class LoreChange
    {
        const string MetaSuffix = ".meta";

        /// <summary>From the repository's top folder.</summary>
        public string Path;

        /// <summary>The path Unity knows the file by, or null for a file outside the Unity project.</summary>
        public string AssetPath;

        public string FullPath;
        public LoreChangeKind Kind;
        public bool IsFolder;
        public bool WithMeta;
        public long Size;

        /// <summary>The paths Lore needs to be told about: the file, its .meta, or both.</summary>
        public readonly List<string> Paths = new List<string>();

        public static List<LoreChange> Group(IReadOnlyList<LoreFile> files)
        {
            var byPath = new Dictionary<string, LoreFile>(StringComparer.Ordinal);
            var foldersWithChanges = new HashSet<string>(StringComparer.Ordinal);
            foreach (LoreFile file in files)
            {
                byPath[file.Path] = file;
                for (int slash = file.Path.LastIndexOf('/'); slash > 0; slash = file.Path.LastIndexOf('/', slash - 1))
                    foldersWithChanges.Add(file.Path.Substring(0, slash));
            }

            var changes = new List<LoreChange>();
            foreach (LoreFile file in files)
            {
                if (IsMeta(file) && byPath.ContainsKey(file.Path.Substring(0, file.Path.Length - MetaSuffix.Length)))
                    continue; // drawn with its asset

                byPath.TryGetValue(file.Path + MetaSuffix, out LoreFile meta);

                // Lore adds and removes a folder along with the files in it, so only an empty one needs naming.
                bool nameItself = !file.IsDirectory || !foldersWithChanges.Contains(file.Path);
                if (!nameItself && meta == null) continue;

                var change = new LoreChange
                {
                    Path = file.Path,
                    Kind = KindOf(file.Action),
                    IsFolder = file.IsDirectory,
                    WithMeta = meta != null,
                    Size = file.Size,
                };
                if (nameItself) change.Paths.Add(file.Path);
                if (meta != null) change.Paths.Add(meta.Path);
                changes.Add(change);
            }

            changes.Sort((a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
            return changes;
        }

        static bool IsMeta(LoreFile file) =>
            !file.IsDirectory && file.Path.EndsWith(MetaSuffix, StringComparison.OrdinalIgnoreCase);

        static LoreChangeKind KindOf(string action)
        {
            switch (action)
            {
                case "add":
                case "copy": return LoreChangeKind.Added;
                case "delete": return LoreChangeKind.Deleted;
                case "move": return LoreChangeKind.Moved;
                default: return LoreChangeKind.Changed;
            }
        }
    }
}
