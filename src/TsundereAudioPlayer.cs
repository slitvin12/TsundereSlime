using System;
using System.Collections.Generic;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using UnityEngine;

namespace TsundereSlime
{
    /// <summary>
    /// Strict 3D proximity audio engine for Tsundere Slime v4.1.0 (supporting slimes, largos,
    /// and non-slime spatial actors such as TsunderePlushToy without triggering choreography
    /// or SlimeActor assumptions), plus a dedicated 2D UI channel reserved exclusively for
    /// Vacpack Inventory chat and CommStation Quest Calls.
    /// </summary>
    public static class TsundereAudioPlayer
    {
        public static float MaxHearDistance = 11.0f;
        public static float MasterVolume = 0.85f;

        private const string ChildVoiceName = "Tsundere3DVoice";
        private const string Close2DObjectName = "TsundereClose2DAudio";
        private const float DefaultMinDistance = 1.2f;
        private const float EdgeFadeWindow = 2.0f;
        private const float HardStopMargin = 3.0f;
        private const float StageSongBlockFactor = 1.5f;

        private const float SlimeEmitterLocalY = 0.50f;
        private const float ToyEmitterLocalY = 0.20f;
        private const float GenericEmitterLocalY = 0.25f;

        private const int PriorityClose2D = 24;
        private const int PriorityStageSong = 48;
        private const int PriorityLongUncut = 64;
        private const int PriorityShort3D = 96;

        private sealed class VoiceChannel
        {
            public IntPtr TargetPtr;
            public GameObject TargetGo;
            public Vacuumable Vac;
            public bool IsSlimeHost;
            public bool IsToyHost;
            public float LocalEmitterY;
            public GameObject VoiceGo;
            public Transform VoiceTransform;
            public AudioSource Source;
            public AudioClip Clip;
            public float ClipDuration;
            public float PlaybackProgress;
            public string SoundId;
            public TsundereSoundEntry Entry;
            public float EntryVolume;
            public bool IsStageSong;
            public bool Active;
            public bool PausedByTimeScale;
            public bool SuspendedByFocus;
            public bool StartedWhileHeld;
        }

        private static readonly Dictionary<string, AudioClip> _clipCache =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<IntPtr, VoiceChannel> _channels =
            new Dictionary<IntPtr, VoiceChannel>();

        private static readonly List<VoiceChannel> _channelList =
            new List<VoiceChannel>(32);

        private static AnimationCurve _rolloffCurve;
        private static IntPtr _stageLeadPtr = IntPtr.Zero;

        private static GameObject _close2DGo;
        private static AudioSource _close2DSource;
        private static string _close2DCurrentId;
        private static bool _close2DIsQuestCall;

        public static AudioClip GetClip(string soundId)
        {
            string key = NormalizeSoundId(soundId);
            if (string.IsNullOrEmpty(key))
                return null;

            if (_clipCache.TryGetValue(key, out AudioClip cached))
            {
                if (IsClipAlive(cached))
                    return cached;

                _clipCache.Remove(key);
            }

            try
            {
                ModAssets assets = ModAssets.Of(typeof(TsundereAudioPlayer).Assembly);
                if (assets == null)
                    return null;

                AudioClip loaded = assets.Clip(key);
                if (IsClipAlive(loaded))
                {
                    loaded.hideFlags = HideFlags.HideAndDontSave | HideFlags.DontUnloadUnusedAsset;
                    UnityEngine.Object.DontDestroyOnLoad(loaded);
                    _clipCache[key] = loaded;
                    return loaded;
                }

                return null;
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.audio.clip." + key, "[TsundereAudioPlayer] GetClip(" + key + "): " + e.Message);
                return null;
            }
        }

        public static bool PlayOnSlime(GameObject slimeGo, string soundId, bool interruptCurrent = false, float pitchJitter = 0.03f)
        {
            if (slimeGo == null || string.IsNullOrWhiteSpace(soundId))
                return false;

            string key = NormalizeSoundId(soundId);
            if (string.IsNullOrEmpty(key))
                return false;

            GameObject root = ResolveTargetRoot(slimeGo);
            if (root == null || !root.activeInHierarchy)
                return false;

            TsundereSoundEntry entry = SafeGetCatalogEntry(key);
            return PlayOnTargetCore(root, key, entry, interruptCurrent, pitchJitter);
        }

