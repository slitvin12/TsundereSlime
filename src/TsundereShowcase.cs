using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.Slime;
using Il2CppTMPro;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TsundereSlime
{
    /// <summary>
    /// Automated 28-chapter (~3.15s each, ~88s total) v3.0 Showcase Director:
    /// Stages a non-kinematic Tsundere Slime on a clean daylight stage 2.45m in front of Beatrix,
    /// displays a top-center ScreenSpaceOverlay Russian cinema banner (zero emojis), demonstrates
    /// all 24 TsundereActStyle choreographies + MMB Pulse Wave Hair Ruffle, Carrot Wrong-Food Snub,
    /// Twin-Tsundere Rivalry, Backup-Dancer Idol Sync, Vacpack Pocket HUD + Quest Call, High Curl Jump,
    /// and Tabby-Tsundere Largo, and writes frame-accurate audio telemetry to showcase_timeline.json.
    /// </summary>
    public static class TsundereShowcase
    {
        private const string CanvasName = "TsundereSlime_ShowcaseBannerHud";
        private const float StageDistanceDefault = 2.45f;
        private const float BannerWidth = 780f;
        private const float BannerHeight = 110f;
        private const float BannerBorder = 2.5f;

        private enum SpecialMode
        {
            StandardAct = 0,
            MinecraftEat = 1,
            BackupIdolTrio = 2,
            PulseHairRuffle = 3,
            CarrotWrongFood = 4,
            SleepyStartle = 5,
            TwinRivalry = 6,
            VacpackQuestCall = 7,
            HighCurlJumpGift = 8,
            TabbyLargoFinale = 9
        }

        private sealed class ChapterSpec
        {
            public int Number;
            public float Duration;
            public string TitleRu;
            public string SubtitleRu;
            public TsundereActStyle Act;
            public TsundereMood Mood;
            public TsundereFaceExpr Face;
            public TsundereEmoteKind Emote;
            public TsundereTrigger Trigger;
            public bool UseSoundCaption;
            public string PrimarySoundId;
            public float PrimaryVolume;
            public SpecialMode Mode;
        }

        private sealed class AudioTimelineEvent
        {
            public float TimeOffsetSec;
            public float MaxDurationSec;
            public string SoundId;
            public float Volume;
            public int ChapterIndex;
            public string ChapterTitle;
        }

        private sealed class ChapterTimelineRecord
        {
            public int Index;
            public float StartOffsetSec;
            public float DurationSec;
            public string Title;
            public string Subtitle;
            public string ActStyle;
        }

        private static readonly List<ChapterSpec> Chapters = BuildChapters();
        private static readonly List<AudioTimelineEvent> AudioEvents = new List<AudioTimelineEvent>(64);
        private static readonly List<ChapterTimelineRecord> ChapterRecords = new List<ChapterTimelineRecord>(32);
        private static readonly List<GameObject> StageActors = new List<GameObject>(16);
        private static readonly List<GameObject> ChapterProps = new List<GameObject>(12);

        private static bool _active;
        private static bool _suppressAutoSpawn;
        private static string _lastState = "idle";
        private static float _startUnscaledTime;
        private static float _chapterStartUnscaledTime;
        private static float _totalPlannedDuration;
        private static int _chapterIdx = -1;

        // Sub-cues inside multi-beat chapters
        private static int _mcNextChompStep;
        private static bool _mcBurpLogged;
        private static bool _subCueA;
        private static bool _subCueB;

        // Stage transform & spawned actors
        private static Vector3 _stageOriginPlayerPos;
        private static Vector3 _stagePos;
        private static Vector3 _stageForward = Vector3.forward;
        private static Vector3 _stageRight = Vector3.right;
        private static float _activeStageDist = StageDistanceDefault;

        private static GameObject _heroGo;
        private static TsundereSlimeBehaviour _heroBeh;
        private static GameObject _rivalGo;
        private static GameObject _backupLeftGo;
        private static GameObject _backupRightGo;
        private static GameObject _largoGo;
        private static GameObject _carrotGo;
        private static int _addedToVacpack;
        private static bool _hidVacForShowcase;

        // Cinema banner UI (never use ?. or ?? on UnityEngine.Object!)
        private static GameObject _canvasGo;
        private static GameObject _bannerGo;
        private static CanvasGroup _bannerGroup;
        private static Image _portraitImg;
        private static TextMeshProUGUI _headerText;
        private static TextMeshProUGUI _titleText;
        private static TextMeshProUGUI _subtitleText;
        private static RectTransform _progressFillRt;

        private static TMP_FontAsset _font;
        private static Sprite _cardSprite;
        private static Texture2D _cardTex;
        private static Sprite _shadowSprite;
        private static Texture2D _shadowTex;
        private static Sprite _circleSprite;
        private static Texture2D _circleTex;
        private static Sprite _portraitSprite;

        public static bool IsActive => _active;
        public static bool SuppressAutoSpawnReactions => _suppressAutoSpawn;
        public static string State => _lastState;
        public static int CurrentChapterNumber => _active && _chapterIdx >= 0 && _chapterIdx < Chapters.Count ? _chapterIdx + 1 : 0;
        public static int TotalChapterCount => Chapters.Count;

        private static string TimelinePath
        {
            get
            {
                string dir = Path.Combine(MelonEnvironment.UserDataDirectory, "TsundereSlime");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "showcase_timeline.json");
            }
        }

        // ------------------------------------------------------------------ Public Controls

        public static bool Start(out string message)
        {
            if (!World.InGame || TsundereMod.SlimeDef == null)
            {
                message = "showcase: not in active game or TsundereSlime disabled";
                return false;
            }

            if (_active)
            {
                StopInternal(completed: false);
            }

            try
            {
                _suppressAutoSpawn = true;
                TsundereDevCmd.ClearFrozen();
                TsundereAudioPlayer.StopAll();
                TsundereChoreography.ClearAll();
                TsundereEmoteProps.ClearAll();
                TsundereInventoryChat.Clear();
                TsundereSpeechHud.Clear();

                EnsureDaylightStage();
                ComputeStageTransform();
                ClearWildClutterFromStage();

                _hidVacForShowcase = TsundereDevCmd.HideVacForShowcase();

                _heroGo = SpawnStageSlime(TsundereMod.SlimeDef, GetStagePoint(StageDistanceDefault, 0f), FaceCameraRotation());
                if (_heroGo == null)
                {
                    _suppressAutoSpawn = false;
                    if (_hidVacForShowcase)
                    {
                        TsundereDevCmd.RestoreVac();
                        _hidVacForShowcase = false;
                    }
                    message = "showcase: failed to spawn hero Tsundere slime";
                    return false;
                }

                _heroBeh = _heroGo.GetComponent<TsundereSlimeBehaviour>();
                if (_heroBeh != null)
                {
                    _heroBeh.SetTrust(0.68f);
                    _heroBeh.RefreshSquashWobble(clearAndRescan: true);
                }

                AudioEvents.Clear();
                ChapterRecords.Clear();

                _totalPlannedDuration = 0f;
                for (int i = 0; i < Chapters.Count; i++)
                    _totalPlannedDuration += Chapters[i].Duration;

                _startUnscaledTime = Time.unscaledTime;
                _chapterIdx = -1;
                _active = true;
                _lastState = "running";

                EnsureBannerBuilt();
                SetBannerVisible(true);

                AdvanceToChapter(0);
                WriteTimelineJson("running");

                message = string.Format(
                    CultureInfo.InvariantCulture,
                    "showcase started: {0} chapters (~{1:0.0}s) -> {2}",
                    Chapters.Count,
                    _totalPlannedDuration,
                    TimelinePath);
                return true;
            }
            catch (Exception e)
            {
                _suppressAutoSpawn = false;
                StopInternal(completed: false);
                message = "showcase start failed: " + e.Message;
                return false;
            }
        }

        public static void Stop()
        {
            if (!_active && StageActors.Count == 0 && ChapterProps.Count == 0)
            {
                SetBannerVisible(false);
                return;
            }
            StopInternal(completed: false);
        }

        public static string DescribeStatus()
        {
            if (!_active)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "showcase state={0} chapters=0/{1} events={2}",
                    _lastState,
                    Chapters.Count,
                    AudioEvents.Count);
            }

            float elapsed = Mathf.Max(0f, Time.unscaledTime - _startUnscaledTime);
            string title = _chapterIdx >= 0 && _chapterIdx < Chapters.Count ? Chapters[_chapterIdx].TitleRu : "";
            return string.Format(
                CultureInfo.InvariantCulture,
                "showcase state=running chapter={0}/{1} elapsed={2:0.0}s/{3:0.0}s events={4} title=\"{5}\"",
                _chapterIdx + 1,
                Chapters.Count,
                elapsed,
                _totalPlannedDuration,
                AudioEvents.Count,
                title);
        }

        public static void Tick()
        {
            if (!_active) return;

            if (!World.InGame)
            {
                StopInternal(completed: false);
                return;
            }

            // Pause showcase progression cleanly while Esc Pause Menu has Time.timeScale == 0
            if (Time.timeScale <= 0.001f)
            {
                float dtPause = Time.unscaledDeltaTime;
                _startUnscaledTime += dtPause;
                _chapterStartUnscaledTime += dtPause;
                return;
            }

            if (_chapterIdx < 0 || _chapterIdx >= Chapters.Count)
            {
                StopInternal(completed: true);
                return;
            }

            // Re-anchor stage only if Beatrix physically walked more than 2.8m away
            if ((World.PlayerPos - _stageOriginPlayerPos).sqrMagnitude > 2.8f * 2.8f)
            {
                ComputeStageTransform();
            }

            ChapterSpec ch = Chapters[_chapterIdx];
            float now = Time.unscaledTime;
            float chapterElapsed = now - _chapterStartUnscaledTime;
            float totalElapsed = now - _startUnscaledTime;

            UpdateBannerVisuals(ch, chapterElapsed, totalElapsed);
            TickChapterSubCues(ch, chapterElapsed);
            KeepStageActorsLeashed(ch);

            if (chapterElapsed >= ch.Duration)
            {
                ExitCurrentChapter(ch);
                int nextIdx = _chapterIdx + 1;
                if (nextIdx >= Chapters.Count)
                {
                    StopInternal(completed: true);
                    return;
                }
                AdvanceToChapter(nextIdx);
                WriteTimelineJson("running");
            }
        }

        // ------------------------------------------------------------------ Chapter Execution

        private static void AdvanceToChapter(int nextIdx)
        {
            _chapterIdx = nextIdx;
            _chapterStartUnscaledTime = Time.unscaledTime;
            _mcNextChompStep = 0;
            _mcBurpLogged = false;
            _subCueA = false;
            _subCueB = false;

            ChapterSpec ch = Chapters[nextIdx];
            float startOffset = Mathf.Max(0f, _chapterStartUnscaledTime - _startUnscaledTime);

            ChapterRecords.Add(new ChapterTimelineRecord
            {
                Index = ch.Number,
                StartOffsetSec = startOffset,
                DurationSec = ch.Duration,
                Title = ch.TitleRu,
                Subtitle = ch.SubtitleRu,
                ActStyle = ch.Act.ToString()
            });

            UpdateBannerTexts(ch);

            TsundereAudioPlayer.StopAll();
            TsundereSpeechHud.Clear();
            DespawnChapterProps();

            switch (ch.Mode)
            {
                case SpecialMode.MinecraftEat:
                    EnterMinecraftEatChapter(ch);
                    break;

                case SpecialMode.BackupIdolTrio:
                    EnterBackupIdolTrioChapter(ch);
                    break;

                case SpecialMode.PulseHairRuffle:
                    EnterPulseHairRuffleChapter(ch);
                    break;

                case SpecialMode.CarrotWrongFood:
                    EnterCarrotWrongFoodChapter(ch);
                    break;

                case SpecialMode.SleepyStartle:
                    EnterStandardActChapter(ch);
                    break;

                case SpecialMode.TwinRivalry:
                    EnterTwinRivalryChapter(ch);
                    break;

                case SpecialMode.VacpackQuestCall:
                    EnterVacpackQuestCallChapter(ch);
                    break;

                case SpecialMode.HighCurlJumpGift:
                    EnterHighCurlJumpChapter(ch);
                    break;

                case SpecialMode.TabbyLargoFinale:
                    EnterTabbyLargoChapter(ch);
                    break;

                case SpecialMode.StandardAct:
                default:
                    EnterStandardActChapter(ch);
                    break;
            }
        }

        private static void EnterStandardActChapter(ChapterSpec ch)
        {
            _activeStageDist = StageDistanceDefault;
            EnsureHeroReady(_activeStageDist, 0f, FaceCameraRotation());
            if (_heroGo == null) return;

            if (_heroBeh != null)
                _heroBeh.SetShowcaseMood(ch.Mood, ch.Duration + 0.5f);

            if (!string.IsNullOrEmpty(ch.PrimarySoundId))
            {
                PlayAndLogSlimeAudio(_heroGo, ch.PrimarySoundId, ch.PrimaryVolume, ch.TitleRu, ch.Duration);
            }

            float actDur = Mathf.Max(1.6f, ch.Duration - 0.18f);
            TsundereChoreography.Perform(_heroGo, ch.Act, actDur, ch.Face, ch.Emote, isBackupDancer: false);
            ShowChapterBubble(_heroGo.transform, ch, GetHeroScale());
        }

        private static void EnterMinecraftEatChapter(ChapterSpec ch)
        {
            _activeStageDist = StageDistanceDefault;
            EnsureHeroReady(_activeStageDist, 0f, FaceCameraRotation());
            if (_heroGo == null) return;

            if (_heroBeh != null)
                _heroBeh.SetShowcaseMood(TsundereMood.ProudTsun, ch.Duration + 0.5f);

            // Place a decorative Cuberry right in front of her mouth as she begins chomping
            IdentifiableType cuberry = Idents.FindByHints(new[] { "Cuberry" }, IdentKind.Food);
            if (cuberry != null)
            {
                Vector3 fruitPos = _heroGo.transform.position - _stageForward * 0.44f + Vector3.up * 0.24f;
                GameObject fruitGo = World.Spawn(cuberry, fruitPos);
                if (fruitGo != null)
                {
                    Rigidbody fRb = fruitGo.GetComponent<Rigidbody>();
                    if (fRb != null)
                    {
                        if (!fRb.isKinematic) fRb.linearVelocity = Vector3.zero;
                        fRb.isKinematic = true;
                    }
                    ChapterProps.Add(fruitGo);
                }
            }

            TsundereChoreography.StartMinecraftEat(_heroGo, 1.65f);
        }

        private static void EnterBackupIdolTrioChapter(ChapterSpec ch)
        {
            _activeStageDist = 2.65f;
            EnsureHeroReady(_activeStageDist, 0f, FaceCameraRotation());
            if (_heroGo == null) return;

            if (_heroBeh != null)
                _heroBeh.SetShowcaseMood(TsundereMood.FlusteredBlush, ch.Duration + 0.5f);

            _backupLeftGo = SpawnStageSlime(TsundereMod.SlimeDef, GetStagePoint(_activeStageDist + 0.18f, -1.05f), FaceCameraRotation());
            _backupRightGo = SpawnStageSlime(TsundereMod.SlimeDef, GetStagePoint(_activeStageDist + 0.18f, 1.05f), FaceCameraRotation());

            PlayAndLogSlimeAudio(_heroGo, ch.PrimarySoundId, ch.PrimaryVolume, ch.TitleRu, ch.Duration);

            float danceDur = Mathf.Max(2.2f, ch.Duration - 0.15f);
            TsundereChoreography.Perform(_heroGo, TsundereActStyle.IdolTsunDance, danceDur, TsundereFaceExpr.Blush, TsundereEmoteKind.MusicNotes, isBackupDancer: false);

            if (_backupLeftGo != null)
                TsundereChoreography.Perform(_backupLeftGo, TsundereActStyle.IdolTsunDance, danceDur, TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, isBackupDancer: true);
            if (_backupRightGo != null)
                TsundereChoreography.Perform(_backupRightGo, TsundereActStyle.IdolTsunDance, danceDur, TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, isBackupDancer: true);

            ShowChapterBubble(_heroGo.transform, ch, GetHeroScale());
        }

        private static void EnterPulseHairRuffleChapter(ChapterSpec ch)
        {
            _activeStageDist = StageDistanceDefault;
            EnsureHeroReady(_activeStageDist, 0f, FaceCameraRotation());
            if (_heroGo == null) return;

            if (_heroBeh != null)
                _heroBeh.SetShowcaseMood(TsundereMood.JealousTantrum, ch.Duration + 0.5f);

            PlayAndLogSlimeAudio(_heroGo, ch.PrimarySoundId, ch.PrimaryVolume, ch.TitleRu, ch.Duration);

            try { TsundereCurlPhysics.TriggerRuffle(_heroGo, 1.45f, 1.30f); } catch { }
            TsundereChoreography.Perform(_heroGo, TsundereActStyle.HairRuffleFix, 2.65f, TsundereFaceExpr.Shock, TsundereEmoteKind.AngerVein, isBackupDancer: false);
            ShowChapterBubble(_heroGo.transform, ch, GetHeroScale());
        }

        private static void EnterCarrotWrongFoodChapter(ChapterSpec ch)
        {
            _activeStageDist = StageDistanceDefault;
            EnsureHeroReady(_activeStageDist, 0f, FaceCameraRotation());
            if (_heroGo == null) return;

            if (_heroBeh != null)
                _heroBeh.SetShowcaseMood(TsundereMood.PoutTurnAway, ch.Duration + 0.5f);

            IdentifiableType carrotType = Idents.FindByHints(new[] { "Carrot" }, IdentKind.Food);
            if (carrotType != null)
            {
                Vector3 carrotPos = _heroGo.transform.position - _stageForward * 0.52f + Vector3.up * 0.20f;
                _carrotGo = World.Spawn(carrotType, carrotPos);
                if (_carrotGo != null)
                {
                    Rigidbody cRb = _carrotGo.GetComponent<Rigidbody>();
                    if (cRb != null && !cRb.isKinematic)
                    {
                        cRb.linearVelocity = Vector3.zero;
                        cRb.angularVelocity = Vector3.zero;
                    }
                    ChapterProps.Add(_carrotGo);
                }
            }

            PlayAndLogSlimeAudio(_heroGo, ch.PrimarySoundId, ch.PrimaryVolume, ch.TitleRu, ch.Duration);
            TsundereChoreography.Perform(_heroGo, TsundereActStyle.PickyFoodKick, 2.65f, TsundereFaceExpr.Happy, TsundereEmoteKind.AngerVein, isBackupDancer: false);
            ShowChapterBubble(_heroGo.transform, ch, GetHeroScale());
        }

        private static void EnterTwinRivalryChapter(ChapterSpec ch)
        {
            _activeStageDist = 2.55f;
            Quaternion leftRot = Quaternion.LookRotation((-_stageForward + _stageRight * 0.65f).normalized, Vector3.up);
            Quaternion rightRot = Quaternion.LookRotation((-_stageForward - _stageRight * 0.65f).normalized, Vector3.up);

            EnsureHeroReady(_activeStageDist, -0.56f, leftRot);
            if (_heroGo == null) return;

            _rivalGo = SpawnStageSlime(TsundereMod.SlimeDef, GetStagePoint(_activeStageDist, 0.56f), rightRot);

            if (_heroBeh != null)
                _heroBeh.SetShowcaseMood(TsundereMood.ProudTsun, ch.Duration + 0.5f);

            PlayAndLogSlimeAudio(_heroGo, ch.PrimarySoundId, ch.PrimaryVolume, ch.TitleRu, ch.Duration);

            float actDur = Mathf.Max(2.4f, ch.Duration - 0.15f);
            TsundereChoreography.Perform(_heroGo, TsundereActStyle.CameraIdolPose, actDur, TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein, isBackupDancer: false);
            TsundereSpeechHud.Say(_heroGo.transform, TsundereTrigger.TsundereRivalChat, TsundereMood.ProudTsun, GetHeroScale(), force: true, duration: actDur);

            if (_rivalGo != null)
            {
                TsundereSlimeBehaviour rivalBeh = _rivalGo.GetComponent<TsundereSlimeBehaviour>();
                if (rivalBeh != null)
                    rivalBeh.SetShowcaseMood(TsundereMood.PoutTurnAway, ch.Duration + 0.5f);
                TsundereChoreography.Perform(_rivalGo, TsundereActStyle.TalkBounce, actDur, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, isBackupDancer: false);
                try { TsundereCurlPhysics.TriggerBounce(_rivalGo, 0.9f, 0.65f); } catch { }
                float rScale = rivalBeh != null ? rivalBeh.Scale : 1.0f;
                TsundereSpeechHud.Say(_rivalGo.transform, TsundereTrigger.TsundereRivalChat, TsundereMood.PoutTurnAway, rScale, force: true, duration: actDur);
            }
        }

        private static void EnterVacpackQuestCallChapter(ChapterSpec ch)
        {
            _activeStageDist = StageDistanceDefault;
            EnsureHeroReady(_activeStageDist, 0f, FaceCameraRotation());

            if (!TsundereInventoryChat.HasTsundereInVacpack(out int inVac, out _) || inVac <= 0)
            {
                _addedToVacpack += VacPack.Add(TsundereMod.SlimeDef, 1);
            }

            if (_heroBeh != null)
                _heroBeh.SetShowcaseMood(TsundereMood.JealousTantrum, ch.Duration + 0.5f);

            TsundereQuestHooks.TriggerQuestCallReaction("showcase", force: true);
            RecordAudioEvent(TsundereSoundCatalog.IdQuestCallKill, 0.92f, ch.TitleRu, ch.Duration);

            if (_heroGo != null)
            {
                float actDur = Mathf.Max(2.4f, ch.Duration - 0.20f);
                TsundereChoreography.Perform(_heroGo, TsundereActStyle.MorningAlarmTantrum, actDur, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, isBackupDancer: false);
                TsundereSpeechHud.Say(_heroGo.transform, TsundereTrigger.QuestCallInterrupt, TsundereMood.JealousTantrum, GetHeroScale(), force: true, duration: actDur);
            }
        }

        private static void EnterHighCurlJumpChapter(ChapterSpec ch)
        {
            _activeStageDist = 2.85f;
            EnsureHeroReady(_activeStageDist, 0f, FaceCameraRotation());
            if (_heroGo == null) return;

            TsundereChoreography.Stop(_heroGo);
            if (_heroBeh != null)
            {
                _heroBeh.SetShowcaseMood(TsundereMood.SecretDere, ch.Duration + 0.5f);
                _heroBeh.SetFaceOverride(TsundereFaceExpr.Elated, ch.Duration);
            }

            TsundereEmoteProps.Show(_heroGo.transform, TsundereEmoteKind.FloatingHearts, ch.Duration - 0.1f, GetHeroScale());
            PlayAndLogSlimeAudio(_heroGo, ch.PrimarySoundId, ch.PrimaryVolume, ch.TitleRu, ch.Duration);

            Rigidbody rb = _heroGo.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (rb.isKinematic) rb.isKinematic = false;
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = new Vector3(0f, 5.65f, 0f);
                    rb.angularVelocity = Vector3.zero;
                }
            }
            try { TsundereCurlPhysics.TriggerBounce(_heroGo, 1.45f, 1.0f); } catch { }
            TsundereSpeechHud.Say(_heroGo.transform, TsundereTrigger.DereGift, TsundereMood.SecretDere, GetHeroScale(), force: true, duration: ch.Duration - 0.1f);
        }

        private static void EnterTabbyLargoChapter(ChapterSpec ch)
        {
            _activeStageDist = 3.45f;
            if (_heroGo != null && _heroGo.activeSelf)
            {
                TsundereChoreography.Stop(_heroGo);
                TsundereAudioPlayer.StopOnSlime(_heroGo);
                _heroGo.SetActive(false);
            }

            SlimeDefinition largoDef = FindTabbyTsundereLargo();
            if (largoDef == null)
            {
                // Fallback to hero if Largo definition was disabled
                EnsureHeroReady(StageDistanceDefault, 0f, FaceCameraRotation());
                return;
            }

            _largoGo = SpawnStageSlime(largoDef, GetStagePoint(_activeStageDist, 0f), FaceCameraRotation());
            if (_largoGo == null) return;

            SlimeEmotions emo = _largoGo.GetComponent<SlimeEmotions>();
            if (emo != null)
            {
                try { emo.Set(SlimeEmotions.Emotion.HUNGER, 0.25f); } catch { }
            }

            TsundereSlimeBehaviour largoBeh = _largoGo.GetComponent<TsundereSlimeBehaviour>();
            float largoScale = largoBeh != null ? largoBeh.Scale : 2.0f;
            if (largoBeh != null)
            {
                largoBeh.RefreshSquashWobble(clearAndRescan: true);
                largoBeh.SetShowcaseMood(TsundereMood.FlusteredBlush, ch.Duration + 0.5f);
            }

            PlayAndLogSlimeAudio(_largoGo, ch.PrimarySoundId, ch.PrimaryVolume, ch.TitleRu, 1.65f);
            TsundereChoreography.Perform(_largoGo, TsundereActStyle.YameteShiver, 1.50f, TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, isBackupDancer: false);
            try { TsundereCurlPhysics.TriggerBounce(_largoGo, 1.15f, 0.85f); } catch { }
            TsundereSpeechHud.Say(_largoGo.transform, TsundereTrigger.LargoGrowShock, TsundereMood.FlusteredBlush, largoScale, force: true, duration: ch.Duration - 0.1f);
        }

        private static void TickChapterSubCues(ChapterSpec ch, float chapterElapsed)
        {
            switch (ch.Mode)
            {
                case SpecialMode.MinecraftEat:
                    {
                        // Match StepMinecraftChomp: chomps every 0.26s up to chompEnd (1.65 - 0.24 = 1.41s), then burp at 1.41s
                        while (_mcNextChompStep < 6 && _mcNextChompStep * 0.26f < 1.41f && chapterElapsed >= _mcNextChompStep * 0.26f)
                        {
                            string chompId = TsundereSoundCatalog.PickMinecraftChompId(_mcNextChompStep);
                            RecordAudioEvent(chompId, 0.90f, ch.TitleRu, 0.25f, interruptPrevious: false);
                            _mcNextChompStep++;
                        }

                        if (!_subCueB && chapterElapsed >= 0.65f)
                        {
                            _subCueB = true;
                            DespawnChapterProps(); // Cuberry consumed mid-chomp!
                        }

                        if (!_mcBurpLogged && chapterElapsed >= 1.41f)
                        {
                            _mcBurpLogged = true;
                            RecordAudioEvent(TsundereSoundCatalog.IdMinecraftBurp, 0.88f, ch.TitleRu, 0.36f, interruptPrevious: false);
                        }

                        if (!_subCueA && chapterElapsed >= 1.72f && _heroGo != null)
                        {
                            _subCueA = true;
                            if (_heroBeh != null)
                                _heroBeh.SetShowcaseMood(TsundereMood.FlusteredBlush, 1.8f);
                            TsundereEmoteProps.Show(_heroGo.transform, TsundereEmoteKind.FloatingHearts, 1.4f, GetHeroScale());
                            PlayAndLogSlimeAudio(_heroGo, TsundereVisuals.SfxBlushSteam, 0.82f, ch.TitleRu, ch.Duration - chapterElapsed);
                            TsundereSpeechHud.Say(_heroGo.transform, TsundereTrigger.FedFavorite, TsundereMood.FlusteredBlush, GetHeroScale(), force: true, duration: 1.45f);
                        }
                        break;
                    }

                case SpecialMode.CarrotWrongFood:
                    {
                        // At ~1.05s into PickyFoodKick, flick the physical Carrot away!
                        if (!_subCueA && chapterElapsed >= 1.05f)
                        {
                            _subCueA = true;
                            if (_carrotGo != null)
                            {
                                Rigidbody cRb = _carrotGo.GetComponent<Rigidbody>();
                                if (cRb != null && !cRb.isKinematic)
                                {
                                    Vector3 kickDir = (-_stageForward * 0.5f + _stageRight * 0.85f).normalized;
                                    cRb.linearVelocity = kickDir * 5.2f + Vector3.up * 2.6f;
                                    cRb.angularVelocity = new Vector3(4f, 9f, 3f);
                                }
                            }
                            if (_heroGo != null)
                            {
                                PlayAndLogSlimeAudio(_heroGo, TsundereVisuals.SfxHmph, 0.85f, ch.TitleRu, ch.Duration - chapterElapsed);
                            }
                        }
                        break;
                    }

                case SpecialMode.SleepyStartle:
                    {
                        // At ~60% of 2.9s SleepyHeadNod (~1.74s), she startles awake with "Ah!"
                        if (!_subCueA && chapterElapsed >= 1.74f && _heroGo != null)
                        {
                            _subCueA = true;
                            PlayAndLogSlimeAudio(_heroGo, TsundereSoundCatalog.IdAnimeAh, 0.86f, ch.TitleRu, ch.Duration - chapterElapsed);
                        }
                        break;
                    }

                case SpecialMode.HighCurlJumpGift:
                    {
                        // After landing & spring curl bounces (~1.62s), toss a Heart-Crystal TsunderePlort toward Beatrix
                        if (!_subCueA && chapterElapsed >= 1.62f && _heroGo != null)
                        {
                            _subCueA = true;
                            TossShowcaseGiftPlort(_heroGo.transform.position);
                            PlayAndLogSlimeAudio(_heroGo, TsundereVisuals.SfxDerePurr, 0.88f, ch.TitleRu, ch.Duration - chapterElapsed);
                        }
                        break;
                    }

                case SpecialMode.TabbyLargoFinale:
                    {
                        // At 1.62s, launch the 2.0x Tabby-Tsundere Largo into a vertical hop showcasing Largo 9-bone curl bounce
                        if (!_subCueA && chapterElapsed >= 1.62f && _largoGo != null)
                        {
                            _subCueA = true;
                            TsundereChoreography.Stop(_largoGo);
                            TsundereSlimeBehaviour largoBeh = _largoGo.GetComponent<TsundereSlimeBehaviour>();
                            if (largoBeh != null)
                                largoBeh.SetFaceOverride(TsundereFaceExpr.Elated, 1.8f);

                            Rigidbody lRb = _largoGo.GetComponent<Rigidbody>();
                            if (lRb != null)
                            {
                                if (lRb.isKinematic) lRb.isKinematic = false;
                                if (!lRb.isKinematic)
                                {
                                    lRb.linearVelocity = new Vector3(0f, 4.95f, 0f);
                                    lRb.angularVelocity = Vector3.zero;
                                }
                            }
                            try { TsundereCurlPhysics.TriggerBounce(_largoGo, 1.35f, 0.95f); } catch { }
                            TsundereEmoteProps.Show(_largoGo.transform, TsundereEmoteKind.FloatingHearts, 1.6f, largoBeh != null ? largoBeh.Scale : 2.0f);
                            PlayAndLogSlimeAudio(_largoGo, TsundereSoundCatalog.IdNyaa, 0.92f, ch.TitleRu, ch.Duration - chapterElapsed);
                        }
                        break;
                    }
            }
        }

        private static void ExitCurrentChapter(ChapterSpec ch)
        {
            if (_heroBeh != null)
                _heroBeh.SetFaceOverride(TsundereFaceExpr.Auto, 0f);

            if (ch.Mode == SpecialMode.BackupIdolTrio)
            {
                DespawnExtraActor(ref _backupLeftGo);
                DespawnExtraActor(ref _backupRightGo);
            }
            else if (ch.Mode == SpecialMode.TwinRivalry)
            {
                DespawnExtraActor(ref _rivalGo);
            }
            else if (ch.Mode == SpecialMode.VacpackQuestCall)
            {
                TsundereInventoryChat.Clear();
                if (_addedToVacpack > 0 && TsundereMod.SlimeDef != null)
                {
                    VacPack.Take(TsundereMod.SlimeDef, _addedToVacpack);
                    _addedToVacpack = 0;
                }
            }
            else if (ch.Mode == SpecialMode.TabbyLargoFinale)
            {
                DespawnExtraActor(ref _largoGo);
            }

            DespawnChapterProps();
        }

        // ------------------------------------------------------------------ Stage, Actors & Physics Helpers

        private static void EnsureDaylightStage()
        {
            try
            {
                SceneContext sc = SceneContext.Instance;
                if (sc != null)
                {
                    TimeDirector td = sc.TimeDirector;
                    if (td != null)
                    {
                        td.FastForwardTo(td.GetNextHour(11.2f));
                    }
                }
            }
            catch { }
        }

        private static void ComputeStageTransform()
        {
            _stageOriginPlayerPos = World.PlayerPos;
            Camera cam = Camera.main;

            Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward;
            Vector3 flatFwd = new Vector3(fwd.x, 0f, fwd.z);
            if (flatFwd.sqrMagnitude < 1e-4f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            _stageForward = flatFwd;
            _stageRight = Vector3.Cross(Vector3.up, flatFwd).normalized;
            _stagePos = GetStagePoint(StageDistanceDefault, 0f);
        }

        private static Vector3 GetStagePoint(float forwardDist, float rightOffset)
        {
            Camera cam = Camera.main;
            Vector3 baseOrigin = cam != null
                ? new Vector3(cam.transform.position.x, World.PlayerPos.y, cam.transform.position.z)
                : World.PlayerPos;

            Vector3 candidate = baseOrigin + _stageForward * forwardDist + _stageRight * rightOffset;
            if (World.GroundBelow(candidate + Vector3.up * 2.6f, out RaycastHit hit, 8.0f))
            {
                candidate.y = hit.point.y + 0.03f;
            }
            else
            {
                candidate.y = World.PlayerPos.y + 0.04f;
            }
            return candidate;
        }

        private static Quaternion FaceCameraRotation()
        {
            return Quaternion.LookRotation(-_stageForward, Vector3.up);
        }

        private static void ClearWildClutterFromStage()
        {
            try
            {
                Vector3 center = GetStagePoint(StageDistanceDefault, 0f);
                Vector3 aside = center - _stageForward * 4.5f + _stageRight * 4.2f;
                foreach (IdentifiableActor ia in World.ActorsNear(center, 2.5f))
                {
                    if (ia == null) continue;
                    GameObject go = ia.gameObject;
                    if (go == null || IsOwnedShowcaseActor(go)) continue;
                    Rigidbody rb = go.GetComponent<Rigidbody>();
                    if (rb != null && !rb.isKinematic)
                    {
                        rb.position = aside + Vector3.up * 0.4f;
                        rb.linearVelocity = Vector3.zero;
                    }
                    go.transform.position = aside + Vector3.up * 0.4f;
                }
            }
            catch { }
        }

        private static bool IsOwnedShowcaseActor(GameObject go)
        {
            if (go == null) return false;
            IntPtr p = go.Pointer;
            for (int i = 0; i < StageActors.Count; i++)
            {
                GameObject s = StageActors[i];
                if (s != null && s.Pointer == p) return true;
            }
            return false;
        }

        private static GameObject SpawnStageSlime(IdentifiableType def, Vector3 pos, Quaternion rot)
        {
            if (def == null) return null;
            GameObject go = World.Spawn(def, pos, rot);
            if (go == null) return null;

            StageActors.Add(go);
            Movement.TakeOver(go, _ => { });

            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (rb.isKinematic) rb.isKinematic = false;
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
            }

            SlimeEmotions emo = go.GetComponent<SlimeEmotions>();
            if (emo != null)
            {
                try
                {
                    emo.Set(SlimeEmotions.Emotion.HUNGER, 0.25f);
                    emo.Set(SlimeEmotions.Emotion.AGITATION, 0.05f);
                    emo.Set(SlimeEmotions.Emotion.FEAR, 0.0f);
                }
                catch { }
            }

            return go;
        }

        private static void EnsureHeroReady(float forwardDist, float rightOffset, Quaternion rot)
        {
            Vector3 targetPos = GetStagePoint(forwardDist, rightOffset);

            if (_heroGo == null)
            {
                _heroGo = SpawnStageSlime(TsundereMod.SlimeDef, targetPos, rot);
                _heroBeh = _heroGo != null ? _heroGo.GetComponent<TsundereSlimeBehaviour>() : null;
                return;
            }

            if (!_heroGo.activeSelf)
                _heroGo.SetActive(true);

            TsundereChoreography.Stop(_heroGo);
            TsundereEmoteProps.ClearOn(_heroGo.transform);
            Movement.TakeOver(_heroGo, _ => { });

            Rigidbody rb = _heroGo.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (rb.isKinematic) rb.isKinematic = false;
                rb.position = targetPos;
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
            }

            _heroGo.transform.position = targetPos;
            _heroGo.transform.rotation = rot;
        }

        private static void KeepStageActorsLeashed(ChapterSpec ch)
        {
            if (ch.Mode == SpecialMode.TabbyLargoFinale)
            {
                LeashActorXZ(_largoGo, GetStagePoint(_activeStageDist, 0f), 0.45f);
                return;
            }

            if (ch.Mode == SpecialMode.TwinRivalry)
            {
                LeashActorXZ(_heroGo, GetStagePoint(_activeStageDist, -0.56f), 0.35f);
                LeashActorXZ(_rivalGo, GetStagePoint(_activeStageDist, 0.56f), 0.35f);
                return;
            }

            LeashActorXZ(_heroGo, GetStagePoint(_activeStageDist, 0f), 0.42f);
            if (ch.Mode == SpecialMode.BackupIdolTrio)
            {
                LeashActorXZ(_backupLeftGo, GetStagePoint(_activeStageDist + 0.18f, -1.05f), 0.36f);
                LeashActorXZ(_backupRightGo, GetStagePoint(_activeStageDist + 0.18f, 1.05f), 0.36f);
            }
        }

        private static void LeashActorXZ(GameObject go, Vector3 anchor, float maxDrift)
        {
            if (go == null || !go.activeInHierarchy) return;
            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb == null || rb.isKinematic) return;

            Vector3 pos = go.transform.position;
            Vector3 horizOffset = new Vector3(pos.x - anchor.x, 0f, pos.z - anchor.z);
            float dist = horizOffset.magnitude;
            if (dist <= maxDrift) return;

            Vector3 pullDir = -horizOffset / dist;
            Vector3 vel = rb.linearVelocity;
            Vector3 pullVel = pullDir * Mathf.Min(3.5f, (dist - maxDrift) * 5.5f);
            rb.linearVelocity = new Vector3(pullVel.x, vel.y, pullVel.z);
        }

        private static void TossShowcaseGiftPlort(Vector3 fromPos)
        {
            IdentifiableType plortType = TsundereMod.PlortType;
            if (plortType == null) return;

            Vector3 spawnPos = fromPos - _stageForward * 0.42f + Vector3.up * 0.65f;
            GameObject plortGo = World.Spawn(plortType, spawnPos);
            if (plortGo == null) return;

            ChapterProps.Add(plortGo);
            Rigidbody pRb = plortGo.GetComponent<Rigidbody>();
            if (pRb != null && !pRb.isKinematic)
            {
                Vector3 vel = -_stageForward * 1.65f + _stageRight * 0.22f + Vector3.up * 3.15f;
                pRb.linearVelocity = vel;
                pRb.angularVelocity = new Vector3(1.8f, 5.4f, 1.1f);
            }
        }

        private static SlimeDefinition FindTabbyTsundereLargo()
        {
            if (TsundereMod.SlimeDef == null) return null;
            IdentifiableType found = Idents.Find("Tabby");
            SlimeDefinition partner = found != null ? found.TryCast<SlimeDefinition>() : null;
            if (partner == null)
            {
                foreach (SlimeDefinition d in Resources.FindObjectsOfTypeAll<SlimeDefinition>())
                {
                    if (d == null || d.IsLargo || string.IsNullOrEmpty(d.name)) continue;
                    if (d.name.IndexOf("Tabby", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        partner = d;
                        break;
                    }
                }
            }
            return partner != null ? Largos.Find(TsundereMod.SlimeDef, partner) : null;
        }

        private static float GetHeroScale()
        {
            return _heroBeh != null ? Mathf.Max(0.75f, _heroBeh.Scale) : 1.0f;
        }

        private static void ShowChapterBubble(Transform target, ChapterSpec ch, float scale)
        {
            if (target == null) return;
            float dur = Mathf.Max(2.2f, ch.Duration - 0.18f);

            if (ch.UseSoundCaption && !string.IsNullOrEmpty(ch.PrimarySoundId))
            {
                TsundereSoundEntry entry = TsundereSoundCatalog.Get(ch.PrimarySoundId);
                if (entry != null && !string.IsNullOrEmpty(entry.CaptionRu))
                {
                    TsundereSpeechHud.SayText(target, entry.CaptionRu, ch.Mood, scale, force: true, duration: dur);
                    return;
                }
            }

            TsundereSpeechHud.Say(target, ch.Trigger, ch.Mood, scale, force: true, duration: dur);
        }

        private static void DespawnExtraActor(ref GameObject actorGo)
        {
            if (actorGo == null) return;
            GameObject go = actorGo;
            actorGo = null;
            try { Movement.Release(go); } catch { }
            try { TsundereChoreography.Stop(go); } catch { }
            try { TsundereAudioPlayer.StopOnSlime(go); } catch { }
            try { TsundereCurlPhysics.Detach(go); } catch { }
            StageActors.Remove(go);
            World.Despawn(go, "TsundereSlime.Showcase");
        }

        private static void DespawnChapterProps()
        {
            _carrotGo = null;
            for (int i = ChapterProps.Count - 1; i >= 0; i--)
            {
                GameObject p = ChapterProps[i];
                if (p != null)
                {
                    try { World.Despawn(p, "TsundereSlime.ShowcaseProp"); } catch { }
                }
            }
            ChapterProps.Clear();
        }

        private static void StopInternal(bool completed)
        {
            bool wasActive = _active;
            _active = false;
            _suppressAutoSpawn = false;
            _lastState = completed ? "done" : (wasActive ? "stopped" : _lastState);

            if (wasActive)
            {
                float finalOffset = Mathf.Max(0f, Time.unscaledTime - _startUnscaledTime);
                ClampOpenAudioEvent(finalOffset);
                WriteTimelineJson(completed ? "done" : "stopped");
            }

            SetBannerVisible(false);

            try { TsundereAudioPlayer.StopAll(); } catch { }
            try { TsundereChoreography.ClearAll(); } catch { }
            try { TsundereEmoteProps.ClearAll(); } catch { }
            try { TsundereInventoryChat.Clear(); } catch { }
            try { TsundereSpeechHud.Clear(); } catch { }

            if (_addedToVacpack > 0 && TsundereMod.SlimeDef != null)
            {
                try { VacPack.Take(TsundereMod.SlimeDef, _addedToVacpack); } catch { }
                _addedToVacpack = 0;
            }

            DespawnChapterProps();

            _heroBeh = null;
            _heroGo = null;
            _rivalGo = null;
            _backupLeftGo = null;
            _backupRightGo = null;
            _largoGo = null;

            for (int i = StageActors.Count - 1; i >= 0; i--)
            {
                GameObject go = StageActors[i];
                if (go == null) continue;
                try
                {
                    if (!go.activeSelf) go.SetActive(true);
                    Movement.Release(go);
                    TsundereCurlPhysics.Detach(go);
                    World.Despawn(go, "TsundereSlime.ShowcaseEnd");
                }
                catch { }
            }
            StageActors.Clear();

            if (_hidVacForShowcase)
            {
                _hidVacForShowcase = false;
                try { TsundereDevCmd.RestoreVac(); } catch { }
            }

            if (wasActive && TsundereMod.Log != null)
            {
                TsundereMod.Log.Msg(string.Format(
                    CultureInfo.InvariantCulture,
                    "[Showcase] {0}: {1} chapters, {2} audio events -> {3}",
                    completed ? "Completed" : "Stopped",
                    ChapterRecords.Count,
                    AudioEvents.Count,
                    TimelinePath));
            }
        }

        // ------------------------------------------------------------------ Audio Playback & JSON Timeline

        private static void PlayAndLogSlimeAudio(GameObject targetGo, string soundId, float fallbackVolume, string chapterTitle, float maxDurSec)
        {
            if (targetGo == null || string.IsNullOrEmpty(soundId)) return;

            float vol = fallbackVolume;
            TsundereSoundEntry entry = TsundereSoundCatalog.Get(soundId);
            if (entry != null && entry.Volume > 0.05f)
                vol = entry.Volume;

            bool played = TsundereAudioPlayer.PlayOnSlime(targetGo, soundId, interruptCurrent: true, pitchJitter: 0.0f);
            if (!played)
            {
                played = TsundereAudioPlayer.PlayClose2D(soundId, vol, interruptCurrent: true);
            }

            if (played || TsundereMod.HasEmbeddedWav(soundId))
            {
                RecordAudioEvent(soundId, vol, chapterTitle, maxDurSec, interruptPrevious: true);
            }
        }

        private static void RecordAudioEvent(string soundId, float volume, string chapterTitle, float maxDurSec, bool interruptPrevious = true)
        {
            if (string.IsNullOrEmpty(soundId)) return;
            float offset = Mathf.Max(0f, Time.unscaledTime - _startUnscaledTime);
            if (interruptPrevious)
            {
                ClampOpenAudioEvent(offset);
            }

            float effectiveVol = Mathf.Clamp(volume * Mathf.Clamp01(TsundereAudioPlayer.MasterVolume), 0.05f, 1.0f);
            AudioEvents.Add(new AudioTimelineEvent
            {
                TimeOffsetSec = offset,
                MaxDurationSec = Mathf.Max(0.15f, maxDurSec),
                SoundId = soundId,
                Volume = effectiveVol,
                ChapterIndex = _chapterIdx >= 0 && _chapterIdx < Chapters.Count ? Chapters[_chapterIdx].Number : 0,
                ChapterTitle = chapterTitle != null ? chapterTitle : ""
            });
        }

        private static void ClampOpenAudioEvent(float cutoffOffsetSec)
        {
            if (AudioEvents.Count == 0) return;
            AudioTimelineEvent prev = AudioEvents[AudioEvents.Count - 1];
            float elapsed = cutoffOffsetSec - prev.TimeOffsetSec;
            if (elapsed > 0.05f && elapsed < prev.MaxDurationSec)
            {
                prev.MaxDurationSec = elapsed;
            }
        }

        private static void WriteTimelineJson(string state)
        {
            try
            {
                float totalElapsed = Mathf.Max(0f, Time.unscaledTime - _startUnscaledTime);
                StringBuilder sb = new StringBuilder(8192);
                sb.Append("{\n");
                sb.AppendFormat(CultureInfo.InvariantCulture, "  \"state\": \"{0}\",\n", JsonEscape(state));
                sb.AppendFormat(CultureInfo.InvariantCulture, "  \"totalChapters\": {0},\n", Chapters.Count);
                sb.AppendFormat(CultureInfo.InvariantCulture, "  \"completedChapters\": {0},\n",
                    string.Equals(state, "done", StringComparison.Ordinal) ? Chapters.Count : ChapterRecords.Count);
                sb.AppendFormat(CultureInfo.InvariantCulture, "  \"durationSec\": {0:0.000},\n", totalElapsed);

                sb.Append("  \"chapters\": [\n");
                for (int i = 0; i < ChapterRecords.Count; i++)
                {
                    ChapterTimelineRecord c = ChapterRecords[i];
                    sb.Append("    { ");
                    sb.AppendFormat(CultureInfo.InvariantCulture, "\"index\": {0}, ", c.Index);
                    sb.AppendFormat(CultureInfo.InvariantCulture, "\"startOffsetSec\": {0:0.000}, ", c.StartOffsetSec);
                    sb.AppendFormat(CultureInfo.InvariantCulture, "\"durationSec\": {0:0.000}, ", c.DurationSec);
                    sb.AppendFormat(CultureInfo.InvariantCulture, "\"actStyle\": \"{0}\", ", JsonEscape(c.ActStyle));
                    sb.AppendFormat(CultureInfo.InvariantCulture, "\"title\": \"{0}\", ", JsonEscape(c.Title));
                    sb.AppendFormat(CultureInfo.InvariantCulture, "\"subtitle\": \"{0}\"", JsonEscape(c.Subtitle));
                    sb.Append(i + 1 < ChapterRecords.Count ? " },\n" : " }\n");
                }
                sb.Append("  ],\n");

                WriteAudioEventsArray(sb, "events", trailingComma: true);
                WriteAudioEventsArray(sb, "audioEvents", trailingComma: false);
                sb.Append("}\n");

                File.WriteAllText(TimelinePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.showcase.json", "WriteTimelineJson failed: " + e.Message);
            }
        }

        private static void WriteAudioEventsArray(StringBuilder sb, string key, bool trailingComma)
        {
            sb.AppendFormat("  \"{0}\": [\n", key);
            for (int i = 0; i < AudioEvents.Count; i++)
            {
                AudioTimelineEvent ev = AudioEvents[i];
                sb.Append("    { ");
                sb.AppendFormat(CultureInfo.InvariantCulture, "\"timeOffsetSec\": {0:0.000}, ", ev.TimeOffsetSec);
                sb.AppendFormat(CultureInfo.InvariantCulture, "\"soundId\": \"{0}\", ", JsonEscape(ev.SoundId));
                sb.AppendFormat(CultureInfo.InvariantCulture, "\"volume\": {0:0.000}, ", ev.Volume);
                sb.AppendFormat(CultureInfo.InvariantCulture, "\"chapterTitle\": \"{0}\", ", JsonEscape(ev.ChapterTitle));
                sb.AppendFormat(CultureInfo.InvariantCulture, "\"chapterIndex\": {0}, ", ev.ChapterIndex);
                sb.AppendFormat(CultureInfo.InvariantCulture, "\"maxDurationSec\": {0:0.000}", ev.MaxDurationSec);
                sb.Append(i + 1 < AudioEvents.Count ? " },\n" : " }\n");
            }
            sb.Append(trailingComma ? "  ],\n" : "  ]\n");
        }

        private static string JsonEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ Top-Center ScreenSpaceOverlay Russian Cinema Banner

        private static void EnsureBannerBuilt()
        {
            if (_canvasGo != null && _bannerGo != null) return;

            try
            {
                GameObject stray = GameObject.Find(CanvasName);
                if (stray != null) Object.Destroy(stray);

                _canvasGo = new GameObject(CanvasName);
                Object.DontDestroyOnLoad(_canvasGo);
                _canvasGo.hideFlags = HideFlags.HideAndDontSave;

                Canvas canvas = _canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 108;

                CanvasScaler scaler = _canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;

                _bannerGo = new GameObject("ShowcaseCinemaBanner");
                RectTransform bannerRt = _bannerGo.AddComponent<RectTransform>();
                _bannerGo.transform.SetParent(_canvasGo.transform, false);
                bannerRt.anchorMin = new Vector2(0.5f, 1f);
                bannerRt.anchorMax = new Vector2(0.5f, 1f);
                bannerRt.pivot = new Vector2(0.5f, 1f);
                bannerRt.anchoredPosition = new Vector2(0f, -18f);
                bannerRt.sizeDelta = new Vector2(BannerWidth, BannerHeight);

                _bannerGroup = _bannerGo.AddComponent<CanvasGroup>();
                _bannerGroup.alpha = 1f;
                _bannerGroup.blocksRaycasts = false;
                _bannerGroup.interactable = false;

                // Soft drop shadow
                GameObject shadowGo = new GameObject("Shadow");
                RectTransform shadowRt = shadowGo.AddComponent<RectTransform>();
                shadowGo.transform.SetParent(_bannerGo.transform, false);
                StretchFill(shadowRt, -8f, -8f, -5f, -10f);
                Image shadowImg = shadowGo.AddComponent<Image>();
                shadowImg.sprite = GetShadowSprite();
                shadowImg.type = Image.Type.Sliced;
                shadowImg.color = new Color(0.03f, 0.01f, 0.04f, 0.64f);
                shadowImg.raycastTarget = false;

                // Sakura pink border
                GameObject borderGo = new GameObject("Border");
                RectTransform borderRt = borderGo.AddComponent<RectTransform>();
                borderGo.transform.SetParent(_bannerGo.transform, false);
                StretchFill(borderRt, 0f, 0f, 0f, 0f);
                Image borderImg = borderGo.AddComponent<Image>();
                borderImg.sprite = GetCardSprite();
                borderImg.type = Image.Type.Sliced;
                borderImg.color = new Color(1.00f, 0.44f, 0.68f, 0.96f);
                borderImg.raycastTarget = false;

                // Deep berry-velvet fill
                GameObject fillGo = new GameObject("Fill");
                RectTransform fillRt = fillGo.AddComponent<RectTransform>();
                fillGo.transform.SetParent(_bannerGo.transform, false);
                StretchFill(fillRt, BannerBorder, BannerBorder, BannerBorder, BannerBorder);
                Image fillImg = fillGo.AddComponent<Image>();
                fillImg.sprite = GetCardSprite();
                fillImg.type = Image.Type.Sliced;
                fillImg.color = new Color(0.10f, 0.035f, 0.085f, 0.93f);
                fillImg.raycastTarget = false;

                // Left mini-portrait emblem
                GameObject ringGo = new GameObject("PortraitRing");
                RectTransform ringRt = ringGo.AddComponent<RectTransform>();
                ringGo.transform.SetParent(_bannerGo.transform, false);
                ringRt.anchorMin = new Vector2(0f, 0.5f);
                ringRt.anchorMax = new Vector2(0f, 0.5f);
                ringRt.pivot = new Vector2(0.5f, 0.5f);
                ringRt.anchoredPosition = new Vector2(52f, 2f);
                ringRt.sizeDelta = new Vector2(62f, 62f);
                Image ringImg = ringGo.AddComponent<Image>();
                ringImg.sprite = GetCircleSprite();
                ringImg.type = Image.Type.Simple;
                ringImg.color = new Color(1.00f, 0.48f, 0.72f, 0.96f);
                ringImg.raycastTarget = false;

                GameObject ringBgGo = new GameObject("PortraitBg");
                RectTransform ringBgRt = ringBgGo.AddComponent<RectTransform>();
                ringBgGo.transform.SetParent(ringGo.transform, false);
                ringBgRt.anchorMin = new Vector2(0.5f, 0.5f);
                ringBgRt.anchorMax = new Vector2(0.5f, 0.5f);
                ringBgRt.pivot = new Vector2(0.5f, 0.5f);
                ringBgRt.anchoredPosition = Vector2.zero;
                ringBgRt.sizeDelta = new Vector2(56f, 56f);
                Image ringBgImg = ringBgGo.AddComponent<Image>();
                ringBgImg.sprite = GetCircleSprite();
                ringBgImg.type = Image.Type.Simple;
                ringBgImg.color = new Color(0.20f, 0.06f, 0.15f, 0.98f);
                ringBgImg.raycastTarget = false;

                GameObject iconGo = new GameObject("PortraitIcon");
                RectTransform iconRt = iconGo.AddComponent<RectTransform>();
                iconGo.transform.SetParent(ringGo.transform, false);
                iconRt.anchorMin = new Vector2(0.5f, 0.5f);
                iconRt.anchorMax = new Vector2(0.5f, 0.5f);
                iconRt.pivot = new Vector2(0.5f, 0.5f);
                iconRt.anchoredPosition = Vector2.zero;
                iconRt.sizeDelta = new Vector2(52f, 52f);
                _portraitImg = iconGo.AddComponent<Image>();
                _portraitImg.sprite = GetPortraitSprite();
                _portraitImg.preserveAspect = true;
                _portraitImg.raycastTarget = false;

                // Line 1: Демонстрация Цундере-слайма • XX/28
                _headerText = CreateBannerLabel("Header", new Vector2(102f, -15f), new Vector2(BannerWidth - 126f, 22f),
                    15.5f, FontStyles.Bold, new Color(1.00f, 0.72f, 0.86f, 1.00f));

                // Line 2: Animation / Reaction Title
                _titleText = CreateBannerLabel("Title", new Vector2(102f, -40f), new Vector2(BannerWidth - 126f, 30f),
                    21.0f, FontStyles.Bold, new Color(1.00f, 0.97f, 0.99f, 1.00f));

                // Line 3: Sound / Act Subtitle
                _subtitleText = CreateBannerLabel("Subtitle", new Vector2(102f, -73f), new Vector2(BannerWidth - 126f, 22f),
                    14.5f, FontStyles.Normal, new Color(0.92f, 0.76f, 0.85f, 0.96f));

                // Bottom progress bar track & fill
                GameObject trackGo = new GameObject("ProgressTrack");
                RectTransform trackRt = trackGo.AddComponent<RectTransform>();
                trackGo.transform.SetParent(_bannerGo.transform, false);
                trackRt.anchorMin = new Vector2(0f, 0f);
                trackRt.anchorMax = new Vector2(1f, 0f);
                trackRt.pivot = new Vector2(0.5f, 0f);
                trackRt.offsetMin = new Vector2(16f, 7f);
                trackRt.offsetMax = new Vector2(-16f, 11f);
                Image trackImg = trackGo.AddComponent<Image>();
                trackImg.color = new Color(1.00f, 0.50f, 0.72f, 0.20f);
                trackImg.raycastTarget = false;

                GameObject barGo = new GameObject("ProgressFill");
                _progressFillRt = barGo.AddComponent<RectTransform>();
                barGo.transform.SetParent(trackGo.transform, false);
                _progressFillRt.anchorMin = new Vector2(0f, 0f);
                _progressFillRt.anchorMax = new Vector2(0.01f, 1f);
                _progressFillRt.offsetMin = Vector2.zero;
                _progressFillRt.offsetMax = Vector2.zero;
                Image barImg = barGo.AddComponent<Image>();
                barImg.color = new Color(1.00f, 0.54f, 0.76f, 0.96f);
                barImg.raycastTarget = false;

                EnsureCyrillicFont();
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.showcase.ui", "TsundereShowcase UI build failed: " + e.Message);
            }
        }

        private static TextMeshProUGUI CreateBannerLabel(string name, Vector2 topLeftPos, Vector2 size, float fontSize, FontStyles style, Color color)
        {
            GameObject go = new GameObject(name);
            RectTransform rt = go.AddComponent<RectTransform>();
            go.transform.SetParent(_bannerGo.transform, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = topLeftPos;
            rt.sizeDelta = size;

            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            try { tmp.textWrappingMode = TextWrappingModes.NoWrap; } catch { }
            return tmp;
        }

        private static void UpdateBannerTexts(ChapterSpec ch)
        {
            EnsureCyrillicFont();
            string headerRaw = string.Format(
                CultureInfo.InvariantCulture,
                "Демонстрация Цундере-слайма \u2022 {0:00}/{1:00}",
                ch.Number,
                Chapters.Count);

            if (_headerText != null) _headerText.text = SanitizeForFont(_font, headerRaw);
            if (_titleText != null) _titleText.text = SanitizeForFont(_font, ch.TitleRu);
            if (_subtitleText != null) _subtitleText.text = SanitizeForFont(_font, ch.SubtitleRu);
        }

        private static void UpdateBannerVisuals(ChapterSpec ch, float chapterElapsed, float totalElapsed)
        {
            if (_bannerGroup != null)
            {
                float fadeIn = Mathf.Clamp01(chapterElapsed / 0.14f);
                _bannerGroup.alpha = 0.88f + 0.12f * fadeIn;
            }
            if (_progressFillRt != null && _totalPlannedDuration > 0.1f)
            {
                float pct = Mathf.Clamp01(totalElapsed / _totalPlannedDuration);
                _progressFillRt.anchorMax = new Vector2(Mathf.Max(0.01f, pct), 1f);
            }
        }

        private static void SetBannerVisible(bool visible)
        {
            if (_bannerGo != null && _bannerGo.activeSelf != visible)
                _bannerGo.SetActive(visible);
            if (_canvasGo != null && _canvasGo.activeSelf != visible)
                _canvasGo.SetActive(visible);
        }

        private static void EnsureCyrillicFont()
        {
            if (_font == null)
            {
                _font = FindBestCyrillicFont();
            }
            if (_font != null)
            {
                if (_headerText != null) _headerText.font = _font;
                if (_titleText != null) _titleText.font = _font;
                if (_subtitleText != null) _subtitleText.font = _font;
            }
        }

        private static TMP_FontAsset FindBestCyrillicFont()
        {
            const string probe = "ДемонстрацияЦундереСлайм";
            TMP_FontAsset best = null;
            int bestScore = int.MinValue;
            HashSet<IntPtr> seen = new HashSet<IntPtr>();

            try
            {
                foreach (TextMeshProUGUI tmp in Object.FindObjectsOfType<TextMeshProUGUI>())
                {
                    if (tmp == null) continue;
                    if (_canvasGo != null && tmp.transform.IsChildOf(_canvasGo.transform)) continue;
                    TMP_FontAsset f = tmp.font;
                    if (f == null || !seen.Add(f.Pointer)) continue;
                    int sc = ScoreFont(f, probe, 35);
                    if (sc > bestScore) { bestScore = sc; best = f; }
                }
            }
            catch { }

            try
            {
                foreach (TMP_FontAsset f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                {
                    if (f == null || !seen.Add(f.Pointer)) continue;
                    int sc = ScoreFont(f, probe, 0);
                    if (sc > bestScore) { bestScore = sc; best = f; }
                }
            }
            catch { }

            return best;
        }

        private static int ScoreFont(TMP_FontAsset f, string probe, int baseBonus)
        {
            if (f == null) return int.MinValue;
            int score = baseBonus;
            string n = f.name != null ? f.name : "";

            bool allOk = true;
            for (int i = 0; i < probe.Length; i++)
            {
                bool has = false;
                try { has = f.HasCharacter(probe[i], true, false); } catch { }
                if (!has) { allOk = false; break; }
            }
            if (allOk) score += 140;

            if (n.IndexOf("Lexend", StringComparison.OrdinalIgnoreCase) >= 0) score += 28;
            else if (n.IndexOf("Mikado", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("Noto", StringComparison.OrdinalIgnoreCase) >= 0) score += 18;

            if (n.IndexOf("Icon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Sprite", StringComparison.OrdinalIgnoreCase) >= 0)
                score -= 95;

            return score;
        }

        private static string SanitizeForFont(TMP_FontAsset font, string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (font == null) return text;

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
                    sb = new StringBuilder(text.Length + 4);
                    sb.Append(text, 0, i);
                }

                switch (ch)
                {
                    case '\u2022':
                        sb.Append('|');
                        break;
                    case '\u2014':
                    case '\u2013':
                        sb.Append('-');
                        break;
                    default:
                        sb.Append(' ');
                        break;
                }
            }
            return sb != null ? sb.ToString() : text;
        }

        private static void StretchFill(RectTransform rt, float left, float right, float top, float bottom)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        private static Sprite GetPortraitSprite()
        {
            if (_portraitSprite != null) return _portraitSprite;
            try { _portraitSprite = ModAssets.Of<TsundereMod>().Sprite("iconSlimeTsundere"); } catch { }
            return _portraitSprite;
        }

        private static Sprite GetCardSprite()
        {
            if (_cardSprite != null) return _cardSprite;
            _cardSprite = BuildRoundedRectSprite(64, 15f, 1.4f, out _cardTex);
            return _cardSprite;
        }

        private static Sprite GetShadowSprite()
        {
            if (_shadowSprite != null) return _shadowSprite;
            _shadowSprite = BuildRoundedRectSprite(64, 19f, 5.5f, out _shadowTex);
            return _shadowSprite;
        }

        private static Sprite GetCircleSprite()
        {
            if (_circleSprite != null) return _circleSprite;
            const int size = 64;
            _circleTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _circleTex.hideFlags = HideFlags.HideAndDontSave;
            Color32[] px = new Color32[size * size];
            float center = (size - 1) * 0.5f;
            float radius = size * 0.5f - 1.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                    float a = Mathf.Clamp01((radius - d) / 1.4f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            _circleTex.SetPixels32(px);
            _circleTex.Apply(false, false);
            _circleSprite = Sprite.Create(_circleTex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            _circleSprite.hideFlags = HideFlags.HideAndDontSave;
            return _circleSprite;
        }

        private static Sprite BuildRoundedRectSprite(int size, float radius, float softness, out Texture2D tex)
        {
            tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32[] px = new Color32[size * size];
            float half = size * 0.5f;
            float inner = half - radius - softness * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - half) - inner);
                    float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - half) - inner);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01((radius - dist) / Mathf.Max(0.8f, softness));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, false);
            int slice = Mathf.Clamp(Mathf.CeilToInt(radius + softness), 6, size / 2 - 2);
            Sprite sp = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(slice, slice, slice, slice));
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        // ------------------------------------------------------------------ 28-Chapter Master Program (~88.2s)

        private static List<ChapterSpec> BuildChapters()
        {
            return new List<ChapterSpec>(28)
            {
                // 01: TalkBounce (Act 1)
                MakeChapter(1, 3.10f,
                    "Приветствие и японская озвучка ElevenLabs",
                    "Хореография: TalkBounce  |  Голос: snd_el_jp_ohayo",
                    TsundereActStyle.TalkBounce, TsundereMood.ProudTsun, TsundereFaceExpr.Happy, TsundereEmoteKind.FloatingHearts,
                    TsundereTrigger.BeatrixArrive, false, TsundereElevenVoicePack.IdJpOhayo, 0.90f),

                // 02: MinecraftChomp (Act 2)
                MakeChapter(2, 3.20f,
                    "Поедание любимой кубнички в стиле Minecraft",
                    "Хореография: MinecraftChomp  |  Звук: snd_mc_eat_1..3 + snd_mc_burp",
                    TsundereActStyle.MinecraftChomp, TsundereMood.FlusteredBlush, TsundereFaceExpr.Elated, TsundereEmoteKind.FoodCrumbs,
                    TsundereTrigger.FedFavorite, false, null, 0.90f, SpecialMode.MinecraftEat),

                // 03: IdolTsunDance (Act 3) + Backup-Dancer Idol Sync
                MakeChapter(3, 3.35f,
                    "Айдол-танец и синхронная подтанцовка трио",
                    "Хореография: IdolTsunDance (x3)  |  Песня: snd_tsun_song",
                    TsundereActStyle.IdolTsunDance, TsundereMood.FlusteredBlush, TsundereFaceExpr.Blush, TsundereEmoteKind.MusicNotes,
                    TsundereTrigger.HighTrustDere, true, TsundereSoundCatalog.IdTsunSong, 0.92f, SpecialMode.BackupIdolTrio),

                // 04: HairRuffleFix (Act 20) + MMB Pulse Wave Hair Ruffle
                MakeChapter(4, 3.10f,
                    "Импульсная волна вакпака (СКМ) и растрепанные локоны",
                    "Хореография: HairRuffleFix  |  Физика: TriggerRuffle + snd_meme_turbina",
                    TsundereActStyle.HairRuffleFix, TsundereMood.JealousTantrum, TsundereFaceExpr.Shock, TsundereEmoteKind.AngerVein,
                    TsundereTrigger.BeatrixPulse, false, "snd_meme_turbina", 0.84f, SpecialMode.PulseHairRuffle),

                // 05: PickyFoodKick (Act 21) + Carrot Wrong-Food Snub
                MakeChapter(5, 3.10f,
                    "Отказ от невкусной морковки и пинок с отворотом",
                    "Хореография: PickyFoodKick  |  Звук: snd_meme_wrong_buzzer",
                    TsundereActStyle.PickyFoodKick, TsundereMood.PoutTurnAway, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein,
                    TsundereTrigger.WrongFoodSnub, false, "snd_meme_wrong_buzzer", 0.88f, SpecialMode.CarrotWrongFood),

                // 06: DazzledShield (Act 22) + Flashlight Blind
                MakeChapter(6, 3.10f,
                    "Ослепление фонариком в упор и защита локонами",
                    "Хореография: DazzledShield  |  Звук: snd_meme_shocked",
                    TsundereActStyle.DazzledShield, TsundereMood.PoutTurnAway, TsundereFaceExpr.Blink, TsundereEmoteKind.AngerVein,
                    TsundereTrigger.FlashlightBlind, false, "snd_meme_shocked", 0.88f),

                // 07: SleepyHeadNod (Act 23) + Night Drowsy Startle
                MakeChapter(7, 3.20f,
                    "Сонное клевание носом и испуганное пробуждение",
                    "Хореография: SleepyHeadNod  |  Звук: snd_meme_brain_fart + snd_anime_ah",
                    TsundereActStyle.SleepyHeadNod, TsundereMood.FlusteredBlush, TsundereFaceExpr.Blink, TsundereEmoteKind.SweatDrop,
                    TsundereTrigger.NightDrowsy, false, "snd_meme_brain_fart", 0.84f, SpecialMode.SleepyStartle),

                // 08: CameraIdolPose (Act 24) + Photo Framing
                MakeChapter(8, 3.10f,
                    "Фотогеничная айдол-поза перед объективом камеры",
                    "Хореография: CameraIdolPose  |  Звук: snd_meme_mogged",
                    TsundereActStyle.CameraIdolPose, TsundereMood.FlusteredBlush, TsundereFaceExpr.Smug, TsundereEmoteKind.FloatingHearts,
                    TsundereTrigger.PhotoPose, false, "snd_meme_mogged", 0.88f),

                // 09: PhonkDriftSpin (Act 4)
                MakeChapter(9, 3.10f,
                    "Скоростной фонк-дрифт на вираже",
                    "Хореография: PhonkDriftSpin  |  Песня: snd_meme_max_verstappen",
                    TsundereActStyle.PhonkDriftSpin, TsundereMood.ProudTsun, TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes,
                    TsundereTrigger.Idle, true, "snd_meme_max_verstappen", 0.90f),

                // 10: ChekushkaFolkHop (Act 5)
                MakeChapter(10, 3.10f,
                    "Задорный народный присяд и пляска локонов",
                    "Хореография: ChekushkaFolkHop  |  Песня: snd_meme_chekushka",
                    TsundereActStyle.ChekushkaFolkHop, TsundereMood.ProudTsun, TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes,
                    TsundereTrigger.Idle, true, "snd_meme_chekushka", 0.85f),

                // 11: ElmoGodAscension (Act 6)
                MakeChapter(11, 3.20f,
                    "Вознесение над ранчо и парящие локоны",
                    "Хореография: ElmoGodAscension  |  Звук: snd_meme_elmo_god",
                    TsundereActStyle.ElmoGodAscension, TsundereMood.ProudTsun, TsundereFaceExpr.Smug, TsundereEmoteKind.FloatingHearts,
                    TsundereTrigger.Idle, true, "snd_meme_elmo_god", 0.88f),

                // 12: JoJoMenacingPose (Act 7)
                MakeChapter(12, 3.10f,
                    "Угрожающая поза ДжоДжо и аура превосходства",
                    "Хореография: JoJoMenacingPose  |  Звук: snd_anime_jojo",
                    TsundereActStyle.JoJoMenacingPose, TsundereMood.PoutTurnAway, TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes,
                    TsundereTrigger.BeatrixSpin, true, TsundereSoundCatalog.IdJoJo, 0.92f),

                // 13: EagleDiveScream (Act 8)
                MakeChapter(13, 3.10f,
                    "Прыжок орла и реакция на полет джетпака",
                    "Хореография: EagleDiveScream  |  Звук: snd_meme_zvuk_orla",
                    TsundereActStyle.EagleDiveScream, TsundereMood.JealousTantrum, TsundereFaceExpr.Shock, TsundereEmoteKind.AngerVein,
                    TsundereTrigger.BeatrixJetpack, false, "snd_meme_zvuk_orla", 0.88f),

                // 14: PanicZhenshchina (Act 9) + Tarr Panic
                MakeChapter(14, 3.10f,
                    "Паника при появлении Варра поблизости",
                    "Хореография: PanicZhenshchina  |  Звук: snd_meme_zhenshchina",
                    TsundereActStyle.PanicZhenshchina, TsundereMood.FlusteredBlush, TsundereFaceExpr.Cry, TsundereEmoteKind.SweatDrop,
                    TsundereTrigger.TarrPanic, false, "snd_meme_zhenshchina", 0.84f),

                // 15: BobuliatsiiaChaos (Act 10)
                MakeChapter(15, 3.10f,
                    "Хаотичный мем-рейв и желейный разнос",
                    "Хореография: BobuliatsiiaChaos  |  Песня: snd_meme_bobuliatsiia",
                    TsundereActStyle.BobuliatsiiaChaos, TsundereMood.ProudTsun, TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes,
                    TsundereTrigger.Idle, true, "snd_meme_bobuliatsiia", 0.86f),

                // 16: StealthNinjaSquat (Act 11)
                MakeChapter(16, 3.10f,
                    "Режим стелс-ниндзя при подкрадывании игрока",
                    "Хореография: StealthNinjaSquat  |  Звук: snd_meme_uzbeki_spiat",
                    TsundereActStyle.StealthNinjaSquat, TsundereMood.FlusteredBlush, TsundereFaceExpr.Blink, TsundereEmoteKind.SweatDrop,
                    TsundereTrigger.BeatrixSneak, false, "snd_meme_uzbeki_spiat", 0.90f),

                // 17: MorningAlarmTantrum (Act 12) + HitByObject
                MakeChapter(17, 3.10f,
                    "Возмущенная истерика от попадания предметом",
                    "Хореография: MorningAlarmTantrum  |  Звук: snd_meme_da_zavali",
                    TsundereActStyle.MorningAlarmTantrum, TsundereMood.JealousTantrum, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein,
                    TsundereTrigger.HitByObject, false, "snd_meme_da_zavali", 0.86f),

                // 18: SadViolinPuddle (Act 13) + Water Spray
                MakeChapter(18, 3.10f,
                    "Обиженная лужица после брызг прохладной водой",
                    "Хореография: SadViolinPuddle  |  Песня: snd_meme_sad_meow",
                    TsundereActStyle.SadViolinPuddle, TsundereMood.PoutTurnAway, TsundereFaceExpr.Cry, TsundereEmoteKind.SweatDrop,
                    TsundereTrigger.WaterSpray, false, "snd_meme_sad_meow", 0.88f),

                // 19: YameteShiver (Act 14) + Stare Blush
                MakeChapter(19, 3.10f,
                    "Смущенная дрожь и румянец под пристальным взглядом",
                    "Хореография: YameteShiver  |  Голос: snd_el_jp_stare",
                    TsundereActStyle.YameteShiver, TsundereMood.FlusteredBlush, TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop,
                    TsundereTrigger.StareClose, false, TsundereElevenVoicePack.IdJpStare, 0.90f),

                // 20: BatiaSwagger (Act 15)
                MakeChapter(20, 3.10f,
                    "Дерзкая хозяйская походка главного слайма",
                    "Хореография: BatiaSwagger  |  Звук: snd_meme_batia_doma",
                    TsundereActStyle.BatiaSwagger, TsundereMood.ProudTsun, TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein,
                    TsundereTrigger.Idle, true, "snd_meme_batia_doma", 0.88f),

                // 21: SaxophoneRomance (Act 16) + Secret Dere RU ElevenLabs Dub
                MakeChapter(21, 3.10f,
                    "Тайная нежность Дере и русская озвучка ElevenLabs",
                    "Хореография: SaxophoneRomance  |  Голос: snd_el_ru_dere_care",
                    TsundereActStyle.SaxophoneRomance, TsundereMood.SecretDere, TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts,
                    TsundereTrigger.HighTrustDere, false, TsundereElevenVoicePack.IdRuDereCare, 0.90f),

                // 22: LobotomyTwitch (Act 17)
                MakeChapter(22, 3.10f,
                    "Короткое замыкание последнего желейного нейрона",
                    "Хореография: LobotomyTwitch  |  Звук: snd_meme_shchibonka",
                    TsundereActStyle.LobotomyTwitch, TsundereMood.PoutTurnAway, TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop,
                    TsundereTrigger.Idle, true, "snd_meme_shchibonka", 0.88f),

                // 23: MarchParade (Act 18)
                MakeChapter(23, 3.10f,
                    "Торжественный парадный марш алых бантиков",
                    "Хореография: MarchParade  |  Песня: snd_meme_gimn_ukrainy",
                    TsundereActStyle.MarchParade, TsundereMood.ProudTsun, TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes,
                    TsundereTrigger.Idle, true, "snd_meme_gimn_ukrainy", 0.86f),

                // 24: LaughGiggle (Act 19)
                MakeChapter(24, 3.10f,
                    "Ехидное хихиканье над неуклюжим рейнджером",
                    "Хореография: LaughGiggle  |  Звук: snd_meme_cat_laugh",
                    TsundereActStyle.LaughGiggle, TsundereMood.FlusteredBlush, TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes,
                    TsundereTrigger.BeatrixHurt, false, "snd_meme_cat_laugh", 0.86f),

                // 25: Twin-Tsundere Rivalry (TsundereRivalChat)
                MakeChapter(25, 3.30f,
                    "Перепалка двух Цундере-соперниц за лучшие хвостики",
                    "Дуэт: CameraIdolPose vs TalkBounce  |  Голос: snd_el_jp_jealous",
                    TsundereActStyle.CameraIdolPose, TsundereMood.ProudTsun, TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein,
                    TsundereTrigger.TsundereRivalChat, false, TsundereElevenVoicePack.IdJpJealous, 0.90f, SpecialMode.TwinRivalry),

                // 26: Vacpack Pocket HUD + Quest Call Interrupt
                MakeChapter(26, 3.30f,
                    "Карманный чат вакпака и ревность к звонку терминала",
                    "Интерфейс: Vacpack HUD + QuestCall  |  Звук: snd_quest_call_kill",
                    TsundereActStyle.MorningAlarmTantrum, TsundereMood.JealousTantrum, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein,
                    TsundereTrigger.QuestCallInterrupt, false, TsundereSoundCatalog.IdQuestCallKill, 0.92f, SpecialMode.VacpackQuestCall),

                // 27: High Curl Jump + Dere Plort Gift
                MakeChapter(27, 3.30f,
                    "Высокий прыжок с 9-костной физикой локонов и бросок плорта",
                    "Физика: CurlJumpPhysics + DereGift  |  Голос: snd_el_jp_dere",
                    TsundereActStyle.None, TsundereMood.SecretDere, TsundereFaceExpr.Elated, TsundereEmoteKind.FloatingHearts,
                    TsundereTrigger.DereGift, false, TsundereElevenVoicePack.IdJpDere, 0.90f, SpecialMode.HighCurlJumpGift),

                // 28: Tabby-Tsundere Largo Finale
                MakeChapter(28, 3.35f,
                    "Мяуровый Цундере-ларго: шок от роста и прыжок с ушками",
                    "Ларго: TsundereTabby (2.0x)  |  Звук: snd_anime_yamete + snd_anime_nyaa",
                    TsundereActStyle.YameteShiver, TsundereMood.FlusteredBlush, TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop,
                    TsundereTrigger.LargoGrowShock, false, TsundereSoundCatalog.IdYamete, 0.88f, SpecialMode.TabbyLargoFinale)
            };
        }

        private static ChapterSpec MakeChapter(
            int number,
            float duration,
            string titleRu,
            string subtitleRu,
            TsundereActStyle act,
            TsundereMood mood,
            TsundereFaceExpr face,
            TsundereEmoteKind emote,
            TsundereTrigger trigger,
            bool useSoundCaption,
            string primarySoundId,
            float primaryVol,
            SpecialMode mode = SpecialMode.StandardAct)
        {
            return new ChapterSpec
            {
                Number = number,
                Duration = duration,
                TitleRu = titleRu,
                SubtitleRu = subtitleRu,
                Act = act,
                Mood = mood,
                Face = face,
                Emote = emote,
                Trigger = trigger,
                UseSoundCaption = useSoundCaption,
                PrimarySoundId = primarySoundId,
                PrimaryVolume = primaryVol,
                Mode = mode
            };
        }
    }
}
