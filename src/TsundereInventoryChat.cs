using System;
using System.Collections.Generic;
using System.Text;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.UI.Options;
using Il2CppMonomiPark.SlimeRancher.UI.Pedia;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TsundereSlime
{
    public enum TsundereInventoryTrigger
    {
        Captured = 0,
        SlotSelected = 1,
        ScrolledPast = 2,
        Overcrowded = 3,
        RivalNeighbor = 4,
        ShakenSprintJetpack = 5,
        FiredOut = 6,
        PocketIdle = 7,
        QuestCallJealous = 8
    }

    public static class TsundereInventoryChat
    {
        public static bool Enabled = true;

        private const string CanvasName = "TsundereSlime_InventoryChatHud";
        private const float CardWidth = 472f;
        private const float PortraitAreaW = 94f;
        private const float BodyRightPad = 20f;
        private const float BodyWidth = CardWidth - PortraitAreaW - BodyRightPad;
        private const float BorderThickness = 2.8f;
        private const float DefaultDuration = 3.8f;
        private const float QuestDuration = 4.6f;
        private const float PopDuration = 0.28f;
        private const float FadeInDuration = 0.12f;
        private const float FadeOutDuration = 0.40f;
        private const float ScanInterval = 0.10f;
        private const float SelectDwellSeconds = 0.18f;
        private const float MinGlobalSpacing = 1.4f;
        private const float IdleMinSeconds = 20f;
        private const float IdleMaxSeconds = 32f;

        private static readonly Vector2 BaseCardPos = new Vector2(48f, 205f);
        private static readonly System.Random Rng = new System.Random();

        private static readonly string[] JpTalkFallbackIds =
        {
            "snd_jp_talk_01", "snd_jp_talk_02", "snd_jp_talk_03", "snd_jp_talk_04",
            "snd_jp_talk_05", "snd_jp_talk_06", "snd_jp_talk_07", "snd_jp_talk_08"
        };

        private static readonly TsundereMood[] IdleMoods =
        {
            TsundereMood.ProudTsun,
            TsundereMood.PoutTurnAway,
            TsundereMood.FlusteredBlush,
            TsundereMood.SecretDere
        };

        private static readonly Dictionary<TsundereInventoryTrigger, float> LastTriggerTimes =
            new Dictionary<TsundereInventoryTrigger, float>();

        // Tracking state
        private static bool _shotHooked;
        private static bool _initialized;
        private static float _nextScanTime;
        private static int _prevTotalCount;
        private static int _prevSelectedIndex = -1;
        private static bool _prevSelectedWasTsundere;
        private static int _pendingSelectSlot = -1;
        private static float _pendingSelectAt;
        private static bool _wasOvercrowded;
        private static string _lastRivalSignature = "";
        private static int _lastTsundereSlot = -1;
        private static float _nextIdleTime;
        private static float _lastAnyTriggerTime = -999f;
        private static string _cachedBuzzerId;
        private static bool _buzzerSearched;
        private static float _nextBlockingUiCheckAt;
        private static bool _blockingModalOpen;

        // Active HUD card state
        private static bool _cardActive;
        private static float _cardStartTime;
        private static float _cardDuration = DefaultDuration;
        private static TsundereInventoryTrigger _cardTrigger;
        private static TsundereMood _cardMood = TsundereMood.ProudTsun;
        private static string _cardRawHeader = "";
        private static string _cardRawBody = "";
        private static float _cardHeight = 104f;

        // Unity UI objects (never use ?. or ?? on UnityEngine.Object!)
        private static GameObject _canvasGo;
        private static GameObject _cardGo;
        private static RectTransform _cardRt;
        private static CanvasGroup _cardGroup;
        private static Image _borderImg;
        private static Image _fillImg;
        private static Image _dividerImg;
        private static Image _portraitGlowImg;
        private static Image _portraitRingImg;
        private static Image _portraitImg;
        private static RectTransform _portraitIconRt;
        private static Image _badgeImg;
        private static RectTransform _badgeRt;
        private static RectTransform _headerRt;
        private static TextMeshProUGUI _headerText;
        private static RectTransform _dividerRt;
        private static RectTransform _bodyRt;
        private static TextMeshProUGUI _bodyText;

        private static TMP_FontAsset _font;
        private static string _fontLang;
        private static Sprite _portraitSprite;
        private static Sprite _cardSprite;
        private static Texture2D _cardTex;
        private static Sprite _shadowSprite;
        private static Texture2D _shadowTex;
        private static Sprite _circleSprite;
        private static Texture2D _circleTex;
        private static Sprite _glowSprite;
        private static Texture2D _glowTex;

        private static readonly Dictionary<TsundereMood, Sprite> BadgeSprites =
            new Dictionary<TsundereMood, Sprite>();
        private static readonly List<Texture2D> BadgeTexes = new List<Texture2D>();

        private static ModAssets Assets => ModAssets.Of(typeof(TsundereInventoryChat).Assembly);

        // ------------------------------------------------------------------ Public Contract

        public static bool HasTsundereInVacpack(out int totalCount, out int firstSlotIndex)
        {
            totalCount = 0;
            firstSlotIndex = -1;

            if (!World.InGame) return false;
            var ammo = VacPack.Ammo;
            if (ammo == null) return false;

            int slots = VacPack.SlotCount;
            for (int i = 0; i < slots; i++)
            {
                var slot = VacPack.Slot(i);
                if (slot.count > 0 && IsTsundereSlimeIdent(slot.id))
                {
                    totalCount += slot.count;
                    if (firstSlotIndex < 0) firstSlotIndex = i;
                }
            }

            return totalCount > 0;
        }

        public static bool Trigger(TsundereInventoryTrigger trigger, bool force = false)
        {
            if (!Enabled) return false;
            if (!World.InGame) return false;

            bool highPriority = trigger == TsundereInventoryTrigger.QuestCallJealous
                             || trigger == TsundereInventoryTrigger.FiredOut
                             || trigger == TsundereInventoryTrigger.Captured;

            if (!force && !IsGameplayHudAllowed() && trigger != TsundereInventoryTrigger.QuestCallJealous)
                return false;

            bool hasTsundere = HasTsundereInVacpack(out int totalCount, out int firstSlot);
            if (!hasTsundere && !force && trigger != TsundereInventoryTrigger.FiredOut)
                return false;

            float now = Time.unscaledTime;
            if (!force)
            {
                if (!highPriority && (now - _lastAnyTriggerTime) < MinGlobalSpacing)
                    return false;

                if (LastTriggerTimes.TryGetValue(trigger, out float lastAt))
                {
                    float cd = GetCooldown(trigger);
                    if ((now - lastAt) < cd)
                        return false;
                }
            }

            TsundereMood mood = PickMoodForTrigger(trigger);
            TsundereTrigger lineTrigger = MapDialogueTrigger(trigger);
            string line = TsundereLines.Pick(lineTrigger, mood);
            if (string.IsNullOrWhiteSpace(line)) return false;

            int displaySlot = firstSlot;
            int displayCount = totalCount;
            if (hasTsundere)
            {
                int sel = VacPack.SelectedIndex;
                if (sel >= 0 && sel < VacPack.SlotCount)
                {
                    var selSlot = VacPack.Slot(sel);
                    if (selSlot.count > 0 && IsTsundereSlimeIdent(selSlot.id))
                    {
                        displaySlot = sel;
                        displayCount = selSlot.count;
                    }
                }
                _lastTsundereSlot = displaySlot;
            }

            EnsureBuilt();
            if (_canvasGo == null || _cardGo == null) return false;
            RefreshFontIfNeeded();

            _cardActive = true;
            _cardStartTime = now;
            _cardDuration = trigger == TsundereInventoryTrigger.QuestCallJealous ? QuestDuration : DefaultDuration;
            _cardTrigger = trigger;
            _cardMood = mood;
            _cardRawHeader = BuildHeaderText(trigger, displaySlot, displayCount);
            _cardRawBody = line.Trim();

            ApplyCardAppearance();

            LastTriggerTimes[trigger] = now;
            _lastAnyTriggerTime = now;
            if (hasTsundere)
                _nextIdleTime = now + NextIdleInterval();

            PlayTriggerSfx(trigger);

            if (IsGameplayHudAllowed())
            {
                if (!_canvasGo.activeSelf) _canvasGo.SetActive(true);
                if (!_cardGo.activeSelf) _cardGo.SetActive(true);
            }

            return true;
        }

        public static void Tick()
        {
            EnsureShotHooked();

            if (!Enabled || !World.InGame)
            {
                if (_canvasGo != null && _canvasGo.activeSelf)
                    _canvasGo.SetActive(false);

                if (!World.InGame)
                {
                    _initialized = false;
                    _pendingSelectSlot = -1;
                    _cardActive = false;
                }
                return;
            }

            float now = Time.unscaledTime;
            bool hudVisible = IsGameplayHudAllowed();

            if (hudVisible)
            {
                TickVacpackMonitor(now);
            }
            else
            {
                _pendingSelectSlot = -1;
            }

            TickCardAnimation(now, hudVisible);
        }

        private static bool IsGameplayHudAllowed()
        {
            if (!World.InGame) return false;
            if (TsundereShowcase.IsActive) return true;

            try
            {
                var sc = SceneContext.Instance;
                if (sc != null)
                {
                    var pmd = sc.PauseMenuDirector;
                    if (pmd != null && pmd.IsPaused())
                        return false;
                }
            }
            catch { }

            if (IsBlockingModalOpen(Time.unscaledTime))
                return false;

            return true;
        }

        private static bool IsBlockingModalOpen(float now)
        {
            if (!Cursor.visible)
            {
                _blockingModalOpen = false;
                return false;
            }

            if (now >= _nextBlockingUiCheckAt)
            {
                _nextBlockingUiCheckAt = now + 0.35f;
                _blockingModalOpen = false;

                try
                {
                    var opt = Object.FindObjectOfType<OptionsUIRoot>();
                    if (IsModalVisiblyActive(opt))
                        _blockingModalOpen = true;
                }
                catch { }

                if (!_blockingModalOpen)
                {
                    try
                    {
                        var pedia = Object.FindObjectOfType<PediaScreen>();
                        if (IsModalVisiblyActive(pedia))
                            _blockingModalOpen = true;
                    }
                    catch { }
                }
            }

            return _blockingModalOpen;
        }

        private static bool IsModalVisiblyActive(MonoBehaviour comp)
        {
            if (comp == null) return false;
            var go = comp.gameObject;
            if (go == null || !go.activeInHierarchy) return false;

            try
            {
                var cg = comp.GetComponentInParent<CanvasGroup>();
                if (cg != null && cg.alpha <= 0.15f)
                    return false;
            }
            catch { }

            return true;
        }

        public static void Clear()
        {
            _initialized = false;
            _nextScanTime = 0f;
            _nextBlockingUiCheckAt = 0f;
            _blockingModalOpen = false;
            _prevTotalCount = 0;
            _prevSelectedIndex = -1;
            _prevSelectedWasTsundere = false;
            _pendingSelectSlot = -1;
            _pendingSelectAt = 0f;
            _wasOvercrowded = false;
            _lastRivalSignature = "";
            _lastTsundereSlot = -1;
            _nextIdleTime = 0f;
            _lastAnyTriggerTime = -999f;
            LastTriggerTimes.Clear();

            _cardActive = false;
            if (_cardGroup != null) _cardGroup.alpha = 0f;
            if (_cardGo != null && _cardGo.activeSelf) _cardGo.SetActive(false);
            if (_canvasGo != null && _canvasGo.activeSelf) _canvasGo.SetActive(false);
        }

        // ------------------------------------------------------------------ Vacpack Monitoring

        private static void EnsureShotHooked()
        {
            if (_shotHooked) return;
            _shotHooked = true;
            VacPack.Shot += OnVacPackShot;
        }

        private static void OnVacPackShot(ShotContext shot)
        {
            if (!Enabled || shot == null) return;
            var ammo = shot.Ammo;
            if (ammo == null || !IsTsundereSlimeIdent(ammo)) return;
            try
            {
                Trigger(TsundereInventoryTrigger.FiredOut, false);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.inv.shot", "[TsundereInventoryChat] OnVacPackShot: " + e.Message);
            }
        }

        private static void TickVacpackMonitor(float now)
        {
            var ammo = VacPack.Ammo;
            if (ammo == null)
            {
                _initialized = false;
                _pendingSelectSlot = -1;
                return;
            }

            int currSel = VacPack.SelectedIndex;
            bool selChanged = _initialized && currSel != _prevSelectedIndex;

            if (!selChanged && now < _nextScanTime)
            {
                if (_pendingSelectSlot >= 0 && now >= _pendingSelectAt)
                {
                    int target = _pendingSelectSlot;
                    _pendingSelectSlot = -1;
                    if (currSel == target && IsSlotTsundere(target))
                        Trigger(TsundereInventoryTrigger.SlotSelected, false);
                }
                return;
            }

            _nextScanTime = now + ScanInterval;

            int slots = VacPack.SlotCount;
            int totalCount = 0;
            int firstSlot = -1;
            int maxSlotCount = 0;
            bool currIsTsundere = false;

            for (int i = 0; i < slots; i++)
            {
                var s = VacPack.Slot(i);
                if (s.count > 0 && IsTsundereSlimeIdent(s.id))
                {
                    totalCount += s.count;
                    if (firstSlot < 0) firstSlot = i;
                    if (s.count > maxSlotCount) maxSlotCount = s.count;
                    if (i == currSel) currIsTsundere = true;
                }
            }

            string rivalSig = totalCount > 0 ? BuildAdjacentRivalSignature(slots) : "";

            if (!_initialized)
            {
                _initialized = true;
                _prevTotalCount = totalCount;
                _prevSelectedIndex = currSel;
                _prevSelectedWasTsundere = currIsTsundere;
                _wasOvercrowded = maxSlotCount >= 10;
                _lastRivalSignature = rivalSig;
                _lastTsundereSlot = firstSlot;
                _nextIdleTime = totalCount > 0 ? now + NextIdleInterval() : 0f;
                return;
            }

            if (firstSlot >= 0)
                _lastTsundereSlot = currIsTsundere ? currSel : firstSlot;

            // 1. Captured & Overcrowded
            bool firedCaptureOrCrowd = false;
            if (totalCount > _prevTotalCount)
            {
                if (maxSlotCount >= 10 && !_wasOvercrowded)
                {
                    _wasOvercrowded = true;
                    firedCaptureOrCrowd = Trigger(TsundereInventoryTrigger.Overcrowded, false);
                }
                else
                {
                    firedCaptureOrCrowd = Trigger(TsundereInventoryTrigger.Captured, false);
                }
            }
            else if (maxSlotCount >= 10 && !_wasOvercrowded)
            {
                _wasOvercrowded = true;
                firedCaptureOrCrowd = Trigger(TsundereInventoryTrigger.Overcrowded, false);
            }

            if (maxSlotCount < 10)
                _wasOvercrowded = false;

            _prevTotalCount = totalCount;

            // 2. Slot selection & scrolling past her slot
            if (selChanged)
            {
                int prevSel = _prevSelectedIndex;
                bool prevWas = _prevSelectedWasTsundere;

                if (_pendingSelectSlot >= 0 && currSel != _pendingSelectSlot)
                {
                    // Switched onto her slot and immediately scrolled off -> ScrolledPast!
                    _pendingSelectSlot = -1;
                    if (totalCount > 0)
                        Trigger(TsundereInventoryTrigger.ScrolledPast, false);
                }
                else if (!currIsTsundere && totalCount > 0
                         && (prevWas || DidJumpOverTsundereSlot(prevSel, currSel, slots)))
                {
                    Trigger(TsundereInventoryTrigger.ScrolledPast, false);
                }
                else if (currIsTsundere && !prevWas)
                {
                    _pendingSelectSlot = currSel;
                    _pendingSelectAt = now + SelectDwellSeconds;
                }

                _prevSelectedIndex = currSel;
                _prevSelectedWasTsundere = currIsTsundere;
            }
            else
            {
                _prevSelectedWasTsundere = currIsTsundere;
                if (_pendingSelectSlot >= 0 && now >= _pendingSelectAt)
                {
                    int target = _pendingSelectSlot;
                    _pendingSelectSlot = -1;
                    if (currSel == target && IsSlotTsundere(target))
                        Trigger(TsundereInventoryTrigger.SlotSelected, false);
                }
            }

            // 3. Rival slime sitting in an adjacent vacpack slot
            if (totalCount > 0)
            {
                if (rivalSig.Length > 0 && !string.Equals(rivalSig, _lastRivalSignature, StringComparison.Ordinal))
                {
                    if (!firedCaptureOrCrowd)
                    {
                        _lastRivalSignature = rivalSig;
                        Trigger(TsundereInventoryTrigger.RivalNeighbor, false);
                    }
                }
                else if (rivalSig.Length == 0)
                {
                    _lastRivalSignature = "";
                }
            }
            else
            {
                _lastRivalSignature = "";
            }

            // 4. Periodic PocketIdle chatter every 20-32s while carried
            if (totalCount > 0)
            {
                if (_nextIdleTime <= 0f)
                    _nextIdleTime = now + NextIdleInterval();
                else if (now >= _nextIdleTime && !_cardActive)
                {
                    Trigger(TsundereInventoryTrigger.PocketIdle, false);
                    _nextIdleTime = now + NextIdleInterval();
                }
            }
            else
            {
                _nextIdleTime = 0f;
            }
        }

        private static bool IsTsundereSlimeIdent(IdentifiableType id)
        {
            if (id == null) return false;
            string name = id.name;
            if (string.IsNullOrEmpty(name)) return false;
            if (name.IndexOf("Tsundere", StringComparison.OrdinalIgnoreCase) < 0) return false;
            if (DietTools.IsPlort(id)) return false;
            if (name.IndexOf("Plort", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return DietTools.IsSlime(id);
        }

        private static bool IsSlotTsundere(int index)
        {
            if (index < 0 || index >= VacPack.SlotCount) return false;
            var s = VacPack.Slot(index);
            return s.count > 0 && IsTsundereSlimeIdent(s.id);
        }

        private static bool DidJumpOverTsundereSlot(int prevSel, int currSel, int slotCount)
        {
            if (prevSel < 0 || currSel < 0 || slotCount <= 2) return false;
            int lo = Math.Min(prevSel, currSel);
            int hi = Math.Max(prevSel, currSel);
            if (hi - lo <= 1) return false;
            for (int i = lo + 1; i < hi; i++)
            {
                if (IsSlotTsundere(i)) return true;
            }
            return false;
        }

        private static string BuildAdjacentRivalSignature(int slotCount)
        {
            StringBuilder sb = null;
            for (int i = 0; i < slotCount; i++)
            {
                if (!IsSlotTsundere(i)) continue;
                CheckRivalNeighborSlot(i - 1, slotCount, ref sb);
                CheckRivalNeighborSlot(i + 1, slotCount, ref sb);
            }
            return sb != null ? sb.ToString() : "";
        }

        private static void CheckRivalNeighborSlot(int neighborIdx, int slotCount, ref StringBuilder sb)
        {
            if (neighborIdx < 0 || neighborIdx >= slotCount) return;
            var ns = VacPack.Slot(neighborIdx);
            if (ns.count <= 0 || ns.id == null) return;
            if (!DietTools.IsSlime(ns.id) || IsTsundereSlimeIdent(ns.id)) return;
            if (sb == null) sb = new StringBuilder(32);
            sb.Append(neighborIdx).Append(':').Append(ns.id.name ?? "").Append(';');
        }

        // ------------------------------------------------------------------ Triggers, Moods & Close-Up 2D SFX

        private static float GetCooldown(TsundereInventoryTrigger trigger)
        {
            switch (trigger)
            {
                case TsundereInventoryTrigger.Captured: return 2.2f;
                case TsundereInventoryTrigger.SlotSelected: return 6.0f;
                case TsundereInventoryTrigger.ScrolledPast: return 7.0f;
                case TsundereInventoryTrigger.Overcrowded: return 24.0f;
                case TsundereInventoryTrigger.RivalNeighbor: return 18.0f;
                case TsundereInventoryTrigger.ShakenSprintJetpack: return 15.0f;
                case TsundereInventoryTrigger.FiredOut: return 2.0f;
                case TsundereInventoryTrigger.PocketIdle: return 18.0f;
                case TsundereInventoryTrigger.QuestCallJealous: return 3.5f;
                default: return 6.0f;
            }
        }

        private static float NextIdleInterval()
        {
            return IdleMinSeconds + (float)Rng.NextDouble() * (IdleMaxSeconds - IdleMinSeconds);
        }

        private static TsundereTrigger MapDialogueTrigger(TsundereInventoryTrigger trigger)
        {
            switch (trigger)
            {
                case TsundereInventoryTrigger.Captured: return TsundereTrigger.InvCaptured;
                case TsundereInventoryTrigger.SlotSelected: return TsundereTrigger.InvSelected;
                case TsundereInventoryTrigger.ScrolledPast: return TsundereTrigger.InvScrolledPast;
                case TsundereInventoryTrigger.Overcrowded: return TsundereTrigger.InvCrowded;
                case TsundereInventoryTrigger.RivalNeighbor: return TsundereTrigger.InvRivalNeighbor;
                case TsundereInventoryTrigger.ShakenSprintJetpack: return TsundereTrigger.InvShaken;
                case TsundereInventoryTrigger.FiredOut: return TsundereTrigger.InvFiredOut;
                case TsundereInventoryTrigger.PocketIdle: return TsundereTrigger.InvPocketIdle;
                case TsundereInventoryTrigger.QuestCallJealous: return TsundereTrigger.QuestCallInterrupt;
                default: return TsundereTrigger.InvPocketIdle;
            }
        }

        private static TsundereMood PickMoodForTrigger(TsundereInventoryTrigger trigger)
        {
            switch (trigger)
            {
                case TsundereInventoryTrigger.Captured:
                    return Rng.Next(2) == 0 ? TsundereMood.FlusteredBlush : TsundereMood.JealousTantrum;
                case TsundereInventoryTrigger.SlotSelected:
                    return TsundereMood.ProudTsun;
                case TsundereInventoryTrigger.ScrolledPast:
                    return TsundereMood.PoutTurnAway;
                case TsundereInventoryTrigger.Overcrowded:
                    return TsundereMood.FlusteredBlush;
                case TsundereInventoryTrigger.RivalNeighbor:
                    return TsundereMood.JealousTantrum;
                case TsundereInventoryTrigger.ShakenSprintJetpack:
                    return TsundereMood.FlusteredBlush;
                case TsundereInventoryTrigger.FiredOut:
                    return TsundereMood.ProudTsun;
                case TsundereInventoryTrigger.QuestCallJealous:
                    return TsundereMood.JealousTantrum;
                case TsundereInventoryTrigger.PocketIdle:
                default:
                    return IdleMoods[Rng.Next(IdleMoods.Length)];
            }
        }

        private static void PlayTriggerSfx(TsundereInventoryTrigger trigger)
        {
            if (TsundereConfig.IsPhraseVoiceMuted) return;

            try
            {
                if (TsundereConfig.AllowElevenJapanese || TsundereConfig.AllowElevenRussian)
                {
                    string elId = null;
                    try
                    {
                        elId = TsundereElevenVoicePack.PickForInventory(trigger);
                    }
                    catch { elId = null; }

                    if (!string.IsNullOrEmpty(elId) && HasWav(elId))
                    {
                        bool interrupt = trigger != TsundereInventoryTrigger.QuestCallJealous
                                      && trigger != TsundereInventoryTrigger.ShakenSprintJetpack
                                      && trigger != TsundereInventoryTrigger.PocketIdle;
                        if (TsundereAudioPlayer.PlayClose2D(elId, 0.84f, interrupt))
                            return;
                    }
                }

                // QuestCallJealous audio (snd_quest_call_kill / snd_quest_call_hotline) is played by TsundereQuestHooks;
                // never interrupt it with a fallback SFX here.
                if (trigger == TsundereInventoryTrigger.QuestCallJealous) return;

                bool allowJpBlips = TsundereConfig.AllowJpTalkBlips;

                switch (trigger)
                {
                    case TsundereInventoryTrigger.Captured:
                        if (allowJpBlips)
                        {
                            PlayRandomAvailable2D(0.76f, true,
                                TsundereSoundCatalog.IdYamete,
                                TsundereSoundCatalog.IdAnimeAh,
                                TsundereVisuals.SfxBakaPop);
                        }
                        else
                        {
                            PlayFirstAvailable2D(0.68f, true, TsundereVisuals.SfxBakaPop, TsundereVisuals.SfxSpeechPip);
                        }
                        break;

                    case TsundereInventoryTrigger.SlotSelected:
                        if (allowJpBlips)
                        {
                            PlayRandomAvailable2D(0.74f, true,
                                TsundereSoundCatalog.IdTuturu,
                                TsundereVisuals.SfxHmph);
                        }
                        else
                        {
                            PlayFirstAvailable2D(0.64f, true, TsundereVisuals.SfxHmph, TsundereVisuals.SfxSpeechPip);
                        }
                        break;

                    case TsundereInventoryTrigger.ScrolledPast:
                        PlayScrolledPastSfx();
                        break;

                    case TsundereInventoryTrigger.Overcrowded:
                        if (allowJpBlips)
                        {
                            PlayRandomAvailable2D(0.78f, true,
                                TsundereSoundCatalog.IdSempai,
                                TsundereVisuals.SfxBlushSteam);
                        }
                        else
                        {
                            PlayFirstAvailable2D(0.74f, true, TsundereVisuals.SfxBlushSteam, TsundereVisuals.SfxBakaPop);
                        }
                        break;

                    case TsundereInventoryTrigger.RivalNeighbor:
                        PlayFirstAvailable2D(0.78f, true, TsundereVisuals.SfxBakaPop);
                        break;

                    case TsundereInventoryTrigger.ShakenSprintJetpack:
                        if (allowJpBlips)
                        {
                            PlayRandomAvailable2D(0.74f, false,
                                TsundereSoundCatalog.IdAnimeAh,
                                TsundereSoundCatalog.IdYamete,
                                TsundereVisuals.SfxHmph);
                        }
                        else
                        {
                            PlayFirstAvailable2D(0.60f, false, TsundereVisuals.SfxHmph, TsundereVisuals.SfxSpeechPip);
                        }
                        break;

                    case TsundereInventoryTrigger.FiredOut:
                        if (allowJpBlips)
                        {
                            PlayFirstAvailable2D(0.82f, true,
                                TsundereSoundCatalog.IdYahoo,
                                TsundereVisuals.SfxBakaPop);
                        }
                        else
                        {
                            PlayFirstAvailable2D(0.70f, true, TsundereVisuals.SfxBakaPop, TsundereVisuals.SfxSpeechPip);
                        }
                        break;

                    case TsundereInventoryTrigger.PocketIdle:
                        PlayPocketIdleSfx();
                        break;
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.inv.sfx", "[TsundereInventoryChat] SFX failed: " + e.Message);
            }
        }

        private static void PlayScrolledPastSfx()
        {
            string buzzerId = ResolveBuzzerSoundId();
            if (!string.IsNullOrEmpty(buzzerId) && Rng.Next(100) < 60)
            {
                if (TsundereAudioPlayer.PlayClose2D(buzzerId, 0.72f, true))
                    return;
            }
            PlayFirstAvailable2D(0.76f, true, TsundereVisuals.SfxBakaPop, TsundereVisuals.SfxHmph);
        }

        private static void PlayPocketIdleSfx()
        {
            if (!TsundereConfig.AllowJpTalkBlips)
            {
                PlayFirstAvailable2D(0.55f, false, TsundereVisuals.SfxSpeechPip);
                return;
            }

            if (Rng.Next(100) < 28 && HasWav(TsundereSoundCatalog.IdNyaa))
            {
                if (TsundereAudioPlayer.PlayClose2D(TsundereSoundCatalog.IdNyaa, 0.72f, false))
                    return;
            }

            try
            {
                var entry = TsundereSoundCatalog.PickRandom(TsundereSoundCategory.JpTalkBlip);
                if (entry != null && !string.IsNullOrEmpty(entry.Id) && HasWav(entry.Id))
                {
                    if (TsundereAudioPlayer.PlayClose2D(entry.Id, 0.72f, false))
                        return;
                }
            }
            catch { }

            PlayRandomAvailable2D(0.70f, false, JpTalkFallbackIds);
        }

        private static string ResolveBuzzerSoundId()
        {
            if (_buzzerSearched) return _cachedBuzzerId;
            _buzzerSearched = true;

            if (HasWav("snd_meme_wrong_buzzer"))
            {
                _cachedBuzzerId = "snd_meme_wrong_buzzer";
                return _cachedBuzzerId;
            }

            var assets = Assets;
            var names = assets.Names;
            for (int i = 0; i < names.Count; i++)
            {
                string n = names[i];
                if (string.IsNullOrEmpty(n) || !n.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) continue;
                int marker = n.IndexOf("snd_meme_", StringComparison.OrdinalIgnoreCase);
                if (marker < 0) continue;
                string id = n.Substring(marker, n.Length - marker - 4);
                if (id.IndexOf("wrong", StringComparison.OrdinalIgnoreCase) >= 0
                    || id.IndexOf("buzzer", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _cachedBuzzerId = id;
                    return _cachedBuzzerId;
                }
            }

            return null;
        }

        private static bool HasWav(string id)
        {
            return !string.IsNullOrEmpty(id) && Assets.Has(id + ".wav");
        }

        private static void PlayFirstAvailable2D(float volumeScale, bool interruptCurrent, params string[] ids)
        {
            if (ids == null) return;
            for (int i = 0; i < ids.Length; i++)
            {
                if (HasWav(ids[i]) && TsundereAudioPlayer.PlayClose2D(ids[i], volumeScale, interruptCurrent))
                    return;
            }
        }

        private static void PlayRandomAvailable2D(float volumeScale, bool interruptCurrent, params string[] ids)
        {
            if (ids == null || ids.Length == 0) return;
            var avail = new List<string>(ids.Length);
            for (int i = 0; i < ids.Length; i++)
            {
                if (HasWav(ids[i])) avail.Add(ids[i]);
            }
            if (avail.Count == 0) return;
            string chosen = avail[Rng.Next(avail.Count)];
            TsundereAudioPlayer.PlayClose2D(chosen, volumeScale, interruptCurrent);
        }

        // ------------------------------------------------------------------ HUD Animation & Layout

        private static void TickCardAnimation(float now, bool hudVisible)
        {
            if (!_cardActive)
            {
                if (_canvasGo != null && _canvasGo.activeSelf)
                    _canvasGo.SetActive(false);
                return;
            }

            float age = now - _cardStartTime;
            if (age >= _cardDuration)
            {
                _cardActive = false;
                if (_cardGroup != null) _cardGroup.alpha = 0f;
                if (_cardGo != null && _cardGo.activeSelf) _cardGo.SetActive(false);
                if (_canvasGo != null && _canvasGo.activeSelf) _canvasGo.SetActive(false);
                return;
            }

            if (!hudVisible)
            {
                if (_canvasGo != null && _canvasGo.activeSelf)
                    _canvasGo.SetActive(false);
                return;
            }

            if (_canvasGo == null || _cardGo == null) return;
            if (!_canvasGo.activeSelf) _canvasGo.SetActive(true);
            if (!_cardGo.activeSelf) _cardGo.SetActive(true);

            RefreshFontIfNeeded();

            // Pop-in slide + elastic bounce + smooth auto-fade out
            float remaining = _cardDuration - age;
            float alphaIn = Mathf.Clamp01(age / FadeInDuration);
            float alphaOut = remaining < FadeOutDuration ? Mathf.Clamp01(remaining / FadeOutDuration) : 1f;
            float totalAlpha = alphaIn * alphaOut;

            if (_cardGroup != null)
                _cardGroup.alpha = totalAlpha;

            float slideOffsetX = 0f;
            float popOffsetY = 0f;
            float scale = 1f;
            if (age < PopDuration)
            {
                float u = Mathf.Clamp01(age / PopDuration);
                float easeOut = 1f - Mathf.Pow(1f - u, 3f);
                slideOffsetX = Mathf.Lerp(-38f, 0f, easeOut);
                popOffsetY = Mathf.Sin(u * Mathf.PI) * 7.5f;
                scale = u < 0.55f
                    ? Mathf.Lerp(0.88f, 1.035f, u / 0.55f)
                    : Mathf.Lerp(1.035f, 1.0f, (u - 0.55f) / 0.45f);
            }

            float exitDropY = (1f - alphaOut) * -9f;

            if (_cardRt != null)
            {
                _cardRt.anchoredPosition = new Vector2(BaseCardPos.x + slideOffsetX, BaseCardPos.y + popOffsetY + exitDropY);
                _cardRt.localScale = new Vector3(scale, scale, 1f);
            }

            // Bouncing mini Tsundere portrait icon
            if (_portraitIconRt != null)
            {
                float hopFreq;
                float hopAmp;
                float tiltAmp;
                if (_cardTrigger == TsundereInventoryTrigger.ShakenSprintJetpack
                    || _cardMood == TsundereMood.JealousTantrum)
                {
                    hopFreq = 12.5f;
                    hopAmp = 5.2f;
                    tiltAmp = 8.5f;
                }
                else if (_cardTrigger == TsundereInventoryTrigger.FiredOut)
                {
                    hopFreq = 10.5f;
                    hopAmp = 6.0f;
                    tiltAmp = 10.5f;
                }
                else if (_cardMood == TsundereMood.SecretDere)
                {
                    hopFreq = 3.8f;
                    hopAmp = 3.0f;
                    tiltAmp = 3.5f;
                }
                else
                {
                    hopFreq = 6.2f;
                    hopAmp = 4.4f;
                    tiltAmp = 5.2f;
                }

                float s = Mathf.Abs(Mathf.Sin(age * hopFreq));
                float yBounce = s * hopAmp - hopAmp * 0.25f;
                float tilt = Mathf.Sin(age * hopFreq * 0.5f) * tiltAmp;
                float stretch = (s - 0.45f) * 0.09f;

                _portraitIconRt.anchoredPosition = new Vector2(0f, yBounce);
                _portraitIconRt.localRotation = Quaternion.Euler(0f, 0f, tilt);
                _portraitIconRt.localScale = new Vector3(1f - stretch * 0.7f, 1f + stretch, 1f);
            }

            // Subtle mood badge pulse
            if (_badgeRt != null)
            {
                float pulse = 1f + Mathf.Sin(age * 6.8f) * 0.08f;
                _badgeRt.localScale = new Vector3(pulse, pulse, 1f);
            }
        }

        private static string BuildHeaderText(TsundereInventoryTrigger trigger, int slotIndex, int count)
        {
            bool ru = TsundereLines.IsRussianLocale();
            if (slotIndex >= 0 && count > 0)
            {
                int slotNum = slotIndex + 1;
                return ru
                    ? "В ВАКПАКЕ \u00B7 Слот " + slotNum + " (\u00D7" + count + ")"
                    : "IN VACPACK \u00B7 Slot " + slotNum + " (\u00D7" + count + ")";
            }

            if (trigger == TsundereInventoryTrigger.FiredOut && _lastTsundereSlot >= 0)
            {
                int slotNum = _lastTsundereSlot + 1;
                return ru
                    ? "ВЫСТРЕЛ ИЗ ВАКПАКА \u00B7 Слот " + slotNum
                    : "VACPACK LAUNCH \u00B7 Slot " + slotNum;
            }

            return ru ? "В ВАКПАКЕ \u00B7 Цундере" : "IN VACPACK \u00B7 Tsundere";
        }

        private static void ApplyCardAppearance()
        {
            if (_cardGo == null) return;

            if (_font != null)
            {
                if (_headerText != null) _headerText.font = _font;
                if (_bodyText != null) _bodyText.font = _font;
            }

            string safeHeader = SanitizeForFont(_font, _cardRawHeader);
            string safeBody = SanitizeForFont(_font, _cardRawBody);

            if (_headerText != null) _headerText.text = safeHeader;
            if (_bodyText != null) _bodyText.text = safeBody;

            Color borderCol = MoodBorderColor(_cardMood);
            Color fillCol = MoodFillColor(_cardMood);
            Color headerCol = MoodHeaderColor(_cardMood);

            if (_borderImg != null) _borderImg.color = borderCol;
            if (_fillImg != null) _fillImg.color = fillCol;
            if (_headerText != null) _headerText.color = headerCol;
            if (_dividerImg != null) _dividerImg.color = new Color(borderCol.r, borderCol.g, borderCol.b, 0.34f);
            if (_portraitGlowImg != null) _portraitGlowImg.color = new Color(borderCol.r, borderCol.g, borderCol.b, 0.36f);
            if (_portraitRingImg != null) _portraitRingImg.color = borderCol;

            if (_portraitImg != null)
            {
                var sp = GetPortraitSprite();
                if (sp != null)
                {
                    _portraitImg.sprite = sp;
                    _portraitImg.color = Color.white;
                    _portraitImg.enabled = true;
                }
                else
                {
                    _portraitImg.enabled = false;
                }
            }

            if (_badgeImg != null)
            {
                _badgeImg.sprite = GetBadgeSprite(_cardMood);
                _badgeImg.color = Color.white;
            }

            Vector2 pref = Vector2.zero;
            if (_bodyText != null)
            {
                try { pref = _bodyText.GetPreferredValues(safeBody, BodyWidth, 240f); } catch { }
            }
            if (pref.y <= 1f)
            {
                int lines = Mathf.Max(1, Mathf.CeilToInt((safeBody.Length * 10.6f) / BodyWidth));
                pref = new Vector2(BodyWidth, lines * 25f);
            }

            float bodyH = Mathf.Clamp(pref.y + 6f, 28f, 150f);
            _cardHeight = Mathf.Max(94f, 41f + bodyH + 14f);

            if (_cardRt != null)
                _cardRt.sizeDelta = new Vector2(CardWidth, _cardHeight);
            if (_bodyRt != null)
                _bodyRt.sizeDelta = new Vector2(BodyWidth, bodyH + 6f);
        }

        // ------------------------------------------------------------------ Canvas & Widget Build

        private static void EnsureBuilt()
        {
            if (_canvasGo != null && _cardGo != null) return;

            try
            {
                var stray = GameObject.Find(CanvasName);
                if (stray != null) Object.Destroy(stray);

                _canvasGo = new GameObject(CanvasName);
                Object.DontDestroyOnLoad(_canvasGo);
                _canvasGo.hideFlags = HideFlags.HideAndDontSave;

                var canvas = _canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 49;

                var scaler = _canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;

                // Root card anchored bottom-left above SR2 health/energy & vacpack ammo
                _cardGo = new GameObject("VacpackChatCard");
                _cardRt = _cardGo.AddComponent<RectTransform>();
                _cardGo.transform.SetParent(_canvasGo.transform, false);
                _cardRt.anchorMin = Vector2.zero;
                _cardRt.anchorMax = Vector2.zero;
                _cardRt.pivot = Vector2.zero;
                _cardRt.anchoredPosition = BaseCardPos;
                _cardRt.sizeDelta = new Vector2(CardWidth, _cardHeight);

                _cardGroup = _cardGo.AddComponent<CanvasGroup>();
                _cardGroup.alpha = 0f;
                _cardGroup.blocksRaycasts = false;
                _cardGroup.interactable = false;

                // Soft drop shadow behind card
                var shadowGo = new GameObject("Shadow");
                var shadowRt = shadowGo.AddComponent<RectTransform>();
                shadowGo.transform.SetParent(_cardGo.transform, false);
                StretchFill(shadowRt, -7f, -7f, -5f, -9f);
                var shadowImg = shadowGo.AddComponent<Image>();
                shadowImg.sprite = GetShadowSprite();
                shadowImg.type = Image.Type.Sliced;
                shadowImg.color = new Color(0.03f, 0.01f, 0.04f, 0.62f);
                shadowImg.raycastTarget = false;

                // Mood-colored rounded pill border
                var borderGo = new GameObject("Border");
                var borderRt = borderGo.AddComponent<RectTransform>();
                borderGo.transform.SetParent(_cardGo.transform, false);
                StretchFill(borderRt, 0f, 0f, 0f, 0f);
                _borderImg = borderGo.AddComponent<Image>();
                _borderImg.sprite = GetCardSprite();
                _borderImg.type = Image.Type.Sliced;
                _borderImg.raycastTarget = false;

                // Dark berry-velvet inner fill
                var fillGo = new GameObject("Fill");
                var fillRt = fillGo.AddComponent<RectTransform>();
                fillGo.transform.SetParent(_cardGo.transform, false);
                StretchFill(fillRt, BorderThickness, BorderThickness, BorderThickness, BorderThickness);
                _fillImg = fillGo.AddComponent<Image>();
                _fillImg.sprite = GetCardSprite();
                _fillImg.type = Image.Type.Sliced;
                _fillImg.color = new Color(0.11f, 0.04f, 0.09f, 0.94f);
                _fillImg.raycastTarget = false;

                // Left portrait container (vertically centered)
                var portFrameGo = new GameObject("PortraitFrame");
                var portFrameRt = portFrameGo.AddComponent<RectTransform>();
                portFrameGo.transform.SetParent(_cardGo.transform, false);
                portFrameRt.anchorMin = new Vector2(0f, 0.5f);
                portFrameRt.anchorMax = new Vector2(0f, 0.5f);
                portFrameRt.pivot = new Vector2(0.5f, 0.5f);
                portFrameRt.anchoredPosition = new Vector2(49f, 0f);
                portFrameRt.sizeDelta = new Vector2(72f, 72f);

                // Soft glow behind portrait ring
                var glowGo = new GameObject("PortraitGlow");
                var glowRt = glowGo.AddComponent<RectTransform>();
                glowGo.transform.SetParent(portFrameGo.transform, false);
                CenterInParent(glowRt, 78f, 78f);
                _portraitGlowImg = glowGo.AddComponent<Image>();
                _portraitGlowImg.sprite = GetGlowSprite();
                _portraitGlowImg.type = Image.Type.Simple;
                _portraitGlowImg.raycastTarget = false;

                // Portrait ring outline
                var ringGo = new GameObject("PortraitRing");
                var ringRt = ringGo.AddComponent<RectTransform>();
                ringGo.transform.SetParent(portFrameGo.transform, false);
                CenterInParent(ringRt, 68f, 68f);
                _portraitRingImg = ringGo.AddComponent<Image>();
                _portraitRingImg.sprite = GetCircleSprite();
                _portraitRingImg.type = Image.Type.Simple;
                _portraitRingImg.raycastTarget = false;

                // Portrait dark circular backdrop
                var portBgGo = new GameObject("PortraitBg");
                var portBgRt = portBgGo.AddComponent<RectTransform>();
                portBgGo.transform.SetParent(portFrameGo.transform, false);
                CenterInParent(portBgRt, 62f, 62f);
                var portBgImg = portBgGo.AddComponent<Image>();
                portBgImg.sprite = GetCircleSprite();
                portBgImg.type = Image.Type.Simple;
                portBgImg.color = new Color(0.18f, 0.06f, 0.14f, 0.96f);
                portBgImg.raycastTarget = false;

                // Bouncing mini iconSlimeTsundere portrait
                var portIconGo = new GameObject("PortraitIcon");
                _portraitIconRt = portIconGo.AddComponent<RectTransform>();
                portIconGo.transform.SetParent(portFrameGo.transform, false);
                CenterInParent(_portraitIconRt, 58f, 58f);
                _portraitImg = portIconGo.AddComponent<Image>();
                _portraitImg.type = Image.Type.Simple;
                _portraitImg.preserveAspect = true;
                _portraitImg.raycastTarget = false;

                // Header line ("В ВАКПАКЕ · Слот N (×K)" / "IN VACPACK · Slot N (×K)")
                var headerGo = new GameObject("HeaderText");
                _headerRt = headerGo.AddComponent<RectTransform>();
                headerGo.transform.SetParent(_cardGo.transform, false);
                _headerRt.anchorMin = new Vector2(0f, 1f);
                _headerRt.anchorMax = new Vector2(0f, 1f);
                _headerRt.pivot = new Vector2(0f, 1f);
                _headerRt.anchoredPosition = new Vector2(PortraitAreaW, -10f);
                _headerRt.sizeDelta = new Vector2(CardWidth - PortraitAreaW - 40f, 22f);
                _headerText = headerGo.AddComponent<TextMeshProUGUI>();
                _headerText.fontSize = 15.5f;
                _headerText.fontStyle = FontStyles.Bold;
                _headerText.alignment = TextAlignmentOptions.MidlineLeft;
                _headerText.overflowMode = TextOverflowModes.Ellipsis;
                _headerText.raycastTarget = false;
                try { _headerText.textWrappingMode = TextWrappingModes.NoWrap; } catch { }

                // Subtle header divider line
                var divGo = new GameObject("HeaderDivider");
                _dividerRt = divGo.AddComponent<RectTransform>();
                divGo.transform.SetParent(_cardGo.transform, false);
                _dividerRt.anchorMin = new Vector2(0f, 1f);
                _dividerRt.anchorMax = new Vector2(0f, 1f);
                _dividerRt.pivot = new Vector2(0f, 1f);
                _dividerRt.anchoredPosition = new Vector2(PortraitAreaW, -35f);
                _dividerRt.sizeDelta = new Vector2(CardWidth - PortraitAreaW - BodyRightPad, 1.5f);
                _dividerImg = divGo.AddComponent<Image>();
                _dividerImg.raycastTarget = false;

                // Cyrillic-safe dialogue body text
                var bodyGo = new GameObject("DialogueText");
                _bodyRt = bodyGo.AddComponent<RectTransform>();
                bodyGo.transform.SetParent(_cardGo.transform, false);
                _bodyRt.anchorMin = new Vector2(0f, 1f);
                _bodyRt.anchorMax = new Vector2(0f, 1f);
                _bodyRt.pivot = new Vector2(0f, 1f);
                _bodyRt.anchoredPosition = new Vector2(PortraitAreaW, -41f);
                _bodyRt.sizeDelta = new Vector2(BodyWidth, 44f);
                _bodyText = bodyGo.AddComponent<TextMeshProUGUI>();
                _bodyText.fontSize = 19.5f;
                _bodyText.lineSpacing = -3f;
                _bodyText.color = new Color(1f, 0.96f, 0.98f, 1f);
                _bodyText.alignment = TextAlignmentOptions.TopLeft;
                _bodyText.overflowMode = TextOverflowModes.Overflow;
                _bodyText.raycastTarget = false;
                try { _bodyText.textWrappingMode = TextWrappingModes.Normal; } catch { }

                // Procedural mood badge perched on top-right corner
                var badgeGo = new GameObject("MoodBadge");
                _badgeRt = badgeGo.AddComponent<RectTransform>();
                badgeGo.transform.SetParent(_cardGo.transform, false);
                _badgeRt.anchorMin = new Vector2(1f, 1f);
                _badgeRt.anchorMax = new Vector2(1f, 1f);
                _badgeRt.pivot = new Vector2(0.5f, 0.5f);
                _badgeRt.anchoredPosition = new Vector2(-10f, -6f);
                _badgeRt.sizeDelta = new Vector2(30f, 30f);
                _badgeRt.localRotation = Quaternion.Euler(0f, 0f, -8f);
                _badgeImg = badgeGo.AddComponent<Image>();
                _badgeImg.type = Image.Type.Simple;
                _badgeImg.raycastTarget = false;

                _cardGo.SetActive(false);
                _canvasGo.SetActive(false);

                RefreshFontIfNeeded();
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.inv.build", "[TsundereInventoryChat] Canvas build failed: " + e.Message);
            }
        }

        private static void StretchFill(RectTransform rt, float left, float right, float top, float bottom)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        private static void CenterInParent(RectTransform rt, float w, float h)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(w, h);
        }

        // ------------------------------------------------------------------ Mood Palette

        private static Color MoodBorderColor(TsundereMood mood)
        {
            switch (mood)
            {
                case TsundereMood.ProudTsun: return new Color(1.00f, 0.42f, 0.66f, 0.98f);
                case TsundereMood.PoutTurnAway: return new Color(0.84f, 0.44f, 1.00f, 0.98f);
                case TsundereMood.JealousTantrum: return new Color(1.00f, 0.24f, 0.36f, 1.00f);
                case TsundereMood.FlusteredBlush: return new Color(1.00f, 0.50f, 0.66f, 0.98f);
                case TsundereMood.SecretDere: return new Color(1.00f, 0.72f, 0.56f, 0.98f);
                default: return new Color(1.00f, 0.42f, 0.66f, 0.98f);
            }
        }

        private static Color MoodFillColor(TsundereMood mood)
        {
            switch (mood)
            {
                case TsundereMood.JealousTantrum: return new Color(0.16f, 0.03f, 0.07f, 0.94f);
                case TsundereMood.FlusteredBlush: return new Color(0.15f, 0.05f, 0.10f, 0.94f);
                case TsundereMood.SecretDere: return new Color(0.14f, 0.06f, 0.11f, 0.93f);
                default: return new Color(0.11f, 0.04f, 0.09f, 0.94f);
            }
        }

        private static Color MoodHeaderColor(TsundereMood mood)
        {
            switch (mood)
            {
                case TsundereMood.JealousTantrum: return new Color(1.00f, 0.56f, 0.62f, 1f);
                case TsundereMood.PoutTurnAway: return new Color(0.90f, 0.70f, 1.00f, 1f);
                case TsundereMood.FlusteredBlush: return new Color(1.00f, 0.72f, 0.82f, 1f);
                case TsundereMood.SecretDere: return new Color(1.00f, 0.84f, 0.68f, 1f);
                default: return new Color(1.00f, 0.68f, 0.82f, 1f);
            }
        }

        // ------------------------------------------------------------------ Cyrillic Font Resolution (matches TsundereSpeechHud)

        private static void RefreshFontIfNeeded()
        {
            string lang = TsundereLines.IsRussianLocale() ? "ru" : "en";
            if (_font != null && string.Equals(_fontLang, lang, StringComparison.Ordinal)) return;

            var next = FindFontForLocale(lang);
            _fontLang = lang;
            if (next != null)
            {
                _font = next;
                if (_cardActive)
                    ApplyCardAppearance();
            }
        }

        private static TMP_FontAsset FindFontForLocale(string lang)
        {
            string probe = string.Equals(lang, "ru", StringComparison.Ordinal) ? "ПриветБакЦунде" : "Az";
            TMP_FontAsset best = null;
            int bestScore = int.MinValue;
            var seen = new HashSet<IntPtr>();

            try
            {
                foreach (var tmp in Object.FindObjectsOfType<TextMeshProUGUI>())
                {
                    if (tmp == null) continue;
                    if (_canvasGo != null && tmp.transform.IsChildOf(_canvasGo.transform)) continue;
                    var f = tmp.font;
                    if (f == null || !seen.Add(f.Pointer)) continue;
                    int sc = ScoreFont(f, probe, true);
                    if (sc > bestScore) { bestScore = sc; best = f; }
                }
            }
            catch { }

            try
            {
                foreach (var f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                {
                    if (f == null || !seen.Add(f.Pointer)) continue;
                    int sc = ScoreFont(f, probe, false);
                    if (sc > bestScore) { bestScore = sc; best = f; }
                }
            }
            catch { }

            return best;
        }

        private static int ScoreFont(TMP_FontAsset f, string probe, bool fromLiveHud)
        {
            if (f == null) return int.MinValue;
            string n = f.name != null ? f.name : "";
            int score = fromLiveHud ? 35 : 0;
            if (FontHasAll(f, probe, true)) score += 120;
            if (FontHasAll(f, probe, false)) score += 30;
            if (FontHasAll(f, "Az09", true)) score += 20;
            bool hasDash = false;
            try { hasDash = f.HasCharacter('\u2014', true, false); } catch { }
            if (hasDash) score += 12;
            if (n.IndexOf("Lexend", StringComparison.OrdinalIgnoreCase) >= 0) score += 28;
            else if (n.IndexOf("Mikado", StringComparison.OrdinalIgnoreCase) >= 0
                  || n.IndexOf("Nunito", StringComparison.OrdinalIgnoreCase) >= 0
                  || n.IndexOf("Noto", StringComparison.OrdinalIgnoreCase) >= 0) score += 18;
            if (n.IndexOf("Icon", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Emoji", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Sprite", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Symbol", StringComparison.OrdinalIgnoreCase) >= 0)
                score -= 90;
            return score;
        }

        private static bool FontHasAll(TMP_FontAsset f, string chars, bool searchFallbacks)
        {
            if (f == null || string.IsNullOrEmpty(chars)) return false;
            for (int i = 0; i < chars.Length; i++)
            {
                bool ok = false;
                try { ok = f.HasCharacter(chars[i], searchFallbacks, false); } catch { }
                if (!ok) return false;
            }
            return true;
        }

        private static string SanitizeForFont(TMP_FontAsset font, string text)
        {
            if (string.IsNullOrEmpty(text) || font == null) return text ?? "";
            StringBuilder sb = null;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch < 128)
                {
                    if (sb != null) sb.Append(ch);
                    continue;
                }
                bool ok = true;
                try { ok = font.HasCharacter(ch, true, false); } catch { ok = true; }
                if (ok)
                {
                    if (sb != null) sb.Append(ch);
                    continue;
                }
                if (sb == null)
                {
                    sb = new StringBuilder(text.Length);
                    sb.Append(text, 0, i);
                }
                switch (ch)
                {
                    case '\u2014':
                    case '\u2013':
                        sb.Append('-');
                        break;
                    case '\u2026':
                        sb.Append("...");
                        break;
                    case '\u2018':
                    case '\u2019':
                        sb.Append('\'');
                        break;
                    case '\u201C':
                    case '\u201D':
                    case '\u00AB':
                    case '\u00BB':
                        sb.Append('"');
                        break;
                    case '\u00B7':
                        sb.Append('|');
                        break;
                    case '\u00D7':
                        sb.Append('x');
                        break;
                    default:
                        sb.Append(ch);
                        break;
                }
            }
            return sb != null ? sb.ToString() : text;
        }

        // ------------------------------------------------------------------ Sprites & Procedural SDF Art

        private static Sprite GetPortraitSprite()
        {
            if (_portraitSprite != null) return _portraitSprite;
            try
            {
                _portraitSprite = Assets.Sprite("iconSlimeTsundere");
            }
            catch { }
            return _portraitSprite;
        }

        private static Sprite GetCardSprite()
        {
            if (_cardSprite != null && _cardTex != null) return _cardSprite;
            const int W = 128, H = 64;
            var tex = MakeTex("TsundereInvHud_Card", W, H);
            var cols = new Color32[W * H];
            float halfW = (W - 2f) * 0.5f;
            float halfH = (H - 2f) * 0.5f;
            float r = 18f;

            for (int y = 0; y < H; y++)
            {
                float py = Mathf.Abs(y + 0.5f - H * 0.5f);
                for (int x = 0; x < W; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - W * 0.5f);
                    float d = SdRoundRect(px, py, halfW, halfH, r);
                    float a = Mathf.Clamp01(0.5f - d);
                    cols[y * W + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels32(cols);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(20f, 20f, 20f, 20f));
            RegisterSprite(sp, "TsundereInvHud_CardSprite");
            _cardTex = tex;
            _cardSprite = sp;
            return _cardSprite;
        }

        private static Sprite GetShadowSprite()
        {
            if (_shadowSprite != null && _shadowTex != null) return _shadowSprite;
            const int W = 128, H = 64;
            var tex = MakeTex("TsundereInvHud_Shadow", W, H);
            var cols = new Color32[W * H];
            float halfW = (W - 14f) * 0.5f;
            float halfH = (H - 14f) * 0.5f;
            float r = 20f;

            for (int y = 0; y < H; y++)
            {
                float py = Mathf.Abs(y + 0.5f - H * 0.5f);
                for (int x = 0; x < W; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - W * 0.5f);
                    float d = SdRoundRect(px, py, halfW, halfH, r);
                    float a = d <= 0f ? 1f : Mathf.Clamp01(1f - d / 6.5f);
                    a = a * a;
                    cols[y * W + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels32(cols);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(28f, 28f, 28f, 28f));
            RegisterSprite(sp, "TsundereInvHud_ShadowSprite");
            _shadowTex = tex;
            _shadowSprite = sp;
            return _shadowSprite;
        }

        private static Sprite GetCircleSprite()
        {
            if (_circleSprite != null && _circleTex != null) return _circleSprite;
            const int S = 64;
            var tex = MakeTex("TsundereInvHud_Circle", S, S);
            var cols = new Color32[S * S];
            float r = (S - 2f) * 0.5f;

            for (int y = 0; y < S; y++)
            {
                float dy = y + 0.5f - S * 0.5f;
                for (int x = 0; x < S; x++)
                {
                    float dx = x + 0.5f - S * 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    float a = Mathf.Clamp01(0.5f - d);
                    cols[y * S + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels32(cols);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            RegisterSprite(sp, "TsundereInvHud_CircleSprite");
            _circleTex = tex;
            _circleSprite = sp;
            return _circleSprite;
        }

        private static Sprite GetGlowSprite()
        {
            if (_glowSprite != null && _glowTex != null) return _glowSprite;
            const int S = 64;
            var tex = MakeTex("TsundereInvHud_Glow", S, S);
            var cols = new Color32[S * S];
            float invR = 1f / (S * 0.5f);

            for (int y = 0; y < S; y++)
            {
                float dy = (y + 0.5f - S * 0.5f) * invR;
                for (int x = 0; x < S; x++)
                {
                    float dx = (x + 0.5f - S * 0.5f) * invR;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - dist);
                    a = a * a;
                    cols[y * S + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels32(cols);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            RegisterSprite(sp, "TsundereInvHud_GlowSprite");
            _glowTex = tex;
            _glowSprite = sp;
            return _glowSprite;
        }

        private static Sprite GetBadgeSprite(TsundereMood mood)
        {
            if (BadgeSprites.TryGetValue(mood, out var sp) && sp != null) return sp;

            const int S = 64;
            var tex = MakeTex("TsundereInvHud_Badge_" + mood, S, S);
            var cols = new Color32[S * S];

            for (int y = 0; y < S; y++)
            {
                float ny = (y + 0.5f) / S * 2f - 1f;
                for (int x = 0; x < S; x++)
                {
                    float nx = (x + 0.5f) / S * 2f - 1f;
                    cols[y * S + x] = EvalMoodBadgePixel(mood, nx, ny);
                }
            }

            tex.SetPixels32(cols);
            tex.Apply(false, true);
            sp = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            RegisterSprite(sp, "TsundereInvHud_BadgeSprite_" + mood);
            BadgeTexes.Add(tex);
            BadgeSprites[mood] = sp;
            return sp;
        }

        private static Color EvalMoodBadgePixel(TsundereMood mood, float nx, float ny)
        {
            switch (mood)
            {
                case TsundereMood.JealousTantrum:
                    return EvalAngerMark(nx, ny, new Color(1f, 0.20f, 0.30f, 1f), new Color(1f, 0.90f, 0.92f, 1f));
                case TsundereMood.PoutTurnAway:
                    return EvalAngerMark(nx * 0.94f - ny * 0.24f, ny * 0.94f + nx * 0.24f,
                        new Color(0.84f, 0.38f, 1f, 1f), new Color(0.98f, 0.88f, 1f, 1f));
                case TsundereMood.FlusteredBlush:
                    return EvalBlushLines(nx, ny);
                case TsundereMood.SecretDere:
                    return EvalTwinHeart(nx, ny);
                case TsundereMood.ProudTsun:
                default:
                    return EvalRibbonSpark(nx, ny);
            }
        }

        private static Color EvalAngerMark(float nx, float ny, Color mainCol, Color coreCol)
        {
            float ax = Mathf.Abs(nx);
            float ay = Mathf.Abs(ny);
            Vector2 c = new Vector2(0.64f, 0.64f);
            float arcDist = Mathf.Abs(Vector2.Distance(new Vector2(ax, ay), c) - 0.44f);
            float trim = Mathf.Max(Mathf.Max(ax - 0.64f, ay - 0.64f), 0.12f - Mathf.Max(ax, ay));
            float d = Mathf.Max(arcDist, trim) - 0.068f;
            return StrokeWithOutline(d, mainCol, coreCol, new Color(0.18f, 0.02f, 0.06f, 0.96f));
        }

        private static Color EvalBlushLines(float nx, float ny)
        {
            float bgDist = SdEllipse(nx, ny, 0.86f, 0.64f);
            float bgA = Mathf.Clamp01((-bgDist) * 8f) * 0.84f;
            Color bg = new Color(1f, 0.46f, 0.64f, bgA);

            float d = 10f;
            float[] offsets = { -0.34f, 0.0f, 0.34f };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector2 a = new Vector2(offsets[i] - 0.16f, -0.34f);
                Vector2 b = new Vector2(offsets[i] + 0.16f, 0.34f);
                float seg = SdSegment(new Vector2(nx, ny), a, b) - 0.065f;
                if (seg < d) d = seg;
            }

            Color stroke = StrokeWithOutline(d, new Color(1f, 0.24f, 0.48f, 1f),
                new Color(1f, 0.84f, 0.90f, 1f), new Color(0.46f, 0.05f, 0.20f, 0.92f));
            return BlendOver(bg, stroke);
        }

        private static Color EvalTwinHeart(float nx, float ny)
        {
            float h1 = SdHeart((nx + 0.14f) * 1.15f, (ny + 0.10f) * 1.15f) / 1.15f;
            float h2 = SdHeart((nx - 0.44f) * 2.10f, (ny - 0.34f) * 2.10f) / 2.10f;
            float sp = SdFourStar(nx + 0.56f, ny - 0.52f, 0.24f);
            float d = Mathf.Min(h1, h2);

            Color hearts = StrokeWithOutline(d, new Color(1f, 0.34f, 0.58f, 1f),
                new Color(1f, 0.76f, 0.84f, 1f), new Color(0.28f, 0.04f, 0.12f, 0.96f));
            float spA = Mathf.Clamp01(0.5f - sp * 18f);
            Color spark = new Color(1f, 0.94f, 0.72f, spA);
            return BlendOver(hearts, spark);
        }

        private static Color EvalRibbonSpark(float nx, float ny)
        {
            float s1 = SdFourStar(nx, ny, 0.78f);
            Color main = StrokeWithOutline(s1, new Color(1f, 0.48f, 0.76f, 1f),
                new Color(1f, 0.96f, 0.86f, 1f), new Color(0.24f, 0.04f, 0.14f, 0.95f));
            float s2 = SdFourStar(nx - 0.48f, ny - 0.46f, 0.26f);
            float s2a = Mathf.Clamp01(0.5f - s2 * 16f);
            return BlendOver(main, new Color(1f, 0.90f, 0.65f, s2a));
        }

        private static Color StrokeWithOutline(float d, Color fill, Color core, Color outline)
        {
            float fillA = Mathf.Clamp01(0.5f - d * 20f);
            float outA = Mathf.Clamp01(0.5f - (d - 0.075f) * 20f);
            if (outA <= 0.001f) return new Color(0f, 0f, 0f, 0f);
            float coreMix = Mathf.Clamp01((-d - 0.015f) * 14f);
            Color inner = Color.Lerp(fill, core, coreMix);
            Color res = Color.Lerp(outline, inner, fillA);
            res.a = outA;
            return res;
        }

        private static Color BlendOver(Color dst, Color src)
        {
            float a = src.a + dst.a * (1f - src.a);
            if (a <= 0.001f) return new Color(0f, 0f, 0f, 0f);
            float r = (src.r * src.a + dst.r * dst.a * (1f - src.a)) / a;
            float g = (src.g * src.a + dst.g * dst.a * (1f - src.a)) / a;
            float b = (src.b * src.a + dst.b * dst.a * (1f - src.a)) / a;
            return new Color(r, g, b, a);
        }

        private static float SdRoundRect(float px, float py, float hw, float hh, float r)
        {
            float qx = px - (hw - r);
            float qy = py - (hh - r);
            float ox = Mathf.Max(qx, 0f);
            float oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float SdEllipse(float x, float y, float rx, float ry)
        {
            float px = x / rx, py = y / ry;
            return (Mathf.Sqrt(px * px + py * py) - 1f) * Mathf.Min(rx, ry);
        }

        private static float SdSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude;
        }

        private static float SdHeart(float x, float y)
        {
            float ax = Mathf.Abs(x);
            float py = y + 0.55f;
            if (py + ax > 1f)
            {
                float dx = ax - 0.25f;
                float dy = py - 0.75f;
                return Mathf.Sqrt(dx * dx + dy * dy) - 0.353553f;
            }
            float d1x = ax, d1y = py - 1f;
            float m = 0.5f * Mathf.Max(ax + py, 0f);
            float d2x = ax - m, d2y = py - m;
            float d1 = d1x * d1x + d1y * d1y;
            float d2 = d2x * d2x + d2y * d2y;
            return Mathf.Sqrt(Mathf.Min(d1, d2)) * Mathf.Sign(ax - py);
        }

        private static float SdFourStar(float x, float y, float r)
        {
            float ax = Mathf.Abs(x);
            float ay = Mathf.Abs(y);
            float w = 0.28f * r;
            float dH = (ax / r + ay / w - 1f) * w;
            float dV = (ay / r + ax / w - 1f) * w;
            return Mathf.Min(dH, dV);
        }

        private static Texture2D MakeTex(string name, int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            Object.DontDestroyOnLoad(tex);
            return tex;
        }

        private static void RegisterSprite(Sprite sp, string name)
        {
            sp.name = name;
            sp.hideFlags = HideFlags.HideAndDontSave;
            Object.DontDestroyOnLoad(sp);
        }
    }
}
