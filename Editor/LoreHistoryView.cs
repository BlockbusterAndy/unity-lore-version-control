using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace BlockbusterAndy.VersionControl
{
    /// <summary>The History tab: commits on the left, the picked commit's files and their diffs on the right. In a
    /// narrow window the commits move to the top, so file names have the full width.</summary>
    internal sealed class LoreHistoryView : VisualElement
    {
        public event Action<LoreRevision> RevisionSelected;
        public event Action<LoreRevision, LoreChange> DiffRequested;

        public readonly LoreDiffView Diff = new LoreDiffView();

        const float StackedBelowWidth = 600f;
        const float SideBySideWidth = 260f;
        const float StackedHeight = 120f;

        readonly List<LoreRevision> _revisions = new List<LoreRevision>();
        readonly List<LoreChange> _files = new List<LoreChange>();
        readonly ListView _revisionList;
        readonly ListView _fileList;
        readonly Label _message;
        readonly TwoPaneSplitView _split;
        long _pushedUpTo = long.MaxValue;

        public LoreHistoryView()
        {
            AddToClassList("lore-page");

            _revisionList = new ListView(_revisions, 38f, MakeRevision, BindRevision);
            _revisionList.AddToClassList("lore-grow");
            _revisionList.selectionChanged += _ => OnRevisionSelected();

            _message = new Label { selection = { isSelectable = true }, enableRichText = false };
            _message.AddToClassList("lore-history__message");
            _fileList = new ListView(_files, 20f, () => new LoreFileRow(withToggle: false),
                (element, i) => ((LoreFileRow)element).Bind(_files[i]));
            _fileList.AddToClassList("lore-grow");
            _fileList.selectionChanged += _ => OnFileSelected();
            _fileList.itemsChosen += items => LorePendingView.Ping(items.OfType<LoreChange>().FirstOrDefault(), open: false);

            var details = new TwoPaneSplitView(1, 180f, TwoPaneSplitViewOrientation.Vertical) { viewDataKey = "lore-history-details" };
            details.Add(LorePendingView.Box("lore-pane", _message, _fileList));
            details.Add(Diff);

            _split = new TwoPaneSplitView(0, SideBySideWidth, TwoPaneSplitViewOrientation.Horizontal);
            _split.Add(LorePendingView.Box("lore-pane", _revisionList));
            _split.Add(details);
            Add(_split);
            RegisterCallback<GeometryChangedEvent>(e => FitWidth(e.newRect.width));
            Diff.ShowMessage("Select a file to see what changed.");
        }

        public LoreRevision Selected => _revisionList.selectedItem as LoreRevision;

        public LoreChange SelectedFile => _fileList.selectedItem as LoreChange;

        public void SetRevisions(List<LoreRevision> revisions)
        {
            string selected = Selected?.Id;
            _revisions.Clear();
            _revisions.AddRange(revisions);
            _revisionList.RefreshItems();
            int index = _revisions.FindIndex(r => r.Id == selected);
            if (index >= 0) _revisionList.SetSelectionWithoutNotify(new[] { index });
            else if (_revisions.Count > 0) _revisionList.selectedIndex = 0;
        }

        /// <summary>Commits after this number are marked as not on the server yet.</summary>
        public void SetPushedUpTo(long number)
        {
            _pushedUpTo = number;
            _revisionList.RefreshItems();
        }

        public void SetFiles(List<LoreChange> files)
        {
            _files.Clear();
            _files.AddRange(files);
            _fileList.ClearSelection();
            _fileList.RefreshItems();
            Diff.ShowMessage("Select a file to see what changed.");
        }

        void FitWidth(float width)
        {
            if (width <= 0f) return; // the other tab is showing
            var wanted = width < StackedBelowWidth ? TwoPaneSplitViewOrientation.Vertical : TwoPaneSplitViewOrientation.Horizontal;
            if (_split.orientation == wanted) return;
            _split.fixedPaneInitialDimension = wanted == TwoPaneSplitViewOrientation.Vertical ? StackedHeight : SideBySideWidth;
            _split.orientation = wanted;
        }

        void OnRevisionSelected()
        {
            LoreRevision revision = Selected;
            _message.text = revision?.Message ?? string.Empty;
            SetFiles(new List<LoreChange>());
            if (revision != null) RevisionSelected?.Invoke(revision);
        }

        void OnFileSelected()
        {
            if (Selected == null || SelectedFile == null) return;
            Diff.ShowMessage("Loading…");
            DiffRequested?.Invoke(Selected, SelectedFile);
        }

        static VisualElement MakeRevision()
        {
            var title = new Label { name = "title", enableRichText = false };
            title.AddToClassList("lore-revision__title");
            var info = new Label { name = "info" };
            info.AddToClassList("lore-revision__info");
            return LorePendingView.Box("lore-revision", title, info);
        }

        void BindRevision(VisualElement element, int index)
        {
            LoreRevision revision = _revisions[index];
            element.Q<Label>("title").text = revision.Message.Split('\n')[0];
            bool waiting = revision.Number > _pushedUpTo;
            element.Q<Label>("info").text = "#" + revision.Number + "  ·  " + revision.Date.ToString("d MMM yyyy, HH:mm")
                                            + (waiting ? "  ·  not pushed" : string.Empty);
            element.tooltip = revision.Message;
        }
    }
}
