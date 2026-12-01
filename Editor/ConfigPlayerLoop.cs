using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.LowLevel;

namespace FatLarva.LiveConfig
{
    internal static class ConfigPlayerLoop
    {
        private struct LiveConfigUpdate
        {
        }

        internal static void Install(PlayerLoopSystem.UpdateFunction callback)
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var removed = RemoveLiveConfigUpdate(ref loop);
            if (InsertLiveConfigUpdate(ref loop, callback))
            {
                PlayerLoop.SetPlayerLoop(loop);
                return;
            }

            if (removed)
            {
                PlayerLoop.SetPlayerLoop(loop);
            }

            Debug.LogWarning("LiveConfig could not find ScriptRunBehaviourUpdate in the current PlayerLoop. " +
                             "Keep that phase in the custom loop to enable LiveConfig updates in Play Mode.");
        }

        internal static void Remove()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            if (RemoveLiveConfigUpdate(ref loop))
            {
                PlayerLoop.SetPlayerLoop(loop);
            }
        }

        private static bool InsertLiveConfigUpdate(ref PlayerLoopSystem loop, PlayerLoopSystem.UpdateFunction callback)
        {
            var systems = loop.subSystemList;
            if (systems == null)
            {
                return false;
            }

            for (var index = 0; index < systems.Length; index++)
            {
                if (systems[index].type == typeof(UnityEngine.PlayerLoop.Update.ScriptRunBehaviourUpdate))
                {
                    var expanded = new PlayerLoopSystem[systems.Length + 1];
                    Array.Copy(systems, 0, expanded, 0, index);
                    expanded[index] = new PlayerLoopSystem
                    {
                        type = typeof(LiveConfigUpdate),
                        updateDelegate = callback
                    };
                    Array.Copy(systems, index, expanded, index + 1, systems.Length - index);
                    loop.subSystemList = expanded;
                    return true;
                }

                var child = systems[index];
                if (InsertLiveConfigUpdate(ref child, callback))
                {
                    systems[index] = child;
                    return true;
                }
            }

            return false;
        }

        private static bool RemoveLiveConfigUpdate(ref PlayerLoopSystem loop)
        {
            var systems = loop.subSystemList;
            if (systems == null)
            {
                return false;
            }

            var removed = false;
            var remaining = new List<PlayerLoopSystem>(systems.Length);
            foreach (var system in systems)
            {
                if (system.type == typeof(LiveConfigUpdate))
                {
                    removed = true;
                    continue;
                }

                var child = system;
                removed |= RemoveLiveConfigUpdate(ref child);
                remaining.Add(child);
            }

            if (removed)
            {
                loop.subSystemList = remaining.ToArray();
            }

            return removed;
        }
    }
}