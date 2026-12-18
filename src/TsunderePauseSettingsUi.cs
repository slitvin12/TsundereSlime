using System;
using System.Collections.Generic;
using System.Text;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppMonomiPark.SlimeRancher.UI.Options;
using Il2CppMonomiPark.SlimeRancher.UI.Pedia;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TsundereSlime
{
    public static class TsunderePauseSettingsUi
    {
        private const string CanvasName = "TsundereSlime_PauseSettingsHud";
        private const float CardWidth = 454f;
        private const float CardHeight = 332f;
        private const float BorderThickness = 2.6f;
        private const float PillBorderThickness = 2.0f;
        private const float SubScreenCheckInterval = 0.25f;

        private static readonly Vector2 CardAnchorPos = new Vector2(-36f, -36f);

        private static readonly Color CardBorderColor = new Color(1.00f, 0.42f, 0.66f, 0.98f);
        private static readonly Color CardFillColor = new Color(0.11f, 0.04f, 0.09f, 0.95f);
        private static readonly Color DividerColor = new Color(1.00f, 0.42f, 0.66f, 0.34f);
        private static readonly Color TitleColor = new Color(1.00f, 0.78f, 0.88f, 1.00f);
        private static readonly Color LabelColor = new Color(0.98f, 0.92f, 0.96f, 0.96f);

        private static readonly Color PillBorderNormal = new Color(0.95f, 0.46f, 0.70f, 0.78f);
        private static readonly Color PillBorderHover = new Color(1.00f, 0.70f, 0.86f, 1.00f);
        private static readonly Color PillFillNormal = new Color(0.22f, 0.08f, 0.17f, 0.95f);
        private static readonly Color PillFillHover = new Color(0.36f, 0.12f, 0.27f, 0.98f);
        private static readonly Color PillFillMuted = new Color(0.17f, 0.11f, 0.15f, 0.92f);
        private static readonly Color PillTextNormal = new Color(1.00f, 0.96f, 0.98f, 1.00f);
        private static readonly Color PillTextMuted = new Color(0.78f, 0.70f, 0.75f, 0.95f);

        private static float _nextSubScreenCheckAt;
        private static bool _subScreenBlocking;
        private static bool _wasPaused;
        private static bool _visible;
        private static float _shownAt;

        private static float _voiceClickPulseUntil;
        private static float _memeClickPulseUntil;
        private static float _spawnHomesClickPulseUntil;
        private static float _guaranteedGrovesClickPulseUntil;
        private static float _marketToyClickPulseUntil;
        private static float _absurdSkitsClickPulseUntil;

        private static bool _hoverVoice;
        private static bool _hoverMeme;
        private static bool _hoverSpawnHomes;
        private static bool _hoverGuaranteedGroves;
        private static bool _hoverMarketToy;
        private static bool _hoverAbsurdSkits;

        private static string _lastLangCode = "";
        private static TsundereVoiceLanguage _lastVoiceLang = TsundereVoiceLanguage.Japanese;
        private static bool _lastMemesEnabled = true;
        private static float _lastMemeInterval = 48f;
        private static bool _lastSpawnHomes = true;
        private static bool _lastGuaranteedGroves = true;
        private static bool _lastMarketToySpawn = true;
        private static bool _lastAbsurdPropSkits = true;
        private static bool _labelsSynced;

        private static Il2CppStructArray<Vector3> _corners;

        // Unity UI objects (never use ?. or ?? on UnityEngine.Object!)
        private static GameObject _canvasGo;
        private static GameObject _cardGo;
        private static RectTransform _cardRt;
        private static CanvasGroup _cardGroup;
        private static Image _portraitImg;
        private static TextMeshProUGUI _titleText;
        private static TextMeshProUGUI _voiceLabelText;
        private static TextMeshProUGUI _memeLabelText;
        private static TextMeshProUGUI _spawnHomesLabelText;
        private static TextMeshProUGUI _guaranteedGrovesLabelText;
        private static TextMeshProUGUI _marketToyLabelText;
        private static TextMeshProUGUI _absurdSkitsLabelText;

        private static RectTransform _voicePillRt;
        private static Image _voicePillBorderImg;
        private static Image _voicePillFillImg;
        private static TextMeshProUGUI _voicePillText;

        private static RectTransform _memePillRt;
        private static Image _memePillBorderImg;
        private static Image _memePillFillImg;
        private static TextMeshProUGUI _memePillText;

        private static RectTransform _spawnHomesPillRt;
        private static Image _spawnHomesPillBorderImg;
        private static Image _spawnHomesPillFillImg;
        private static TextMeshProUGUI _spawnHomesPillText;

        private static RectTransform _guaranteedGrovesPillRt;
        private static Image _guaranteedGrovesPillBorderImg;
        private static Image _guaranteedGrovesPillFillImg;
        private static TextMeshProUGUI _guaranteedGrovesPillText;

        private static RectTransform _marketToyPillRt;
        private static Image _marketToyPillBorderImg;
        private static Image _marketToyPillFillImg;
        private static TextMeshProUGUI _marketToyPillText;

        private static RectTransform _absurdSkitsPillRt;
        private static Image _absurdSkitsPillBorderImg;
        private static Image _absurdSkitsPillFillImg;
        private static TextMeshProUGUI _absurdSkitsPillText;

        private static TMP_FontAsset _font;
        private static string _fontLang;
        private static Sprite _portraitSprite;
        private static Sprite _cardSprite;
        private static Texture2D _cardTex;
        private static Sprite _shadowSprite;
        private static Texture2D _shadowTex;
        private static Sprite _pillSprite;
        private static Texture2D _pillTex;
        private static Sprite _circleSprite;
        private static Texture2D _circleTex;

        private static ModAssets Assets => ModAssets.Of(typeof(TsunderePauseSettingsUi).Assembly);

        public static bool IsVisible => _visible;

        // ------------------------------------------------------------------ Public Lifecycle

        public static void Tick()
        {
            float now = Time.unscaledTime;
            bool pausedInGame = World.InGame && IsPauseDirectorPaused();

            if (!pausedInGame)
            {
                _wasPaused = false;
                _subScreenBlocking = false;
                SetVisible(false, now);
                return;
            }

            if (!_wasPaused)
            {
                _wasPaused = true;
                _nextSubScreenCheckAt = 0f;
            }

            if (IsSubScreenBlocking(now))
            {
                SetVisible(false, now);
                return;
            }

            EnsureBuilt();
            if (_canvasGo == null || _cardGo == null)
            {
                _visible = false;
                return;
            }

            bool justShown = !_visible;
            SetVisible(true, now);
            RefreshFontIfNeeded();
            SyncLabelsIfNeeded(justShown);
            TickPointerInteraction(now);
            TickVisuals(now);
        }

        private static bool IsPauseDirectorPaused()
        {
            try
            {
                var sc = SceneContext.Instance;
                if (sc != null)
                {
                    var pmd = sc.PauseMenuDirector;
                    if (pmd != null)
                        return pmd.IsPaused();
                }
            }
            catch { }

            return false;
        }

        private static bool IsSubScreenBlocking(float now)
        {
            if (now >= _nextSubScreenCheckAt)
            {
                _nextSubScreenCheckAt = now + SubScreenCheckInterval;
                _subScreenBlocking = false;

                try
                {
                    var opt = Object.FindObjectOfType<OptionsUIRoot>();
                    if (IsComponentVisiblyActive(opt))
                        _subScreenBlocking = true;
                }
                catch { }

                if (!_subScreenBlocking)
                {
                    try
                    {
                        var pedia = Object.FindObjectOfType<PediaScreen>();
                        if (IsComponentVisiblyActive(pedia))
                            _subScreenBlocking = true;
                    }
                    catch { }
                }
            }

            return _subScreenBlocking;
        }

        private static bool IsComponentVisiblyActive(MonoBehaviour comp)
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
            _nextSubScreenCheckAt = 0f;
            _subScreenBlocking = false;
            _wasPaused = false;
            _visible = false;
            ClearHoverState();
            _labelsSynced = false;
            _voiceClickPulseUntil = 0f;
            _memeClickPulseUntil = 0f;
            _spawnHomesClickPulseUntil = 0f;
            _guaranteedGrovesClickPulseUntil = 0f;
            _marketToyClickPulseUntil = 0f;
            _absurdSkitsClickPulseUntil = 0f;

            if (_cardGroup != null) _cardGroup.alpha = 0f;
            if (_cardGo != null && _cardGo.activeSelf) _cardGo.SetActive(false);
            if (_canvasGo != null && _canvasGo.activeSelf) _canvasGo.SetActive(false);
        }

        private static void ClearHoverState()
        {
            _hoverVoice = false;
            _hoverMeme = false;
            _hoverSpawnHomes = false;
            _hoverGuaranteedGroves = false;
            _hoverMarketToy = false;
            _hoverAbsurdSkits = false;
        }

        // ------------------------------------------------------------------ Interaction & Cycling

        private static void SetVisible(bool show, float now)
        {
            if (show == _visible)
            {
                if (_canvasGo != null && _canvasGo.activeSelf != show)
                    _canvasGo.SetActive(show);
                if (_cardGo != null && _cardGo.activeSelf != show)
                    _cardGo.SetActive(show);
                return;
            }

            _visible = show;
            if (show)
            {
                _shownAt = now;
                ClearHoverState();
                if (_canvasGo != null && !_canvasGo.activeSelf) _canvasGo.SetActive(true);
                if (_cardGo != null && !_cardGo.activeSelf) _cardGo.SetActive(true);
            }
            else
            {
                ClearHoverState();
                if (_cardGroup != null) _cardGroup.alpha = 0f;
                if (_cardGo != null && _cardGo.activeSelf) _cardGo.SetActive(false);
                if (_canvasGo != null && _canvasGo.activeSelf) _canvasGo.SetActive(false);
            }
        }

        private static void TickPointerInteraction(float now)
        {
            ClearHoverState();

            try
            {
                var mouse = Mouse.current;
                if (mouse == null) return;

                Vector2 pos = mouse.position.ReadValue();
                _hoverVoice = IsScreenPointInRect(_voicePillRt, pos);
                _hoverMeme = !_hoverVoice && IsScreenPointInRect(_memePillRt, pos);
                _hoverSpawnHomes = !_hoverVoice && !_hoverMeme && IsScreenPointInRect(_spawnHomesPillRt, pos);
                _hoverGuaranteedGroves = !_hoverVoice && !_hoverMeme && !_hoverSpawnHomes
                    && IsScreenPointInRect(_guaranteedGrovesPillRt, pos);
                _hoverMarketToy = !_hoverVoice && !_hoverMeme && !_hoverSpawnHomes && !_hoverGuaranteedGroves
                    && IsScreenPointInRect(_marketToyPillRt, pos);
                _hoverAbsurdSkits = !_hoverVoice && !_hoverMeme && !_hoverSpawnHomes && !_hoverGuaranteedGroves && !_hoverMarketToy
                    && IsScreenPointInRect(_absurdSkitsPillRt, pos);

                if (mouse.leftButton == null || !mouse.leftButton.wasPressedThisFrame)
                    return;

                if (_hoverVoice)
                {
                    OnClickVoiceLanguage(now);
                }
                else if (_hoverMeme)
                {
                    OnClickMemeFrequency(now);
                }
                else if (_hoverSpawnHomes)
                {
                    OnClickSpawnHomes(now);
                }
                else if (_hoverGuaranteedGroves)
                {
                    OnClickGuaranteedGroves(now);
                }
                else if (_hoverMarketToy)
                {
                    OnClickMarketToy(now);
                }
                else if (_hoverAbsurdSkits)
                {
                    OnClickAbsurdSkits(now);
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.pauseui.input", "[TsunderePauseSettingsUi] Mouse check: " + e.Message);
            }
        }

        private static void OnClickVoiceLanguage(float now)
        {
            _voiceClickPulseUntil = now + 0.14f;
            TsundereVoiceLanguage next = TsundereConfig.CycleVoiceLanguage();
            SyncLabelsIfNeeded(true);
            PlayVoicePreview(next);
        }

        private static void OnClickMemeFrequency(float now)
        {
            _memeClickPulseUntil = now + 0.14f;

            bool enabled = TsundereConfig.RandomMemeSounds != null && TsundereConfig.RandomMemeSounds.Value;
            float interval = TsundereConfig.MemeIntervalSeconds != null ? TsundereConfig.MemeIntervalSeconds.Value : 48f;

            // Cycle: Rare (48s) -> Very Rare (90s) -> Often (24s) -> Off -> Rare (48s)
            if (!enabled)
            {
                if (TsundereConfig.RandomMemeSounds != null) TsundereConfig.RandomMemeSounds.Value = true;
                if (TsundereConfig.MemeIntervalSeconds != null) TsundereConfig.MemeIntervalSeconds.Value = 48f;
            }
            else if (interval >= 70f)
            {
                if (TsundereConfig.RandomMemeSounds != null) TsundereConfig.RandomMemeSounds.Value = true;
                if (TsundereConfig.MemeIntervalSeconds != null) TsundereConfig.MemeIntervalSeconds.Value = 24f;
            }
            else if (interval <= 32f)
            {
                if (TsundereConfig.RandomMemeSounds != null) TsundereConfig.RandomMemeSounds.Value = false;
            }
            else
            {
                if (TsundereConfig.RandomMemeSounds != null) TsundereConfig.RandomMemeSounds.Value = true;
                if (TsundereConfig.MemeIntervalSeconds != null) TsundereConfig.MemeIntervalSeconds.Value = 90f;
            }

            TsundereConfig.Save();
            SyncLabelsIfNeeded(true);
            PlayToggleFeedback(TsundereVisuals.SfxSpeechPip, 0.45f);
        }

        private static void OnClickSpawnHomes(float now)
        {
            _spawnHomesClickPulseUntil = now + 0.14f;
            bool next = !GetSpawnHomesEnabled();
            if (TsundereConfig.SpawnHomes != null) TsundereConfig.SpawnHomes.Value = next;
            TsundereSpawns.UseSpawnHomes = next;
            TsundereConfig.Save();
            SyncLabelsIfNeeded(true);
            PlayToggleFeedback(TsundereVisuals.SfxSpeechPip, 0.45f);
        }

        private static void OnClickGuaranteedGroves(float now)
        {
            _guaranteedGrovesClickPulseUntil = now + 0.14f;
            bool next = !GetGuaranteedGrovesEnabled();
            if (TsundereConfig.GuaranteedHabitatGroves != null) TsundereConfig.GuaranteedHabitatGroves.Value = next;
            TsundereSpawns.GuaranteedGroves = next;
            TsundereConfig.Save();
            SyncLabelsIfNeeded(true);
            PlayToggleFeedback(TsundereVisuals.SfxSpeechPip, 0.45f);
        }

        private static void OnClickMarketToy(float now)
        {
            _marketToyClickPulseUntil = now + 0.14f;
            bool next = !GetMarketToySpawnEnabled();
            if (TsundereConfig.PlortMarketToySpawn != null) TsundereConfig.PlortMarketToySpawn.Value = next;
            TsundereToy.EnableMarketSpawn = next;
            TsundereConfig.Save();
            SyncLabelsIfNeeded(true);

            if (next && HasWav(TsundereToy.SfxToySqueak))
                PlayToggleFeedback(TsundereToy.SfxToySqueak, 0.42f);
            else
                PlayToggleFeedback(TsundereVisuals.SfxSpeechPip, 0.45f);
        }

        private static void OnClickAbsurdSkits(float now)
        {
            _absurdSkitsClickPulseUntil = now + 0.14f;
            bool next = !GetAbsurdPropSkitsEnabled();
            if (TsundereConfig.AbsurdPropSkits != null) TsundereConfig.AbsurdPropSkits.Value = next;
            TsundereAbsurdTheater.Enabled = next;
            if (!next)
            {
                try { TsundereAbsurdTheater.ClearAll(); } catch { }
            }
            TsundereConfig.Save();
            SyncLabelsIfNeeded(true);
            PlayToggleFeedback(TsundereVisuals.SfxSpeechPip, 0.45f);
        }

        private static void PlayToggleFeedback(string soundId, float volumeScale)
        {
            if (TsundereConfig.IsPhraseVoiceMuted || !HasWav(soundId)) return;
            try { TsundereAudioPlayer.PlayClose2D(soundId, volumeScale, false); } catch { }
        }

        private static bool GetSpawnHomesEnabled()
        {
            return TsundereConfig.SpawnHomes != null ? TsundereConfig.SpawnHomes.Value : TsundereSpawns.UseSpawnHomes;
        }

        private static bool GetGuaranteedGrovesEnabled()
        {
            return TsundereConfig.GuaranteedHabitatGroves != null
                ? TsundereConfig.GuaranteedHabitatGroves.Value
                : TsundereSpawns.GuaranteedGroves;
        }

        private static bool GetMarketToySpawnEnabled()
        {
            return TsundereConfig.PlortMarketToySpawn != null
                ? TsundereConfig.PlortMarketToySpawn.Value
                : TsundereToy.EnableMarketSpawn;
        }

        private static bool GetAbsurdPropSkitsEnabled()
        {
            return TsundereConfig.AbsurdPropSkits != null
                ? TsundereConfig.AbsurdPropSkits.Value
                : TsundereAbsurdTheater.Enabled;
        }

        private static void PlayVoicePreview(TsundereVoiceLanguage lang)
        {
            string previewId = null;
            switch (lang)
            {
                case TsundereVoiceLanguage.Japanese:
                    previewId = TsundereElevenVoicePack.IdJpBaka;
                    break;
                case TsundereVoiceLanguage.Russian:
                    previewId = TsundereElevenVoicePack.IdRuStare;
                    break;
                case TsundereVoiceLanguage.JapaneseAndRussian:
                    previewId = TsundereElevenVoicePack.IdJpDere;
                    break;
                case TsundereVoiceLanguage.JpBlipsOnly:
                    previewId = "snd_jp_talk_01";
                    break;
                case TsundereVoiceLanguage.Off:
                default:
                    return;
            }

            if (string.IsNullOrEmpty(previewId) || !HasWav(previewId)) return;
            try
            {
                TsundereAudioPlayer.PlayClose2D(previewId, 0.72f, true);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.pauseui.preview", "[TsunderePauseSettingsUi] Preview SFX: " + e.Message);
            }
        }

        private static bool IsScreenPointInRect(RectTransform rt, Vector2 screenPos)
        {
            if (rt == null) return false;
            if (_corners == null) _corners = new Il2CppStructArray<Vector3>(4);
            rt.GetWorldCorners(_corners);

            float minX = Mathf.Min(Mathf.Min(_corners[0].x, _corners[1].x), Mathf.Min(_corners[2].x, _corners[3].x));
            float maxX = Mathf.Max(Mathf.Max(_corners[0].x, _corners[1].x), Mathf.Max(_corners[2].x, _corners[3].x));
            float minY = Mathf.Min(Mathf.Min(_corners[0].y, _corners[1].y), Mathf.Min(_corners[2].y, _corners[3].y));
            float maxY = Mathf.Max(Mathf.Max(_corners[0].y, _corners[1].y), Mathf.Max(_corners[2].y, _corners[3].y));

            if (maxX - minX < 2f || maxY - minY < 2f) return false;
            return screenPos.x >= minX && screenPos.x <= maxX && screenPos.y >= minY && screenPos.y <= maxY;
        }

        private static bool HasWav(string id)
        {
            return !string.IsNullOrEmpty(id) && Assets.Has(id + ".wav");
        }

        // ------------------------------------------------------------------ Labels & Visual Updates

        private static void SyncLabelsIfNeeded(bool force)
        {
            string langCode = TsundereLines.IsRussianLocale() ? "ru" : "en";
            TsundereVoiceLanguage voiceLang = TsundereConfig.CurrentVoiceLanguage;
            bool memesEnabled = TsundereConfig.RandomMemeSounds != null && TsundereConfig.RandomMemeSounds.Value;
            float memeInterval = TsundereConfig.MemeIntervalSeconds != null ? TsundereConfig.MemeIntervalSeconds.Value : 48f;
            bool spawnHomes = GetSpawnHomesEnabled();
            bool guaranteedGroves = GetGuaranteedGrovesEnabled();
            bool marketToy = GetMarketToySpawnEnabled();
            bool absurdSkits = GetAbsurdPropSkitsEnabled();

            if (!force
                && _labelsSynced
                && string.Equals(_lastLangCode, langCode, StringComparison.Ordinal)
                && _lastVoiceLang == voiceLang
                && _lastMemesEnabled == memesEnabled
                && Mathf.Abs(_lastMemeInterval - memeInterval) < 0.1f
                && _lastSpawnHomes == spawnHomes
                && _lastGuaranteedGroves == guaranteedGroves
                && _lastMarketToySpawn == marketToy
                && _lastAbsurdPropSkits == absurdSkits)
            {
                return;
            }

            _labelsSynced = true;
            _lastLangCode = langCode;
            _lastVoiceLang = voiceLang;
            _lastMemesEnabled = memesEnabled;
            _lastMemeInterval = memeInterval;
            _lastSpawnHomes = spawnHomes;
            _lastGuaranteedGroves = guaranteedGroves;
            _lastMarketToySpawn = marketToy;
            _lastAbsurdPropSkits = absurdSkits;

            bool ru = string.Equals(langCode, "ru", StringComparison.Ordinal);

            ApplyFontToLabels();

            if (_titleText != null)
                _titleText.text = SanitizeForFont(_font, ru ? "Цундере-слайм \u2014 Настройки" : "Tsundere Slime \u2014 Settings");
            if (_voiceLabelText != null)
                _voiceLabelText.text = SanitizeForFont(_font, ru ? "Озвучка фраз:" : "Phrase Voice:");
            if (_memeLabelText != null)
                _memeLabelText.text = SanitizeForFont(_font, ru ? "Мемы и танцы:" : "Memes & Dances:");
            if (_spawnHomesLabelText != null)
                _spawnHomesLabelText.text = SanitizeForFont(_font, ru ? "Дикие рощи:" : "Wild Home Groves:");
            if (_guaranteedGrovesLabelText != null)
                _guaranteedGrovesLabelText.text = SanitizeForFont(_font, ru ? "Гарант в рощах:" : "Grove Greeting:");
            if (_marketToyLabelText != null)
                _marketToyLabelText.text = SanitizeForFont(_font, ru ? "Плюш у рынка:" : "Market Plushie:");
            if (_absurdSkitsLabelText != null)
                _absurdSkitsLabelText.text = SanitizeForFont(_font, ru ? "3D-сценки:" : "3D Prop Skits:");

            if (_voicePillText != null)
                _voicePillText.text = SanitizeForFont(_font, FormatVoiceLanguage(voiceLang, ru));
            if (_memePillText != null)
                _memePillText.text = SanitizeForFont(_font, FormatMemePreset(memesEnabled, memeInterval, ru));
            if (_spawnHomesPillText != null)
                _spawnHomesPillText.text = SanitizeForFont(_font, FormatToggle(spawnHomes, ru ? "Вкл (4 зоны)" : "On (4 zones)", ru));
            if (_guaranteedGrovesPillText != null)
                _guaranteedGrovesPillText.text = SanitizeForFont(_font, FormatToggle(guaranteedGroves, ru ? "Вкл (2 слайма)" : "On (2 slimes)", ru));
            if (_marketToyPillText != null)
                _marketToyPillText.text = SanitizeForFont(_font, FormatToggle(marketToy, ru ? "Вкл (рынок)" : "On (Market)", ru));
            if (_absurdSkitsPillText != null)
                _absurdSkitsPillText.text = SanitizeForFont(_font, FormatToggle(absurdSkits, ru ? "Вкл (9 шт.)" : "On (9 skits)", ru));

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
        }

        private static string FormatVoiceLanguage(TsundereVoiceLanguage lang, bool ru)
        {
            switch (lang)
            {
                case TsundereVoiceLanguage.Japanese:
                    return ru ? "Японская (JP)" : "Japanese (JP)";
                case TsundereVoiceLanguage.Russian:
                    return ru ? "Русская (RU)" : "Russian (RU)";
                case TsundereVoiceLanguage.JapaneseAndRussian:
                    return ru ? "Японская + Русская" : "Japanese + Russian";
                case TsundereVoiceLanguage.JpBlipsOnly:
                    return ru ? "Короткие JP-звуки" : "Short JP Blips";
                case TsundereVoiceLanguage.Off:
                    return ru ? "Выкл" : "Off";
                default:
                    return ru ? "Японская (JP)" : "Japanese (JP)";
            }
        }

        private static string FormatMemePreset(bool enabled, float interval, bool ru)
        {
            if (!enabled)
                return ru ? "Выкл" : "Off";
            if (interval >= 70f)
                return ru ? "Очень редко (90 с)" : "Very Rare (90s)";
            if (interval <= 32f)
                return ru ? "Часто (24 с)" : "Often (24s)";
            return ru ? "Редко (48 с)" : "Rare (48s)";
        }

        private static string FormatToggle(bool enabled, string onLabel, bool ru)
        {
            return enabled ? onLabel : (ru ? "Выкл" : "Off");
        }

        private static void TickVisuals(float now)
        {
            float age = Mathf.Max(0f, now - _shownAt);
            float alpha = Mathf.Clamp01(age / 0.14f);
            if (_cardGroup != null) _cardGroup.alpha = alpha;

            if (_cardRt != null)
            {
                float slideY = (1f - alpha) * 12f;
                _cardRt.anchoredPosition = new Vector2(CardAnchorPos.x, CardAnchorPos.y + slideY);
            }

            bool voiceMuted = TsundereConfig.IsPhraseVoiceMuted;
            UpdatePillVisual(
                _voicePillRt, _voicePillBorderImg, _voicePillFillImg, _voicePillText,
                _hoverVoice, voiceMuted, now < _voiceClickPulseUntil);

            bool memesOff = TsundereConfig.RandomMemeSounds != null && !TsundereConfig.RandomMemeSounds.Value;
            UpdatePillVisual(
                _memePillRt, _memePillBorderImg, _memePillFillImg, _memePillText,
                _hoverMeme, memesOff, now < _memeClickPulseUntil);

            UpdatePillVisual(
                _spawnHomesPillRt, _spawnHomesPillBorderImg, _spawnHomesPillFillImg, _spawnHomesPillText,
                _hoverSpawnHomes, !GetSpawnHomesEnabled(), now < _spawnHomesClickPulseUntil);

            UpdatePillVisual(
                _guaranteedGrovesPillRt, _guaranteedGrovesPillBorderImg, _guaranteedGrovesPillFillImg, _guaranteedGrovesPillText,
                _hoverGuaranteedGroves, !GetGuaranteedGrovesEnabled(), now < _guaranteedGrovesClickPulseUntil);

            UpdatePillVisual(
                _marketToyPillRt, _marketToyPillBorderImg, _marketToyPillFillImg, _marketToyPillText,
                _hoverMarketToy, !GetMarketToySpawnEnabled(), now < _marketToyClickPulseUntil);

            UpdatePillVisual(
                _absurdSkitsPillRt, _absurdSkitsPillBorderImg, _absurdSkitsPillFillImg, _absurdSkitsPillText,
                _hoverAbsurdSkits, !GetAbsurdPropSkitsEnabled(), now < _absurdSkitsClickPulseUntil);
        }

        private static void UpdatePillVisual(
            RectTransform rt,
            Image borderImg,
            Image fillImg,
            TextMeshProUGUI text,
            bool hovered,
            bool muted,
            bool pulsing)
        {
            if (borderImg != null)
                borderImg.color = hovered ? PillBorderHover : (muted ? new Color(0.60f, 0.44f, 0.54f, 0.72f) : PillBorderNormal);
            if (fillImg != null)
                fillImg.color = hovered ? PillFillHover : (muted ? PillFillMuted : PillFillNormal);
            if (text != null)
                text.color = hovered ? Color.white : (muted ? PillTextMuted : PillTextNormal);
            if (rt != null)
            {
                float s = pulsing ? 0.965f : (hovered ? 1.02f : 1.0f);
                rt.localScale = new Vector3(s, s, 1f);
            }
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
                canvas.sortingOrder = 115;

                var scaler = _canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;

                // Root card anchored top-right (-36, -36), size 454 x 332
                _cardGo = new GameObject("PauseSettingsCard");
                _cardRt = _cardGo.AddComponent<RectTransform>();
                _cardGo.transform.SetParent(_canvasGo.transform, false);
                _cardRt.anchorMin = new Vector2(1f, 1f);
                _cardRt.anchorMax = new Vector2(1f, 1f);
                _cardRt.pivot = new Vector2(1f, 1f);
                _cardRt.anchoredPosition = CardAnchorPos;
                _cardRt.sizeDelta = new Vector2(CardWidth, CardHeight);

                _cardGroup = _cardGo.AddComponent<CanvasGroup>();
                _cardGroup.alpha = 0f;
                _cardGroup.blocksRaycasts = false;
                _cardGroup.interactable = false;

                // Drop shadow
                var shadowGo = new GameObject("Shadow");
                var shadowRt = shadowGo.AddComponent<RectTransform>();
                shadowGo.transform.SetParent(_cardGo.transform, false);
                StretchFill(shadowRt, -7f, -7f, -5f, -9f);
                var shadowImg = shadowGo.AddComponent<Image>();
                shadowImg.sprite = GetShadowSprite();
                shadowImg.type = Image.Type.Sliced;
                shadowImg.color = new Color(0.03f, 0.01f, 0.04f, 0.65f);
                shadowImg.raycastTarget = false;

                // Outer border
                var borderGo = new GameObject("Border");
                var borderRt = borderGo.AddComponent<RectTransform>();
                borderGo.transform.SetParent(_cardGo.transform, false);
                StretchFill(borderRt, 0f, 0f, 0f, 0f);
                var borderImg = borderGo.AddComponent<Image>();
                borderImg.sprite = GetCardSprite();
                borderImg.type = Image.Type.Sliced;
                borderImg.color = CardBorderColor;
                borderImg.raycastTarget = false;

                // Inner berry-velvet fill
                var fillGo = new GameObject("Fill");
                var fillRt = fillGo.AddComponent<RectTransform>();
                fillGo.transform.SetParent(_cardGo.transform, false);
                StretchFill(fillRt, BorderThickness, BorderThickness, BorderThickness, BorderThickness);
                var fillImg = fillGo.AddComponent<Image>();
                fillImg.sprite = GetCardSprite();
                fillImg.type = Image.Type.Sliced;
                fillImg.color = CardFillColor;
                fillImg.raycastTarget = false;

                // Header mini portrait ring + iconSlimeTsundere
                var portRingGo = new GameObject("PortraitRing");
                var portRingRt = portRingGo.AddComponent<RectTransform>();
                portRingGo.transform.SetParent(_cardGo.transform, false);
                portRingRt.anchorMin = new Vector2(0f, 1f);
                portRingRt.anchorMax = new Vector2(0f, 1f);
                portRingRt.pivot = new Vector2(0.5f, 0.5f);
                portRingRt.anchoredPosition = new Vector2(33f, -29f);
                portRingRt.sizeDelta = new Vector2(38f, 38f);
                var portRingImg = portRingGo.AddComponent<Image>();
                portRingImg.sprite = GetCircleSprite();
                portRingImg.type = Image.Type.Simple;
                portRingImg.color = CardBorderColor;
                portRingImg.raycastTarget = false;

                var portBgGo = new GameObject("PortraitBg");
                var portBgRt = portBgGo.AddComponent<RectTransform>();
                portBgGo.transform.SetParent(portRingGo.transform, false);
                CenterInParent(portBgRt, 34f, 34f);
                var portBgImg = portBgGo.AddComponent<Image>();
                portBgImg.sprite = GetCircleSprite();
                portBgImg.type = Image.Type.Simple;
                portBgImg.color = new Color(0.18f, 0.06f, 0.14f, 0.96f);
                portBgImg.raycastTarget = false;

                var portIconGo = new GameObject("PortraitIcon");
                var portIconRt = portIconGo.AddComponent<RectTransform>();
                portIconGo.transform.SetParent(portRingGo.transform, false);
                CenterInParent(portIconRt, 32f, 32f);
                _portraitImg = portIconGo.AddComponent<Image>();
                _portraitImg.type = Image.Type.Simple;
                _portraitImg.preserveAspect = true;
                _portraitImg.raycastTarget = false;

                // Header title
                var titleGo = new GameObject("Title");
                var titleRt = titleGo.AddComponent<RectTransform>();
                titleGo.transform.SetParent(_cardGo.transform, false);
                titleRt.anchorMin = new Vector2(0f, 1f);
                titleRt.anchorMax = new Vector2(0f, 1f);
                titleRt.pivot = new Vector2(0f, 0.5f);
                titleRt.anchoredPosition = new Vector2(60f, -29f);
                titleRt.sizeDelta = new Vector2(CardWidth - 76f, 28f);
                _titleText = titleGo.AddComponent<TextMeshProUGUI>();
                _titleText.fontSize = 18.5f;
                _titleText.fontStyle = FontStyles.Bold;
                _titleText.color = TitleColor;
                _titleText.alignment = TextAlignmentOptions.MidlineLeft;
                _titleText.overflowMode = TextOverflowModes.Ellipsis;
                _titleText.raycastTarget = false;
                try { _titleText.textWrappingMode = TextWrappingModes.NoWrap; } catch { }

                // Divider line
                var divGo = new GameObject("Divider");
                var divRt = divGo.AddComponent<RectTransform>();
                divGo.transform.SetParent(_cardGo.transform, false);
                divRt.anchorMin = new Vector2(0f, 1f);
                divRt.anchorMax = new Vector2(0f, 1f);
                divRt.pivot = new Vector2(0f, 1f);
                divRt.anchoredPosition = new Vector2(16f, -53f);
                divRt.sizeDelta = new Vector2(CardWidth - 32f, 1.5f);
                var divImg = divGo.AddComponent<Image>();
                divImg.color = DividerColor;
                divImg.raycastTarget = false;

                // Row 1: Phrase Voice
                BuildSettingRow(
                    "VoiceRow",
                    -78f,
                    out _voiceLabelText,
                    out _voicePillRt,
                    out _voicePillBorderImg,
                    out _voicePillFillImg,
                    out _voicePillText);

                // Row 2: Memes & Dances
                BuildSettingRow(
                    "MemeRow",
                    -120f,
                    out _memeLabelText,
                    out _memePillRt,
                    out _memePillBorderImg,
                    out _memePillFillImg,
                    out _memePillText);

                // Section divider between Audio/Voice and v4.1.0 World & Theater toggles
                var div2Go = new GameObject("DividerWorld");
                var div2Rt = div2Go.AddComponent<RectTransform>();
                div2Go.transform.SetParent(_cardGo.transform, false);
                div2Rt.anchorMin = new Vector2(0f, 1f);
                div2Rt.anchorMax = new Vector2(0f, 1f);
                div2Rt.pivot = new Vector2(0f, 1f);
                div2Rt.anchoredPosition = new Vector2(16f, -146f);
                div2Rt.sizeDelta = new Vector2(CardWidth - 32f, 1.5f);
                var div2Img = div2Go.AddComponent<Image>();
                div2Img.color = DividerColor;
                div2Img.raycastTarget = false;

                // Row 3: Wild Home Groves (4 zones)
                BuildSettingRow(
                    "SpawnHomesRow",
                    -172f,
                    out _spawnHomesLabelText,
                    out _spawnHomesPillRt,
                    out _spawnHomesPillBorderImg,
                    out _spawnHomesPillFillImg,
                    out _spawnHomesPillText);

                // Row 4: Guaranteed Grove Greeting
                BuildSettingRow(
                    "GuaranteedGrovesRow",
                    -214f,
                    out _guaranteedGrovesLabelText,
                    out _guaranteedGrovesPillRt,
                    out _guaranteedGrovesPillBorderImg,
                    out _guaranteedGrovesPillFillImg,
                    out _guaranteedGrovesPillText);

                // Row 5: Plort Market Plushie Toy
                BuildSettingRow(
                    "MarketToyRow",
                    -256f,
                    out _marketToyLabelText,
                    out _marketToyPillRt,
                    out _marketToyPillBorderImg,
                    out _marketToyPillFillImg,
                    out _marketToyPillText);

                // Row 6: Absurd 3D Prop Theater
                BuildSettingRow(
                    "AbsurdSkitsRow",
                    -298f,
                    out _absurdSkitsLabelText,
                    out _absurdSkitsPillRt,
                    out _absurdSkitsPillBorderImg,
                    out _absurdSkitsPillFillImg,
                    out _absurdSkitsPillText);

                _cardGo.SetActive(false);
                _canvasGo.SetActive(false);
                _labelsSynced = false;

                RefreshFontIfNeeded();
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.pauseui.build", "[TsunderePauseSettingsUi] Build failed: " + e.Message);
            }
        }

        private static void BuildSettingRow(
            string prefix,
            float centerY,
            out TextMeshProUGUI labelText,
            out RectTransform pillRt,
            out Image pillBorderImg,
            out Image pillFillImg,
            out TextMeshProUGUI pillText)
        {
            var labelGo = new GameObject(prefix + "_Label");
            var labelRt = labelGo.AddComponent<RectTransform>();
            labelGo.transform.SetParent(_cardGo.transform, false);
            labelRt.anchorMin = new Vector2(0f, 1f);
            labelRt.anchorMax = new Vector2(0f, 1f);
            labelRt.pivot = new Vector2(0f, 0.5f);
            labelRt.anchoredPosition = new Vector2(18f, centerY);
            labelRt.sizeDelta = new Vector2(188f, 32f);
            labelText = labelGo.AddComponent<TextMeshProUGUI>();
            labelText.fontSize = 16.0f;
            labelText.color = LabelColor;
            labelText.alignment = TextAlignmentOptions.MidlineLeft;
            labelText.overflowMode = TextOverflowModes.Ellipsis;
            labelText.raycastTarget = false;
            try { labelText.textWrappingMode = TextWrappingModes.NoWrap; } catch { }

            var pillGo = new GameObject(prefix + "_Pill");
            pillRt = pillGo.AddComponent<RectTransform>();
            pillGo.transform.SetParent(_cardGo.transform, false);
            pillRt.anchorMin = new Vector2(0f, 1f);
            pillRt.anchorMax = new Vector2(0f, 1f);
            pillRt.pivot = new Vector2(0.5f, 0.5f);
            pillRt.anchoredPosition = new Vector2(326f, centerY);
            pillRt.sizeDelta = new Vector2(220f, 34f);

            var pillBorderGo = new GameObject(prefix + "_PillBorder");
            var pillBorderRt = pillBorderGo.AddComponent<RectTransform>();
            pillBorderGo.transform.SetParent(pillGo.transform, false);
            StretchFill(pillBorderRt, 0f, 0f, 0f, 0f);
            pillBorderImg = pillBorderGo.AddComponent<Image>();
            pillBorderImg.sprite = GetPillSprite();
            pillBorderImg.type = Image.Type.Sliced;
            pillBorderImg.color = PillBorderNormal;
            pillBorderImg.raycastTarget = false;

            var pillFillGo = new GameObject(prefix + "_PillFill");
            var pillFillRt = pillFillGo.AddComponent<RectTransform>();
            pillFillGo.transform.SetParent(pillGo.transform, false);
            StretchFill(pillFillRt, PillBorderThickness, PillBorderThickness, PillBorderThickness, PillBorderThickness);
            pillFillImg = pillFillGo.AddComponent<Image>();
            pillFillImg.sprite = GetPillSprite();
            pillFillImg.type = Image.Type.Sliced;
            pillFillImg.color = PillFillNormal;
            pillFillImg.raycastTarget = false;

            var pillTextGo = new GameObject(prefix + "_PillText");
            var pillTextRt = pillTextGo.AddComponent<RectTransform>();
            pillTextGo.transform.SetParent(pillGo.transform, false);
            StretchFill(pillTextRt, 10f, 10f, 2f, 2f);
            pillText = pillTextGo.AddComponent<TextMeshProUGUI>();
            pillText.fontSize = 15.5f;
            pillText.fontStyle = FontStyles.Bold;
            pillText.color = PillTextNormal;
            pillText.alignment = TextAlignmentOptions.Center;
            pillText.overflowMode = TextOverflowModes.Ellipsis;
            pillText.raycastTarget = false;
            try { pillText.textWrappingMode = TextWrappingModes.NoWrap; } catch { }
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

        // ------------------------------------------------------------------ Cyrillic Font Resolution

        private static void RefreshFontIfNeeded()
        {
            string lang = TsundereLines.IsRussianLocale() ? "ru" : "en";
            if (_font != null && string.Equals(_fontLang, lang, StringComparison.Ordinal)) return;

            var next = FindFontForLocale(lang);
            _fontLang = lang;
            if (next != null)
            {
                _font = next;
                ApplyFontToLabels();
                SyncLabelsIfNeeded(true);
            }
        }

        private static void ApplyFontToLabels()
        {
            if (_font == null) return;
            if (_titleText != null) _titleText.font = _font;
            if (_voiceLabelText != null) _voiceLabelText.font = _font;
            if (_memeLabelText != null) _memeLabelText.font = _font;
            if (_spawnHomesLabelText != null) _spawnHomesLabelText.font = _font;
            if (_guaranteedGrovesLabelText != null) _guaranteedGrovesLabelText.font = _font;
            if (_marketToyLabelText != null) _marketToyLabelText.font = _font;
            if (_absurdSkitsLabelText != null) _absurdSkitsLabelText.font = _font;
            if (_voicePillText != null) _voicePillText.font = _font;
            if (_memePillText != null) _memePillText.font = _font;
            if (_spawnHomesPillText != null) _spawnHomesPillText.font = _font;
            if (_guaranteedGrovesPillText != null) _guaranteedGrovesPillText.font = _font;
            if (_marketToyPillText != null) _marketToyPillText.font = _font;
            if (_absurdSkitsPillText != null) _absurdSkitsPillText.font = _font;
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
            try { _portraitSprite = Assets.Sprite("iconSlimeTsundere"); } catch { }
            return _portraitSprite;
        }

        private static Sprite GetCardSprite()
        {
            if (_cardSprite != null && _cardTex != null) return _cardSprite;
            const int W = 128, H = 64;
            var tex = MakeTex("TsunderePauseUi_Card", W, H);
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
            RegisterSprite(sp, "TsunderePauseUi_CardSprite");
            _cardTex = tex;
            _cardSprite = sp;
            return _cardSprite;
        }

        private static Sprite GetPillSprite()
        {
            if (_pillSprite != null && _pillTex != null) return _pillSprite;
            const int W = 96, H = 40;
            var tex = MakeTex("TsunderePauseUi_Pill", W, H);
            var cols = new Color32[W * H];
            float halfW = (W - 2f) * 0.5f;
            float halfH = (H - 2f) * 0.5f;
            float r = 14f;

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
                SpriteMeshType.FullRect, new Vector4(16f, 16f, 16f, 16f));
            RegisterSprite(sp, "TsunderePauseUi_PillSprite");
            _pillTex = tex;
            _pillSprite = sp;
            return _pillSprite;
        }

        private static Sprite GetShadowSprite()
        {
            if (_shadowSprite != null && _shadowTex != null) return _shadowSprite;
            const int W = 128, H = 64;
            var tex = MakeTex("TsunderePauseUi_Shadow", W, H);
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
            RegisterSprite(sp, "TsunderePauseUi_ShadowSprite");
            _shadowTex = tex;
            _shadowSprite = sp;
            return _shadowSprite;
        }

        private static Sprite GetCircleSprite()
        {
            if (_circleSprite != null && _circleTex != null) return _circleSprite;
            const int S = 64;
            var tex = MakeTex("TsunderePauseUi_Circle", S, S);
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
            RegisterSprite(sp, "TsunderePauseUi_CircleSprite");
            _circleTex = tex;
            _circleSprite = sp;
            return _circleSprite;
        }

        private static float SdRoundRect(float px, float py, float hw, float hh, float r)
        {
            float qx = px - (hw - r);
            float qy = py - (hh - r);
            float ox = Mathf.Max(qx, 0f);
            float oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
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
