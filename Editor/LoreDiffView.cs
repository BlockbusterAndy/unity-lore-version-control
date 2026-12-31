using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace BlockbusterAndy.VersionControl
{
    /// <summary>Shows a text diff with added and removed lines coloured. Only the visible lines have elements.</summary>
    internal sealed class LoreDiffView : VisualElement
    {
        const int LongestLine = 400; // scene and mesh files hold lines of many thousand characters

        readonly ListView _lines;
        readonly Label _message;
        readonly List<string> _text = new List<string>();

        public LoreDiffView()
        {
            AddToClassList("lore-diff");
            var font = EditorGUIUtility.Load("Fonts/RobotoMono/RobotoMono-Regular.ttf") as Font;

            _lines = new ListView(_text, 16f, MakeLine, BindLine) { selectionType = SelectionType.None };
            _lines.AddToClassList("lore-diff__lines");
            if (font != null) _lines.style.unityFontDefinition = FontDefinition.FromFont(font);
            Add(_lines);

            _message = new Label();
            _message.AddToClassList("lore-empty");
            Add(_message);
            ShowMessage(string.Empty);
        }

        public void ShowMessage(string message)
        {
            _message.text = message;
            _message.style.display = DisplayStyle.Flex;
            _lines.style.display = DisplayStyle.None;
        }

        public void ShowDiff(string diff)
        {
            if (string.IsNullOrWhiteSpace(diff))
            {
                ShowMessage("No text changes.");
                return;
            }

            if (diff.StartsWith("Binary files differ"))
            {
                ShowMessage("Binary file: there is no text to compare.");
                return;
            }

            _text.Clear();
            _text.AddRange(diff.TrimEnd('\n').Split('\n'));
            _message.style.display = DisplayStyle.None;
            _lines.style.display = DisplayStyle.Flex;
            _lines.Rebuild();
            _lines.ScrollToItem(0);
        }

        static VisualElement MakeLine()
        {
            var label = new Label { enableRichText = false };
            label.AddToClassList("lore-diff__line");
            return label;
        }

        void BindLine(VisualElement element, int index)
        {
            string line = _text[index].TrimEnd('\r');
            bool header = line.StartsWith("--- ") || line.StartsWith("+++ ") || line.StartsWith("@@");
            ((Label)element).text = line.Length > LongestLine ? line.Substring(0, LongestLine) + " …" : line;
            element.EnableInClassList("lore-diff__line--header", header);
            element.EnableInClassList("lore-diff__line--added", !header && line.StartsWith("+"));
            element.EnableInClassList("lore-diff__line--removed", !header && line.StartsWith("-"));
        }
    }
}
