using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.UIElements;

namespace BlockbusterAndy.VersionControl
{
    /// <summary>One file in a list: tick box (pending changes only), icon, name, folder, what happened, size.</summary>
    internal sealed class LoreFileRow : VisualElement
    {
        static readonly string[] KindClasses =
            { "lore-kind--changed", "lore-kind--added", "lore-kind--deleted", "lore-kind--moved" };

        const float NarrowWidth = 340f;

        public readonly Toggle Toggle;

        readonly Image _icon = new Image();
        readonly Label _name = new Label { enableRichText = false };
        readonly Label _folder = new Label { enableRichText = false };
        readonly Label _kind = new Label();
        readonly Label _size = new Label();

        public LoreFileRow(bool withToggle)
        {
            AddToClassList("lore-row");
            if (withToggle)
            {
                Toggle = new Toggle();
                Add(Toggle);
            }

            _icon.AddToClassList("lore-row__icon");
            _name.AddToClassList("lore-row__name");
            _folder.AddToClassList("lore-row__folder");
            _kind.AddToClassList("lore-row__kind");
            _size.AddToClassList("lore-row__size");
            Add(_icon);
            Add(_name);
            Add(_folder);
            Add(_kind);
            Add(_size);

            // With little room, the name matters more than the folder (also in the tooltip) and the size.
            RegisterCallback<GeometryChangedEvent>(e => EnableInClassList("lore-row--narrow", e.newRect.width < NarrowWidth));
        }

        public void Bind(LoreChange change)
        {
            int slash = change.Path.LastIndexOf('/');
            _icon.image = IconOf(change);
            _name.text = change.Path.Substring(slash + 1) + (change.WithMeta ? "  + meta" : string.Empty);
            _folder.text = slash > 0 ? change.Path.Substring(0, slash) : string.Empty;
            _kind.text = change.Kind.ToString();
            _size.text = change.Kind == LoreChangeKind.Deleted || change.IsFolder ? string.Empty : EditorUtility.FormatBytes(change.Size);
            tooltip = change.Path;
            for (int i = 0; i < KindClasses.Length; i++) _kind.EnableInClassList(KindClasses[i], i == (int)change.Kind);
        }

        static Texture IconOf(LoreChange change)
        {
            if (change.IsFolder) return EditorGUIUtility.IconContent("Folder Icon").image;
            Texture cached = change.AssetPath != null ? AssetDatabase.GetCachedIcon(change.AssetPath) : null;
            return cached != null ? cached : InternalEditorUtility.GetIconForFile(change.Path);
        }
    }
}
