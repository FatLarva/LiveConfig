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
                switch (stream.GetEventType(index))
                {
                    case ObjectChangeKind.ChangeAssetObjectProperties:
                        stream.GetChangeAssetObjectPropertiesEvent(index, out var asset);
                        ConfigBindingWatcher.Queue(asset.entityId);
                        if (EditorUtility.EntityIdToObject(asset.entityId) is ScriptableObject owner && owner != null)
                        {
                            ConfigUpdates.RequestDiff(owner);
                        }

                        break;
                    case ObjectChangeKind.ChangeGameObjectOrComponentProperties:
                        stream.GetChangeGameObjectOrComponentPropertiesEvent(index, out var component);
                        ConfigBindingWatcher.Queue(component.entityId);
                        break;
                    case ObjectChangeKind.UpdatePrefabInstances:
                        stream.GetUpdatePrefabInstancesEvent(index, out var prefabs);
                        foreach (var id in prefabs.entityIds)
                        {
                            ConfigBindingWatcher.QueuePrefabInstance(id);
                        }

                        break;
                }
            }
        }
    }
}