        public static bool PlayCategoryOnSlime(GameObject slimeGo, TsundereSoundCategory category, out TsundereSoundEntry played, bool interruptCurrent = false)
        {
            played = null;
            if (slimeGo == null)
                return false;

            if (MasterVolume <= 0.0001f)
                return false;

            GameObject root = ResolveTargetRoot(slimeGo);
            if (root == null || !root.activeInHierarchy)
                return false;

            if (!TryGetListenerPosition(out Vector3 listenerPos))
                return false;

            float maxDist = GetEffectiveMaxDistance();
            Vector3 emitterPos = GetTargetEmitterPosition(root);
            float dist = Vector3.Distance(listenerPos, emitterPos);
            if (dist > maxDist)
                return false;

            if (!interruptCurrent && IsPlayingOnRoot(root))
                return false;

            if (IsStageSongCategory(category) && !interruptCurrent)
            {
                if (HasConflictingNearbyStageSong(root, maxDist))
                    return false;
            }

            TsundereSoundEntry candidate = null;
            try
            {
                candidate = TsundereSoundCatalog.PickRandom(category);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.audio.pickcat", "[TsundereAudioPlayer] PickRandom(" + category + "): " + e.Message);
                return false;
            }

            if (candidate == null || string.IsNullOrWhiteSpace(candidate.Id))
                return false;

            string key = NormalizeSoundId(candidate.Id);
            float jitter = GetDefaultCategoryJitter(category);
            if (!PlayOnTargetCore(root, key, candidate, interruptCurrent, jitter))
                return false;

            played = candidate;
            return true;
        }

        public static bool PlayClose2D(string soundId, float volumeScale = 0.85f, bool interruptCurrent = true)
        {
            if (string.IsNullOrWhiteSpace(soundId))
                return false;

            if (MasterVolume <= 0.0001f || volumeScale <= 0.0001f)
                return false;

            string key = NormalizeSoundId(soundId);
            if (string.IsNullOrEmpty(key))
                return false;

            try
            {
                AudioSource src = EnsureClose2DSource();
                if (src == null)
                    return false;

                TsundereSoundEntry entry = SafeGetCatalogEntry(key);
                bool incomingIsQuestCall = IsQuestCallSound(key, entry);

                if (src.isPlaying)
                {
                    if (!interruptCurrent)
                        return false;

                    // Never let an immediate Vacpack reaction blip cut off an active CommStation Quest Call rant.
                    if (_close2DIsQuestCall && !incomingIsQuestCall)
                        return false;
                }

                AudioClip clip = GetClip(key);
                if (clip == null)
                    return false;

                float entryVol = ResolveEntryVolume(entry, 1.0f);
                float masterVol = Mathf.Clamp(MasterVolume, 0f, 1.5f);
                float scale = Mathf.Clamp(volumeScale, 0f, 1.5f);
                float finalVol = Mathf.Clamp01(entryVol * scale * masterVol);

                src.Stop();
                src.loop = false;
                src.clip = clip;
                src.pitch = 1.0f;
                src.volume = finalVol;
                src.time = 0f;
                src.Play();

                _close2DCurrentId = key;
                _close2DIsQuestCall = incomingIsQuestCall;
                return true;
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.audio.2d", "[TsundereAudioPlayer] PlayClose2D(" + key + "): " + e.Message);
                return false;
            }
        }

        public static bool IsPlayingOn(GameObject slimeGo)
        {
            if (slimeGo == null)
                return false;

            GameObject root = ResolveTargetRoot(slimeGo);
            if (root == null)
                return false;

            return IsPlayingOnRoot(root);
        }

        public static bool IsStageSongActive(out GameObject leadSlime, out TsundereSoundEntry activeSong)
        {
            leadSlime = null;
            activeSong = null;

            if (_stageLeadPtr != IntPtr.Zero)
            {
                if (_channels.TryGetValue(_stageLeadPtr, out VoiceChannel lead) && IsValidActiveStageLead(lead))
                {
                    leadSlime = lead.TargetGo;
                    activeSong = lead.Entry;
                    return true;
                }

                _stageLeadPtr = IntPtr.Zero;
            }

            VoiceChannel promoted = PromoteFallbackStageLead();
            if (promoted != null)
            {
                leadSlime = promoted.TargetGo;
                activeSong = promoted.Entry;
                return true;
            }

            return false;
        }

        public static void StopOn(GameObject targetGo)
        {
            StopOnSlime(targetGo);
        }

        public static void StopOn(Transform targetRoot)
        {
            if (targetRoot != null)
                StopOnSlime(targetRoot.gameObject);
        }

