using UnityEditor;
using UnityEngine;

namespace BlockbusterAndy.VersionControl
{
    /// <summary>Tells an open Lore window that assets were saved, added, moved or deleted.</summary>
    internal sealed class LoreAssetWatcher : AssetPostprocessor
    {
        // Looks for windows instead of keeping a static event, which would hold on to its listeners when Unity
        // enters Play Mode without reloading scripts.
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (imported.Length + deleted.Length + moved.Length == 0) return;
            foreach (LoreWindow window in Resources.FindObjectsOfTypeAll<LoreWindow>()) window.QueueRefresh();
        }
    }
}
