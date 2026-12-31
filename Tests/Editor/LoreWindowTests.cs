using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;

namespace BlockbusterAndy.VersionControl.Tests
{
    // The Lore window's logic. The tests that run lore.exe use a throwaway offline repository in the temp folder,
    // never the project's own; they are skipped on a machine without the Lore CLI.
    public class LoreWindowTests
    {
        private string _root;
        private LoreRepository _repository;

        [TearDown]
        public void DeleteRepository()
        {
            if (_root != null && Directory.Exists(_root)) Directory.Delete(_root, true);
            _root = null;
        }

        [Test]
        public void Group_PutsAnAssetAndItsMetaInOneRow()
        {
            List<LoreChange> changes = LoreChange.Group(new[]
            {
                File("Assets/Hero.prefab", "keep"), File("Assets/Hero.prefab.meta", "keep"), File("Assets/Alone.png.meta", "keep"),
            });

            CollectionAssert.AreEqual(new[] { "Assets/Alone.png.meta", "Assets/Hero.prefab" }, changes.Select(c => c.Path));
            CollectionAssert.AreEquivalent(new[] { "Assets/Hero.prefab", "Assets/Hero.prefab.meta" }, changes[1].Paths);
            Assert.IsTrue(changes[1].WithMeta);
        }

        [Test]
        public void Group_NamesAFolderOnlyWhenItIsEmpty()
        {
            List<LoreChange> changes = LoreChange.Group(new[]
            {
                Folder("Assets/Full"), File("Assets/Full.meta", "add"), File("Assets/Full/a.txt", "add"), Folder("Assets/Empty"),
            });

            CollectionAssert.AreEqual(new[] { "Assets/Empty" }, changes.Single(c => c.Path == "Assets/Empty").Paths);
            CollectionAssert.AreEqual(new[] { "Assets/Full.meta" }, changes.Single(c => c.Path == "Assets/Full").Paths);
        }

        [TestCase("plain", "plain")]
        [TestCase("", "\"\"")]
        [TestCase("two words", "\"two words\"")]
        [TestCase("say \"hi\"", "\"say \\\"hi\\\"\"")]
        [TestCase("ends with slash \\", "\"ends with slash \\\\\"")]
        public void JoinArguments_QuotesForWindows(string argument, string expected)
        {
            Assert.AreEqual(expected, LoreCli.JoinArguments(argument));
        }

        [Test]
        public async Task Commit_TakesOnlyTheTickedFiles()
        {
            await CreateRepository();
            Write("Assets/ticked ünï.txt", "1");
            Write("Assets/unticked.txt", "1");
            Write("Assets/New/inside.txt", "1");
            // Someone staged everything beforehand, for example in Lore Desktop.
            Assert.IsTrue((await LoreCli.RunAsync(_root, "--offline", "stage", "--scan", ".")).Ok);

            const string message = "First \"quoted\" line\n\n-- second line \\";
            Assert.IsNull(await _repository.CommitAsync(new[] { "Assets/ticked ünï.txt" }, message, true));

            CollectionAssert.AreEquivalent(new[] { "Assets/unticked.txt", "Assets/New/inside.txt" }, await ChangedFiles());
            LoreRevision revision = (await _repository.HistoryAsync()).revisions.Single();
            Assert.AreEqual(message, revision.Message);
            Assert.IsNull(revision.Parent);
            Assert.Less((DateTime.Now - revision.Date).Duration().TotalMinutes, 5);
            List<LoreChange> files = LoreChange.Group((await _repository.RevisionFilesAsync(revision)).files);
            Assert.IsTrue(files.Any(f => f.Path == "Assets/ticked ünï.txt" && f.Kind == LoreChangeKind.Added));
        }

        [Test]
        public async Task Commit_RecordsDeletedFilesAndFolders()
        {
            await CreateRepository();
            Write("Assets/Old/a.txt", "1");
            Write("Assets/Old/b.txt", "1");
            await CommitEverything("one");
            Directory.Delete(Path.Combine(_root, "Assets/Old"), true);

            await CommitEverything("two");

            CollectionAssert.IsEmpty((await _repository.ScanAsync()).status.Files);
            Assert.AreEqual(2, (await _repository.HistoryAsync()).revisions.Count);
        }