        public static void StopOnSlime(GameObject slimeGo)
        {
            if (slimeGo == null)
                return;

            GameObject root = ResolveTargetRoot(slimeGo);
            if (root == null)
                return;

            IntPtr ptr = root.Pointer;
            if (_channels.TryGetValue(ptr, out VoiceChannel ch) && ch != null)
            {
                StopChannel(ch);
                return;
            }

            Transform rootTr = root.transform;
            if (rootTr != null)
            {
                Transform child = rootTr.Find(ChildVoiceName);
                if (child != null)
                {
                    AudioSource src = child.GetComponent<AudioSource>();
                    if (src != null)
                    {
                        try
                        {
                            src.Stop();
                            src.clip = null;
                        }
                        catch { }
                    }
                }
            }
        }

        public static void ClearAll()
        {
            StopAll();
        }

        public static void StopAll()
        {
            for (int i = _channelList.Count - 1; i >= 0; i--)
            {
                VoiceChannel ch = _channelList[i];
                if (ch == null)
                {
                    _channelList.RemoveAt(i);
                    continue;
                }

                StopChannel(ch);

                if (ch.TargetGo == null || ch.Source == null)
                {
                    _channels.Remove(ch.TargetPtr);
                    _channelList.RemoveAt(i);
                }
            }

            _stageLeadPtr = IntPtr.Zero;

            if (_close2DSource != null)
            {
                try
                {
                    _close2DSource.Stop();
                    _close2DSource.clip = null;
                }
                catch { }
            }

            _close2DCurrentId = null;
            _close2DIsQuestCall = false;
        }

        public static void Tick()
        {
            bool appFocused = true;
            try { appFocused = Application.isFocused; } catch { appFocused = true; }

            bool listenerPaused = false;
            try { listenerPaused = AudioListener.pause; } catch { listenerPaused = false; }

            if (_close2DSource != null && !_close2DSource.isPlaying && appFocused && !listenerPaused)
            {
                _close2DCurrentId = null;
                _close2DIsQuestCall = false;
            }

            if (_channelList.Count == 0)
            {
                _stageLeadPtr = IntPtr.Zero;
                return;
            }

            try
            {
                bool gamePaused = (Time.timeScale == 0f) || listenerPaused;
                bool hasListener = TryGetListenerPosition(out Vector3 listenerPos);
                float maxDist = GetEffectiveMaxDistance();
                float edgeStart = Mathf.Max(0.5f, maxDist - EdgeFadeWindow);
                float hardStopDist = maxDist + HardStopMargin;
                float masterVol = Mathf.Clamp(MasterVolume, 0f, 1.5f);
                float unscaledDt = Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.25f);

                for (int i = _channelList.Count - 1; i >= 0; i--)
                {
                    VoiceChannel ch = _channelList[i];
                    if (ch == null || ch.TargetGo == null || ch.Source == null)
                    {
                        if (ch != null)
                        {
                            _channels.Remove(ch.TargetPtr);
                            if (_stageLeadPtr == ch.TargetPtr)
                                _stageLeadPtr = IntPtr.Zero;
                        }
                        _channelList.RemoveAt(i);
                        continue;
                    }

                    if (!ch.Active)
                        continue;

                    if (!ch.TargetGo.activeInHierarchy || !hasListener)
                    {
                        StopChannel(ch);
                        continue;
                    }

                    bool heldNow = IsTargetHeld(ch.TargetGo, ch.Vac);
                    if (!heldNow && ch.StartedWhileHeld)
                    {
                        ch.StartedWhileHeld = false;
                    }
                    else if (heldNow && !ch.StartedWhileHeld)
                    {
                        StopChannel(ch);
                        continue;
                    }

                    if (gamePaused)
                    {
                        if (!ch.PausedByTimeScale)
                        {
                            bool stillHasRemainingAudio = ch.ClipDuration > 0.1f && (ch.PlaybackProgress + 0.08f) < ch.ClipDuration;
                            if (ch.Source.isPlaying || stillHasRemainingAudio)
                            {
                                try { ch.Source.Pause(); } catch { }
                                ch.PausedByTimeScale = true;
                            }
                            else
                            {
                                StopChannel(ch);
                            }
                        }
                        continue;
                    }

                    if (ch.PausedByTimeScale)
                    {
                        ch.PausedByTimeScale = false;
                        ResumeChannelPlayback(ch);
                    }

                    if (!appFocused)
                    {
                        if (!ch.Source.isPlaying)
                        {
                            if (ch.ClipDuration > 0.1f && (ch.PlaybackProgress + 0.15f) < ch.ClipDuration)
                            {
                                ch.SuspendedByFocus = true;
                                continue;
                            }

                            StopChannel(ch);
                            continue;
                        }
                    }
                    else if (ch.SuspendedByFocus)
                    {
                        ch.SuspendedByFocus = false;
                        if (!ch.Source.isPlaying)
                            ResumeChannelPlayback(ch);
                    }

                    if (!ch.Source.isPlaying)
                    {
                        StopChannel(ch);
                        continue;
                    }

                    // Track exact clip progress without any artificial timer truncation so 10s-17.8s WAVs play in full.
                    float srcTime = 0f;
                    try { srcTime = ch.Source.time; } catch { srcTime = 0f; }
                    if (srcTime > 0.01f)
                    {
                        ch.PlaybackProgress = srcTime;
                    }
                    else
                    {
                        float pitchFactor = 1f;
                        try { pitchFactor = Mathf.Max(0.5f, Mathf.Abs(ch.Source.pitch)); } catch { pitchFactor = 1f; }
                        ch.PlaybackProgress += unscaledDt * pitchFactor;
                    }

                    if (Mathf.Abs(ch.Source.maxDistance - maxDist) > 0.05f)
                        ch.Source.maxDistance = maxDist;

                    Vector3 emitterPos = ch.VoiceTransform != null
                        ? ch.VoiceTransform.position
                        : GetTargetEmitterPosition(ch.TargetGo);

                    float d = Vector3.Distance(listenerPos, emitterPos);
                    if (d > hardStopDist)
                    {
                        StopChannel(ch);
                        continue;
                    }

                    float edgeFade = Mathf.Clamp01(1f - Mathf.Max(0f, d - edgeStart) / EdgeFadeWindow);
                    float targetVol = Mathf.Clamp01(ch.EntryVolume * masterVol * edgeFade);
                    ch.Source.volume = targetVol;
                }

                if (_stageLeadPtr != IntPtr.Zero)
                {
                    if (!_channels.TryGetValue(_stageLeadPtr, out VoiceChannel lead) || !IsValidActiveStageLead(lead))
                    {
                        _stageLeadPtr = IntPtr.Zero;
                        PromoteFallbackStageLead();
                    }
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.audio.tick", "[TsundereAudioPlayer] Tick: " + e.Message);
            }
        }

