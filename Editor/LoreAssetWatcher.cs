using System;
using UnityEditor;

namespace BlockbusterAndy.Lore
{
    /// <summary>Tells an open Lore window that assets were saved, added, moved or deleted.</summary>
    internal sealed class LoreAssetWatcher : AssetPostprocessor
    {
        public static event Action AssetsChanged;

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (imported.Length + deleted.Length + moved.Length > 0) AssetsChanged?.Invoke();
        }
    }
}
