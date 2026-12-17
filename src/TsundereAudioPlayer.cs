using System;
using System.Collections.Generic;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using UnityEngine;

namespace TsundereSlime
{
    /// <summary>
    /// Strict 3D proximity audio engine for Tsundere Slime v2.0, plus a dedicated 2D UI channel
    /// reserved exclusively for Vacpack Inventory chat and CommStation Quest Calls.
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

        private sealed class VoiceChannel
        {
            public IntPtr SlimePtr;
            public GameObject SlimeGo;
            public Vacuumable Vac;
            public GameObject VoiceGo;
            public Transform VoiceTransform;
            public AudioSource Source;
            public string SoundId;
            public TsundereSoundEntry Entry;
            public float EntryVolume;
            public bool IsStageSong;
            public bool Active;
            public bool PausedByTimeScale;
            public bool StartedWhileHeld;
        }

        private static readonly Dictionary<string, AudioClip> _clipCache =
            new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<IntPtr, VoiceChannel> _channels =
            new Dictionary<IntPtr, VoiceChannel>();

        private static readonly List<VoiceChannel> _channelList =
            new List<VoiceChannel>(24);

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

            if (_clipCache.TryGetValue(key, out AudioClip cached) && cached != null)
                return cached;

            try
            {
                ModAssets assets = ModAssets.Of(typeof(TsundereAudioPlayer).Assembly);
                if (assets == null)
                    return null;

                AudioClip loaded = assets.Clip(key);
                if (loaded != null)
                    _clipCache[key] = loaded;

                return loaded;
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

            GameObject root = ResolveSlimeRoot(slimeGo);
            if (root == null || !root.activeInHierarchy)
                return false;

            TsundereSoundEntry entry = SafeGetCatalogEntry(key);
            return PlayOnSlimeCore(root, key, entry, interruptCurrent, pitchJitter);
        }

        public static bool PlayCategoryOnSlime(GameObject slimeGo, TsundereSoundCategory category, out TsundereSoundEntry played, bool interruptCurrent = false)
        {
            played = null;
            if (slimeGo == null)
                return false;

            if (MasterVolume <= 0.0001f)
                return false;

            GameObject root = ResolveSlimeRoot(slimeGo);
            if (root == null || !root.activeInHierarchy)
                return false;

            if (!TryGetListenerPosition(out Vector3 listenerPos))
                return false;

            float maxDist = GetEffectiveMaxDistance();
            Vector3 emitterPos = GetSlimeEmitterPosition(root);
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
            if (!PlayOnSlimeCore(root, key, candidate, interruptCurrent, jitter))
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

            GameObject root = ResolveSlimeRoot(slimeGo);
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
                    leadSlime = lead.SlimeGo;
                    activeSong = lead.Entry;
                    return true;
                }

