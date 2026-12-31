using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace BlockbusterAndy.VersionControl
{
    /// <summary>The Lore operations the window offers, on the repository in one folder.</summary>
    internal sealed class LoreRepository
    {
        const int HistoryLength = 200;

        readonly string _root;
        readonly string _projectPrefix; // "" when the Unity project is the repository's top folder, else "Game/"

        public LoreRepository(string root, string projectFolder)
        {
            _root = root;
            _projectPrefix = projectFolder.Length > root.Length ? projectFolder.Substring(root.TrimEnd('/').Length + 1) + "/" : string.Empty;
        }

        /// <summary>The repository the Unity project is in, or null. The project may be a subfolder of it.</summary>
        public static LoreRepository Find(string projectFolder)
        {
            projectFolder = projectFolder.Replace('\\', '/').TrimEnd('/');
            for (string folder = projectFolder; !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder)?.Replace('\\', '/'))
                if (File.Exists(Path.Combine(folder, ".lore", "instance"))) return new LoreRepository(folder, projectFolder);
            return null;
        }

        /// <summary>Groups files into rows and works out where each one is for Unity and on disk.</summary>
        public List<LoreChange> ToChanges(IReadOnlyList<LoreFile> files)
        {
            List<LoreChange> changes = LoreChange.Group(files);
            foreach (LoreChange change in changes)
            {
                change.FullPath = _root + "/" + change.Path;
                if (change.Path.StartsWith(_projectPrefix, StringComparison.Ordinal))
                    change.AssetPath = change.Path.Substring(_projectPrefix.Length);
            }

            return changes;
        }

        /// <summary>The changed files on disk. Never asks the server, which takes 10 s to give up when it is away.</summary>
        public async Task<(LoreStatus status, string error)> ScanAsync()
        {
            LoreResult result = await LoreCli.RunAsync(_root, "--offline", "status", "--scan");
            return result.Ok ? (await ParseAsync(result, LoreParser.ParseStatus), null) : (null, result.Error);
        }

        /// <summary>How this copy compares with the server.</summary>
        public async Task<LoreStatus> CheckServerAsync()
        {
            LoreResult result = await LoreCli.RunAsync(_root, "status", "--revision-only");
            return result.Ok ? LoreParser.ParseStatus(result.Output) : new LoreStatus();
        }

        /// <summary>
        /// Commits exactly <paramref name="paths"/>. Anything else that was staged, here or in Lore Desktop, is
        /// unstaged first, and the staged list is checked before the commit. Returns an error, or null.
        /// </summary>
        public async Task<string> CommitAsync(IReadOnlyCollection<string> paths, string message, bool offline)
        {
            var wanted = new HashSet<string>(paths, StringComparer.Ordinal);

            (List<string> others, string error) = await StagedOutsideAsync(wanted);
            if (error != null) return error;
            if (others.Count > 0)
            {
                LoreResult unstage = await RunOnPathsAsync("unstage", others);
                if (!unstage.Ok) return unstage.Error;
            }

            LoreResult stage = await RunOnPathsAsync("stage", wanted);
            if (!stage.Ok) return stage.Error;

            (others, error) = await StagedOutsideAsync(wanted);
            if (error != null) return error;
            if (others.Count > 0) return "Nothing was committed: Lore also staged " + others[0] + ", which isn't ticked.";

            LoreResult commit = offline
                ? await LoreCli.RunAsync(_root, "--offline", "commit", "--", message)
                : await LoreCli.RunAsync(_root, "commit", "--", message);
            return commit.Ok ? null : commit.Error;
        }

        public async Task<string> PushAsync()
        {
            LoreResult result = await LoreCli.RunAsync(_root, "push");
            return result.Ok ? null : result.Error;
        }

        /// <summary>Puts changed and deleted files back to the last commit. The edits are lost.</summary>
        public async Task<string> UndoAsync(IReadOnlyCollection<string> paths)
        {
            LoreResult unstage = await RunOnPathsAsync("unstage", paths);
            if (!unstage.Ok) return unstage.Error;
            LoreResult reset = await RunOnPathsAsync("reset", paths, offline: false); // old contents live on the server
            return reset.Ok ? null : reset.Error;
        }

        public async Task<(List<LoreRevision> revisions, string error)> HistoryAsync()
        {
            LoreResult result = await LoreCli.RunAsync(_root, "history", HistoryLength.ToString());
            return result.Ok ? (await ParseAsync(result, LoreParser.ParseHistory), null) : (null, result.Error);
        }

        public async Task<(List<LoreFile> files, string error)> RevisionFilesAsync(LoreRevision revision)
        {
            LoreResult result = await LoreCli.RunAsync(_root, "revision", "info", "--delta", revision.Id);
            return result.Ok ? (await ParseAsync(result, LoreParser.ParseDelta), null) : (null, result.Error);
        }

        /// <summary>The text changes in one file: against the last commit, or those <paramref name="revision"/> made.</summary>
        public async Task<string> DiffAsync(string path, LoreRevision revision = null)
        {
            LoreResult result;
            if (revision == null) result = await LoreCli.RunAsync(_root, "diff", "--", path);
            else if (revision.Parent == null) return "Added in the first revision.";
            else result = await LoreCli.RunAsync(_root, "diff", "--source", revision.Parent, "--target", revision.Id, "--", path);
            return result.Ok ? await ParseAsync(result, LoreParser.ParseDiff) : result.Error;
        }

        async Task<(List<string> paths, string error)> StagedOutsideAsync(HashSet<string> wanted)
        {
            (LoreStatus status, string error) = await ScanAsync();
            if (error != null) return (null, error);

            // Folders follow the files in them, so only files can be out of place.
            List<string> others = status.Files
                .Where(f => f.Staged && !f.IsDirectory && !wanted.Contains(f.Path))
                .Select(f => f.Path).ToList();
            return (others, null);
        }

        /// <summary>
        /// Hands the paths over in a file, because a long list doesn't fit on a command line. They are absolute:
        /// lore reads relative ones from the list's own folder, and skips a path it can't place without an error.
        /// </summary>
        async Task<LoreResult> RunOnPathsAsync(string command, IEnumerable<string> paths, bool offline = true)
        {
            string list = Path.Combine(Path.GetTempPath(), "lore-paths-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllLines(list, paths.Select(p => _root + "/" + p), new UTF8Encoding(false));
                return offline
                    ? await LoreCli.RunAsync(_root, "--offline", command, "--targets", list)
                    : await LoreCli.RunAsync(_root, command, "--targets", list);
            }
            catch (IOException e)
            {
                return new LoreResult(false, string.Empty, e.Message);
            }
            finally
            {
                File.Delete(list);
            }
        }

        static Task<T> ParseAsync<T>(LoreResult result, Func<string, T> parse) => Task.Run(() => parse(result.Output));
    }
}