        private static void ResumeChannelPlayback(VoiceChannel ch)
        {
            if (ch == null || ch.Source == null)
                return;

            try
            {
                ch.Source.UnPause();
                if (!ch.Source.isPlaying && IsClipAlive(ch.Clip) && ch.ClipDuration > 0.15f && (ch.PlaybackProgress + 0.12f) < ch.ClipDuration)
                {
                    ch.Source.clip = ch.Clip;
                    ch.Source.time = Mathf.Clamp(ch.PlaybackProgress, 0f, Mathf.Max(0f, ch.ClipDuration - 0.05f));
                    ch.Source.Play();
                }
            }
            catch { }
        }

        private static bool PlayOnTargetCore(GameObject root, string key, TsundereSoundEntry entry, bool interruptCurrent, float pitchJitter)
        {
            if (MasterVolume <= 0.0001f)
                return false;

            if (!TryGetListenerPosition(out Vector3 listenerPos))
                return false;

            float maxDist = GetEffectiveMaxDistance();
            Vector3 emitterPos = GetTargetEmitterPosition(root);
            float dist = Vector3.Distance(listenerPos, emitterPos);
            if (dist > maxDist)
                return false;

            try
            {
                IntPtr ptr = root.Pointer;
                VoiceChannel existing = null;
                if (_channels.TryGetValue(ptr, out VoiceChannel found))
                    existing = found;

                if (existing != null && IsChannelPlayingOrPaused(existing))
                {
                    if (!interruptCurrent)
                        return false;
                }

                Vacuumable vac = existing != null && existing.Vac != null
                    ? existing.Vac
                    : SafeGetVacuumable(root);

                bool isToyHost;
                bool isSlimeHost;
                if (existing != null && existing.TargetGo != null)
                {
                    isToyHost = existing.IsToyHost;
                    isSlimeHost = existing.IsSlimeHost;
                }
                else
                {
                    ClassifyTargetHost(root, out isToyHost, out isSlimeHost);
                }

                bool heldNow = IsTargetHeld(root, vac);
                bool isStageSongCategory = entry != null && IsStageSongCategory(entry.Category);
                // Only actual slime actors can act as idol stage song leads; non-slimes (e.g. TsunderePlushToy) never claim leadSlime.
                bool isStageSong = isStageSongCategory && isSlimeHost;

                if (isStageSong)
                {
                    if (heldNow && !interruptCurrent)
                        return false;

                    if (TryFindConflictingNearbyStageSong(root, maxDist, out VoiceChannel rivalSong))
                    {
                        if (!interruptCurrent)
                            return false;

                        StopChannel(rivalSong);
                    }
                }

                AudioClip clip = GetClip(key);
                if (clip == null)
                    return false;

                VoiceChannel ch = GetOrCreateChannel(root, ptr, vac, isToyHost, isSlimeHost, maxDist);
                if (ch == null || ch.Source == null)
                    return false;

                float clipLen = Mathf.Max(0f, clip.length);
                float entryVol = ResolveEntryVolume(entry, 0.90f);
                float edgeStart = Mathf.Max(0.5f, maxDist - EdgeFadeWindow);
                float edgeFade = Mathf.Clamp01(1f - Mathf.Max(0f, dist - edgeStart) / EdgeFadeWindow);
                float masterVol = Mathf.Clamp(MasterVolume, 0f, 1.5f);
                float initialVol = Mathf.Clamp01(entryVol * masterVol * edgeFade);

                float pitch = 1.0f;
                float clampedJitter = Mathf.Clamp(pitchJitter, 0f, 0.30f);
                if (clampedJitter > 0.0001f && (!isStageSongCategory || clampedJitter > 0.031f))
                    pitch = 1.0f + World.Rand(-clampedJitter, clampedJitter);

                int voicePriority = isStageSong
                    ? PriorityStageSong
                    : (clipLen >= 4.0f ? PriorityLongUncut : PriorityShort3D);

                bool wasStageLead = _stageLeadPtr == ptr;

                ch.Source.Stop();
                ch.Source.loop = false;
                ch.Source.priority = voicePriority;
                ch.Source.maxDistance = maxDist;
                ch.Source.clip = clip;
                ch.Source.pitch = pitch;
                ch.Source.volume = initialVol;
                ch.Source.time = 0f;
                ch.Source.Play();

                ch.Clip = clip;
                ch.ClipDuration = clipLen;
                ch.PlaybackProgress = 0f;
                ch.SoundId = key;
                ch.Entry = entry;
                ch.EntryVolume = entryVol;
                ch.IsStageSong = isStageSong && !heldNow;
                ch.Active = true;
                ch.PausedByTimeScale = false;
                ch.SuspendedByFocus = false;
                ch.StartedWhileHeld = heldNow;

                bool pausedNow = Time.timeScale == 0f;
                if (!pausedNow)
                {
                    try { pausedNow = AudioListener.pause; } catch { pausedNow = false; }
                }

                if (pausedNow)
                {
                    ch.Source.Pause();
                    ch.PausedByTimeScale = true;
                }

                if (ch.IsStageSong)
                {
                    _stageLeadPtr = ptr;
                }
                else if (wasStageLead)
                {
                    _stageLeadPtr = IntPtr.Zero;
                    PromoteFallbackStageLead();
                }

                return true;
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.audio.play3d", "[TsundereAudioPlayer] PlayOnSlime(" + key + "): " + e.Message);
                return false;
            }
        }

