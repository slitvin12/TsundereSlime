using System;
using System.Collections.Generic;
using CottonLibrary.Forge;
using HarmonyLib;
using Il2CppMonomiPark.SlimeRancher.Dialogue.CommStation;
using Il2CppMonomiPark.SlimeRancher.UI.CommStation;
using Il2CppMonomiPark.SlimeRancher.UI.RanchHouse;
using UnityEngine;

namespace TsundereSlime
{
    /// <summary>
    /// Static Harmony hooks for SR2 rancher quest calls (Comm Station and Holo-Projectors)
    /// and Ranch House sleep events. All patches are applied automatically by MelonLoader at startup.
    /// </summary>
    public static class TsundereQuestHooks
    {
        public static bool Enabled = true;
        public static int CallsIntercepted { get; private set; }

        private const float DebounceSeconds = 4.0f;
        private const float RapidRepeatWindowSeconds = 45.0f;
        private const float NearbySlimeRadius = 12.0f;
        private const float QuestCallVolumeScale = 0.92f;
        private const int MaxQuestBubbles = 2;

        private static float _lastCallUnscaled = -1000f;
        private static bool _lastPlayedHotline;

        private static bool IsQuestCallEnabled()
        {
            if (!Enabled) return false;
            var cfg = TsundereConfig.QuestCallSound;
            if (cfg != null && !cfg.Value) return false;
            return true;
        }

        public static void TriggerQuestCallReaction(string callerHint = null, bool force = false)
        {
            try
            {
                float now = Time.unscaledTime;
                if (!force)
                {
                    if (!IsQuestCallEnabled()) return;
                    if (now - _lastCallUnscaled < DebounceSeconds) return;
                }

                bool rapidRepeat = !force && (now - _lastCallUnscaled) <= RapidRepeatWindowSeconds;
                bool useHotline = rapidRepeat && !_lastPlayedHotline;
                string soundId = useHotline
                    ? TsundereSoundCatalog.IdQuestCallHotline
                    : TsundereSoundCatalog.IdQuestCallKill;

                _lastPlayedHotline = useHotline;
                _lastCallUnscaled = now;
                CallsIntercepted++;

                try
                {
                    TsundereAudioPlayer.PlayClose2D(soundId, QuestCallVolumeScale, true);
                }
                catch (Exception e)
                {
                    ForgeLog.WarnOnce("tsun.quest.audio", "TsundereQuestHooks PlayClose2D: " + e.Message);
                }

                bool inVacpack = false;
                try
                {
                    if (TsundereInventoryChat.HasTsundereInVacpack(out int invCount, out _) && invCount > 0)
                    {
                        inVacpack = true;
                        TsundereInventoryChat.Trigger(TsundereInventoryTrigger.QuestCallJealous, force);
                    }
                }
                catch (Exception e)
                {
                    ForgeLog.WarnOnce("tsun.quest.inv", "TsundereQuestHooks InventoryChat: " + e.Message);
                }

                int nearbyNotified = NotifyNearbySlimes();

                if (TsundereMod.Log != null)
                {
                    string callerLabel = string.IsNullOrEmpty(callerHint) ? "unknown" : callerHint;
                    TsundereMod.Log.Msg(
                        $"[QuestHooks] Quest call #{CallsIntercepted} (caller={callerLabel}, sfx={soundId}, force={force}, vacpack={inVacpack}, nearby={nearbyNotified})");
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.quest.trigger", "TsundereQuestHooks.TriggerQuestCallReaction: " + e.Message);
            }
        }

        private static int NotifyNearbySlimes()
        {
            var all = TsundereSlimeBehaviour.All;
            if (all == null || all.Count == 0) return 0;

            Vector3 refPos;
            var player = World.Player;
            if (player != null && player.transform != null)
            {
                refPos = player.transform.position + Vector3.up * 0.9f;
            }
            else
            {
                var cam = Camera.main;
                if (cam != null && cam.transform != null)
                    refPos = cam.transform.position;
                else
                    return 0;
            }

            float maxDistSqr = NearbySlimeRadius * NearbySlimeRadius;
            var nearby = new List<(TsundereSlimeBehaviour beh, float distSqr)>();

            for (int i = all.Count - 1; i >= 0; i--)
            {
                var beh = all[i];
                if (beh == null) continue;
                var go = beh.gameObject;
                if (go == null || !go.activeInHierarchy) continue;
                var tr = beh.transform;
                if (tr == null) continue;

                float distSqr = (tr.position - refPos).sqrMagnitude;
                if (distSqr <= maxDistSqr)
                    nearby.Add((beh, distSqr));
            }

            if (nearby.Count == 0) return 0;

            if (nearby.Count > 1)
                nearby.Sort((a, b) => a.distSqr.CompareTo(b.distSqr));

            int bubblesShown = 0;
            for (int i = 0; i < nearby.Count; i++)
            {
                var beh = nearby[i].beh;
                if (beh == null) continue;
                var go = beh.gameObject;
                var tr = beh.transform;
                if (go == null || tr == null) continue;

                float scale = Mathf.Clamp(beh.Scale, 0.5f, 4.0f);

                try
                {
                    TsundereChoreography.Perform(
                        go,
                        TsundereActStyle.MorningAlarmTantrum,
                        2.8f,
                        TsundereFaceExpr.Angry,
                        TsundereEmoteKind.AngerVein,
                        false);
                }
                catch (Exception e)
                {
                    ForgeLog.WarnOnce("tsun.quest.choreo", "TsundereQuestHooks Choreography: " + e.Message);
                }

                try
                {
                    TsundereEmoteProps.Show(tr, TsundereEmoteKind.AngerVein, 3.8f, scale);
                }
                catch (Exception e)
                {
                    ForgeLog.WarnOnce("tsun.quest.emote", "TsundereQuestHooks EmoteProps: " + e.Message);
                }

                if (bubblesShown < MaxQuestBubbles)
                {
                    try
                    {
                        if (TsundereSpeechHud.Say(
                            tr,
                            TsundereTrigger.QuestCallInterrupt,
                            TsundereMood.JealousTantrum,
                            scale,
                            true,
                            3.8f))
                        {
                            bubblesShown++;
                        }
                    }
                    catch (Exception e)
                    {
                        ForgeLog.WarnOnce("tsun.quest.hud", "TsundereQuestHooks SpeechHud: " + e.Message);
                    }
                }
            }

            return nearby.Count;
        }

        internal static string ExtractCallerHint(IRancher rancher)
        {
            if (rancher == null) return null;
            try
            {
                string debugName = rancher.DebugName;
                if (!string.IsNullOrEmpty(debugName)) return debugName;
            }
            catch { }

            try
            {
                string id = rancher.GetId();
                if (!string.IsNullOrEmpty(id)) return id;
            }
            catch { }

            return null;
        }
    }

