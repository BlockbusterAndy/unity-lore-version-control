using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace BlockbusterAndy.VersionControl
{
    /// <summary>The Pending changes tab: a tick list of changed assets, a comment box, and the selected file's diff.</summary>
    internal sealed class LorePendingView : VisualElement
    {
        static string ShowOnDisk =>
            Application.platform == RuntimePlatform.OSXEditor ? "Show in Finder" : "Show in File Explorer";

        /// <summary>Raised with whether to push afterwards.</summary>
        public event Action<bool> CommitRequested;
        public event Action<IReadOnlyList<LoreChange>> UndoRequested;
        public event Action<LoreChange> DiffRequested;

        public readonly LoreDiffView Diff = new LoreDiffView();

        readonly LoreWindowState _state;
        readonly List<LoreChange> _visible = new List<LoreChange>();
        readonly TextField _comment;
        readonly Button _commitAndPush;
        readonly Button _commit;
        readonly Toggle _all;
        readonly Label _count;
        readonly ListView _list;
        readonly Label _empty;

        List<LoreChange> _changes = new List<LoreChange>();
        string _filter = string.Empty;
        string _shownPath;

        public LorePendingView(LoreWindowState state)
        {
            _state = state;
            AddToClassList("lore-page");

            _comment = new TextField { multiline = true, value = state.Comment };
            _comment.textEdition.placeholder = "What did you change?";
            _comment.AddToClassList("lore-comment");
            _comment.RegisterValueChangedCallback(e =>
            {
                _state.Comment = e.newValue;
                UpdateButtons();
            });

            _commitAndPush = new Button(() => CommitRequested?.Invoke(true)) { text = "Commit & Push" };
            _commitAndPush.tooltip = "Commit the ticked files and send them to the server";
            _commitAndPush.AddToClassList("lore-primary");
            _commit = new Button(() => CommitRequested?.Invoke(false)) { text = "Commit" };
            _commit.tooltip = "Commit the ticked files. Push later";

            var buttons = Box("lore-commit__buttons", _commitAndPush, _commit);
            Add(Box("lore-commit", _comment, buttons));

            _all = new Toggle { tooltip = "Tick or untick every file listed" };
            _all.RegisterValueChangedCallback(e => TickAll(e.newValue));
            _count = new Label();
            _count.AddToClassList("lore-grow");
            var search = new ToolbarSearchField();
            search.AddToClassList("lore-search");
            search.RegisterValueChangedCallback(e =>
            {
                _filter = e.newValue ?? string.Empty;
                RefreshList();
            });
            Add(Box("lore-listbar", _all, _count, search));

            _list = new ListView(_visible, 20f, MakeRow, BindRow) { selectionType = SelectionType.Multiple };
            _list.AddToClassList("lore-grow");
            _list.selectionChanged += _ => ShowSelectedDiff();
            _list.itemsChosen += items => Ping(items.OfType<LoreChange>().FirstOrDefault(), open: true);
            _list.AddManipulator(new ContextualMenuManipulator(BuildMenu));

            _empty = new Label("No changes to commit.");
            _empty.AddToClassList("lore-empty");

            var split = new TwoPaneSplitView(1, 180f, TwoPaneSplitViewOrientation.Vertical) { viewDataKey = "lore-pending-split" };
            split.Add(Box("lore-pane", _list, _empty));
            split.Add(Diff);
            Add(split);

            Diff.ShowMessage("Select a file to see what changed.");
            RefreshList();
        }

        public string Comment => _comment.value.Trim();

        public IReadOnlyList<LoreChange> Ticked => _changes.Where(IsTicked).ToList();

        public void ClearComment() => _comment.value = string.Empty;

        public void SetChanges(List<LoreChange> changes)
        {
            _changes = changes;
            // Forget files that are no longer changed, so they start ticked if they change again.
            _state.Unticked.IntersectWith(changes.Select(c => c.Path));
            RefreshList();
        }

        void RefreshList()
        {
            var selected = new HashSet<string>(_list.selectedItems.OfType<LoreChange>().Select(c => c.Path));
            _visible.Clear();
            _visible.AddRange(_changes.Where(c => c.Path.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0));
            _list.RefreshItems();
            _list.SetSelectionWithoutNotify(Enumerable.Range(0, _visible.Count).Where(i => selected.Contains(_visible[i].Path)));

            bool none = _visible.Count == 0;
            _empty.text = _changes.Count == 0 ? "No changes to commit." : "No changed file matches the search.";
            _empty.style.display = none ? DisplayStyle.Flex : DisplayStyle.None;
            _list.style.display = none ? DisplayStyle.None : DisplayStyle.Flex;
            UpdateButtons();
            ShowSelectedDiff();
        }

        void UpdateButtons()
        {
            int ticked = _changes.Count(IsTicked);
            int visibleTicked = _visible.Count(IsTicked);
            _count.text = _changes.Count == 0 ? "No changes" : ticked + " of " + _changes.Count + " files ticked";
            _all.SetEnabled(_visible.Count > 0);
            _all.SetValueWithoutNotify(_visible.Count > 0 && visibleTicked == _visible.Count);
            _all.showMixedValue = visibleTicked > 0 && visibleTicked < _visible.Count;

            bool ready = ticked > 0 && Comment.Length > 0;
            _commit.SetEnabled(ready);
            _commitAndPush.SetEnabled(ready);
        }

        bool IsTicked(LoreChange change) => !_state.Unticked.Contains(change.Path);

        void SetTicked(LoreChange change, bool ticked)
        {
            if (ticked) _state.Unticked.Remove(change.Path);
            else _state.Unticked.Add(change.Path);
        }

        void TickAll(bool ticked)
        {
            foreach (LoreChange change in _visible) SetTicked(change, ticked);
            _list.RefreshItems();
            UpdateButtons();
        }

        // ---- rows -------------------------------------------------------------------------------------------------

        VisualElement MakeRow()
        {
            var row = new LoreFileRow(withToggle: true);
            row.Toggle.RegisterValueChangedCallback(e =>
            {
                if (!(row.userData is LoreChange change)) return;
                // Ticking one of several selected rows ticks them all.
                List<LoreChange> selected = _list.selectedItems.OfType<LoreChange>().ToList();
                if (selected.Contains(change)) selected.ForEach(c => SetTicked(c, e.newValue));
                else SetTicked(change, e.newValue);
                _list.RefreshItems();
                UpdateButtons();
            });
            return row;
        }

        void BindRow(VisualElement element, int index)
        {
            LoreChange change = _visible[index];
            var row = (LoreFileRow)element;
            row.userData = change;
            row.Bind(change);
            row.Toggle.SetValueWithoutNotify(IsTicked(change));
        }

        void ShowSelectedDiff()
        {
            List<LoreChange> selected = _list.selectedItems.OfType<LoreChange>().ToList();
            string path = selected.Count == 1 ? selected[0].Path : null;
            if (path == null)
            {
                _shownPath = null;
                Diff.ShowMessage(selected.Count == 0 ? "Select a file to see what changed." : selected.Count + " files selected.");
                return;
            }

            if (path != _shownPath) Diff.ShowMessage("Loading…");
            _shownPath = path;
            DiffRequested?.Invoke(selected[0]);
        }

        /// <summary>True while <paramref name="change"/> is still the row whose diff is on show.</summary>
        public bool IsShowing(LoreChange change) => _shownPath == change.Path;

        void BuildMenu(ContextualMenuPopulateEvent e)
        {
            List<LoreChange> selected = _list.selectedItems.OfType<LoreChange>().ToList();
            if (selected.Count == 0) return;

            LoreChange first = selected[0];
            var one = selected.Count == 1 && first.Kind != LoreChangeKind.Deleted
                ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled;
            e.menu.AppendAction("Open", _ => Ping(first, open: true), one);
            e.menu.AppendAction("Show in Project", _ => Ping(first, open: false), one);
            e.menu.AppendAction(ShowOnDisk, _ => EditorUtility.RevealInFinder(first.FullPath), one);
            e.menu.AppendSeparator();

            // A new file has no earlier version to go back to, and deleting it is not this window's job.
            List<LoreChange> undoable = selected.Where(CanUndo).ToList();
            e.menu.AppendAction("Undo Changes…", _ => UndoRequested?.Invoke(undoable),
                undoable.Count > 0 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        }

        static bool CanUndo(LoreChange change) =>
            change.Kind == LoreChangeKind.Changed || change.Kind == LoreChangeKind.Deleted;

        internal static void Ping(LoreChange change, bool open)
        {
            if (change == null) return;
            Object asset = change.AssetPath != null ? AssetDatabase.LoadMainAssetAtPath(change.AssetPath) : null;
            if (asset == null)
            {
                if (change.Kind != LoreChangeKind.Deleted) EditorUtility.RevealInFinder(change.FullPath);
                return;
            }

            if (open && !change.IsFolder) AssetDatabase.OpenAsset(asset);
            else EditorGUIUtility.PingObject(asset);
        }

        internal static VisualElement Box(string className, params VisualElement[] children)
        {
            var box = new VisualElement();
            box.AddToClassList(className);
            foreach (VisualElement child in children) box.Add(child);
            return box;
        }
    }
}
