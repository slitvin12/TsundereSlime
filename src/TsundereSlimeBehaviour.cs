using System;
using System.Collections.Generic;
using CottonLibrary;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.DataModel;
using Il2CppMonomiPark.SlimeRancher.Regions;
using Il2CppMonomiPark.SlimeRancher.Slime;
using Il2CppMonomiPark.SlimeRancher.Slime.SquashWobble;
using UnityEngine;

namespace TsundereSlime
{
    /// <summary>
    /// v3.0 Gameplay behaviour for Tsundere Slime and its largos:
    /// A) Stare-blush, 180-deg turn-away & behind-your-back eating
    /// B) Jealousy sensor, radial push on rivals, 3D AngerVein & comic baka boop
    /// C) Water spray & vacpack held reactions with anime/meme 3D audio & choreography
    /// D) Minecraft Eating crunch+crumbs+burp, Trust progression, SecretDere plort gift toss & soothing aura
    /// E) Beatrix 13-action reactive choreography (incl. MMB Pulse Wave hair ruffle, flashlight blind, photo pose, night visit)
    /// F) Collision & world sensors (wrong-food carrot snub, hit-by-object tantrum, Tarr panic, twin-Tsundere rivalry, Largo shock)
    /// </summary>
    public class TsundereSlimeBehaviour : MonoBehaviour
    {
        public TsundereSlimeBehaviour(IntPtr ptr) : base(ptr) { }

        public static readonly List<TsundereSlimeBehaviour> All = new();

        static float _nextGlobalSkitAt;
        static float _nextGlobalSongAt;
        static float _nextGlobalRivalChatAt;

        internal static void ResetGlobalPacing()
        {
            _nextGlobalSkitAt = 0f;
            _nextGlobalSongAt = 0f;
            _nextGlobalRivalChatAt = 0f;
        }

        SlimeActor _actor;
        IdentifiableActor _identActor;
        Vacuumable _vac;
        RegionMember _regionMember;
        RingtailStatue _ringtailStatue;
        Rigidbody _rb;
        SlimeFaceAnimator _faceAnim;
        SlimeAppearanceApplicator _applicator;
        RubberBoneEffectShader _rubberBone;
        MaterialSwap _swap;
        Vector3 _canonicalScale = Vector3.one;
        float _postVacGuardUntil;
        float _badScaleTimer;
        bool _isLargo;
        bool _started;
        bool _visualDirty;

        TsundereMood _mood = TsundereMood.ProudTsun;
        float _moodUntil;
        float _forcedMoodUntil;
        float _trust = 0.08f;

        // Manual face override (from dev cmd)
        TsundereFaceExpr _faceOverride = TsundereFaceExpr.Auto;
        float _faceOverrideUntil;

        // Stare-blush & behind-your-back eating
        float _stareTimer;
        float _stareCooldownUntil;
        float _shyWindowUntil;
        bool _starePoutTriggered;
        bool _stareBlushTriggered;
        bool _shyTakenOver;
        float _nextRefuseCalloutAt;
        float _lingerTimer;

        // Jealousy & boop
        float _nextJealousScanAt;
        float _jealousCooldownUntil;
        float _nextPinchAt;

        // Water & vacpack
        float _nextWaterAt;
        float _nextWaterSpeechAt;
        float _nextVacSpeechAt;
        bool _wasHeld;

        // Feeding (Minecraft eat + 1.6s delayed post-meal reaction), toys, gift, aura, ambient
        float _pendingPostMealAt;
        bool _pendingPostMealFav;
        float _nextGiftAt;
        float _pendingGiftAt;
        bool _pendingGiftSpawn;
        float _pendingDereAt;
        float _nextToyCheckAt;
        float _nextToyTrustAt;
        float _nextToySpeechAt;
        float _nextAuraAt;
        float _nextIdleAt;
        float _nextHighTrustSayAt;
        float _lastSpeechAt = -100f;
        float _lastMainSfxAt = -100f;
        float _lastEatEventAt = -100f;

        // v2.0/v3.0 Beatrix watcher, proximity skits, backup dance, SquashWobble sync & world/collision sensors
        float _lastBeatrixActionAt = -100f;
        float _nextSkitAt;
        float _nextBackupCheckAt;
        float _nextElevenVoiceAt;
        int _swRefreshFrames;
        float _nextCollisionReactAt;
        float _nextWorldSensorAt;
        float _nextWrongFoodScanReactAt;
        float _nextTarrPanicAt;
        float _nextRivalChatAt;
        float _nextWeatherFussAt;

        // Smooth 180 turn-away
        float _turningUntil;
        Quaternion _turnTargetRot;

        // Cached corral calm check
        bool _inCorralCached;
        float _nextCorralCheckAt;

        // Particle emitters
        ParticleSystem _blushFx;
        ParticleSystem _jealousFx;
        ParticleSystem _dereFx;

        public TsundereMood CurrentMood => _mood;
        public float Trust => _trust;
        public float Scale => _actor != null ? _actor.Scale : transform.lossyScale.x;
        public Vector3 CanonicalScale => _canonicalScale;
        public bool IsLargo => _isLargo;
        public bool IsFree => _actor != null && _actor.Free;
        public float LastBeatrixActionTime => _lastBeatrixActionAt;

        public bool IsCalmInCorral()
        {
            if (TsundereConfig.CalmInCorral != null && !TsundereConfig.CalmInCorral.Value)
                return false;
            if (Time.time >= _nextCorralCheckAt)
            {
                _nextCorralCheckAt = Time.time + 1.0f;
                bool inside = false;
                try
                {
                    Vector3 p = _actor != null ? _actor.Center : transform.position;
                    inside = CorralRegion.IsWithin(p) || CorralRegion.IsWithin(transform.position);
                }
                catch { inside = false; }
                _inCorralCached = inside;
            }
            return _inCorralCached;
        }

        public bool CanStartChoreography =>
            _started &&
            _actor != null &&
            _actor.Alive &&
            gameObject.activeInHierarchy &&
            !_actor.Held &&
            !_actor.Launched &&
            !_actor.Captive &&
            !_actor.Tornadoed &&
            !TsundereChoreography.IsBusyWithVacuum(gameObject) &&
            !IsHibernating() &&
            Time.time >= _postVacGuardUntil &&
            !IsPetrifiedStatue();

        public static int AttachToLive()
        {
            if (TsundereMod.SlimeDef == null) return 0;
            int attached = 0;
            try
            {
                var eats = UnityEngine.Object.FindObjectsOfType<SlimeEat>(true);
                if (eats == null) return 0;
                for (int i = 0; i < eats.Length; i++)
                {
                    SlimeEat eat = eats[i];
                    if (eat == null) continue;
                    SlimeDefinition d = eat.SlimeDefinition;
                    if (d == null || !SlimeEvents.Matches(d, TsundereMod.SlimeDef, largos: true)) continue;
                    GameObject go = eat.gameObject;
                    if (go == null || go.GetComponent<TsundereSlimeBehaviour>() != null) continue;
                    go.AddComponent<TsundereSlimeBehaviour>();
                    attached++;
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.attachlive", "AttachToLive: " + e.Message);
            }
            return attached;
        }

        public static void RestoreAllForSave()
        {
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var b = All[i];
                if (b == null) { All.RemoveAt(i); continue; }
                b.PrepareForSave();
            }
        }

        void PrepareForSave()
        {
            ReleaseShyMovement();
            try { TsundereCurlPhysics.Detach(gameObject); } catch { }
            try { TsundereChoreography.Stop(gameObject); } catch { }
            if (!TsundereChoreography.IsBusyWithVacuum(gameObject))
            {
                if (_canonicalScale.x < 0.5f)
                    _canonicalScale = TsundereChoreography.ResolveCanonicalBaseScale(gameObject);
                transform.localScale = _canonicalScale;
                _badScaleTimer = 0f;
            }
            if (_faceOverride != TsundereFaceExpr.Auto)
            {
                _faceOverride = TsundereFaceExpr.Auto;
                _faceOverrideUntil = 0f;
                try { TsundereVisuals.ApplyFaceOverride(gameObject, _swap, TsundereFaceExpr.Auto); } catch { }
            }
            if (_swap != null && _swap.Active)
            {
                _swap.RestoreAll();
                _visualDirty = true;
            }
        }

        void Start()
        {
            try
            {
                _actor = new SlimeActor(gameObject);
                _identActor = GetComponent<IdentifiableActor>();
                if (_identActor == null) _identActor = GetComponentInParent<IdentifiableActor>();
                _vac = _actor.Vac != null ? _actor.Vac : GetComponent<Vacuumable>();
                _regionMember = GetComponent<RegionMember>();
                _ringtailStatue = GetComponent<RingtailStatue>();
                _rb = _actor.Rb;
                _isLargo = _actor.IsLargo;
                _canonicalScale = TsundereChoreography.ResolveCanonicalBaseScale(gameObject);
                _faceAnim = GetComponent<SlimeFaceAnimator>();
                if (_faceAnim == null) _faceAnim = GetComponentInChildren<SlimeFaceAnimator>(true);
                _applicator = GetComponent<SlimeAppearanceApplicator>();
                if (_applicator == null) _applicator = GetComponentInChildren<SlimeAppearanceApplicator>(true);
                _rubberBone = GetComponentInChildren<RubberBoneEffectShader>(true);
                _swap = new MaterialSwap();
                _started = true;

                RefreshVacGuard();
                try { TsundereRadiant.EnsureRadiantModelSynced(gameObject); } catch { }
                AddToAll();
                CreateParticles();
                _swRefreshFrames = 2;
                RefreshSquashWobble(clearAndRescan: true);

                try { TsunderePersistence.TryRestoreActor(this); } catch { }
                ApplyMood(_mood, wobble: false);

                float interval = Mathf.Max(6.0f, TsundereConfig.MemeIntervalSeconds.Value);
                _nextJealousScanAt = Time.time + World.Rand(0.3f, 0.9f);
                _nextToyCheckAt = Time.time + World.Rand(1.5f, 4.0f);
                _nextAuraAt = Time.time + World.Rand(0.5f, 1.2f);
                _nextIdleAt = Time.time + World.Rand(9f, 17f);
                _nextSkitAt = Time.time + World.Rand(interval * 0.45f, interval * 1.15f);
                _nextBackupCheckAt = Time.time + World.Rand(0.6f, 1.4f);
                _nextWorldSensorAt = Time.time + World.Rand(0.9f, 2.2f);

                if (_isLargo && World.InGame && Time.timeSinceLevelLoad > 8.0f &&
                    !TsundereShowcase.SuppressAutoSpawnReactions &&
                    World.DistToPlayer(transform.position) < 9.5f)
                {
                    TriggerLargoGrowShock();
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.start", "TsundereSlimeBehaviour.Start: " + e.Message);
            }
        }

        void OnEnable()
        {
            if (_started) AddToAll();
        }

        void OnDisable()
        {
            CleanupTransientState();
            RemoveFromAll();
        }

        void OnDestroy()
        {
            CleanupTransientState();
            RemoveFromAll();
        }

        void CleanupTransientState()
        {
            try { ReleaseShyMovement(); } catch { }
            try { TsundereCurlPhysics.Detach(gameObject); } catch { }
            try { TsundereAudioPlayer.StopOnSlime(gameObject); } catch { }
            try { TsundereChoreography.Stop(gameObject); } catch { }
            try { TsundereEmoteProps.ClearOn(transform); } catch { }
            try { if (_faceAnim != null) _faceAnim.SetShouldBlush(false); } catch { }
            try
            {
                if (_faceOverride != TsundereFaceExpr.Auto)
                {
                    _faceOverride = TsundereFaceExpr.Auto;
                    TsundereVisuals.ApplyFaceOverride(gameObject, _swap, TsundereFaceExpr.Auto);
                }
            }
            catch { }
            try { if (_swap != null && _swap.Active) _swap.RestoreAll(); } catch { }
            try
            {
                Gfx.SetEmitting(_blushFx, false);
                Gfx.SetEmitting(_jealousFx, false);
                Gfx.SetEmitting(_dereFx, false);
            }
            catch { }
        }

        void AddToAll()
        {
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var item = All[i];
                if (item == null) { All.RemoveAt(i); continue; }
                if (item.Pointer == Pointer) return;
            }
            All.Add(this);
        }

        void RemoveFromAll()
        {
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var item = All[i];
                if (item == null || item.Pointer == Pointer) All.RemoveAt(i);
            }
        }