        private static VoiceChannel GetOrCreateChannel(
            GameObject root,
            IntPtr ptr,
            Vacuumable vac,
            bool isToyHost,
            bool isSlimeHost,
            float maxDist)
        {
            float desiredLocalY = ComputeLocalEmitterY(isToyHost, isSlimeHost);

            if (_channels.TryGetValue(ptr, out VoiceChannel ch) && ch != null)
            {
                if (ch.TargetGo != null && ch.VoiceGo != null && ch.Source != null)
                {
                    if (ch.Vac == null && vac != null)
                        ch.Vac = vac;
                    ch.IsToyHost = isToyHost;
                    ch.IsSlimeHost = isSlimeHost;
                    ch.LocalEmitterY = desiredLocalY;
                    return ch;
                }

                _channels.Remove(ptr);
                for (int i = _channelList.Count - 1; i >= 0; i--)
                {
                    VoiceChannel item = _channelList[i];
                    if (item == null || item.TargetPtr == ptr)
                        _channelList.RemoveAt(i);
                }
            }

            Transform rootTr = root.transform;
            if (rootTr == null)
                return null;

            GameObject voiceGo = null;
            Transform existingChild = rootTr.Find(ChildVoiceName);
            if (existingChild != null)
                voiceGo = existingChild.gameObject;

            if (voiceGo == null)
            {
                voiceGo = new GameObject(ChildVoiceName);
                Transform vt = voiceGo.transform;
                vt.SetParent(rootTr, false);
                vt.localPosition = new Vector3(0f, desiredLocalY, 0f);
                vt.localRotation = Quaternion.identity;
                vt.localScale = Vector3.one;
            }
            else
            {
                Transform vt = voiceGo.transform;
                if (vt != null)
                    vt.localPosition = new Vector3(0f, desiredLocalY, 0f);
            }

            AudioSource src = voiceGo.GetComponent<AudioSource>();
            if (src == null)
                src = voiceGo.AddComponent<AudioSource>();

            Configure3DSource(src, maxDist);

            VoiceChannel created = new VoiceChannel
            {
                TargetPtr = ptr,
                TargetGo = root,
                Vac = vac,
                IsSlimeHost = isSlimeHost,
                IsToyHost = isToyHost,
                LocalEmitterY = desiredLocalY,
                VoiceGo = voiceGo,
                VoiceTransform = voiceGo.transform,
                Source = src,
                Clip = null,
                ClipDuration = 0f,
                PlaybackProgress = 0f,
                EntryVolume = 0.90f,
                Active = false,
                PausedByTimeScale = false,
                SuspendedByFocus = false,
                IsStageSong = false,
                StartedWhileHeld = false
            };

            _channels[ptr] = created;
            _channelList.Add(created);
            return created;
        }

