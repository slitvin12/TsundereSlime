using System;
using CottonLibrary;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppInterop.Runtime.Injection;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(TsundereSlime.TsundereMod), "Tsundere Slime", "4.2.1", "slitvin12")]
[assembly: MelonGame("MonomiPark", "SlimeRancher2")]
[assembly: MelonAdditionalDependencies("CottonLibrary")]

namespace TsundereSlime
{
    public class TsundereMod : ForgeMod<TsundereMod>
    {
        public static MelonLogger.Instance Log { get; private set; }
        public static SlimeDefinition SlimeDef { get; private set; }
        public static IdentifiableType PlortType { get; private set; }

        /// <summary>Safe Il2CppInterop 1.5 liveness check: checks ReferenceEquals and WasCollected BEFORE UnityEngine.Object.op_Equality.</summary>
        internal static bool Alive(UnityEngine.Object o) => !ReferenceEquals(o, null) && !o.WasCollected && o != null;

        static bool _bubbleHooked;
        static float _nextGlobalBubbleVoiceAt;
        static float _nextAutoElevenBubbleAt;
        static readonly System.Collections.Generic.Dictionary<IntPtr, float> _nextSlimeBubbleVoiceAt = new();

        internal static void NoteDirectVoicePlayed(GameObject slimeGo, float holdSeconds = 2.6f)
        {
            float now = Time.unscaledTime;
            _nextGlobalBubbleVoiceAt = Mathf.Max(_nextGlobalBubbleVoiceAt, now + Mathf.Min(2.5f, holdSeconds));
            if (slimeGo != null)
                _nextSlimeBubbleVoiceAt[slimeGo.Pointer] = now + holdSeconds;
        }

        internal static bool HasEmbeddedWav(string soundId)
        {
            if (string.IsNullOrWhiteSpace(soundId)) return false;
            string clean = soundId.Trim();
            string file = clean.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? clean : clean + ".wav";
            return ModAssets.Of<TsundereMod>().Has(file);
        }

        public override void OnInitializeMelon()
        {
            base.OnInitializeMelon();
            try
            {
                if (!ClassInjector.IsTypeRegisteredInIl2Cpp<TsundereSlimeBehaviour>())
                    ClassInjector.RegisterTypeInIl2Cpp<TsundereSlimeBehaviour>();
            }
            catch (Exception e)
            {
                LoggerInstance.Warning("RegisterTypeInIl2Cpp<TsundereSlimeBehaviour>: " + e.Message);
            }
            Log = LoggerInstance;
            TsundereConfig.Init();
            SyncLiveSettings();

            if (!_bubbleHooked)
            {
                _bubbleHooked = true;
                TsundereSpeechHud.OnBubbleShown += OnSpeechBubbleShown;
            }

            TsundereDevCmd.Register();
            Log.Msg("Tsundere Slime v4.2.1 initialized");
        }

        static void SyncLiveSettings()
        {
            TsundereSpeechHud.Enabled = TsundereConfig.SpeechBubbles.Value;
            TsundereAudioPlayer.MaxHearDistance = Mathf.Clamp(TsundereConfig.MaxSoundDistance.Value, 3.0f, 35.0f);
            TsundereAudioPlayer.MasterVolume = Mathf.Clamp01(TsundereConfig.SoundVolume.Value);
            TsundereInventoryChat.Enabled = TsundereConfig.InventoryChat.Value;
            TsundereQuestHooks.Enabled = TsundereConfig.QuestCallSound.Value;
            TsundereCurlPhysics.Enabled = TsundereConfig.CurlJumpPhysics.Value;
            TsundereSpawns.UseSpawnHomes = TsundereConfig.SpawnHomes.Value;
            TsundereSpawns.GuaranteedGroves = TsundereConfig.GuaranteedHabitatGroves.Value;
            TsundereSpawns.BaseShare = Mathf.Clamp(TsundereConfig.SpawnShare.Value, 0f, 0.9f);
            TsundereToy.EnableMarketSpawn = TsundereConfig.PlortMarketToySpawn.Value;
            TsundereAbsurdTheater.Enabled = TsundereConfig.AbsurdPropSkits.Value;
        }