        void CreateParticles()
        {
            float s = Mathf.Max(0.75f, Scale);
            var localPos = new Vector3(0f, 0.55f * s, 0f);
            float rad = 0.55f * s;
            _blushFx = Gfx.Sparkles("TsundereBlushFx", transform, localPos, null,
                new Color(1f, 0.48f, 0.76f, 0.95f), new Color(1f, 0.80f, 0.92f, 0.95f),
                rate: 10f, life: 0.9f, size0: 0.05f * s, size1: 0.12f * s, radius: rad, max: 20, speed: 0.35f);
            _jealousFx = Gfx.Sparkles("TsundereJealousFx", transform, localPos, null,
                new Color(1f, 0.18f, 0.25f, 0.95f), new Color(1f, 0.45f, 0.15f, 0.95f),
                rate: 14f, life: 0.75f, size0: 0.06f * s, size1: 0.14f * s, radius: rad, max: 24, speed: 0.65f);
            _dereFx = Gfx.Sparkles("TsundereDereFx", transform, localPos, null,
                new Color(1f, 0.66f, 0.86f, 0.95f), new Color(1f, 0.92f, 0.62f, 0.95f),
                rate: 9f, life: 1.15f, size0: 0.05f * s, size1: 0.13f * s, radius: rad, max: 22, speed: 0.3f);

            Gfx.SetEmitting(_blushFx, false);
            Gfx.SetEmitting(_jealousFx, false);
            Gfx.SetEmitting(_dereFx, false);
        }

        void Update()
        {
            if (!_started || _actor == null || !_actor.Alive) return;

            try
            {
                if (_swRefreshFrames > 0)
                {
                    _swRefreshFrames--;
                    RefreshSquashWobble(clearAndRescan: false);
                }

                if (_visualDirty)
                {
                    _visualDirty = false;
                    ApplyMood(_mood, wobble: false);
                }

                if (_faceOverride != TsundereFaceExpr.Auto && _faceOverrideUntil > 0f && Time.time >= _faceOverrideUntil)
                {
                    SetFaceOverride(TsundereFaceExpr.Auto, 0f);
                }

                float dt = Time.deltaTime;
                if (dt <= 0f || Time.timeScale <= 0f) return;

                RefreshVacGuard();

                // 1) Held transition (vacpack tug + Yamete! + Pedia unlock)
                UpdateVacReaction();

                if (IsPetrifiedStatue())
                {
                    ReleaseShyMovement();
                    if (TsundereChoreography.IsPerforming(gameObject, out _))
                    {
                        try { TsundereChoreography.Stop(gameObject); } catch { }
                    }
                    return;
                }

                // 2) Pending transitions (1.6s post-Minecraft-eat reaction, post-favorite Dere, Dere gift)
                if (_pendingPostMealAt > 0f && Time.time >= _pendingPostMealAt)
                {
                    _pendingPostMealAt = 0f;
                    CompletePostMealReaction(_pendingPostMealFav);
                }
                if (_pendingDereAt > 0f && Time.time >= _pendingDereAt)
                {
                    _pendingDereAt = 0f;
                    if (_mood != TsundereMood.JealousTantrum)
                        SetMood(TsundereMood.SecretDere, 6.0f);
                }
                if (_pendingGiftAt > 0f && Time.time >= _pendingGiftAt)
                {
                    _pendingGiftAt = 0f;
                    TriggerDereGift(_pendingGiftSpawn);
                    _pendingGiftSpawn = false;
                }

                // 3) Mood decay back to baseline
                if (_moodUntil > 0f && Time.time >= _moodUntil && Time.time >= _forcedMoodUntil)
                {
                    _moodUntil = 0f;
                    bool wasTantrum = _mood == TsundereMood.JealousTantrum;
                    var baseline = _trust >= 0.62f ? TsundereMood.SecretDere : TsundereMood.ProudTsun;
                    if (wasTantrum && _actor.Agitation > 0.35f)
                        _actor.SetEmotion(SlimeEmotions.Emotion.AGITATION, 0.22f);
                    if (_mood != baseline)
                    {
                        _mood = baseline;
                        ApplyMood(baseline, wobble: false);
                    }
                }
                if (IsCalmInCorral() && Time.time >= _forcedMoodUntil)
                {
                    if (_mood == TsundereMood.JealousTantrum)
                    {
                        _moodUntil = 0f;
                        var baseline = _trust >= 0.62f ? TsundereMood.SecretDere : TsundereMood.ProudTsun;
                        _mood = baseline;
                        ApplyMood(baseline, wobble: false);
                    }
                    if (_actor.Agitation > 0.30f)
                        _actor.SetEmotion(SlimeEmotions.Emotion.AGITATION, 0.15f);
                }

                // 4) Smooth 180 turn-away (only when free and not performing choreography)
                if (_turningUntil > Time.time && _actor.Free && !TsundereChoreography.IsPerforming(gameObject, out _))
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, _turnTargetRot, Mathf.Clamp01(dt * 11f));
                }

                // 5) Compute player view metrics
                var cam = Camera.main;
                Vector3 center = _actor.Center;
                float dist = float.MaxValue;
                float dot = -1f;
                bool clearLos = false;
                if (cam != null && World.InGame)
                {
                    Vector3 toSlime = center - cam.transform.position;
                    dist = toSlime.magnitude;
                    if (dist > 0.01f) dot = Vector3.Dot(cam.transform.forward, toSlime / dist);
                    if (dist <= 7.5f)
                        clearLos = !Physics.Linecast(cam.transform.position, center, World.GroundMask, QueryTriggerInteraction.Ignore);
                }

                if (TsundereShowcase.IsActive) return;

                // WalkAway callout after lingering nearby
                UpdateWalkAway(dt, dist, clearLos);

                // 6) Mechanic A: Stare-Blush & Behind-Your-Back Eating
                UpdateStareBlush(dt, dist, dot, clearLos);

                // 7) Mechanic B: Jealousy Sensor & Comic Pinch
                if (Time.time >= _nextJealousScanAt)
                {
                    _nextJealousScanAt = Time.time + 0.45f;
                    UpdateJealousySensor(dist);
                }
                UpdateComicPinch(dist);

                // 8) Mechanic D: Nearby Toy trust & Corral Soothing Aura
                if (Time.time >= _nextToyCheckAt)
                {
                    _nextToyCheckAt = Time.time + 3.5f;
                    UpdateNearbyToyTrust(dist);
                }
                if (Time.time >= _nextAuraAt)
                {
                    _nextAuraAt = Time.time + 1.0f;
                    UpdateDereCalmAura();
                }

                // 9) v3.0 Throttled 1.8s World Sensors (Tarr panic, wrong food snub, twin rivalry, rain/wind fuss)
                if (Time.time >= _nextWorldSensorAt)
                {
                    _nextWorldSensorAt = Time.time + 1.8f;
                    UpdateWorldSensors(dist);
                }

                // 10) v2.0 Synchronized Backup Dancer & Spontaneous Proximity Anime/Meme Skits
                UpdateProximitySkitsAndDance(dist);

