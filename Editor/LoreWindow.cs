using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace BlockbusterAndy.Lore
{
    /// <summary>What has to survive a script reload: the comment being written and the unticked files.</summary>
    [Serializable]
    internal sealed class LoreWindowState : ISerializationCallbackReceiver
    {
        public string Comment = string.Empty;
        public bool ShowHistory;
        public HashSet<string> Unticked = new HashSet<string>();

        [SerializeField] List<string> unticked = new List<string>();

        public void OnBeforeSerialize() => unticked = Unticked.ToList();
        public void OnAfterDeserialize() => Unticked = new HashSet<string>(unticked);
    }

    /// <summary>
    /// Tools > Lore Version Control: commit, push and look through history without leaving Unity.
    /// This class joins the parts: <see cref="LoreRepository"/> runs the commands, <see cref="LorePendingView"/>
    /// and <see cref="LoreHistoryView"/> draw the two tabs.
    /// </summary>
    internal sealed class LoreWindow : EditorWindow
    {
        const string StylePath = "Packages/com.blockbusterandy.lore-version-control/Editor/LoreWindow.uss";
        const string InstallPage = "https://github.com/EpicGames/lore";
        const double ServerCheckInterval = 60d;
        const long RefreshDelayMs = 300;

        [SerializeField] LoreWindowState state = new LoreWindowState();

        LoreRepository _repository;
        LorePendingView _pending;
        LoreHistoryView _history;
        ToolbarToggle _pendingTab;
        ToolbarToggle _historyTab;
        Label _branch;
        Label _server;
        ToolbarButton _push;
        ToolbarButton _refresh;
        HelpBox _notice;
        VisualElement _content;
        IVisualElementScheduledItem _refreshLater;

        // Unity carries private fields across a script reload and turns a null string into "", so a window that was
        // idle, or in the middle of a scan, would come back stuck. These start fresh instead.
        [NonSerialized] string _busy; // what the running operation is called; null when idle
        [NonSerialized] bool _scanning;
        [NonSerialized] bool _scanAgain;
        [NonSerialized] bool _checkingServer;
        [NonSerialized] double _serverCheckedAt = double.NegativeInfinity;
        [NonSerialized] LoreStatus _serverStatus;

        [MenuItem("Tools/Lore Version Control")]
        static void Open()
        {
            GetWindow<LoreWindow>("Lore").Show();
        }

        void OnEnable()
        {
            titleContent = new GUIContent("Lore", EditorGUIUtility.IconContent("UnityEditor.VersionControl").image);
            minSize = new Vector2(460f, 320f);
            LoreAssetWatcher.AssetsChanged += QueueRefresh;
        }

        void OnDisable()
        {
            LoreAssetWatcher.AssetsChanged -= QueueRefresh;
        }

        void OnFocus()
        {
            QueueRefresh();
        }

        void CreateGUI()
        {
            rootVisualElement.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath));
            rootVisualElement.EnableInClassList("lore-light", !EditorGUIUtility.isProSkin);

            if (LoreCli.FindExe() == null)
            {
                ShowSetup("The Lore command-line program was not found. Install it, or show this window where it is.", true);
                return;
            }

            _repository = LoreRepository.Find(Directory.GetCurrentDirectory());
            if (_repository == null)
            {
                ShowSetup("This project isn't in a Lore repository yet. In a terminal in the project's folder, run "
                          + "\"lore repository create <address of the new repository>\", then press Try again.", false);
                return;
            }

            BuildToolbar();
            _notice = new HelpBox { messageType = HelpBoxMessageType.Error };
            _notice.AddToClassList("lore-notice");
            _notice.Add(new Button(() => Notify(null)) { text = "Dismiss" });
            rootVisualElement.Add(_notice);
            Notify(null);

            _pending = new LorePendingView(state);
            _pending.CommitRequested += Commit;
            _pending.UndoRequested += Undo;
            _pending.DiffRequested += ShowPendingDiff;
            _history = new LoreHistoryView();
            _history.RevisionSelected += ShowRevisionFiles;
            _history.DiffRequested += ShowRevisionDiff;
            _content = LorePendingView.Box("lore-page", _pending, _history);
            rootVisualElement.Add(_content);

            _refreshLater = rootVisualElement.schedule.Execute(() => Refresh());
            _refreshLater.Pause();
            SelectTab(state.ShowHistory);
            Refresh(checkServer: true);
        }

        void ShowSetup(string message, bool offerPicker)
        {
            rootVisualElement.Add(new HelpBox(message, HelpBoxMessageType.Info));
            if (offerPicker)
            {
                rootVisualElement.Add(new Button(() =>
                {
                    string path = EditorUtility.OpenFilePanel("Find " + LoreCli.ExeName, string.Empty, Path.GetExtension(LoreCli.ExeName).TrimStart('.'));
                    if (path.Length > 0) LoreCli.SetExe(path);
                    Rebuild();
                }) { text = "Find " + LoreCli.ExeName + "…" });
                rootVisualElement.Add(new Button(() => Application.OpenURL(InstallPage)) { text = "Get Lore" });
            }

            rootVisualElement.Add(new Button(Rebuild) { text = "Try again" });
        }

        void Rebuild()
        {
            rootVisualElement.Clear();
            CreateGUI();
        }

        void BuildToolbar()
        {
            _pendingTab = new ToolbarToggle { text = "Pending Changes" };
            _pendingTab.RegisterValueChangedCallback(_ => SelectTab(false));
            _historyTab = new ToolbarToggle { text = "History" };
            _historyTab.RegisterValueChangedCallback(_ => SelectTab(true));

            _branch = new Label { tooltip = "Current branch" };
            _branch.AddToClassList("lore-toolbar__label");
            _server = new Label();
            _server.AddToClassList("lore-toolbar__label");
            _push = new ToolbarButton(Push) { text = "Push" };
            _refresh = new ToolbarButton(() => Refresh(checkServer: true)) { text = "Refresh" };

            var toolbar = new Toolbar();
            toolbar.Add(_pendingTab);
            toolbar.Add(_historyTab);
            toolbar.Add(new ToolbarSpacer { flex = true });
            toolbar.Add(_server);
            toolbar.Add(_branch);
            toolbar.Add(_push);
            toolbar.Add(_refresh);
            rootVisualElement.Add(toolbar);
        }

        void SelectTab(bool history)
        {
            state.ShowHistory = history;
            _pendingTab.SetValueWithoutNotify(!history);
            _historyTab.SetValueWithoutNotify(history);
            _pending.style.display = history ? DisplayStyle.None : DisplayStyle.Flex;
            _history.style.display = history ? DisplayStyle.Flex : DisplayStyle.None;
            if (history) LoadHistory();
        }

        void Notify(string error)
        {
            _notice.text = error ?? string.Empty;
            _notice.style.display = string.IsNullOrEmpty(error) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // ---- reading ----------------------------------------------------------------------------------------------

        void QueueRefresh()
        {
            _refreshLater?.ExecuteLater(RefreshDelayMs); // one scan for a burst of saves
        }

        async void Refresh(bool checkServer = false)
        {
            if (_pending == null || _busy != null) return; // an operation refreshes when it ends
            if (checkServer || EditorApplication.timeSinceStartup - _serverCheckedAt > ServerCheckInterval) CheckServer();
            if (_scanning)
            {
                _scanAgain = true;
                return;
            }

            _scanning = true;
            (LoreStatus status, string error) = await _repository.ScanAsync();
            _scanning = false;
            if (this == null) return;

            if (error != null) Notify(error);
            else if (_busy == null)
            {
                _branch.text = status.Branch;
                _pending.SetChanges(_repository.ToChanges(status.Files));
            }

            if (!_scanAgain) return;
            _scanAgain = false;
            Refresh();
        }

        async void CheckServer()
        {
            if (_checkingServer) return;
            _checkingServer = true;
            _serverCheckedAt = EditorApplication.timeSinceStartup;
            LoreStatus status = await _repository.CheckServerAsync();
            _checkingServer = false;
            if (this == null) return;
            _serverStatus = status;
            UpdateServer();
        }

        void UpdateServer()
        {
            if (_busy != null)
            {
                _server.text = _busy;
                return;
            }

            if (_serverStatus == null)
            {
                _server.text = "Checking the server…";
                return;
            }

            long waiting = _serverStatus.LocalNumber - _serverStatus.RemoteNumber;
            _push.SetEnabled(_serverStatus.RemoteAvailable && _serverStatus.LocalAhead);
            _push.text = _serverStatus.LocalAhead && waiting > 0 ? "Push (" + waiting + ")" : "Push";
            if (!_serverStatus.RemoteAvailable) _server.text = "Server can't be reached";
            else if (_serverStatus.RemoteAhead) _server.text = "Newer commits on the server";
            else _server.text = _serverStatus.LocalAhead ? "Not pushed yet" : "Up to date";
            _history.SetPushedUpTo(_serverStatus.RemoteAvailable ? _serverStatus.RemoteNumber : long.MaxValue);
        }

        async void LoadHistory()
        {
            (List<LoreRevision> revisions, string error) = await _repository.HistoryAsync();
            if (this == null) return;
            if (error != null) Notify(error);
            else _history.SetRevisions(revisions);
        }

        async void ShowPendingDiff(LoreChange change)
        {
            string diff = change.IsFolder ? string.Empty : await _repository.DiffAsync(change.Path);
            if (this != null && _pending.IsShowing(change)) _pending.Diff.ShowDiff(diff);
        }

        async void ShowRevisionFiles(LoreRevision revision)
        {
            (List<LoreFile> files, string error) = await _repository.RevisionFilesAsync(revision);
            if (this == null || _history.Selected != revision) return;
            if (error != null) Notify(error);
            else _history.SetFiles(_repository.ToChanges(files));
        }

        async void ShowRevisionDiff(LoreRevision revision, LoreChange file)
        {
            string diff = file.IsFolder ? string.Empty : await _repository.DiffAsync(file.Path, revision);
            if (this != null && _history.SelectedFile == file) _history.Diff.ShowDiff(diff);
        }

        // ---- changing -----------------------------------------------------------------------------------------------

        async void Commit(bool push)
        {
            string message = _pending.Comment;
            List<string> paths = _pending.Ticked.SelectMany(c => c.Paths).ToList();
            if (_busy != null || paths.Count == 0 || message.Length == 0) return;
            // Unsaved scene edits aren't on disk, so they would silently be left out.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            bool offline = _serverStatus != null && !_serverStatus.RemoteAvailable;
            bool committed = await Run("Committing…", () => _repository.CommitAsync(paths, message, offline));
            if (this == null) return;
            if (committed)
            {
                _pending.ClearComment();
                if (push) await Run("Pushing…", PushAfterCommit);
            }

            AfterChange();
        }

        async Task<string> PushAfterCommit()
        {
            string error = await _repository.PushAsync();
            return error == null ? null : "Your commit is saved on this computer, but it wasn't pushed: " + error + ". Press Push to try again.";
        }

        async void Push()
        {
            if (_busy != null) return;
            await Run("Pushing…", _repository.PushAsync);
            AfterChange();
        }

        async void Undo(IReadOnlyList<LoreChange> changes)
        {
            if (_busy != null || changes.Count == 0) return;
            string names = string.Join("\n", changes.Take(10).Select(c => c.Path));
            if (changes.Count > 10) names += "\n… and " + (changes.Count - 10) + " more";
            if (!EditorUtility.DisplayDialog("Undo changes?",
                    "These files go back to the last Lore commit. Your edits to them are lost, and this can't be undone:\n\n" + names,
                    "Undo Changes", "Cancel")) return;

            await Run("Undoing…", () => _repository.UndoAsync(changes.SelectMany(c => c.Paths).ToList()));
            AssetDatabase.Refresh();
            AfterChange();
        }

        /// <summary>
        /// Runs one operation with the window locked. Script reloads wait for it, because a reload would drop the
        /// steps that follow, such as the push after a commit.
        /// </summary>
        async Task<bool> Run(string label, Func<Task<string>> operation)
        {
            _busy = label;
            Notify(null);
            _content.SetEnabled(false);
            _push.SetEnabled(false);
            _refresh.SetEnabled(false);
            UpdateServer();
            EditorApplication.LockReloadAssemblies();
            string error;
            try
            {
                error = await operation();
            }
            catch (Exception e)
            {
                error = e.Message;
            }
            finally
            {
                EditorApplication.UnlockReloadAssemblies();
            }

            _busy = null;
            if (this == null) return error == null;
            _content.SetEnabled(true);
            _refresh.SetEnabled(true);
            UpdateServer();
            Notify(error);
            return error == null;
        }

        void AfterChange()
        {
            if (this == null) return;
            Refresh(checkServer: true);
            if (state.ShowHistory) LoadHistory();
        }
    }
}