        static void OnSpeechBubbleShown(Transform slimeRoot, TsundereTrigger trigger, TsundereMood mood)
        {
            try
            {
                if (TsundereShowcase.IsActive) return;
                if (TsundereConfig.IsPhraseVoiceMuted ||
                    (!TsundereConfig.JapaneseTalkVoice.Value && TsundereConfig.CurrentVoiceLanguage == TsundereVoiceLanguage.JpBlipsOnly))
                    return;
                if (slimeRoot == null || trigger == TsundereTrigger.QuestCallInterrupt) return;
                var go = slimeRoot.gameObject;
                if (go == null) return;

                // Never talk over active voice/song on this slime, Minecraft eating, or nearby stage song
                if (TsundereAudioPlayer.IsPlayingOn(go)) return;
                if (TsundereChoreography.IsPerforming(go, out var activeAct) && activeAct == TsundereActStyle.MinecraftChomp)
                    return;
                if (TsundereAudioPlayer.IsStageSongActive(out var lead, out _) &&
                    lead != null && (lead.transform.position - go.transform.position).sqrMagnitude <= 14f * 14f)
                    return;

                float now = Time.unscaledTime;
                if (now < _nextGlobalBubbleVoiceAt) return;
                if (_nextSlimeBubbleVoiceAt.TryGetValue(go.Pointer, out float nextForSlime) && now < nextForSlime)
                    return;

                // First try ElevenLabs voiceover according to configured VoiceoverLanguage (default: Japanese)
                if ((TsundereConfig.AllowElevenJapanese || TsundereConfig.AllowElevenRussian) && now >= _nextAutoElevenBubbleAt)
                {
                    string elVoice = null;
                    try
                    {
                        elVoice = TsundereElevenVoicePack.PickForTrigger(
                            trigger,
                            allowJapanese: TsundereConfig.AllowElevenJapanese,
                            allowRussian: TsundereConfig.AllowElevenRussian);
                    }
                    catch { elVoice = null; }

                    if (!string.IsNullOrEmpty(elVoice) && HasEmbeddedWav(elVoice))
                    {
                        if (TsundereAudioPlayer.PlayOnSlime(go, elVoice, interruptCurrent: false))
                        {
                            var entry = TsundereSoundCatalog.Get(elVoice);
                            float hold = entry != null && entry.EstDuration > 0.5f ? Mathf.Clamp(entry.EstDuration, 2.5f, 5.5f) : 2.8f;
                            _nextGlobalBubbleVoiceAt = now + 2.5f;
                            _nextAutoElevenBubbleAt = now + hold;
                            _nextSlimeBubbleVoiceAt[go.Pointer] = now + hold;
                            return;
                        }
                    }
                }

                // Fallback to short Japanese anime talk voicelet ONLY when AllowJpTalkBlips is enabled
                if (TsundereConfig.AllowJpTalkBlips)
                {
                    if (TsundereAudioPlayer.PlayCategoryOnSlime(go, TsundereSoundCategory.JpTalkBlip, out _, interruptCurrent: false))
                    {
                        _nextGlobalBubbleVoiceAt = now + 1.6f;
                        _nextSlimeBubbleVoiceAt[go.Pointer] = now + 2.4f;
                    }
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.jptalk", "OnSpeechBubbleShown voice: " + e.Message);
            }
        }

        protected override void DeclareContent()
        {
            TsundereVisuals.ConfigureLargoStyle();
            Slime("Tsundere")
                .Colors(TsundereVisuals.HexTop, TsundereVisuals.HexMid, TsundereVisuals.HexBot, TsundereVisuals.HexAmmo)
                .Eats(FoodGroups.Fruits)
                .Favorite("Cuberry", "Pogo")
                .Toys("Stuffed", "Plush", "BeachBall", "Yarn", "Ball")
                .Plort(46f, 8f)
                .KeepRadiant()
                .Largo()
                .Spawn(Library.SpawnLocations.RainbowFields | Library.SpawnLocations.StarlightStand | Library.SpawnLocations.EmberValley | Library.SpawnLocations.PowderfallBluffs, TsundereConfig.SpawnShare)
                .Enabled(TsundereConfig.Enabled)
                .Voices(TsundereVisuals.SfxDerePurr, TsundereVisuals.SfxHmph, TsundereVisuals.SfxBakaPop, TsundereVisuals.SfxHmph)
                .Customize(b =>
                {
                    TsundereVisuals.CustomizeSlime(b);
                    TsundereVisuals.CustomizePlort(b);
                })
                .Behaviour<TsundereSlimeBehaviour>(largos: true);
        }

        protected override void OnContentCreated()
        {
            var b = GetSlime("Tsundere");
            if (b == null || b.Def == null) return;
            SlimeDef = b.Def;
            PlortType = b.PlortType;

            try { TsundereRadiant.Build(SlimeDef); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.rad.build", "TsundereRadiant.Build: " + e.Message); }

            try { TsundereRadiant.RegisterWildSpawns(SlimeDef); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.rad.spawns", "TsundereRadiant.RegisterWildSpawns: " + e.Message); }

            try { TsunderePedia.Init(SlimeDef, PlortType); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.pedia.init", "TsunderePedia.Init: " + e.Message); }

            try { TsundereSpawns.Init(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.spawns.init", "TsundereSpawns.Init: " + e.Message); }

            try { TsundereToy.Init(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.toy.init", "TsundereToy.Init: " + e.Message); }

            try { TsunderePersistence.RegisterAllPersistence(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.persist.init", "TsunderePersistence.RegisterAllPersistence: " + e.Message); }

            SlimeEvents.OnEat<TsundereSlimeBehaviour>((beh, food) =>
            {
                if (beh != null) beh.OnEatFood(food);
            });
            SlimeEvents.OnWater<TsundereSlimeBehaviour>(beh =>
            {
                if (beh != null) beh.OnSprayedWithWater();
            });

            if (PlortType != null)
            {
                Idents.AddToGroup("PlortGroupDroneExplorer", PlortType);
            }
        }

        protected override void OnGameLoaded()
        {
            SafeClearAll(resetSlimeList: false);

            try { TsundereSlimeBehaviour.AttachToLive(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.attachtolive", "AttachToLive: " + e.Message); }

            try
            {
                if (SlimeDef != null)
                    TsundereRadiant.RegisterWildSpawns(SlimeDef);
            }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.rad.loadspawns", "RegisterWildSpawns: " + e.Message); }

            try { TsunderePedia.OnGameLoaded(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.pedia.load", "TsunderePedia.OnGameLoaded: " + e.Message); }

            try { TsunderePersistence.OnSavedGameLoaded(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.persist.gameload", "TsunderePersistence.OnSavedGameLoaded: " + e.Message); }
        }

        public override void OnUpdate()
        {
            base.OnUpdate();
            SyncLiveSettings();

            try { TsundereShowcase.Tick(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.showcase", "TsundereShowcase.Tick: " + e.Message); }

            try { TsundereAudioPlayer.Tick(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.audio", "TsundereAudioPlayer.Tick: " + e.Message); }

            try { TsundereChoreography.Tick(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.choreo", "TsundereChoreography.Tick: " + e.Message); }

            try { TsundereAbsurdTheater.Tick(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.theater", "TsundereAbsurdTheater.Tick: " + e.Message); }

            if (World.InGame)
            {
                try { TsundereSpawns.Tick(); }
                catch (Exception e) { ForgeLog.WarnOnce("tsun.spawns.tick", "TsundereSpawns.Tick: " + e.Message); }

                try { TsundereToy.Tick(); }
                catch (Exception e) { ForgeLog.WarnOnce("tsun.toy.tick", "TsundereToy.Tick: " + e.Message); }
            }

            try { TsundereEmoteProps.Tick(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.emotes", "TsundereEmoteProps.Tick: " + e.Message); }

            try { TsunderePlayerWatcher.Tick(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.watcher", "TsunderePlayerWatcher.Tick: " + e.Message); }

            try { TsundereInventoryChat.Tick(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.invchat", "TsundereInventoryChat.Tick: " + e.Message); }

            try { TsundereSpeechHud.Tick(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.hud", "TsundereSpeechHud.Tick: " + e.Message); }

            try { TsunderePedia.Tick(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.pedia.tick", "TsunderePedia.Tick: " + e.Message); }

            try { TsunderePauseSettingsUi.Tick(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.pauseui", "TsunderePauseSettingsUi.Tick: " + e.Message); }

            if (TsundereConfig.Diagnostics.Value)
            {
                try { TsundereDevCmd.Tick(); }
                catch (Exception e) { ForgeLog.WarnOnce("tsun.cmd", "TsundereDevCmd.Tick: " + e.Message); }
            }
            else
            {
                TsundereDevCmd.TickFrozenOnly();
            }
        }

        public override void OnLateUpdate()
        {
            base.OnLateUpdate();
            try { TsundereCurlPhysics.Tick(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.curls", "TsundereCurlPhysics.Tick: " + e.Message); }
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            base.OnSceneWasLoaded(buildIndex, sceneName);
            if (sceneName == "MainMenuEnvironment")
            {
                OnSessionEnded();
                try { TsundereDevCmd.RestoreVac(); } catch { }
            }
        }

        internal static void OnSessionEnded()
        {
            SafeClearAll(resetSlimeList: true);
            try { TsunderePersistence.ClearSession(); } catch { }
        }

        public override void PreGameSaving()
        {
            base.PreGameSaving();
            try { TsundereShowcase.Stop(); } catch { }
            try { TsundereAbsurdTheater.ClearAll(); } catch { }
            try { TsunderePersistence.OnPreGameSaving(); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.persist.save", "TsunderePersistence.OnPreGameSaving: " + e.Message); }
            try { TsundereDevCmd.ClearFrozen(); } catch { }
            try { TsundereCurlPhysics.ClearAll(); } catch { }
            try { TsundereSlimeBehaviour.RestoreAllForSave(); } catch { }
        }

        static void SafeClearAll(bool resetSlimeList)
        {
            try { TsundereShowcase.Stop(); } catch { }
            try { TsundereAudioPlayer.StopAll(); } catch { }
            try { TsundereChoreography.ClearAll(); } catch { }
            try { TsundereAbsurdTheater.ClearAll(); } catch { }
            try { TsundereSpawns.ClearSession(); } catch { }
            try { TsundereToy.ClearSession(); } catch { }
            try { TsundereCurlPhysics.ClearAll(); } catch { }
            try { TsundereEmoteProps.ClearAll(); } catch { }
            try { TsunderePlayerWatcher.Reset(); } catch { }
            try { TsundereInventoryChat.Clear(); } catch { }
            try { TsunderePauseSettingsUi.Clear(); } catch { }
            try { TsundereSpeechHud.Clear(); } catch { }
            try { TsundereDevCmd.ClearFrozen(); } catch { }
            TsundereSlimeBehaviour.ResetGlobalPacing();
            _nextSlimeBubbleVoiceAt.Clear();
            if (resetSlimeList) TsundereSlimeBehaviour.All.Clear();
        }
    }

    [HarmonyLib.HarmonyPatch(typeof(Il2CppMonomiPark.SlimeRancher.UI.MarketUI), nameof(Il2CppMonomiPark.SlimeRancher.UI.MarketUI.Start))]
    internal static class TsundereMarketBoardFallbackPatch
    {
        [HarmonyLib.HarmonyPrefix, HarmonyLib.HarmonyPriority(HarmonyLib.Priority.Low)]
        private static void Prefix(Il2CppMonomiPark.SlimeRancher.UI.MarketUI __instance)
        {
            try
            {
                if (!TsundereMod.Alive(__instance) || __instance._config == null || __instance._config._plorts == null || __instance.pricesPanels == null)
                    return;

                var seen = new System.Collections.Generic.HashSet<string>();
                int uniquePlorts = 0;
                foreach (var p in __instance._config._plorts)
                {
                    if (p == null) continue;
                    string id = p.IdentType != null ? (p.IdentType.ReferenceId ?? p.IdentType.name) : null;
                    if (!string.IsNullOrEmpty(id) && !seen.Add(id)) continue;
                    uniquePlorts++;
                }

                int totalSlots = 0;
                var panels = new System.Collections.Generic.List<Il2CppMonomiPark.SlimeRancher.UI.MarketUI.PricesPanelEntry>();
                var used = new System.Collections.Generic.HashSet<IntPtr>();
                foreach (var e in __instance.pricesPanels)
                {
                    if (e == null || e.panel == null) continue;
                    panels.Add(e);
                    used.Add(e.panel.Pointer);
                    totalSlots += e.entryCount;
                }

                // No-op when ClassicSlimes or vanilla already provides enough slots for every registered plort.
                if (uniquePlorts <= totalSlots || __instance.pricesPanelGroup == null)
                    return;

                Transform grpTr = __instance.pricesPanelGroup.transform;
                for (int i = 0; i < grpTr.childCount && totalSlots < uniquePlorts; i++)
                {
                    GameObject child = grpTr.GetChild(i).gameObject;
                    if (!TsundereMod.Alive(child) || used.Contains(child.Pointer)) continue;
                    if (child.GetComponent<UnityEngine.UI.GridLayoutGroup>() == null) continue;
                    if (!child.activeSelf) child.SetActive(true);
                    int addCap = System.Math.Min(3, uniquePlorts - totalSlots);
                    panels.Add(new Il2CppMonomiPark.SlimeRancher.UI.MarketUI.PricesPanelEntry { panel = child, entryCount = addCap });
                    used.Add(child.Pointer);
                    totalSlots += addCap;
                }

                __instance.pricesPanels = Gc.Array(panels);
            }
            catch { }
        }
    }
}