                // 11) Ambient idle / high-trust speech
                if (Time.time >= _nextIdleAt)
                {
                    _nextIdleAt = Time.time + World.Rand(13f, 22f);
                    UpdateAmbientSpeech(dist, clearLos);
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.update", "TsundereSlimeBehaviour.Update: " + e.Message);
            }
        }

        void LateUpdate()
        {
            if (!_started || _actor == null || !_actor.Alive) return;

            RefreshVacGuard();

            if (TsundereChoreography.IsPerforming(gameObject, out _))
            {
                _badScaleTimer = 0f;
                return;
            }

            if (CanStartChoreography)
            {
                Vector3 curScale = transform.localScale;
                if ((curScale - _canonicalScale).sqrMagnitude > 0.0025f)
                {
                    _badScaleTimer += Time.deltaTime;
                    if (_badScaleTimer >= 0.30f || curScale.x < 0.65f * _canonicalScale.x)
                    {
                        transform.localScale = _canonicalScale;
                        _badScaleTimer = 0f;
                    }
                }
                else
                {
                    _badScaleTimer = 0f;
                }
            }
            else
            {
                _badScaleTimer = 0f;
            }

            if (_faceOverride != TsundereFaceExpr.Auto)
            {
                try { TsundereVisuals.ApplyFaceOverride(gameObject, _swap, _faceOverride); }
                catch { }
                return;
            }
            if (_actor.Asleep || _applicator == null || IsPetrifiedStatue()) return;

            try
            {
                var cur = _applicator.SlimeExpression;
                if (cur != SlimeFace.SlimeExpression.HAPPY && cur != SlimeFace.SlimeExpression.HUNGRY) return;

                switch (_mood)
                {
                    case TsundereMood.FlusteredBlush:
                        _applicator.SetExpression(SlimeFace.SlimeExpression.BLUSH);
                        break;
                    case TsundereMood.JealousTantrum:
                    case TsundereMood.PoutTurnAway:
                        _applicator.SetExpression(SlimeFace.SlimeExpression.ANGRY);
                        break;
                    case TsundereMood.SecretDere:
                        _applicator.SetExpression(SlimeFace.SlimeExpression.ELATED);
                        break;
                }
            }
            catch { }
        }

        void UpdateVacReaction()
        {
            bool held = _actor.Held;
            if (held && !_wasHeld)
            {
                _postVacGuardUntil = Time.time + 0.55f;
                _badScaleTimer = 0f;
                ReleaseShyMovement();
                try { TsundereChoreography.Stop(gameObject); } catch { }
                try { TsunderePedia.TryUnlockFromSlime(gameObject); } catch { }

                if (Time.time >= _nextVacSpeechAt)
                {
                    _nextVacSpeechAt = Time.time + 4.5f;
                    Wobble(new Vector3(0f, 2.4f, 0f));
                    PlaySfx(TsundereVisuals.SfxBakaPop, 0.80f);

                    // 3D source stops when Held, so play Yamete via close-up 2D when within hearing range
                    if (World.DistToPlayer(transform.position) <= TsundereAudioPlayer.MaxHearDistance)
                    {
                        var yamete = ResolveSoundId(TsundereSoundCatalog.IdYamete, "yamete");
                        if (yamete != null)
                            TsundereAudioPlayer.PlayClose2D(yamete, 0.82f, interruptCurrent: true);
                    }

                    TsundereEmoteProps.Show(transform, TsundereEmoteKind.SweatDrop, 2.2f, Scale);
                    Say(TsundereTrigger.VacTug, TsundereMood.JealousTantrum, force: true);
                }
            }
            _wasHeld = held;
        }

        void UpdateWalkAway(float dt, float dist, bool clearLos)
        {
            if (!_actor.Free || _actor.Asleep) return;
            if (dist <= 5.5f && clearLos)
            {
                _lingerTimer = Mathf.Min(10f, _lingerTimer + dt);
            }
            else if (_lingerTimer >= 2.2f && dist >= 7.8f && dist <= 16f)
            {
                _lingerTimer = 0f;
                if (_mood != TsundereMood.JealousTantrum)
                {
                    TryPlayElevenTriggerOnSlime(TsundereTrigger.WalkAway, interrupt: false);
                    Say(TsundereTrigger.WalkAway, _mood);
                }
            }
            else if (dist > 16f)
            {
                _lingerTimer = 0f;
            }
        }

        void UpdateStareBlush(float dt, float dist, float dot, bool clearLos)
        {
            if (!TsundereConfig.StareBlush.Value || !_actor.Free || _actor.Asleep)
            {
                ReleaseShyMovement();
                return;
            }
            if (TsundereChoreography.IsPerforming(gameObject, out _)) return;

            bool activelyStaredAt = dist <= 6.0f && dot > 0.78f && clearLos;
            bool watching = dist <= 7.5f && dot >= 0.25f && clearLos;

            bool calmCorral = IsCalmInCorral();
            if (Time.time >= _stareCooldownUntil && _mood != TsundereMood.JealousTantrum)
            {
                if (activelyStaredAt)
                {
                    _stareTimer += dt;

                    if (calmCorral)
                    {
                        if (_stareTimer >= 2.2f && !_stareBlushTriggered)
                        {
                            _stareBlushTriggered = true;
                            _stareCooldownUntil = Time.time + 22.0f;
                            SetMood(TsundereMood.FlusteredBlush, 4.8f);
                            PlaySfx(TsundereVisuals.SfxBlushSteam, 0.85f);
                            TryPlayElevenTriggerOnSlime(TsundereTrigger.StareClose, interrupt: false);
                            TsundereEmoteProps.Show(transform, TsundereEmoteKind.SweatDrop, 2.8f, Scale);
                            Say(TsundereTrigger.StareClose, TsundereMood.FlusteredBlush, force: true);
                        }
                    }
                    else
                    {
                        if (_stareTimer >= 1.4f && !_starePoutTriggered)
                        {
                            _starePoutTriggered = true;
                            _shyWindowUntil = Mathf.Max(_shyWindowUntil, Time.time + 6.6f);
                            SetMood(TsundereMood.PoutTurnAway, 6.6f);
                            if (!TryPlayElevenTriggerOnSlime(TsundereTrigger.StareClose, interrupt: false))
                                PlaySfx(TsundereVisuals.SfxHmph, 0.9f);
                            TsundereEmoteProps.Show(transform, TsundereEmoteKind.AngerVein, 2.2f, Scale);
                            TurnAwayAndHop(2.2f, 3.8f);
                            Say(TsundereTrigger.StareClose, TsundereMood.PoutTurnAway);
                        }

                        if (_stareTimer >= 3.2f && !_stareBlushTriggered)
                        {
                            _stareBlushTriggered = true;
                            _shyWindowUntil = Time.time + 4.8f;
                            SetMood(TsundereMood.FlusteredBlush, 4.8f);
                            PlaySfx(TsundereVisuals.SfxBlushSteam, 0.85f);
                            TryPlayElevenTriggerOnSlime(TsundereTrigger.StareClose, interrupt: true, bypassCooldown: true);
                            TsundereEmoteProps.Show(transform, TsundereEmoteKind.SweatDrop, 2.8f, Scale);
                            Say(TsundereTrigger.StareClose, TsundereMood.FlusteredBlush, force: true);
                        }
                    }
                }
                else if (!_starePoutTriggered)
                {
                    _stareTimer = Mathf.Max(0f, _stareTimer - dt * 1.5f);
                }
            }

            // Shy window: refuse nearby fruit while watched, dash to eat behind your back when player looks away
            if (!calmCorral && _shyWindowUntil > Time.time && _mood != TsundereMood.JealousTantrum)
            {
                if (watching)
                {
                    var food = FindNearestEdibleFood(4.5f);
                    if (food != null)
                    {
                        TakeOverShyMovement();
                        if (Time.time >= _nextRefuseCalloutAt && (food.transform.position - transform.position).sqrMagnitude <= 12.25f)
                        {
                            _nextRefuseCalloutAt = Time.time + 4.8f;
                            TurnAwayAndHop(1.4f, 2.6f);
                            PlaySfx(TsundereVisuals.SfxHmph, 0.75f);
                            TsundereEmoteProps.Show(transform, TsundereEmoteKind.AngerVein, 1.8f, Scale);
                            Say(TsundereTrigger.StareEatRefuse, _mood);
                        }
                    }
                    else
                    {
                        ReleaseShyMovement();
                    }
                }
                else
                {
                    ReleaseShyMovement();
                    var food = FindNearestEdibleFood(6.5f);
                    if (food != null)
                    {
                        if (_actor.Eat != null)
                        {
                            try { _actor.Eat.ResetEatClock(); } catch { }
                        }
                        if (_rb != null && !_rb.isKinematic)
                        {
                            Vector3 toFood = food.transform.position - transform.position;
                            Vector3 horiz = new Vector3(toFood.x, 0f, toFood.z);
                            if (horiz.sqrMagnitude > 0.01f)
                            {
                                var dir = horiz.normalized;
                                _turnTargetRot = Quaternion.LookRotation(dir, Vector3.up);
                                _turningUntil = Time.time + 0.25f;
                                _rb.AddForce(dir * 5.4f + Vector3.up * 2.5f, ForceMode.VelocityChange);
                            }
                        }
                        EndShyWindow();
                    }
                }
            }
            else
            {
                ReleaseShyMovement();
                if (_starePoutTriggered && Time.time >= _shyWindowUntil)
                    EndShyWindow();
            }
        }

        void EndShyWindow()
        {
            ReleaseShyMovement();
            _shyWindowUntil = 0f;
            _stareTimer = 0f;
            _starePoutTriggered = false;
            _stareBlushTriggered = false;
            _stareCooldownUntil = Time.time + 20.0f;
        }

        void TakeOverShyMovement()
        {
            if (_shyTakenOver) return;
            _shyTakenOver = true;
            Movement.TakeOver(gameObject, _ => { });
        }

        void ReleaseShyMovement()
        {
            if (!_shyTakenOver) return;
            _shyTakenOver = false;
            Movement.Release(gameObject);
        }

        IdentifiableActor FindNearestEdibleFood(float radius)
        {
            if (_actor.Eat == null) return null;
            IdentifiableActor best = null;
            float bestSqr = radius * radius;
            foreach (var ia in World.ActorsNear(transform.position, radius))
            {
                if (ia == null || ia.identType == null) continue;
                if (ia.identType.Is<SlimeDefinition>() || ia.identType.Is<ToyDefinition>()) continue;
                try
                {
                    if (!_actor.Eat.DoesEat(ia.identType)) continue;
                }
                catch { continue; }
                float sqr = (ia.transform.position - transform.position).sqrMagnitude;
                if (sqr < bestSqr) { bestSqr = sqr; best = ia; }
            }
            return best;
        }

        void TurnAwayAndHop(float horizSpeed, float upSpeed)
        {
            Vector3 playerPos = World.PlayerPos;
            Vector3 away = transform.position - playerPos;
            away.y = 0f;
            if (away.sqrMagnitude < 1e-4f) away = -transform.forward;
            away.y = 0f;
            if (away.sqrMagnitude < 1e-4f) away = Vector3.back;
            away.Normalize();

            _turnTargetRot = Quaternion.LookRotation(away, Vector3.up);
            _turningUntil = Time.time + 0.35f;

            if (_rb != null && !_rb.isKinematic && IsGrounded())
                _rb.AddForce(away * horizSpeed + Vector3.up * upSpeed, ForceMode.VelocityChange);
            try { TsundereCurlPhysics.TriggerBounce(gameObject, 0.9f, 0.6f); } catch { }
        }

        void UpdateJealousySensor(float dist)
        {
            if (!TsundereConfig.JealousyBoop.Value || !_actor.Free || _actor.Asleep) return;
            if (IsCalmInCorral()) return;
            if (Time.time < _jealousCooldownUntil) return;

            bool triggered = false;
            bool hungryTrigger = false;

            if (dist <= 6.5f)
            {
                var vac = VacPack.Vacuum;
                if (vac != null)
                {
                    var heldObj = vac.HeldObject();
                    if (heldObj != null)
                    {
                        var heldIdent = World.IdentOf(heldObj);
                        var heldDef = heldIdent != null ? heldIdent.TryCast<SlimeDefinition>() : null;
                        if (heldDef != null && !SlimeEvents.Matches(heldDef, TsundereMod.SlimeDef, true))
                            triggered = true;
                    }
                }
            }

            var cam = Camera.main;
            if (!triggered && dist <= 6.5f && cam != null)
            {
                foreach (var a in World.ActorsNear(World.PlayerPos, 4.5f))
                {
                    if (a == null || a.gameObject == gameObject || a.identType == null) continue;
                    var rivalDef = a.identType.TryCast<SlimeDefinition>();
                    if (rivalDef == null || SlimeEvents.Matches(rivalDef, TsundereMod.SlimeDef, true)) continue;
                    Vector3 toRival = a.transform.position + Vector3.up * 0.4f - cam.transform.position;
                    float rd = toRival.magnitude;
                    if (rd > 0.1f && Vector3.Dot(cam.transform.forward, toRival / rd) > 0.88f)
                    {
                        triggered = true;
                        break;
                    }
                }
            }

            if (!triggered && _actor.Hunger >= 0.85f && _actor.Agitation >= 0.72f)
            {
                triggered = true;
                hungryTrigger = true;
            }

            if (triggered)
            {
                _jealousCooldownUntil = Time.time + 26.0f;
                EnterJealousTantrum(hungryTrigger);
            }
        }

        void EnterJealousTantrum(bool hungryTrigger)
        {
            EndShyWindow();
            _actor.SetEmotion(SlimeEmotions.Emotion.AGITATION, Mathf.Max(_actor.Agitation, 0.88f));
            SetMood(TsundereMood.JealousTantrum, 5.0f);
            PlaySfx(TsundereVisuals.SfxBakaPop, 0.85f);

            string tantrumClip = !hungryTrigger ? PickElevenForTrigger(TsundereTrigger.JealousNearby) : null;
            if (tantrumClip == null) tantrumClip = ResolveSoundId("snd_meme_zhenshchina", "zhenshchina");
            if (tantrumClip != null && TsundereAudioPlayer.PlayOnSlime(gameObject, tantrumClip, interruptCurrent: true))
                NoteVoiceHold(tantrumClip);

            TsundereChoreography.Perform(gameObject, TsundereActStyle.PanicZhenshchina, 2.8f, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, isBackupDancer: false);
            PushNearbyRivals();

            if (_rb != null && !_rb.isKinematic && IsGrounded())
                _rb.AddForce(Vector3.up * 3.8f, ForceMode.VelocityChange);

            Say(hungryTrigger ? TsundereTrigger.Hungry : TsundereTrigger.JealousNearby, TsundereMood.JealousTantrum, force: true);
        }

        void PushNearbyRivals()
        {
            foreach (var a in World.ActorsNear(transform.position, 4.5f))
            {
                if (a == null || a.gameObject == gameObject || a.identType == null) continue;
                var sd = a.identType.TryCast<SlimeDefinition>();
                if (sd == null || SlimeEvents.Matches(sd, TsundereMod.SlimeDef, true)) continue;
                var rRb = a.GetComponent<Rigidbody>();
                if (rRb == null || rRb.isKinematic) continue;
                Vector3 push = a.transform.position - transform.position;
                push.y = 0f;
                if (push.sqrMagnitude < 0.01f) push = Vector3.forward;
                rRb.AddForce(push.normalized * 4.5f + Vector3.up * 2.5f, ForceMode.VelocityChange);
            }
        }

        void UpdateComicPinch(float dist)
        {
            if (!TsundereConfig.JealousyBoop.Value) return;
            if (IsCalmInCorral()) return;
            int dmg = TsundereConfig.PinchDamage.Value;
            if (dmg <= 0 || !_actor.Free || _actor.Asleep) return;
            if (dist > 2.6f || Time.time < _nextPinchAt) return;
            if (_mood != TsundereMood.JealousTantrum && _actor.Agitation < 0.45f) return;

            _nextPinchAt = Time.time + 8.0f;
            if (_rb != null && !_rb.isKinematic && IsGrounded())
            {
                Vector3 toP = World.PlayerPos - transform.position;
                toP.y = 0f;
                if (toP.sqrMagnitude > 0.01f)
                    _rb.AddForce(toP.normalized * 3.2f + Vector3.up * 3.0f, ForceMode.VelocityChange);
            }
            Wobble(new Vector3(0f, 3.0f, 1.5f));
            Dmg.Player(dmg, gameObject, "SlimeAttack");
            PlaySfx(TsundereVisuals.SfxBakaPop, 0.9f);
        }

        public void OnSprayedWithWater()
        {
            if (Time.time < _nextWaterAt) return;
            _nextWaterAt = Time.time + 1.2f;

            EndShyWindow();
            _actor.SetEmotion(SlimeEmotions.Emotion.AGITATION, Mathf.Min(_actor.Agitation, 0.15f));
            _actor.Emote(SlimeEmotions.Emotion.FEAR, -0.30f);

            if (_mood == TsundereMood.JealousTantrum || _mood == TsundereMood.FlusteredBlush || _mood == TsundereMood.PoutTurnAway)
                SetMood(TsundereMood.ProudTsun, 4.0f);
            else
                Wobble(new Vector3(0f, -1.8f, 0f));

            bool useSadMeow = World.Chance(0.55f);
            string waterClip = useSadMeow
                ? ResolveSoundId("snd_meme_sad_meow", "sad_meow", TsundereSoundCatalog.IdAnimeAh)
                : ResolveSoundId(TsundereSoundCatalog.IdAnimeAh, "snd_meme_sad_meow", "sad_meow");

            if (waterClip != null && TsundereAudioPlayer.PlayOnSlime(gameObject, waterClip, interruptCurrent: true))
            {
                bool isSad = waterClip.IndexOf("sad_meow", StringComparison.OrdinalIgnoreCase) >= 0;
                TsundereChoreography.Perform(gameObject,
                    isSad ? TsundereActStyle.SadViolinPuddle : TsundereActStyle.YameteShiver,
                    2.6f,
                    isSad ? TsundereFaceExpr.Cry : TsundereFaceExpr.Blush,
                    TsundereEmoteKind.SweatDrop,
                    isBackupDancer: false);
            }
            else
            {
                PlaySfx(TsundereVisuals.SfxHmph, 0.85f);
                TsundereEmoteProps.Show(transform, TsundereEmoteKind.SweatDrop, 2.2f, Scale);
            }

            if (Time.time >= _nextWaterSpeechAt)
            {
                _nextWaterSpeechAt = Time.time + 4.5f;
                Say(TsundereTrigger.WaterSpray, _mood, force: true);
            }
        }

        public void OnAte(IdentifiableType food) => OnEatFood(food);

        public void OnEatFood(IdentifiableType food)
        {
            _lastEatEventAt = Time.time;
            if (food == null) return;

            try { TsunderePedia.TryUnlockFromSlime(gameObject); } catch { }

            bool isFav = IsFavoriteFood(food);
            EndShyWindow();

            // Increment trust right away so immediate queries (e.g. dev `feed fav`) see exact new trust
            _trust = Mathf.Clamp01(_trust + (isFav ? 0.24f : 0.10f));
            if (isFav)
            {
                _actor.SetEmotion(SlimeEmotions.Emotion.AGITATION, Mathf.Min(_actor.Agitation, 0.08f));
                _actor.Emote(SlimeEmotions.Emotion.FEAR, -0.30f);
            }
            else
            {
                _actor.Emote(SlimeEmotions.Emotion.AGITATION, -0.20f);
            }

            // Start v2.0 Minecraft Eating crunch + 3D crumbs + belly pop + burp immediately, delaying post-meal reaction 1.6s
            TsundereChoreography.StartMinecraftEat(gameObject, 1.65f);
            _pendingPostMealFav = isFav;
            _pendingPostMealAt = Time.time + 1.60f;
        }

        void CompletePostMealReaction(bool isFav)
        {
            if (_actor == null || !_actor.Alive) return;

            if (isFav)
            {
                SetMood(TsundereMood.FlusteredBlush, 2.6f);
                _pendingDereAt = Time.time + 2.1f;
                PlaySfx(TsundereVisuals.SfxBlushSteam, 0.82f);
                TryPlayElevenTriggerOnSlime(TsundereTrigger.FedFavorite, interrupt: true, bypassCooldown: true);
                TsundereEmoteProps.Show(transform, TsundereEmoteKind.FloatingHearts, 3.0f, Scale);
                Say(TsundereTrigger.FedFavorite, TsundereMood.FlusteredBlush, force: true);

                if (TsundereConfig.DereGifts.Value && _trust >= 0.55f && Time.time >= _nextGiftAt && World.DistToPlayer(transform.position) <= 12f)
                {
                    _pendingGiftAt = Time.time + 2.6f;
                    _pendingGiftSpawn = false;
                }
            }
            else
            {
                var nextMood = _trust >= 0.60f ? TsundereMood.SecretDere : TsundereMood.ProudTsun;
                SetMood(nextMood, 4.0f);
                if (nextMood == TsundereMood.SecretDere)
                    TsundereEmoteProps.Show(transform, TsundereEmoteKind.FloatingHearts, 2.5f, Scale);
                Say(TsundereTrigger.FedNormal, nextMood);

                if (TsundereConfig.DereGifts.Value && _trust >= 0.55f && Time.time >= _nextGiftAt && World.DistToPlayer(transform.position) <= 11f)
                {
                    _pendingGiftAt = Time.time + 2.2f;
                    _pendingGiftSpawn = false;
                }
            }
        }

        bool IsFavoriteFood(IdentifiableType food)
        {
            if (food == null) return false;
            if (food.name != null && food.name.IndexOf("Cuberry", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            var diet = _actor != null && _actor.Def != null ? _actor.Def.Diet : null;
            if (diet != null && diet.FavoriteIdents != null)
            {
                foreach (var fav in diet.FavoriteIdents)
                    if (fav != null && fav.Pointer == food.Pointer) return true;
            }
            return false;
        }

        void UpdateNearbyToyTrust(float distToPlayer)
        {
            if (Time.time < _nextToyTrustAt || _actor.Asleep) return;
            foreach (var a in World.ActorsNear(transform.position, 3.6f))
            {
                if (a == null || a.identType == null || !a.identType.Is<ToyDefinition>()) continue;
                _nextToyTrustAt = Time.time + 15.0f;
                _trust = Mathf.Clamp01(_trust + 0.03f);
                if (distToPlayer <= 10f && Time.time >= _nextToySpeechAt)
                {
                    _nextToySpeechAt = Time.time + 28.0f;
                    var toyMood = _trust >= 0.55f ? TsundereMood.SecretDere : TsundereMood.FlusteredBlush;
                    SetMood(toyMood, 4.0f);
                    TsundereEmoteProps.Show(transform, TsundereEmoteKind.FloatingHearts, 2.6f, Scale);
                    Say(TsundereTrigger.ToyGift, toyMood);
                }
                break;
            }
        }

        void UpdateDereCalmAura()
        {
            if (!TsundereConfig.DereCalmAura.Value) return;
            if (_mood != TsundereMood.SecretDere && _trust < 0.60f) return;

            _actor.Emote(SlimeEmotions.Emotion.AGITATION, -0.04f);
            foreach (var a in World.ActorsNear(transform.position, 6.5f))
            {
                if (a == null || a.gameObject == gameObject || a.identType == null) continue;
                if (!a.identType.Is<SlimeDefinition>()) continue;
                var emo = a.GetComponent<SlimeEmotions>();
                if (emo == null) continue;
                try
                {
                    emo.Adjust(SlimeEmotions.Emotion.AGITATION, -0.06f);
                    emo.Adjust(SlimeEmotions.Emotion.FEAR, -0.05f);
                }
                catch { }
            }
        }

        // ------------------------------------------------------------------ v2.0 Proximity Skits, Backup Dance & Beatrix Reactions

        void UpdateProximitySkitsAndDance(float dist)
        {
            if (!TsundereConfig.RandomMemeSounds.Value || !World.InGame) return;
            if (_actor.Held || _actor.Asleep || _pendingPostMealAt > 0f) return;

            float maxDist = TsundereAudioPlayer.MaxHearDistance;

            // Check every ~1.2s whether a nearby Tsundere started a stage song so we join as synchronized backup dancer!
            if (Time.time >= _nextBackupCheckAt)
            {
                _nextBackupCheckAt = Time.time + 1.2f;
                if (_actor.Free && dist <= maxDist + 2.5f && !TsundereChoreography.IsPerforming(gameObject, out _))
                {
                    if (TsundereAudioPlayer.IsStageSongActive(out var lead, out var song) &&
                        lead != null && lead.Pointer != gameObject.Pointer &&
                        (lead.transform.position - transform.position).sqrMagnitude <= 10.5f * 10.5f)
                    {
                        var danceAct = song != null && song.Act != TsundereActStyle.None ? song.Act : TsundereActStyle.IdolTsunDance;
                        var danceFace = song != null && song.Face != TsundereFaceExpr.Auto ? song.Face : TsundereFaceExpr.Elated;
                        float danceDur = song != null && song.EstDuration > 1.0f ? Mathf.Clamp(song.EstDuration * 0.65f, 2.8f, 6.5f) : 4.2f;
                        TsundereChoreography.Perform(gameObject, danceAct, danceDur, danceFace, TsundereEmoteKind.MusicNotes, isBackupDancer: true);
                        return;
                    }
                }
            }

            if (Time.time < _nextSkitAt) return;
            if (Time.time < _nextGlobalSkitAt)
            {
                _nextSkitAt = Time.time + World.Rand(8.0f, 16.0f);
                return;
            }
            float interval = Mathf.Max(6.0f, TsundereConfig.MemeIntervalSeconds.Value);
            _nextSkitAt = Time.time + World.Rand(interval * 0.78f, interval * 1.28f);

            // Strict proximity rule: spontaneous skits ONLY fire when Beatrix is within MaxSoundDistance!
            if (dist > maxDist || !_actor.Free) return;
            if (TsundereChoreography.IsPerforming(gameObject, out _) || TsundereAudioPlayer.IsPlayingOn(gameObject)) return;

            if (PlayRandomSkit(preferAnime: true, force: false))
                _nextGlobalSkitAt = Time.time + Mathf.Max(22.0f, interval * 0.65f);
        }

        public bool PlayRandomSkit(bool preferAnime = true, bool force = false)
        {
            if (_actor == null || !_actor.Alive || IsPetrifiedStatue()) return false;
            if (!force && (!CanStartChoreography || _actor.Asleep)) return false;

            if (!force && TsundereAudioPlayer.IsStageSongActive(out var lead, out var song) &&
                lead != null && lead.Pointer != gameObject.Pointer &&
                (lead.transform.position - transform.position).sqrMagnitude <= 11f * 11f)
            {
                var danceAct = song != null && song.Act != TsundereActStyle.None ? song.Act : TsundereActStyle.IdolTsunDance;
                var danceFace = song != null && song.Face != TsundereFaceExpr.Auto ? song.Face : TsundereFaceExpr.Elated;
                TsundereChoreography.Perform(gameObject, danceAct, 4.5f, danceFace, TsundereEmoteKind.MusicNotes, isBackupDancer: true);
                return true;
            }

            bool excludeAngry = !force && IsCalmInCorral();
            var entry = TsundereSoundCatalog.PickRandomWeighted(preferAnime, excludeAngry);
            if (!force && entry != null &&
                (entry.Category == TsundereSoundCategory.AnimeSong || entry.Category == TsundereSoundCategory.MemeSong) &&
                Time.time < _nextGlobalSongAt)
            {
                var fallbackCat = World.Chance(0.35f) ? TsundereSoundCategory.MemeReaction : TsundereSoundCategory.AnimeReaction;
                entry = TsundereSoundCatalog.PickRandom(fallbackCat, excludeAngry);
                if (entry == null) entry = TsundereSoundCatalog.PickRandom(TsundereSoundCategory.AnimeReaction, excludeAngry);
            }
            if (entry == null || string.IsNullOrEmpty(entry.Id)) return false;

            bool ok = PlaySoundAndAct(entry.Id, force);
            if (ok && (entry.Category == TsundereSoundCategory.AnimeSong || entry.Category == TsundereSoundCategory.MemeSong))
                _nextGlobalSongAt = Time.time + 85.0f;
            return ok;
        }

        public bool PlaySoundAndAct(string soundId, bool force = false)
        {
            if (_actor == null || !_actor.Alive || string.IsNullOrWhiteSpace(soundId) || IsPetrifiedStatue()) return false;
            if (!force && (!CanStartChoreography || _actor.Asleep)) return false;

            var entry = ResolveSoundEntry(soundId);
            string actualId = entry != null ? entry.Id : soundId.Trim();

            bool played = TsundereAudioPlayer.PlayOnSlime(gameObject, actualId, interruptCurrent: force);
            if (!played && !force) return false;

            float dur = entry != null && entry.EstDuration > 0.25f ? entry.EstDuration : 3.0f;
            var clip = TsundereAudioPlayer.GetClip(actualId);
            if (clip != null && clip.length > 0.25f) dur = clip.length;

            var act = entry != null && entry.Act != TsundereActStyle.None ? entry.Act : TsundereActStyle.TalkBounce;
            var face = entry != null ? entry.Face : TsundereFaceExpr.Auto;
            var emote = entry != null ? entry.Emote : TsundereEmoteKind.None;

            float choreoDur = force ? Mathf.Clamp(dur, 0.8f, 18.0f) : Mathf.Clamp(dur, 0.8f, 5.8f);
            TsundereChoreography.Perform(gameObject, act, choreoDur, face, emote, isBackupDancer: false);

            if (entry != null && TsundereConfig.SpeechBubbles.Value)
            {
                bool ru = TsundereLines.IsRussianLocale();
                string cap = ru ? entry.CaptionRu : entry.CaptionEn;
                if (string.IsNullOrEmpty(cap))
                    cap = !string.IsNullOrEmpty(entry.CaptionRu) ? entry.CaptionRu : entry.CaptionEn;
                if (!string.IsNullOrEmpty(cap) && (force || Time.time - _lastSpeechAt >= Mathf.Max(1.0f, TsundereConfig.SpeechCooldown.Value)))
                {
                    if (TsundereSpeechHud.SayText(transform, cap, _mood, Scale, force: force, duration: Mathf.Clamp(dur, 2.5f, 4.5f)))
                        _lastSpeechAt = Time.time;
                }
            }

            return played || force;
        }

        public void OnBeatrixAction(TsunderePlayerAction action)
        {
            if (action == TsunderePlayerAction.None || _actor == null || !_actor.Alive) return;
            if (_actor.Held || !CanStartChoreography) return;
            if (_actor.Asleep)
            {
                if (action != TsunderePlayerAction.WokeFromSleep &&
                    action != TsunderePlayerAction.NightVisit &&
                    action != TsunderePlayerAction.FlashlightShined &&
                    action != TsunderePlayerAction.PulseOrShoot)
                    return;
                if (_actor.Emotions != null)
                {
                    try { _actor.Emotions.SetAsleep(false); } catch { }
                }
            }

            _lastBeatrixActionAt = Time.time;
            bool calmCorral = IsCalmInCorral();
            if (calmCorral && (action == TsunderePlayerAction.SprintingBy || action == TsunderePlayerAction.JetpackHover))
                return;

            TsundereTrigger trig;
            TsundereMood mood;
            TsundereActStyle act;
            TsundereFaceExpr face;
            TsundereEmoteKind emote;
            string soundId;
            float dur = 2.8f;
            bool keepExactDur = false;

            switch (action)
            {
                case TsunderePlayerAction.SprintingBy:
                    trig = TsundereTrigger.BeatrixSprint;
                    mood = TsundereMood.PoutTurnAway;
                    act = TsundereActStyle.TalkBounce;
                    face = TsundereFaceExpr.Angry;
                    emote = TsundereEmoteKind.AngerVein;
                    soundId = PickElevenForTrigger(TsundereTrigger.BeatrixSprint);
                    if (soundId == null && TsundereConfig.AllowJpTalkBlips)
                        soundId = ResolveSoundId(TsundereSoundCatalog.IdYahoo);
                    dur = 2.1f;
                    try { TsundereCurlPhysics.TriggerBounce(gameObject, 0.7f, 0.5f); } catch { }
                    break;

                case TsunderePlayerAction.BunnyJumping:
                    trig = TsundereTrigger.BeatrixJump;
                    mood = TsundereMood.ProudTsun;
                    act = TsundereActStyle.TalkBounce;
                    face = TsundereFaceExpr.Smug;
                    emote = TsundereEmoteKind.MusicNotes;
                    soundId = PickElevenForTrigger(TsundereTrigger.Idle);
                    if (soundId == null && TsundereConfig.AllowJpTalkBlips)
                        soundId = ResolveSoundId(TsundereSoundCatalog.IdYahoo);
                    dur = 2.0f;
                    break;

                case TsunderePlayerAction.JetpackHover:
                    trig = TsundereTrigger.BeatrixJetpack;
                    mood = TsundereMood.JealousTantrum;
                    soundId = PickElevenForTrigger(TsundereTrigger.BeatrixJetpack);
                    if (soundId == null)
                    {
                        soundId = World.Chance(0.5f)
                            ? ResolveSoundId("zdravstvuite", "orla", TsundereSoundCatalog.IdJoJo)
                            : ResolveSoundId("orla", "zdravstvuite", TsundereSoundCatalog.IdJoJo);
                    }
                    act = soundId != null && soundId.IndexOf("zdravstvuite", StringComparison.OrdinalIgnoreCase) >= 0
                        ? TsundereActStyle.ElmoGodAscension
                        : TsundereActStyle.EagleDiveScream;
                    face = act == TsundereActStyle.ElmoGodAscension ? TsundereFaceExpr.Smug : TsundereFaceExpr.Shock;
                    emote = TsundereEmoteKind.AngerVein;
                    dur = 3.2f;
                    break;

                case TsunderePlayerAction.SneakCreep:
                    trig = TsundereTrigger.BeatrixSneak;
                    mood = TsundereMood.FlusteredBlush;
                    act = TsundereActStyle.StealthNinjaSquat;
                    face = TsundereFaceExpr.Blush;
                    emote = TsundereEmoteKind.SweatDrop;
                    soundId = ResolveSoundId("uzbeki", TsundereSoundCatalog.IdYamete);
                    dur = 3.2f;
                    break;

                case TsunderePlayerAction.SpinOrbit:
                    trig = TsundereTrigger.BeatrixSpin;
                    mood = TsundereMood.PoutTurnAway;
                    act = TsundereActStyle.JoJoMenacingPose;
                    face = TsundereFaceExpr.Smug;
                    emote = TsundereEmoteKind.SweatDrop;
                    soundId = ResolveSoundId(TsundereSoundCatalog.IdJoJo, "bobuliatsiia", "lobotomy");
                    dur = 3.4f;
                    break;

                case TsunderePlayerAction.PulseOrShoot:
                    trig = TsundereTrigger.BeatrixPulse;
                    mood = calmCorral ? TsundereMood.FlusteredBlush : TsundereMood.JealousTantrum;
                    act = TsundereActStyle.HairRuffleFix;
                    face = TsundereFaceExpr.Shock;
                    emote = calmCorral ? TsundereEmoteKind.SweatDrop : TsundereEmoteKind.AngerVein;
                    soundId = calmCorral ? null : PickElevenForTrigger(TsundereTrigger.BeatrixPulse);
                    if (soundId == null)
                        soundId = calmCorral
                            ? ResolveSoundId(TsundereSoundCatalog.IdYamete, TsundereSoundCatalog.IdAnimeAh)
                            : ResolveSoundId("snd_meme_turbina", "snd_meme_da_zavali", TsundereSoundCatalog.IdYamete);
                    dur = 2.5f;
                    keepExactDur = true;
                    try { TsundereCurlPhysics.TriggerRuffle(gameObject, 1.4f, 1.25f); } catch { }
                    break;

                case TsunderePlayerAction.FlashlightShined:
                    trig = TsundereTrigger.FlashlightBlind;
                    mood = calmCorral ? TsundereMood.FlusteredBlush : TsundereMood.PoutTurnAway;
                    act = TsundereActStyle.DazzledShield;
                    face = TsundereFaceExpr.Blink;
                    emote = calmCorral ? TsundereEmoteKind.SweatDrop : TsundereEmoteKind.AngerVein;
                    soundId = PickElevenForTrigger(TsundereTrigger.FlashlightBlind);
                    if (soundId == null)
                        soundId = ResolveSoundId("snd_meme_shocked", TsundereSoundCatalog.IdAnimeAh, TsundereSoundCatalog.IdYamete);
                    dur = 2.4f;
                    keepExactDur = true;
                    break;

                case TsunderePlayerAction.PhotoFraming:
                    trig = TsundereTrigger.PhotoPose;
                    mood = _trust >= 0.55f ? TsundereMood.SecretDere : TsundereMood.FlusteredBlush;
                    act = TsundereActStyle.CameraIdolPose;
                    face = TsundereFaceExpr.Smug;
                    emote = TsundereEmoteKind.FloatingHearts;
                    soundId = PickElevenForTrigger(TsundereTrigger.PhotoPose);
                    if (soundId == null)
                        soundId = ResolveSoundId("snd_meme_mogged", TsundereSoundCatalog.IdNyaa, TsundereSoundCatalog.IdGirlVoice);
                    dur = 2.8f;
                    keepExactDur = true;
                    break;

                case TsunderePlayerAction.NightVisit:
                    trig = TsundereTrigger.NightDrowsy;
                    mood = TsundereMood.FlusteredBlush;
                    act = TsundereActStyle.SleepyHeadNod;
                    face = TsundereFaceExpr.Blink;
                    emote = TsundereEmoteKind.SweatDrop;
                    soundId = PickElevenForTrigger(TsundereTrigger.NightDrowsy);
                    if (soundId == null)
                        soundId = ResolveSoundId(TsundereSoundCatalog.IdAnimeAh, "snd_meme_brain_fart", TsundereSoundCatalog.IdSempai);
                    dur = 3.0f;
                    keepExactDur = true;
                    break;

                case TsunderePlayerAction.IdleAfk:
                    trig = TsundereTrigger.BeatrixAfk;
                    mood = TsundereMood.ProudTsun;
                    act = TsundereActStyle.IdolTsunDance;
                    face = TsundereFaceExpr.Smug;
                    emote = TsundereEmoteKind.MusicNotes;
                    soundId = ResolveSoundId(TsundereSoundCatalog.IdTsunSong, TsundereSoundCatalog.IdGirlVoice);
                    dur = 4.6f;
                    break;

                case TsunderePlayerAction.WokeFromSleep:
                    trig = TsundereTrigger.BeatrixWakeUp;
                    mood = calmCorral ? TsundereMood.FlusteredBlush : TsundereMood.PoutTurnAway;
                    act = calmCorral ? TsundereActStyle.SleepyHeadNod : TsundereActStyle.MorningAlarmTantrum;
                    face = calmCorral ? TsundereFaceExpr.Blink : TsundereFaceExpr.Angry;
                    emote = calmCorral ? TsundereEmoteKind.SweatDrop : TsundereEmoteKind.AngerVein;
                    soundId = calmCorral ? null : PickElevenForTrigger(TsundereTrigger.BeatrixWakeUp);
                    if (soundId == null)
                        soundId = calmCorral
                            ? ResolveSoundId(TsundereSoundCatalog.IdOhayo, TsundereSoundCatalog.IdTuturu)
                            : ResolveSoundId(TsundereSoundCatalog.IdWakeup, "budilnik", TsundereSoundCatalog.IdOhayo);
                    dur = 3.5f;
                    break;

                case TsunderePlayerAction.TookDamage:
                    trig = TsundereTrigger.BeatrixHurt;
                    mood = TsundereMood.FlusteredBlush;
                    act = TsundereActStyle.LaughGiggle;
                    face = TsundereFaceExpr.Blush;
                    emote = TsundereEmoteKind.SweatDrop;
                    soundId = PickElevenForTrigger(TsundereTrigger.BeatrixHurt);
                    if (soundId == null) soundId = ResolveSoundId("cat_laugh", TsundereSoundCatalog.IdNyaa, "sad_meow");
                    dur = 2.8f;
                    break;

                case TsunderePlayerAction.FreshArrival:
                default:
                    trig = TsundereTrigger.BeatrixArrive;
                    mood = _trust >= 0.55f ? TsundereMood.SecretDere : TsundereMood.ProudTsun;
                    act = _trust >= 0.55f ? TsundereActStyle.IdolTsunDance : TsundereActStyle.BatiaSwagger;
                    face = _trust >= 0.55f ? TsundereFaceExpr.Elated : TsundereFaceExpr.Smug;
                    emote = _trust >= 0.55f ? TsundereEmoteKind.FloatingHearts : TsundereEmoteKind.None;
                    soundId = PickElevenForTrigger(TsundereTrigger.BeatrixArrive);
                    if (soundId == null)
                    {
                        soundId = _trust >= 0.55f
                            ? ResolveSoundId(TsundereSoundCatalog.IdTuturu, TsundereSoundCatalog.IdOhayo)
                            : ResolveSoundId(TsundereSoundCatalog.IdOhayo, "saliut", TsundereSoundCatalog.IdTuturu);
                    }
                    dur = 2.8f;
                    break;
            }

            dur = Mathf.Clamp(dur, 1.6f, 4.2f);
            SetMood(mood, Mathf.Max(3.5f, dur));
            if (soundId != null)
            {
                var entry = TsundereSoundCatalog.Get(soundId);
                if (!keepExactDur && entry != null && entry.EstDuration > 0.4f)
                    dur = Mathf.Clamp(entry.EstDuration, 1.6f, 4.2f);
                if (TsundereAudioPlayer.PlayOnSlime(gameObject, soundId, interruptCurrent: true))
                    NoteVoiceHold(soundId);
            }
            TsundereChoreography.Perform(gameObject, act, dur, face, emote, isBackupDancer: false);
            Say(trig, mood, force: true, duration: Mathf.Clamp(dur, 3.0f, 4.5f));
        }

        // ------------------------------------------------------------------ v3.0 SquashWobble Sync, Collisions & World Sensors

        public void RefreshSquashWobble(bool clearAndRescan = false)
        {
            try
            {
                var listSw = GetComponentsInChildren<SquashWobbleViaShader>(true);
                if (listSw == null || listSw.Length == 0) return;

                var allRenderers = GetComponentsInChildren<Renderer>(true);
                int childRendererCount = allRenderers != null ? allRenderers.Length : 0;

                for (int sIdx = 0; sIdx < listSw.Length; sIdx++)
                {
                    var sw = listSw[sIdx];
                    if (sw == null) continue;

                    bool needConfirm = clearAndRescan;
                    var list = sw.renderers;
                    if (list != null)
                    {
                        if (clearAndRescan)
                        {
                            list.Clear();
                            needConfirm = true;
                        }
                        else
                        {
                            for (int i = list.Count - 1; i >= 0; i--)
                            {
                                var r = list[i];
                                if (ReferenceEquals(r, null) || r.WasCollected || r == null)
                                {
                                    list.RemoveAt(i);
                                    needConfirm = true;
                                }
                            }
                            if (list.Count == 0 || list.Count < childRendererCount)
                                needConfirm = true;
                        }
                    }
                    else
                    {
                        needConfirm = true;
                    }

                    if (needConfirm)
                    {
                        sw.ConfirmRenderers();
                    }

                    list = sw.renderers;
                    if (list != null)
                    {
                        for (int i = list.Count - 1; i >= 0; i--)
                        {
                            var r = list[i];
                            if (ReferenceEquals(r, null) || r.WasCollected || r == null)
                                list.RemoveAt(i);
                        }
                    }
                }
            }
            catch { }
        }

        void OnCollisionEnter(Collision col)
        {
            try
            {
                HandleCollisionEnter(col);
            }
            catch { }
        }

        void HandleCollisionEnter(Collision col)
        {
            if (!_started || _actor == null || !_actor.Alive || _actor.Held || col == null) return;
            if (TsundereShowcase.IsActive || Time.time < _nextCollisionReactAt) return;

            GameObject otherGo = col.gameObject;
            if (otherGo == null || otherGo.Pointer == gameObject.Pointer) return;

            Rigidbody otherRb = col.rigidbody;
            if (otherRb == null) otherRb = otherGo.GetComponentInParent<Rigidbody>();
            if (otherRb == null) return; // Ignore static terrain, walls, and corral barriers

            float sqrVel = col.relativeVelocity.sqrMagnitude;
            if (sqrVel < 3.0f) return;

            if (World.DistToPlayer(transform.position) > 16.5f) return;

            IdentifiableType otherType = World.IdentOf(otherGo);
            if (otherType == null && otherRb.gameObject != null)
                otherType = World.IdentOf(otherRb.gameObject);

            string otherName = otherType != null && !string.IsNullOrEmpty(otherType.name)
                ? otherType.name
                : (otherGo.name != null ? otherGo.name : "");

            // 1) Non-fruit foods -> WrongFoodSnub (PickyFoodKick + gentle push away)
            if (IsWrongFoodForMe(otherType, otherName))
            {
                _nextCollisionReactAt = Time.time + 6.5f;
                _nextWrongFoodScanReactAt = Time.time + 16.0f;
                TriggerWrongFoodSnub(otherRb.gameObject != null ? otherRb.gameObject : otherGo, otherRb);
                return;
            }

            // Do not scold edible fruits when hungry so SlimeEat can chomp them peacefully
            if (otherType != null && _actor.Def != null && DietTools.Eats(_actor.Def, otherType) && _actor.Hunger >= 0.20f)
                return;

            // 2) High-speed plorts, crates, toys, resources, or fast-launched slimes -> HitByObject
            if (IsCalmInCorral()) return;
            bool isSlime = DietTools.IsSlime(otherType);
            if (isSlime && sqrVel < 16.0f) return; // Ignore gentle slime-to-slime idle hops

            bool isPlort = DietTools.IsPlort(otherType) || ContainsKeyword(otherName, "Plort");
            bool isToy = (otherType != null && otherType.Is<ToyDefinition>()) ||
                         ContainsKeyword(otherName, "Toy", "Ball", "Plush", "Stuffed", "Yarn");
            bool isCrateOrProp = ContainsKeyword(otherName, "Crate", "Container", "Resource", "Stone", "Jelly", "Wax", "Oil", "Diamond", "Shard");

            if (isPlort || isToy || isCrateOrProp || isSlime || sqrVel >= 11.0f)
            {
                _nextCollisionReactAt = Time.time + 14.0f;
                TriggerHitByObject();
            }
        }

        void UpdateWorldSensors(float dist)
        {
            if (!World.InGame || dist > 11.0f || !_actor.Free || _actor.Asleep || _pendingPostMealAt > 0f) return;

            // 1) Nearby Tarr within 16m -> TarrPanic
            if (Time.time >= _nextTarrPanicAt)
            {
                foreach (var a in World.ActorsNear(transform.position, 16.0f))
                {
                    if (a == null || a.identType == null || string.IsNullOrEmpty(a.identType.name)) continue;
                    if (a.identType.name.IndexOf("Tarr", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _nextTarrPanicAt = Time.time + 18.0f;
                        TriggerTarrPanic(a.transform.position);
                        return;
                    }
                }
            }

            if (TsundereChoreography.IsPerforming(gameObject, out _)) return;

            // 2) Nearby wrong food (veggies/meat) within 2.5m -> WrongFoodSnub
            if (Time.time >= _nextWrongFoodScanReactAt)
            {
                foreach (var a in World.ActorsNear(transform.position, 2.5f))
                {
                    if (a == null || a.identType == null) continue;
                    if (IsWrongFoodForMe(a.identType, a.identType.name))
                    {
                        _nextWrongFoodScanReactAt = Time.time + 20.0f;
                        _nextCollisionReactAt = Time.time + 6.5f;
                        TriggerWrongFoodSnub(a.gameObject, a.GetComponent<Rigidbody>());
                        return;
                    }
                }
            }

            // 3) Nearby 2nd TsundereSlimeBehaviour within 2.6m -> TsundereRivalChat dual-slime argument
            if (!IsCalmInCorral() && Time.time >= _nextRivalChatAt && Time.time >= _nextGlobalRivalChatAt)
            {
                float maxRivalSqr = 2.6f * 2.6f;
                for (int i = All.Count - 1; i >= 0; i--)
                {
                    var peer = All[i];
                    if (peer == null) { All.RemoveAt(i); continue; }
                    if (peer.Pointer == Pointer || !peer._started || peer._actor == null || !peer._actor.Alive) continue;
                    if (!peer._actor.Free || peer._actor.Asleep || Time.time < peer._nextRivalChatAt) continue;
                    if (peer.IsCalmInCorral()) continue;
                    if (TsundereChoreography.IsPerforming(peer.gameObject, out _)) continue;
                    if ((peer.transform.position - transform.position).sqrMagnitude <= maxRivalSqr)
                    {
                        _nextRivalChatAt = Time.time + 30.0f;
                        peer._nextRivalChatAt = Time.time + 30.0f;
                        _nextGlobalRivalChatAt = Time.time + 22.0f;
                        TriggerTwinRivalry(peer);
                        return;
                    }
                }
            }

            // 4) Rain / Storm / Strong Wind outdoor fuss -> RainWindFuss
            if (Time.time >= _nextWeatherFussAt)
            {
                bool stormy = ForgeWeather.IsActive(WeatherKind.Rain | WeatherKind.Thunder | WeatherKind.Wind | WeatherKind.SlimeRain) ||
                              ForgeWeather.WindIntensity >= 0.62f;
                if (stormy && !Physics.Raycast(transform.position + Vector3.up * 0.4f, Vector3.up, 12f, World.GroundMask, QueryTriggerInteraction.Ignore))
                {
                    _nextWeatherFussAt = Time.time + 55.0f;
                    SetMood(TsundereMood.PoutTurnAway, 3.8f);
                    try { TsundereCurlPhysics.TriggerRuffle(gameObject, 1.35f, 1.05f); } catch { }
                    TsundereChoreography.Perform(gameObject, TsundereActStyle.HairRuffleFix, 2.4f, TsundereFaceExpr.Angry, TsundereEmoteKind.SweatDrop, isBackupDancer: false);
                    Say(TsundereTrigger.RainWindFuss, TsundereMood.PoutTurnAway);
                }
            }
        }

        bool IsWrongFoodForMe(IdentifiableType t, string rawName)
        {
            if (t != null)
            {
                if (DietTools.IsSlime(t) || DietTools.IsPlort(t) || t.Is<ToyDefinition>()) return false;
                if (_actor != null && _actor.Def != null && DietTools.Eats(_actor.Def, t)) return false;
                if (Library.fruits != null && Idents.InGroup(Library.fruits, t)) return false;
                if ((Library.veggies != null && Idents.InGroup(Library.veggies, t)) ||
                    (Library.meat != null && Idents.InGroup(Library.meat, t)))
                    return true;
            }

            if (string.IsNullOrEmpty(rawName)) return false;
            if (ContainsKeyword(rawName, "Fruit", "Cuberry", "Pogo", "MintMango", "PricklePear", "Pomegranate", "Kookadoba", "PhaseLemon"))
                return false;

            return ContainsKeyword(rawName,
                "Veggie", "Meat", "Hen", "Chick", "Roostro", "Carrot", "Beet", "Oca", "Parsnip", "Lettuce");
        }

        static bool ContainsKeyword(string text, params string[] keywords)
        {
            if (string.IsNullOrEmpty(text) || keywords == null) return false;
            for (int i = 0; i < keywords.Length; i++)
            {
                if (!string.IsNullOrEmpty(keywords[i]) &&
                    text.IndexOf(keywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        public void TriggerWrongFoodSnub(GameObject foodGo, Rigidbody foodRb)
        {
            EndShyWindow();
            SetMood(TsundereMood.PoutTurnAway, 3.8f);

            if (foodRb != null && !foodRb.isKinematic)
            {
                Vector3 push = foodGo != null ? (foodGo.transform.position - transform.position) : transform.forward;
                push.y = 0f;
                if (push.sqrMagnitude < 1e-4f) push = transform.forward;
                push.Normalize();
                foodRb.AddForce(push * 3.8f + Vector3.up * 2.1f, ForceMode.VelocityChange);
            }

            string clip = PickElevenForTrigger(TsundereTrigger.WrongFoodSnub);
            if (clip == null) clip = ResolveSoundId("snd_meme_wrong_buzzer", "wrong_buzzer");
            if (clip != null && TsundereAudioPlayer.PlayOnSlime(gameObject, clip, interruptCurrent: true))
                NoteVoiceHold(clip);
            else
                PlaySfx(TsundereVisuals.SfxHmph, 0.88f);

            TsundereChoreography.Perform(gameObject, TsundereActStyle.PickyFoodKick, 2.4f, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, isBackupDancer: false);
            try { TsundereCurlPhysics.TriggerBounce(gameObject, 0.85f, 0.65f); } catch { }
            Say(TsundereTrigger.WrongFoodSnub, TsundereMood.PoutTurnAway, force: true, duration: 3.4f);
        }

        public void TriggerHitByObject()
        {
            EndShyWindow();
            SetMood(TsundereMood.JealousTantrum, 4.0f);

            string clip = PickElevenForTrigger(TsundereTrigger.HitByObject);
            if (clip == null) clip = ResolveSoundId("snd_meme_da_zavali", "snd_meme_punch", TsundereSoundCatalog.IdYamete);
            if (clip != null && TsundereAudioPlayer.PlayOnSlime(gameObject, clip, interruptCurrent: true))
                NoteVoiceHold(clip);
            else
                PlaySfx(TsundereVisuals.SfxBakaPop, 0.90f);

            TsundereChoreography.Perform(gameObject, TsundereActStyle.MorningAlarmTantrum, 2.5f, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, isBackupDancer: false);
            try { TsundereCurlPhysics.TriggerBounce(gameObject, 1.15f, 0.85f); } catch { }
            Say(TsundereTrigger.HitByObject, TsundereMood.JealousTantrum, force: true, duration: 3.4f);
        }

        public void TriggerTarrPanic(Vector3 hazardPos)
        {
            EndShyWindow();
            if (_actor != null) _actor.SetEmotion(SlimeEmotions.Emotion.FEAR, 0.95f);
            SetMood(TsundereMood.FlusteredBlush, 4.5f);

            if (_rb != null && !_rb.isKinematic && IsGrounded())
            {
                Vector3 away = transform.position - hazardPos;
                away.y = 0f;
                if (away.sqrMagnitude < 1e-4f) away = -transform.forward;
                away.Normalize();
                _rb.AddForce(away * 3.4f + Vector3.up * 3.3f, ForceMode.VelocityChange);
            }

            string clip = PickElevenForTrigger(TsundereTrigger.TarrPanic);
            if (clip == null) clip = ResolveSoundId("snd_meme_zhenshchina", "zhenshchina", TsundereSoundCatalog.IdYamete);
            if (clip != null && TsundereAudioPlayer.PlayOnSlime(gameObject, clip, interruptCurrent: true))
                NoteVoiceHold(clip);

            TsundereChoreography.Perform(gameObject, TsundereActStyle.PanicZhenshchina, 2.9f, TsundereFaceExpr.Cry, TsundereEmoteKind.SweatDrop, isBackupDancer: false);
            try { TsundereCurlPhysics.TriggerRuffle(gameObject, 1.25f, 1.15f); } catch { }
            Say(TsundereTrigger.TarrPanic, TsundereMood.FlusteredBlush, force: true, duration: 3.6f);
        }

        public void TriggerTwinRivalry(TsundereSlimeBehaviour rival)
        {
            SetMood(TsundereMood.ProudTsun, 4.0f);

            if (rival != null && rival._actor != null && rival._actor.Alive)
            {
                Vector3 delta = rival.transform.position - transform.position;
                delta.y = 0f;
                if (delta.sqrMagnitude > 1e-4f)
                {
                    Vector3 dir = delta.normalized;
                    _turnTargetRot = Quaternion.LookRotation(dir, Vector3.up);
                    _turningUntil = Time.time + 0.35f;
                    rival._turnTargetRot = Quaternion.LookRotation(-dir, Vector3.up);
                    rival._turningUntil = Time.time + 0.35f;
                }

                rival.SetMood(TsundereMood.PoutTurnAway, 4.0f);
                TsundereChoreography.Perform(rival.gameObject, TsundereActStyle.TalkBounce, 2.9f, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, isBackupDancer: false);
                try { TsundereCurlPhysics.TriggerBounce(rival.gameObject, 0.85f, 0.6f); } catch { }
                TsundereSpeechHud.Say(rival.transform, TsundereTrigger.TsundereRivalChat, TsundereMood.PoutTurnAway, rival.Scale, force: true, duration: 3.3f);
            }

            string clip = PickElevenForTrigger(TsundereTrigger.TsundereRivalChat);
            if (clip == null) clip = ResolveSoundId("snd_meme_mogged", TsundereSoundCatalog.IdGirlVoice);
            if (clip != null && TsundereAudioPlayer.PlayOnSlime(gameObject, clip, interruptCurrent: true))
                NoteVoiceHold(clip);
            else
                PlaySfx(TsundereVisuals.SfxHmph, 0.88f);

            TsundereChoreography.Perform(gameObject, TsundereActStyle.CameraIdolPose, 2.9f, TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein, isBackupDancer: false);
            try { TsundereCurlPhysics.TriggerBounce(gameObject, 0.9f, 0.65f); } catch { }
            Say(TsundereTrigger.TsundereRivalChat, TsundereMood.ProudTsun, force: true, duration: 3.3f);
        }

        public void TriggerLargoGrowShock()
        {
            EndShyWindow();
            SetMood(TsundereMood.FlusteredBlush, 4.5f);

            string clip = PickElevenForTrigger(TsundereTrigger.LargoGrowShock);
            if (clip == null) clip = ResolveSoundId(TsundereSoundCatalog.IdYamete, "snd_meme_shocked", TsundereSoundCatalog.IdAnimeAh);
            if (clip != null && TsundereAudioPlayer.PlayOnSlime(gameObject, clip, interruptCurrent: true))
                NoteVoiceHold(clip);
            else
                PlaySfx(TsundereVisuals.SfxBlushSteam, 0.88f);

            TsundereChoreography.Perform(gameObject, TsundereActStyle.YameteShiver, 2.8f, TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, isBackupDancer: false);
            try { TsundereCurlPhysics.TriggerBounce(gameObject, 1.1f, 0.85f); } catch { }
            Say(TsundereTrigger.LargoGrowShock, TsundereMood.FlusteredBlush, force: true, duration: 3.6f);
        }

        void UpdateAmbientSpeech(float dist, bool clearLos)
        {
            if (!World.InGame || dist > 8.5f || !clearLos || _actor.Asleep) return;
            if (_mood == TsundereMood.JealousTantrum || _pendingPostMealAt > 0f) return;
            if (TsundereChoreography.IsPerforming(gameObject, out _)) return;

            if (_trust >= 0.60f && Time.time >= _nextHighTrustSayAt)
            {
                _nextHighTrustSayAt = Time.time + 22f;
                SetMood(TsundereMood.SecretDere, 5.0f);

                string dereClip = PickElevenForTrigger(TsundereTrigger.HighTrustDere);
                if (dereClip == null)
                {
                    dereClip = World.Chance(0.38f)
                        ? ResolveSoundId(TsundereSoundCatalog.IdTsunSong, TsundereSoundCatalog.IdNyaa)
                        : (World.Chance(0.5f)
                            ? ResolveSoundId(TsundereSoundCatalog.IdRomance, TsundereSoundCatalog.IdNyaa)
                            : ResolveSoundId(TsundereSoundCatalog.IdNyaa));
                }
                if (dereClip != null && TsundereAudioPlayer.PlayOnSlime(gameObject, dereClip, interruptCurrent: false))
                {
                    NoteVoiceHold(dereClip);
                    bool isSong = string.Equals(dereClip, TsundereSoundCatalog.IdTsunSong, StringComparison.OrdinalIgnoreCase);
                    bool isSax = string.Equals(dereClip, TsundereSoundCatalog.IdRomance, StringComparison.OrdinalIgnoreCase);
                    TsundereChoreography.Perform(gameObject,
                        isSong ? TsundereActStyle.IdolTsunDance : (isSax ? TsundereActStyle.SaxophoneRomance : TsundereActStyle.TalkBounce),
                        isSong ? 5.0f : 3.2f,
                        TsundereFaceExpr.Elated,
                        isSong ? TsundereEmoteKind.MusicNotes : TsundereEmoteKind.FloatingHearts,
                        isBackupDancer: false);
                }
                else
                {
                    TsundereEmoteProps.Show(transform, TsundereEmoteKind.FloatingHearts, 3.0f, Scale);
                }

                Say(TsundereTrigger.HighTrustDere, TsundereMood.SecretDere);
                if (TsundereConfig.DereGifts.Value && Time.time >= _nextGiftAt && World.Chance(0.35f))
                    TriggerDereGift(false);
                return;
            }

            if (_actor.Hunger >= 0.72f)
            {
                Say(TsundereTrigger.Hungry, TsundereMood.PoutTurnAway);
                return;
            }

            Say(TsundereTrigger.Idle, _mood);
        }

        // ------------------------------------------------------------------ Public / Dev Helpers

        public void SetFaceOverride(TsundereFaceExpr expr, float duration = 12.0f)
        {
            _faceOverride = expr;
            _faceOverrideUntil = expr == TsundereFaceExpr.Auto || duration <= 0f ? 0f : Time.time + duration;
            try
            {
                TsundereVisuals.ApplyFaceOverride(gameObject, _swap, expr);
                RefreshSquashWobble(clearAndRescan: false);
                if (expr == TsundereFaceExpr.Auto)
                    SyncFacialExpression(_mood);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.faceov", "ApplyFaceOverride: " + e.Message);
            }
        }

        internal void SetShowcaseMood(TsundereMood mood, float duration = 4.5f)
        {
            _forcedMoodUntil = Time.time + duration;
            SetMood(mood, duration);
        }

        public void ForceMood(TsundereMood mood, float duration = 8.0f)
        {
            _forcedMoodUntil = Time.time + duration;
            if (mood == TsundereMood.JealousTantrum)
                _actor.SetEmotion(SlimeEmotions.Emotion.AGITATION, Mathf.Max(_actor.Agitation, 0.88f));
            else if (_actor.Agitation > 0.4f)
                _actor.SetEmotion(SlimeEmotions.Emotion.AGITATION, 0.15f);

            SetMood(mood, duration);
            switch (mood)
            {
                case TsundereMood.PoutTurnAway:
                    PlaySfx(TsundereVisuals.SfxHmph, 0.9f);
                    TsundereEmoteProps.Show(transform, TsundereEmoteKind.AngerVein, 2.5f, Scale);
                    try { TsundereCurlPhysics.TriggerBounce(gameObject, 0.9f, 0.6f); } catch { }
                    break;
                case TsundereMood.JealousTantrum:
                    PlaySfx(TsundereVisuals.SfxBakaPop, 0.9f);
                    TsundereEmoteProps.Show(transform, TsundereEmoteKind.AngerVein, 3.5f, Scale);
                    break;
                case TsundereMood.FlusteredBlush:
                    PlaySfx(TsundereVisuals.SfxBlushSteam, 0.85f);
                    TryPlayElevenTriggerOnSlime(TsundereTrigger.StareClose, interrupt: true, bypassCooldown: true);
                    TsundereEmoteProps.Show(transform, TsundereEmoteKind.SweatDrop, 3.0f, Scale);
                    break;
                case TsundereMood.SecretDere:
                    {
                        var dereId = PickElevenForTrigger(TsundereTrigger.HighTrustDere, bypassCooldown: true);
                        if (dereId == null) dereId = ResolveSoundId(TsundereSoundCatalog.IdNyaa, TsundereSoundCatalog.IdRomance);
                        if (dereId != null && TsundereAudioPlayer.PlayOnSlime(gameObject, dereId, interruptCurrent: false))
                            NoteVoiceHold(dereId);
                        else
                            PlaySfx(TsundereVisuals.SfxDerePurr, 0.9f);
                        TsundereEmoteProps.Show(transform, TsundereEmoteKind.FloatingHearts, 3.5f, Scale);
                        break;
                    }
            }
        }

        public bool TriggerDereGift(bool forceSpawn = true)
        {
            if (!forceSpawn && (!TsundereConfig.DereGifts.Value || Time.time < _nextGiftAt)) return false;
            _nextGiftAt = Time.time + 45.0f;

            EndShyWindow();
            if (_actor.Agitation > 0.2f) _actor.SetEmotion(SlimeEmotions.Emotion.AGITATION, 0.05f);
            SetMood(TsundereMood.SecretDere, 6.0f);

            string dereClip = PickElevenForTrigger(TsundereTrigger.DereGift, bypassCooldown: forceSpawn);
            if (dereClip == null)
            {
                dereClip = World.Chance(0.45f)
                    ? ResolveSoundId(TsundereSoundCatalog.IdRomance, TsundereSoundCatalog.IdNyaa)
                    : ResolveSoundId(TsundereSoundCatalog.IdNyaa, TsundereSoundCatalog.IdRomance);
            }
            if (dereClip != null && TsundereAudioPlayer.PlayOnSlime(gameObject, dereClip, interruptCurrent: true))
                NoteVoiceHold(dereClip);
            else
                PlaySfx(TsundereVisuals.SfxDerePurr, 0.9f);

            TsundereEmoteProps.Show(transform, TsundereEmoteKind.FloatingHearts, 3.6f, Scale);

            var cam = Camera.main;
            Vector3 viewerPos = cam != null ? cam.transform.position : World.PlayerPos + Vector3.up * 1.1f;
            Vector3 toViewer = viewerPos - transform.position;
            Vector3 horiz = new Vector3(toViewer.x, 0f, toViewer.z);
            float viewerDist = horiz.magnitude;
            Vector3 dir = viewerDist > 0.01f ? horiz / viewerDist : transform.forward;

            if (_rb != null && !_rb.isKinematic && IsGrounded())
                _rb.AddForce(dir * 2.0f + Vector3.up * 3.4f, ForceMode.VelocityChange);
            else
                Wobble(new Vector3(0f, 2.6f, 1.0f));

            GameObject giftGo = null;
            var giftType = TsundereMod.PlortType;
            if (giftType == null) giftType = DietTools.Produce(_actor != null ? _actor.Def : null);
            if (giftType != null)
            {
                float bestSqr = 4.5f * 4.5f;
                foreach (var a in World.ActorsNear(transform.position, 4.5f))
                {
                    if (a == null || a.identType == null || a.identType.Pointer != giftType.Pointer) continue;
                    var aRb = a.GetComponent<Rigidbody>();
                    if (aRb == null || aRb.isKinematic) continue;
                    float s = (a.transform.position - transform.position).sqrMagnitude;
                    if (s < bestSqr) { bestSqr = s; giftGo = a.gameObject; }
                }
                if (giftGo == null)
                {
                    Vector3 spawnPos = transform.position + dir * (0.48f * Scale) + Vector3.up * (0.72f * Scale);
                    giftGo = World.Spawn(giftType, spawnPos);
                }
            }

            if (giftGo != null)
            {
                var pRb = giftGo.GetComponent<Rigidbody>();
                if (pRb != null && !pRb.isKinematic)
                {
                    float stopFromViewer = Mathf.Clamp(viewerDist * 0.62f, 1.15f, 1.65f);
                    float travelDist = Mathf.Max(0.45f, viewerDist - stopFromViewer);
                    Vector3 landingPos = transform.position + dir * travelDist;
                    if (World.GroundBelow(landingPos + Vector3.up * 2.5f, out var hit, 8f))
                        landingPos.y = hit.point.y + 0.22f;
                    else
                        landingPos.y = transform.position.y + 0.15f;

                    Vector3 delta = landingPos - giftGo.transform.position;
                    Vector3 hDelta = new Vector3(delta.x, 0f, delta.z);
                    float tFlight = Mathf.Clamp(0.52f + hDelta.magnitude * 0.08f, 0.52f, 1.05f);
                    float g = Mathf.Abs(Physics.gravity.y);
                    if (g < 1f) g = 9.81f;
                    Vector3 vel = hDelta / tFlight + Vector3.up * (delta.y / tFlight + 0.5f * g * tFlight);
                    pRb.linearVelocity = vel;
                    pRb.angularVelocity = new Vector3(1.4f, 5.2f, 0.9f);
                }
            }

            _turnTargetRot = Quaternion.LookRotation(-dir, Vector3.up);
            _turningUntil = Time.time + 0.4f;
            try { TsundereCurlPhysics.TriggerBounce(gameObject, 0.7f, 0.5f); } catch { }

            Say(TsundereTrigger.DereGift, TsundereMood.SecretDere, force: true);
            return giftGo != null;
        }

        public void TriggerBakaBoop()
        {
            _jealousCooldownUntil = Time.time + 11.0f;
            EnterJealousTantrum(false);
            try { TsundereCurlPhysics.TriggerBounce(gameObject, 0.9f, 0.6f); } catch { }

            int dmg = TsundereConfig.PinchDamage.Value;
            float dist = World.DistToPlayer(_actor != null ? _actor.Center : transform.position);
            if (dmg > 0 && dist <= 4.0f)
            {
                _nextPinchAt = Time.time + 8.0f;
                Dmg.Player(dmg, gameObject, "SlimeAttack");
            }
        }

        public void SetTrust(float val)
        {
            _trust = Mathf.Clamp01(val);
            if (_trust >= 0.60f && _mood != TsundereMood.JealousTantrum)
                SetMood(TsundereMood.SecretDere, 8.0f);
            else if (_trust < 0.60f && _mood == TsundereMood.SecretDere)
                SetMood(TsundereMood.ProudTsun, 4.0f);
        }

        public long TryGetActorId()
        {
            try
            {
                IdentifiableActor ia = _identActor != null ? _identActor : GetComponent<IdentifiableActor>();
                if (ia == null) ia = GetComponentInParent<IdentifiableActor>();
                if (ia == null) return 0L;
                return ia.GetActorId().Value;
            }
            catch
            {
                return 0L;
            }
        }

        public void RestorePersistedTrust(float trust, TsundereMood mood)
        {
            _trust = Mathf.Clamp01(trust);
            TsundereMood resolved = mood;
            if (!Enum.IsDefined(typeof(TsundereMood), resolved))
            {
                resolved = _trust >= 0.62f ? TsundereMood.SecretDere : TsundereMood.ProudTsun;
            }

            _mood = resolved;
            if (resolved == TsundereMood.ProudTsun || (resolved == TsundereMood.SecretDere && _trust >= 0.60f))
            {
                _moodUntil = 0f;
            }
            else
            {
                _moodUntil = Time.time + 6.0f;
            }

            if (_started)
            {
                ApplyMood(_mood, wobble: false);
            }
            else
            {
                _visualDirty = true;
            }
        }

        public bool IsPetrifiedStatue()
        {
            if (!gameObject.activeInHierarchy) return true;
            if (_ringtailStatue != null) return true;

            try
            {
                IdentifiableActor ia = _identActor != null ? _identActor : GetComponent<IdentifiableActor>();
                if (ia != null)
                {
                    ActorModel model = ia._model;
                    if (model != null)
                    {
                        SlimeModel sm = model.TryCast<SlimeModel>();
                        if (sm != null && sm.isStatue) return true;
                        if (model.TryCast<StatueFormModel>() != null) return true;
                    }
                }

                if (_applicator != null && _applicator.Appearance != null)
                {
                    string appName = _applicator.Appearance.name;
                    if (!string.IsNullOrEmpty(appName) &&
                        (appName.IndexOf("Stone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         appName.IndexOf("Statue", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        return true;
                    }
                }
            }
            catch { }

            return false;
        }

        void RefreshVacGuard()
        {
            if (_vac == null && _actor != null)
                _vac = _actor.Vac;
            if (_vac == null) return;

            try
            {
                if (_vac.IsHeld() || _vac.IsCaptive() || _vac.IsLaunched())
                {
                    _postVacGuardUntil = Time.time + 0.55f;
                    _badScaleTimer = 0f;
                }
            }
            catch { }
        }

        bool IsHibernating()
        {
            if (_regionMember == null) return false;
            try
            {
                return _regionMember._hibernating;
            }
            catch
            {
                return false;
            }
        }

        public bool SimulateEat(IdentifiableType food)
        {
            if (food == null)
            {
                food = Idents.FindByHints(new[] { "Cuberry" }, IdentKind.Food);
                if (food == null) food = Idents.FindByHints(new[] { "Pogo" }, IdentKind.Food);
            }
            if (food == null) return false;

            var eat = _actor != null ? _actor.Eat : GetComponent<SlimeEat>();
            float beforeEat = _lastEatEventAt;
            bool isFav = IsFavoriteFood(food);
            Vector3 fxPos = transform.position + transform.forward * 0.42f + Vector3.up * (0.35f * Scale);
            GameObject foodGo = World.Spawn(food, fxPos);

            if (eat != null)
            {
                try
                {
                    var fxPrefab = isFav && eat.EatFavoriteFX != null ? eat.EatFavoriteFX : eat.EatFX;
                    if (fxPrefab != null)
                        FXHelpers.SpawnAndPlayFX(fxPrefab, fxPos, transform.rotation);
                }
                catch { }

                try
                {
                    var produceIds = new Il2CppSystem.Collections.Generic.List<IdentifiableType>();
                    eat.GetProducedIds(food, produceIds);
                    if (produceIds.Count > 0)
                    {
                        var emptyList = new Il2CppSystem.Collections.Generic.List<IdentifiableType>();
                        eat.EatImmediate(foodGo, food, produceIds, emptyList, true, 0.0);
                    }
                }
                catch (Exception e)
                {
                    ForgeLog.WarnOnce("tsun.simeat", "SimulateEat EatImmediate: " + e.Message);
                }
            }

            if (foodGo != null) World.Despawn(foodGo, "TsundereSlime.SimulateEat");

            if (_lastEatEventAt <= beforeEat)
            {
                var produce = DietTools.Produce(_actor != null ? _actor.Def : null);
                if (produce == null) produce = TsundereMod.PlortType;
                int count = isFav ? 2 : 1;
                if (produce != null)
                {
                    for (int i = 0; i < count; i++)
                    {
                        var p = World.Spawn(produce, transform.position + Vector3.up * (0.65f * Scale) + transform.right * ((i - 0.5f) * 0.3f));
                        var pRb = p != null ? p.GetComponent<Rigidbody>() : null;
                        if (pRb != null && !pRb.isKinematic)
                            pRb.linearVelocity = transform.forward * 1.6f + Vector3.up * 2.4f + transform.right * ((i - 0.5f) * 1.1f);
                    }
                }
                OnEatFood(food);
            }
            return true;
        }

        // ------------------------------------------------------------------ Helpers

        string PickElevenForTrigger(TsundereTrigger trigger, bool bypassCooldown = false)
        {
            if (TsundereConfig.IsPhraseVoiceMuted) return null;
            bool allowJp = TsundereConfig.AllowElevenJapanese;
            bool allowRu = TsundereConfig.AllowElevenRussian;
            if (!allowJp && !allowRu) return null;

            if (!bypassCooldown && Time.time < _nextElevenVoiceAt) return null;
            if (TsundereChoreography.IsPerforming(gameObject, out var activeAct) && activeAct == TsundereActStyle.MinecraftChomp)
                return null;

            string elId = null;
            try { elId = TsundereElevenVoicePack.PickForTrigger(trigger, allowJapanese: allowJp, allowRussian: allowRu); }
            catch { elId = null; }

            if (string.IsNullOrEmpty(elId) || !TsundereMod.HasEmbeddedWav(elId))
                return null;
            return elId;
        }

        bool TryPlayElevenTriggerOnSlime(TsundereTrigger trigger, bool interrupt, bool bypassCooldown = false)
        {
            string elId = PickElevenForTrigger(trigger, bypassCooldown);
            if (elId == null) return false;
            if (!TsundereAudioPlayer.PlayOnSlime(gameObject, elId, interruptCurrent: interrupt))
                return false;
            NoteVoiceHold(elId);
            return true;
        }

        void NoteVoiceHold(string soundId)
        {
            var entry = TsundereSoundCatalog.Get(soundId);
            float hold = entry != null && entry.EstDuration > 0.5f ? Mathf.Clamp(entry.EstDuration, 2.5f, 6.0f) : 2.8f;
            _nextElevenVoiceAt = Time.time + hold;
            TsundereMod.NoteDirectVoicePlayed(gameObject, hold);
        }

        public static TsundereSoundEntry ResolveSoundEntry(params string[] hints)
        {
            if (hints == null || hints.Length == 0) return null;
            IReadOnlyList<TsundereSoundEntry> all = null;
            try { all = TsundereSoundCatalog.All; } catch { }

            for (int h = 0; h < hints.Length; h++)
            {
                string q = hints[h];
                if (string.IsNullOrWhiteSpace(q)) continue;
                q = q.Trim();

                try
                {
                    var exact = TsundereSoundCatalog.Get(q);
                    if (exact != null) return exact;
                }
                catch { }

                if (all != null)
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        var e = all[i];
                        if (e != null && !string.IsNullOrEmpty(e.Id) &&
                            e.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                            return e;
                    }
                }
            }
            return null;
        }

        public static string ResolveSoundId(params string[] hints)
        {
            var e = ResolveSoundEntry(hints);
            if (e != null && !string.IsNullOrEmpty(e.Id)) return e.Id;
            if (hints != null)
            {
                var assets = ModAssets.Of<TsundereMod>();
                for (int i = 0; i < hints.Length; i++)
                {
                    string h = hints[i];
                    if (string.IsNullOrWhiteSpace(h)) continue;
                    string clean = h.Trim();
                    if (assets.Has(clean.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? clean : clean + ".wav"))
                        return clean;
                }
            }
            return null;
        }

        void SetMood(TsundereMood mood, float duration)
        {
            bool wasTantrum = _mood == TsundereMood.JealousTantrum;
            _mood = mood;
            _moodUntil = duration > 0f ? Time.time + duration : 0f;
            if (wasTantrum && mood != TsundereMood.JealousTantrum && _actor != null && _actor.Agitation > 0.35f)
                _actor.SetEmotion(SlimeEmotions.Emotion.AGITATION, 0.18f);
            ApplyMood(mood, wobble: true);
        }

        void ApplyMood(TsundereMood mood, bool wobble)
        {
            try
            {
                TsundereVisuals.ApplyMoodVisual(gameObject, _swap, mood, _isLargo);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.moodvis", "ApplyMoodVisual: " + e.Message);
            }

            RefreshSquashWobble(clearAndRescan: false);

            Gfx.SetEmitting(_blushFx, mood == TsundereMood.FlusteredBlush);
            Gfx.SetEmitting(_jealousFx, mood == TsundereMood.JealousTantrum);
            Gfx.SetEmitting(_dereFx, mood == TsundereMood.SecretDere);

            if (_faceOverride != TsundereFaceExpr.Auto)
            {
                try { TsundereVisuals.ApplyFaceOverride(gameObject, _swap, _faceOverride); } catch { }
            }
            else if (!TsundereChoreography.IsPerforming(gameObject, out _))
            {
                SyncFacialExpression(mood);
            }

            if (wobble)
            {
                switch (mood)
                {
                    case TsundereMood.PoutTurnAway: Wobble(new Vector3(0f, 1.9f, -1.0f)); break;
                    case TsundereMood.JealousTantrum: Wobble(new Vector3(0f, 3.1f, 0f)); break;
                    case TsundereMood.FlusteredBlush: Wobble(new Vector3(0f, 2.2f, 0f)); break;
                    case TsundereMood.SecretDere: Wobble(new Vector3(0f, 1.8f, 0.6f)); break;
                }
            }
        }

        void SyncFacialExpression(TsundereMood mood)
        {
            if (_actor != null && _actor.Asleep) return;
            try
            {
                if (_faceAnim != null)
                {
                    _faceAnim.SetShouldBlush(mood == TsundereMood.FlusteredBlush);
                    switch (mood)
                    {
                        case TsundereMood.JealousTantrum:
                            _faceAnim.SetState(SlimeFaceAnimator.SlimeFaceStates.ANGRY);
                            break;
                        case TsundereMood.PoutTurnAway:
                            _faceAnim.SetState(SlimeFaceAnimator.SlimeFaceStates.GRIMACE);
                            break;
                        case TsundereMood.SecretDere:
                            _faceAnim.SetState(SlimeFaceAnimator.SlimeFaceStates.ELATED);
                            break;
                        default:
                            _faceAnim.SetState(SlimeFaceAnimator.SlimeFaceStates.HAPPY);
                            break;
                    }
                }
                if (_applicator != null)
                {
                    switch (mood)
                    {
                        case TsundereMood.FlusteredBlush:
                            _applicator.SetExpression(SlimeFace.SlimeExpression.BLUSH);
                            break;
                        case TsundereMood.JealousTantrum:
                        case TsundereMood.PoutTurnAway:
                            _applicator.SetExpression(SlimeFace.SlimeExpression.ANGRY);
                            break;
                        case TsundereMood.SecretDere:
                            _applicator.SetExpression(SlimeFace.SlimeExpression.ELATED);
                            break;
                        default:
                            _applicator.SetExpression(SlimeFace.SlimeExpression.HAPPY);
                            break;
                    }
                }
            }
            catch { }
        }

        void Wobble(Vector3 impulse)
        {
            if (_rubberBone == null) return;
            try { _rubberBone.AddImpulseForce(impulse); } catch { }
        }

        bool Say(TsundereTrigger trigger, TsundereMood mood, bool force = false, float duration = 3.4f)
        {
            if (!TsundereConfig.SpeechBubbles.Value) return false;
            float cd = Mathf.Max(0.5f, TsundereConfig.SpeechCooldown.Value);
            if (!force && Time.time - _lastSpeechAt < cd) return false;

            bool shown = TsundereSpeechHud.Say(transform, trigger, mood, Scale, force, duration);
            if (shown)
            {
                _lastSpeechAt = Time.time;
                if (!TsundereConfig.IsPhraseVoiceMuted &&
                    !TsundereConfig.AllowJpTalkBlips &&
                    !TsundereConfig.AllowElevenRussian &&
                    Time.time - _lastMainSfxAt > 0.3f)
                    PlaySfx(TsundereVisuals.SfxSpeechPip, 0.55f);
            }
            return shown;
        }

        void PlaySfx(string wavKey, float volume)
        {
            try
            {
                _lastMainSfxAt = Time.time;
                var cue = Snd.Cue(ModAssets.Of<TsundereMod>(), wavKey, false, volume, 20f, wavKey);
                if (cue != null) Snd.Play(cue, transform.position);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.sfx." + wavKey, $"PlaySfx {wavKey}: {e.Message}");
            }
        }

        bool IsGrounded()
        {
            float s = _actor != null ? Mathf.Max(0.5f, _actor.Scale) : 1f;
            return Physics.Raycast(transform.position + Vector3.up * (0.15f * s), Vector3.down, 0.9f * s, World.GroundMask, QueryTriggerInteraction.Ignore);
        }
    }
}