    [HarmonyPatch(typeof(ConversationUI), nameof(ConversationUI.ShowConversation))]
    internal static class TsundereConversationShowPatch
    {
        private static void Postfix(IConversationSource model)
        {
            try
            {
                string caller = null;
                if (model != null)
                {
                    IRancher rancher = null;
                    try { rancher = model.Rancher; } catch { }
                    caller = TsundereQuestHooks.ExtractCallerHint(rancher);
                }

                TsundereQuestHooks.TriggerQuestCallReaction(caller, false);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.patch.conv", "ConversationUI.ShowConversation patch: " + e.Message);
            }
        }
    }

    [HarmonyPatch(typeof(CommSelectionUI), nameof(CommSelectionUI.OnBeforeItemClick))]
    internal static class TsundereCommSelectionClickPatch
    {
        private static void Postfix(CommSelectionUI __instance, int index, bool selectedItemClicked)
        {
            try
            {
                if (!selectedItemClicked) return;

                string caller = null;
                if (__instance != null)
                {
                    IRancher rancher = null;
                    try { rancher = __instance._currentRancher; } catch { }
                    caller = TsundereQuestHooks.ExtractCallerHint(rancher);
                }

                TsundereQuestHooks.TriggerQuestCallReaction(caller, false);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.patch.commclick", "CommSelectionUI.OnBeforeItemClick patch: " + e.Message);
            }
        }
    }

    [HarmonyPatch(typeof(RanchHouseSleepItemViewModel), nameof(RanchHouseSleepItemViewModel.InvokeBehavior))]
    internal static class TsundereRanchHouseSleepPatch
    {
        private static void Postfix()
        {
            try
            {
                TsunderePlayerWatcher.NotifyPlayerSlept();
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.patch.sleep", "RanchHouseSleepItemViewModel.InvokeBehavior patch: " + e.Message);
            }
        }
    }
}
