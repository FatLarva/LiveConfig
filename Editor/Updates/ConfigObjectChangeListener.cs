using UnityEditor;
using UnityEngine;

namespace FatLarva.LiveConfig
{
    internal static class ConfigObjectChangeListener
    {
        internal static void Initialize()
        {
            ConfigThread.RequireMainThread();
            ObjectChangeEvents.changesPublished -= OnChangesPublished;
            ObjectChangeEvents.changesPublished += OnChangesPublished;
        }

        internal static void Shutdown()
        {
            ObjectChangeEvents.changesPublished -= OnChangesPublished;
        }

        private static void OnChangesPublished(ref ObjectChangeEventStream stream)
        {
            ConfigThread.RequireMainThread();
            for (var index = 0; index < stream.length; index++)
            {
                if (stream.GetEventType(index) != ObjectChangeKind.ChangeAssetObjectProperties)
                {
                    continue;
                }

                stream.GetChangeAssetObjectPropertiesEvent(index, out var change);
                if (EditorUtility.EntityIdToObject(change.entityId) is ScriptableObject owner && owner != null)
                {
                    // Only queue the reported owner. The dispatcher resolves its existing trackers;
                    // this notification never initializes a facade or invokes a consumer directly.
                    ConfigUpdates.RequestDiff(owner);
                }
            }
        }
    }
}