        private static void Configure3DSource(AudioSource src, float maxDist)
        {
            if (src == null)
                return;

            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 1.0f;
            src.dopplerLevel = 0.08f;
            src.spread = 16f;
            src.reverbZoneMix = 0.30f;
            src.priority = PriorityShort3D;
            src.rolloffMode = AudioRolloffMode.Custom;
            src.minDistance = DefaultMinDistance;
            src.maxDistance = maxDist;
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, GetOrCreateRolloffCurve());
        }

        private static AudioSource EnsureClose2DSource()
        {
            if (_close2DGo != null && _close2DSource != null)
                return _close2DSource;

            if (_close2DGo == null)
            {
                _close2DGo = new GameObject(Close2DObjectName);
                _close2DGo.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(_close2DGo);
            }

            _close2DSource = _close2DGo.GetComponent<AudioSource>();
            if (_close2DSource == null)
                _close2DSource = _close2DGo.AddComponent<AudioSource>();

            _close2DSource.playOnAwake = false;
            _close2DSource.loop = false;
            _close2DSource.spatialBlend = 0f;
            _close2DSource.dopplerLevel = 0f;
            _close2DSource.reverbZoneMix = 0f;
            _close2DSource.bypassReverbZones = true;
            _close2DSource.ignoreListenerPause = true;
            _close2DSource.priority = PriorityClose2D;
            return _close2DSource;
        }

        private static AnimationCurve GetOrCreateRolloffCurve()
        {
            if (_rolloffCurve != null && _rolloffCurve.length >= 2)
                return _rolloffCurve;

            // Smooth natural proximity rolloff over normalized distance [0..1] (0..MaxHearDistance),
            // staying full near 0..1.2m and dropping smoothly to exact 0.0f at 1.0.
            AnimationCurve curve = new AnimationCurve();
            curve.AddKey(new Keyframe(0.00f, 1.00f, 0.00f, 0.00f));
            curve.AddKey(new Keyframe(0.12f, 0.98f, -0.25f, -0.40f));
            curve.AddKey(new Keyframe(0.45f, 0.56f, -1.45f, -1.45f));
            curve.AddKey(new Keyframe(0.78f, 0.16f, -0.95f, -0.85f));
            curve.AddKey(new Keyframe(1.00f, 0.00f, 0.00f, 0.00f));
            _rolloffCurve = curve;
            return curve;
        }

        private static void StopChannel(VoiceChannel ch)
        {
            if (ch == null)
                return;

            if (ch.Source != null)
            {
                try
                {
                    ch.Source.Stop();
                    ch.Source.clip = null;
                }
                catch { }
            }

            bool wasLead = _stageLeadPtr != IntPtr.Zero && _stageLeadPtr == ch.TargetPtr;

            ch.Active = false;
            ch.PausedByTimeScale = false;
            ch.SuspendedByFocus = false;
            ch.IsStageSong = false;
            ch.StartedWhileHeld = false;
            ch.Clip = null;
            ch.ClipDuration = 0f;
            ch.PlaybackProgress = 0f;
            ch.Entry = null;
            ch.SoundId = null;

            if (wasLead)
            {
                _stageLeadPtr = IntPtr.Zero;
                PromoteFallbackStageLead();
            }
        }

        private static bool IsPlayingOnRoot(GameObject root)
        {
            if (root == null || !root.activeInHierarchy)
                return false;

            if (!_channels.TryGetValue(root.Pointer, out VoiceChannel ch) || ch == null)
                return false;

            return IsChannelPlayingOrPaused(ch);
        }

        private static bool IsChannelPlayingOrPaused(VoiceChannel ch)
        {
            if (ch == null || !ch.Active)
                return false;

            if (ch.TargetGo == null || !ch.TargetGo.activeInHierarchy || ch.Source == null)
                return false;

            return ch.Source.isPlaying || ch.PausedByTimeScale || ch.SuspendedByFocus;
        }