                _stageLeadPtr = IntPtr.Zero;
            }

            VoiceChannel promoted = PromoteFallbackStageLead();
            if (promoted != null)
            {
                leadSlime = promoted.SlimeGo;
                activeSong = promoted.Entry;
                return true;
            }

            return false;
        }

        public static void StopOnSlime(GameObject slimeGo)
        {
            if (slimeGo == null)
                return;

            GameObject root = ResolveSlimeRoot(slimeGo);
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

                if (ch.SlimeGo == null || ch.Source == null)
                {
                    _channels.Remove(ch.SlimePtr);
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
            if (_close2DSource != null && !_close2DSource.isPlaying)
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
                bool gamePaused = Time.timeScale == 0f;
                bool hasListener = TryGetListenerPosition(out Vector3 listenerPos);
                float maxDist = GetEffectiveMaxDistance();
                float edgeStart = Mathf.Max(0.5f, maxDist - EdgeFadeWindow);
                float hardStopDist = maxDist + HardStopMargin;
                float masterVol = Mathf.Clamp(MasterVolume, 0f, 1.5f);

                for (int i = _channelList.Count - 1; i >= 0; i--)
                {
                    VoiceChannel ch = _channelList[i];
                    if (ch == null || ch.SlimeGo == null || ch.Source == null)
                    {
                        if (ch != null)
                        {
                            _channels.Remove(ch.SlimePtr);
                            if (_stageLeadPtr == ch.SlimePtr)
                                _stageLeadPtr = IntPtr.Zero;
                        }
                        _channelList.RemoveAt(i);
                        continue;
                    }

                    if (!ch.Active)
                        continue;

                    if (!ch.SlimeGo.activeInHierarchy || !hasListener)
                    {
                        StopChannel(ch);
                        continue;
                    }

                    bool heldNow = IsSlimeHeld(ch.SlimeGo, ch.Vac);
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
                            if (ch.Source.isPlaying)
                            {
                                ch.Source.Pause();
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
                        ch.Source.UnPause();
                    }

                    if (!ch.Source.isPlaying)
                    {
                        StopChannel(ch);
                        continue;
                    }

                    if (Mathf.Abs(ch.Source.maxDistance - maxDist) > 0.05f)
                        ch.Source.maxDistance = maxDist;

                    Vector3 emitterPos = ch.VoiceTransform != null
                        ? ch.VoiceTransform.position
                        : GetSlimeEmitterPosition(ch.SlimeGo);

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

        private static bool PlayOnSlimeCore(GameObject root, string key, TsundereSoundEntry entry, bool interruptCurrent, float pitchJitter)
        {
            if (MasterVolume <= 0.0001f)
                return false;

            if (!TryGetListenerPosition(out Vector3 listenerPos))
                return false;

            float maxDist = GetEffectiveMaxDistance();
            Vector3 emitterPos = GetSlimeEmitterPosition(root);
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
                    : root.GetComponent<Vacuumable>();

                bool heldNow = IsSlimeHeld(root, vac);
                bool isStageSong = entry != null && IsStageSongCategory(entry.Category);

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

                VoiceChannel ch = GetOrCreateChannel(root, ptr, vac, maxDist);
                if (ch == null || ch.Source == null)
                    return false;

                float entryVol = ResolveEntryVolume(entry, 0.90f);
                float edgeStart = Mathf.Max(0.5f, maxDist - EdgeFadeWindow);
                float edgeFade = Mathf.Clamp01(1f - Mathf.Max(0f, dist - edgeStart) / EdgeFadeWindow);
                float masterVol = Mathf.Clamp(MasterVolume, 0f, 1.5f);
                float initialVol = Mathf.Clamp01(entryVol * masterVol * edgeFade);

                float pitch = 1.0f;
                float clampedJitter = Mathf.Clamp(pitchJitter, 0f, 0.30f);
                if (clampedJitter > 0.0001f && (!isStageSong || clampedJitter > 0.031f))
                    pitch = 1.0f + World.Rand(-clampedJitter, clampedJitter);

                bool wasStageLead = _stageLeadPtr == ptr;

                ch.Source.Stop();
                ch.Source.maxDistance = maxDist;
                ch.Source.clip = clip;
                ch.Source.pitch = pitch;
                ch.Source.volume = initialVol;
                ch.Source.time = 0f;
                ch.Source.Play();

                ch.SoundId = key;
                ch.Entry = entry;
                ch.EntryVolume = entryVol;
                ch.IsStageSong = isStageSong && !heldNow;
                ch.Active = true;
                ch.PausedByTimeScale = false;
                ch.StartedWhileHeld = heldNow;

                if (Time.timeScale == 0f)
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

        private static VoiceChannel GetOrCreateChannel(GameObject root, IntPtr ptr, Vacuumable vac, float maxDist)
        {
            if (_channels.TryGetValue(ptr, out VoiceChannel ch) && ch != null)
            {
                if (ch.SlimeGo != null && ch.VoiceGo != null && ch.Source != null)
                {
                    if (ch.Vac == null && vac != null)
                        ch.Vac = vac;
                    return ch;
                }

                _channels.Remove(ptr);
                for (int i = _channelList.Count - 1; i >= 0; i--)
                {
                    VoiceChannel item = _channelList[i];
                    if (item == null || item.SlimePtr == ptr)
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
                vt.localPosition = new Vector3(0f, 0.5f, 0f);
                vt.localRotation = Quaternion.identity;
                vt.localScale = Vector3.one;
            }

            AudioSource src = voiceGo.GetComponent<AudioSource>();
            if (src == null)
                src = voiceGo.AddComponent<AudioSource>();

            Configure3DSource(src, maxDist);

            VoiceChannel created = new VoiceChannel
            {
                SlimePtr = ptr,
                SlimeGo = root,
                Vac = vac,
                VoiceGo = voiceGo,
                VoiceTransform = voiceGo.transform,
                Source = src,
                EntryVolume = 0.90f,
                Active = false,
                PausedByTimeScale = false,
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
            src.priority = 112;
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
            _close2DSource.priority = 32;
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

            bool wasLead = _stageLeadPtr != IntPtr.Zero && _stageLeadPtr == ch.SlimePtr;

            ch.Active = false;
            ch.PausedByTimeScale = false;
            ch.IsStageSong = false;
            ch.StartedWhileHeld = false;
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

            if (ch.SlimeGo == null || !ch.SlimeGo.activeInHierarchy || ch.Source == null)
                return false;

            return ch.Source.isPlaying || ch.PausedByTimeScale;
        }

        private static bool IsValidActiveStageLead(VoiceChannel ch)
        {
            if (!IsChannelPlayingOrPaused(ch))
                return false;

            if (!ch.IsStageSong || ch.Entry == null)
                return false;

            if (IsSlimeHeld(ch.SlimeGo, ch.Vac))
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
                    _stageLeadPtr = ch.SlimePtr;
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
            Vector3 selfPos = GetSlimeEmitterPosition(candidateRoot);
            float blockRadius = maxDist * StageSongBlockFactor;

            // Check primary stage lead first.
            if (IsStageSongActive(out GameObject leadGo, out _))
            {
                if (leadGo != null && leadGo.Pointer != selfPtr)
                {
                    float distToLead = Vector3.Distance(selfPos, GetSlimeEmitterPosition(leadGo));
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
                if (ch == null || ch.SlimePtr == selfPtr)
                    continue;

                if (!IsValidActiveStageLead(ch))
                    continue;

                float d = Vector3.Distance(selfPos, GetSlimeEmitterPosition(ch.SlimeGo));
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

        private static GameObject ResolveSlimeRoot(GameObject slimeGo)
        {
            if (slimeGo == null)
                return null;

            try
            {
                IdentifiableActor actor = slimeGo.GetComponentInParent<IdentifiableActor>();
                if (actor != null)
                {
                    GameObject actorGo = actor.gameObject;
                    if (actorGo != null)
                        return actorGo;
                }
            }
            catch { }

            return slimeGo;
        }

        private static Vector3 GetSlimeEmitterPosition(GameObject root)
        {
            if (root == null)
                return Vector3.zero;

            if (_channels.TryGetValue(root.Pointer, out VoiceChannel ch) && ch != null && ch.VoiceTransform != null)
                return ch.VoiceTransform.position;

            Transform tr = root.transform;
            if (tr == null)
                return Vector3.zero;

            float scaleY = Mathf.Max(0.5f, tr.lossyScale.y);
            return tr.position + new Vector3(0f, 0.5f * scaleY, 0f);
        }

        private static bool IsSlimeHeld(GameObject root, Vacuumable cachedVac)
        {
            if (root == null)
                return false;

            Vacuumable vac = cachedVac;
            if (vac == null)
            {
                try { vac = root.GetComponent<Vacuumable>(); }
                catch { return false; }
            }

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