        [Test]
        public async Task Diff_ShowsPendingAndCommittedChanges()
        {
            await CreateRepository();
            Write("Assets/a.txt", "before\n");
            await CommitEverything("one");
            Write("Assets/a.txt", "after\n");
            StringAssert.Contains("+after", await _repository.DiffAsync("Assets/a.txt"));

            await CommitEverything("two");
            LoreRevision latest = (await _repository.HistoryAsync()).revisions[0];
            StringAssert.Contains("-before", await _repository.DiffAsync("Assets/a.txt", latest));
        }

        [Test]
        public async Task Undo_RestoresTheNamedFilesAndLeavesTheRest()
        {
            await CreateRepository();
            Write("Assets/changed.txt", "old");
            Write("Assets/deleted.txt", "old");
            Write("Assets/kept.txt", "old");
            await CommitEverything("one");
            Write("Assets/changed.txt", "new");
            Write("Assets/kept.txt", "new");
            System.IO.File.Delete(Path.Combine(_root, "Assets/deleted.txt"));

            Assert.IsNull(await _repository.UndoAsync(new[] { "Assets/changed.txt", "Assets/deleted.txt" }));

            Assert.AreEqual("old", Read("Assets/changed.txt"));
            Assert.AreEqual("old", Read("Assets/deleted.txt"));
            Assert.AreEqual("new", Read("Assets/kept.txt"));
        }

        [Test]
        public async Task Push_WithoutAServer_ReturnsLoresOwnError()
        {
            await CreateRepository();
            StringAssert.Contains("No remote", await _repository.PushAsync());
        }

        [Test]
        public async Task Find_WorksForAUnityProjectInASubfolder()
        {
            await CreateRepository();
            Write("Game/Assets/a.txt", "1");
            Write("notes.txt", "1");

            LoreRepository repository = LoreRepository.Find(_root + "/Game");

            List<LoreChange> changes = repository.ToChanges((await repository.ScanAsync()).status.Files);
            LoreChange asset = changes.Single(c => c.Path == "Game/Assets/a.txt");
            Assert.AreEqual("Assets/a.txt", asset.AssetPath);
            Assert.IsTrue(System.IO.File.Exists(asset.FullPath));
            Assert.IsNull(changes.Single(c => c.Path == "notes.txt").AssetPath);
            Assert.IsNull(await repository.CommitAsync(asset.Paths, "one", true));
            CollectionAssert.AreEqual(new[] { "notes.txt" }, await ChangedFiles());
        }

        [Test]
        public void Find_OutsideARepository_ReturnsNull()
        {
            Assert.IsNull(LoreRepository.Find(Path.GetTempPath()));
        }

        private async Task CreateRepository()
        {
            if (LoreCli.FindExe() == null) Assert.Ignore("The Lore CLI isn't installed.");
            _root = Path.Combine(Path.GetTempPath(), "lore test " + Guid.NewGuid().ToString("N")).Replace('\\', '/');
            Directory.CreateDirectory(_root);
            LoreResult created = await LoreCli.RunAsync(_root, "--offline", "--identity", "tester", "repository", "create", "test");
            Assert.IsTrue(created.Ok, created.Error);
            _repository = LoreRepository.Find(_root);
            Assert.IsNotNull(_repository);
        }

        private async Task CommitEverything(string message)
        {
            List<LoreChange> changes = LoreChange.Group((await _repository.ScanAsync()).status.Files);
            Assert.IsNull(await _repository.CommitAsync(changes.SelectMany(c => c.Paths).ToList(), message, true));
        }

        private async Task<IEnumerable<string>> ChangedFiles() =>
            (await _repository.ScanAsync()).status.Files.Where(f => !f.IsDirectory).Select(f => f.Path);

        private void Write(string path, string text)
        {
            string full = Path.Combine(_root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            System.IO.File.WriteAllText(full, text);
        }

        private string Read(string path) => System.IO.File.ReadAllText(Path.Combine(_root, path));

        private static LoreFile File(string path, string action) => new LoreFile { Path = path, Action = action };

        private static LoreFile Folder(string path) => new LoreFile { Path = path, Action = "add", IsDirectory = true };
    }
}