        private static bool IsValidActiveStageLead(VoiceChannel ch)
        {
            if (!IsChannelPlayingOrPaused(ch))
                return false;

            if (!ch.IsSlimeHost || !ch.IsStageSong || ch.Entry == null)
                return false;

            if (IsTargetHeld(ch.TargetGo, ch.Vac))
                return false;

            return true;
        }

        private static VoiceChannel PromoteFallbackStageLead()
        {
            for (int i = 0; i < _channelList.Count; i++)
            {
                VoiceChannel ch = _channelList[i];
                if (IsValidActiveStageLead(ch))
                {
                    _stageLeadPtr = ch.TargetPtr;
                    return ch;
                }
            }

            _stageLeadPtr = IntPtr.Zero;
            return null;
        }

        private static bool HasConflictingNearbyStageSong(GameObject candidateRoot, float maxDist)
        {
            return TryFindConflictingNearbyStageSong(candidateRoot, maxDist, out _);
        }

        private static bool TryFindConflictingNearbyStageSong(GameObject candidateRoot, float maxDist, out VoiceChannel conflicting)
        {
            conflicting = null;
            if (candidateRoot == null)
                return false;

            IntPtr selfPtr = candidateRoot.Pointer;
            Vector3 selfPos = GetTargetEmitterPosition(candidateRoot);
            float blockRadius = maxDist * StageSongBlockFactor;

            // Check primary stage lead first.
            if (IsStageSongActive(out GameObject leadGo, out _))
            {
                if (leadGo != null && leadGo.Pointer != selfPtr)
                {
                    float distToLead = Vector3.Distance(selfPos, GetTargetEmitterPosition(leadGo));
                    if (distToLead <= blockRadius)
                    {
                        if (_channels.TryGetValue(leadGo.Pointer, out VoiceChannel leadCh))
                            conflicting = leadCh;
                        return true;
                    }
                }
            }

            // Also check any other active stage song channel in case multiple distant singers exist across zones.
            for (int i = 0; i < _channelList.Count; i++)
            {
                VoiceChannel ch = _channelList[i];
                if (ch == null || ch.TargetPtr == selfPtr)
                    continue;

                if (!IsValidActiveStageLead(ch))
                    continue;

                float d = Vector3.Distance(selfPos, GetTargetEmitterPosition(ch.TargetGo));
                if (d <= blockRadius)
                {
                    conflicting = ch;
                    return true;
                }
            }

            return false;
        }

        private static bool TryGetListenerPosition(out Vector3 listenerPos)
        {
            listenerPos = Vector3.zero;
            if (!World.InGame)
                return false;

            Camera cam = Camera.main;
            if (cam != null)
            {
                Transform ct = cam.transform;
                if (ct != null)
                {
                    listenerPos = ct.position;
                    return true;
                }
            }

            GameObject player = World.Player;
            if (player != null)
            {
                Transform pt = player.transform;
                if (pt != null)
                {
                    listenerPos = pt.position;
                    return true;
                }
            }

            try
            {
                Transform sectrListener = SECTR_AudioSystem.Listener;
                if (sectrListener != null)
                {
                    listenerPos = sectrListener.position;
                    return true;
                }
            }
            catch { }

            return false;
        }

        private static GameObject ResolveTargetRoot(GameObject targetGo)
        {
            if (targetGo == null)
                return null;

            try
            {
                // Fast path: targetGo itself is already the actor root (Slime, Largo, or TsunderePlushToy).
                if (targetGo.GetComponent<IdentifiableActor>() != null
                    || targetGo.GetComponent<TsundereSlimeBehaviour>() != null
                    || targetGo.GetComponent<Identifiable>() != null)
                {
                    return targetGo;
                }

                IdentifiableActor parentActor = targetGo.GetComponentInParent<IdentifiableActor>();
                if (parentActor != null)
                {
                    GameObject actorGo = parentActor.gameObject;
                    if (actorGo != null)
                        return actorGo;
                }
            }
            catch { }

            return targetGo;
        }

        private static void ClassifyTargetHost(GameObject root, out bool isToyHost, out bool isSlimeHost)
        {
            isToyHost = false;
            isSlimeHost = false;

            if (root == null)
                return;

            try
            {
                if (TsundereToy.IsTsundereToy(root))
                {
                    isToyHost = true;
                    isSlimeHost = false;
                    return;
                }
            }
            catch { }

            try
            {
                if (root.GetComponent<TsundereSlimeBehaviour>() != null)
                {
                    isSlimeHost = true;
                    return;
                }
            }
            catch { }

            try
            {
                IdentifiableType identType = World.IdentOf(root);
                if (identType != null)
                {
                    if (identType.TryCast<ToyDefinition>() != null)
                    {
                        isToyHost = true;
                        isSlimeHost = false;
                        return;
                    }

                    if (identType.TryCast<SlimeDefinition>() != null)
                    {
                        isSlimeHost = true;
                        return;
                    }
                }
            }
            catch { }
        }

        private static float ComputeLocalEmitterY(bool isToyHost, bool isSlimeHost)
        {
            if (isToyHost)
                return ToyEmitterLocalY;

            if (isSlimeHost)
                return SlimeEmitterLocalY;

            return GenericEmitterLocalY;
        }

        private static Vector3 GetTargetEmitterPosition(GameObject root)
        {
            if (root == null)
                return Vector3.zero;

            if (_channels.TryGetValue(root.Pointer, out VoiceChannel ch) && ch != null)
            {
                if (ch.VoiceTransform != null)
                    return ch.VoiceTransform.position;

                Transform cachedRootTr = root.transform;
                if (cachedRootTr != null)
                {
                    float sy = Mathf.Max(0.4f, cachedRootTr.lossyScale.y);
                    return cachedRootTr.position + new Vector3(0f, ch.LocalEmitterY * sy, 0f);
                }
            }

            Transform tr = root.transform;
            if (tr == null)
                return Vector3.zero;

            bool isToy = false;
            try { isToy = TsundereToy.IsTsundereToy(root); } catch { isToy = false; }

            float localY = isToy ? ToyEmitterLocalY : SlimeEmitterLocalY;
            float scaleY = Mathf.Max(0.4f, tr.lossyScale.y);
            return tr.position + new Vector3(0f, localY * scaleY, 0f);
        }

        private static Vacuumable SafeGetVacuumable(GameObject root)
        {
            if (root == null)
                return null;

            try
            {
                return root.GetComponent<Vacuumable>();
            }
            catch
            {
                return null;
            }
        }

        private static bool IsTargetHeld(GameObject root, Vacuumable cachedVac)
        {
            if (root == null)
                return false;

            Vacuumable vac = cachedVac;
            if (vac == null)
                vac = SafeGetVacuumable(root);

            if (vac == null)
                return false;

            try
            {
                return vac.IsHeld();
            }
            catch
            {
                return false;
            }
        }

        private static bool IsClipAlive(AudioClip clip)
        {
            if (clip == null)
                return false;

            try
            {
                if (clip.WasCollected)
                    return false;

                return clip.samples > 0 && clip.length > 0.005f;
            }
            catch
            {
                return false;
            }
        }

        private static TsundereSoundEntry SafeGetCatalogEntry(string normalizedKey)
        {
            if (string.IsNullOrEmpty(normalizedKey))
                return null;

            try
            {
                return TsundereSoundCatalog.Get(normalizedKey);
            }
            catch
            {
                return null;
            }
        }

        private static float ResolveEntryVolume(TsundereSoundEntry entry, float fallback)
        {
            if (entry == null)
                return fallback;

            if (entry.Volume <= 0.01f)
                return fallback;

            return Mathf.Clamp(entry.Volume, 0.05f, 1.5f);
        }

        private static bool IsStageSongCategory(TsundereSoundCategory category)
        {
            return category == TsundereSoundCategory.AnimeSong
                || category == TsundereSoundCategory.MemeSong;
        }

        private static bool IsQuestCallSound(string normalizedKey, TsundereSoundEntry entry)
        {
            if (entry != null && entry.Category == TsundereSoundCategory.QuestCall)
                return true;

            return !string.IsNullOrEmpty(normalizedKey)
                && normalizedKey.StartsWith("snd_quest_call", StringComparison.OrdinalIgnoreCase);
        }

        private static float GetDefaultCategoryJitter(TsundereSoundCategory category)
        {
            switch (category)
            {
                case TsundereSoundCategory.JpTalkBlip:
                    return 0.045f;
                case TsundereSoundCategory.MinecraftEat:
                    return 0.05f;
                case TsundereSoundCategory.AnimeSong:
                case TsundereSoundCategory.MemeSong:
                case TsundereSoundCategory.QuestCall:
                    return 0.0f;
                default:
                    return 0.03f;
            }
        }

        private static float GetEffectiveMaxDistance()
        {
            return Mathf.Max(2.5f, MaxHearDistance);
        }

        private static string NormalizeSoundId(string soundId)
        {
            if (string.IsNullOrWhiteSpace(soundId))
                return null;

            string s = soundId.Trim();
            if (s.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.Length - 4);

            return s;
        }
    }
}
