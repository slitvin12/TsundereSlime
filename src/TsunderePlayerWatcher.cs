using System;
using System.Collections.Generic;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.Player.CharacterController;
using Il2CppMonomiPark.SlimeRancher.Slime;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace TsundereSlime
{
    public enum TsunderePlayerAction
    {
        None = 0, SprintingBy = 1, BunnyJumping = 2, JetpackHover = 3, SneakCreep = 4,
        SpinOrbit = 5, PulseOrShoot = 6, IdleAfk = 7, WokeFromSleep = 8, TookDamage = 9, FreshArrival = 10,
        FlashlightShined = 11, PhotoFraming = 12, NightVisit = 13
    }

    public static class TsunderePlayerWatcher
    {
        const float PollInterval = 0.12f;
        const float GlobalTriggerSpacing = 8.0f;
        const float ExplicitPulseMinSpacing = 0.9f;

        const float RadiusSprint = 7.2f;
        const float RadiusBunnyJump = 9.5f;
        const float RadiusJetpack = 10.5f;
        const float RadiusSneak = 5.5f;
        const float RadiusSpinOrbit = 9.5f;
        const float RadiusPulseWave = 10.5f;
        const float RadiusIdleAfk = 8.0f;
        const float RadiusWokeSleep = 12.0f;
        const float RadiusTookDamage = 10.5f;
        const float RadiusFreshArrival = 10.0f;
        const float RadiusFlashlight = 7.2f;
        const float FlashlightMaxAngleDeg = 26.0f;
        const float PhotoMinDistance = 1.7f;
        const float PhotoMaxDistance = 4.5f;
        const float PhotoMaxAimAngleDeg = 15.0f;
        const float RadiusNightVisit = 7.5f;
        const float RadiusVacpackPlushie = 8.0f;
        const float PlushiePerSlimeCooldown = 25.0f;
        const float PlushieMultiSlimeSpacing = 2.2f;
        const float FreshArrivalResetDistance = 28.0f;
        const float DefaultHearDistance = 10.5f;

        struct AngleSample
        {
            public float Time;
            public float DeltaDeg;
        }

        struct CachedSlimeComponents
        {
            public GameObject OwnerGo;
            public Vacuumable Vac;
            public SlimeEmotions Emotions;
        }

        static readonly float[] _actionCooldownUntil = new float[16];
        static readonly List<float> _jumpTimes = new List<float>(8);
        static readonly List<AngleSample> _orbitSamples = new List<AngleSample>(48);
        static readonly List<AngleSample> _yawSamples = new List<AngleSample>(32);
        static readonly Dictionary<IntPtr, CachedSlimeComponents> _slimeCache = new Dictionary<IntPtr, CachedSlimeComponents>();
        static readonly List<Light> _playerLights = new List<Light>(8);
        static readonly HashSet<IntPtr> _seenLightPtrs = new HashSet<IntPtr>();
        static readonly Dictionary<IntPtr, float> _plushieSlimeCooldownUntil = new Dictionary<IntPtr, float>();

        static bool _wasInGame;
        static IntPtr _lastPlayerPtr;
        static IntPtr _lastCamRootPtr;
        static GameObject _cachedPlayer;
        static SRCharacterController _controller;
        static float _playerAttachedAt;
        static float _nextLightRescanAt;

        static float _nextSampleAt;
        static float _lastSampleTime;
        static float _nextGlobalTriggerAt;
        static float _lastAnyTriggerAt = -100f;

        // Per-frame edge & rotation accumulators between 0.12s polls
        static bool _hasFrameState;
        static bool _wasGroundedFrame;
        static SRCharacterController.AnimationAirborneState _prevAirborneState;
        static float _lastJumpRecordedAt = -100f;
        static bool _wasPulsingFrame;
        static float _pendingPulseWaveUntil;

        static bool _hasPrevFrameCam;
        static Vector3 _prevFrameCamFwd;
        static float _prevFrameCamYawDeg;
        static bool _hasPrevFrameCamYaw;
        static float _frameSignedYawAccumDeg;
        static float _frameCamAngleAccumDeg;

        // Sample-to-sample player motion & timers
        static bool _hasPrevSample;
        static Vector3 _prevPlayerPos;
        static float _sprintTimer;
        static float _vacSprintTimer;
        static float _jetpackHoverTimer;
        static float _vacJetpackTimer;
        static float _nextVacShakenAt;
        static float _sneakTimer;
        static float _idleAfkTimer;
        static float _flashlightTimer;
        static float _photoFramingTimer;
        static float _nightVisitTimer;
        static float _nextAnyPlushieReactAt;

        // SpinOrbit around nearest slime
        static IntPtr _orbitTargetPtr;
        static bool _hasPrevOrbitAngle;
        static float _prevOrbitAngleDeg;

        // Sleep wake-up state
        static bool _hasPendingWakeUp;
        static float _wakeUpWindowExpiresAt = -1f;

        // Health tracking
        static bool _hasLastHealth;
        static int _lastHealth = -1;

        // Fresh arrival state
        static bool _armedFreshArrival = true;
        static bool _hadCloseSlime;
        static Vector3 _lastClosePlayerPos;

        public static TsunderePlayerAction LastAction { get; private set; } = TsunderePlayerAction.None;

        public static void NotifyPlayerSlept()
        {
            _hasPendingWakeUp = true;
            _wakeUpWindowExpiresAt = -1f;
        }

        public static void SimulateAction(TsunderePlayerAction action)
        {
            if (action == TsunderePlayerAction.None) return;

            try
            {
                LastAction = action;

                float hearLimit = GetHearLimit();
                float maxActionDist = action == TsunderePlayerAction.WokeFromSleep
                    ? Mathf.Max(RadiusWokeSleep, hearLimit)
                    : hearLimit;

                TsundereSlimeBehaviour nearest = FindNearestFreeSlime(maxActionDist, maxActionDist, out _, allowSleeping: true);
                if (nearest != null)
                {
                    nearest.OnBeatrixAction(action);
                }

                if (action == TsunderePlayerAction.SprintingBy || action == TsunderePlayerAction.JetpackHover)
                {
                    if (TsundereInventoryChat.HasTsundereInVacpack(out int vacCount, out _) && vacCount > 0)
                    {
                        bool forceInv = nearest == null;
                        TsundereInventoryChat.Trigger(TsundereInventoryTrigger.ShakenSprintJetpack, forceInv);
                    }
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.watcher.sim", "TsunderePlayerWatcher.SimulateAction: " + e.Message);
            }
        }

        public static void Reset()
        {
            _wasInGame = false;
            _lastPlayerPtr = IntPtr.Zero;
            _lastCamRootPtr = IntPtr.Zero;
            _cachedPlayer = null;
            _controller = null;
            _playerAttachedAt = 0f;
            _nextLightRescanAt = 0f;

            _nextSampleAt = 0f;
            _lastSampleTime = 0f;
            _nextGlobalTriggerAt = 0f;
            _lastAnyTriggerAt = -100f;
            Array.Clear(_actionCooldownUntil, 0, _actionCooldownUntil.Length);

            _hasFrameState = false;
            _wasGroundedFrame = true;
            _prevAirborneState = SRCharacterController.AnimationAirborneState.GROUNDED;
            _lastJumpRecordedAt = -100f;
            _wasPulsingFrame = false;
            _pendingPulseWaveUntil = 0f;

            _hasPrevFrameCam = false;
            _prevFrameCamFwd = Vector3.forward;
            _prevFrameCamYawDeg = 0f;
            _hasPrevFrameCamYaw = false;
            _frameSignedYawAccumDeg = 0f;
            _frameCamAngleAccumDeg = 0f;

            _hasPrevSample = false;
            _prevPlayerPos = Vector3.zero;
            _sprintTimer = 0f;
            _vacSprintTimer = 0f;
            _jetpackHoverTimer = 0f;
            _vacJetpackTimer = 0f;
            _nextVacShakenAt = 0f;
            _sneakTimer = 0f;
            _idleAfkTimer = 0f;
            _flashlightTimer = 0f;
            _photoFramingTimer = 0f;
            _nightVisitTimer = 0f;
            _nextAnyPlushieReactAt = 0f;

            _orbitTargetPtr = IntPtr.Zero;
            _hasPrevOrbitAngle = false;
            _prevOrbitAngleDeg = 0f;

            _jumpTimes.Clear();
            _orbitSamples.Clear();
            _yawSamples.Clear();
            _slimeCache.Clear();
            _playerLights.Clear();
            _seenLightPtrs.Clear();
            _plushieSlimeCooldownUntil.Clear();

            _hasPendingWakeUp = false;
            _wakeUpWindowExpiresAt = -1f;

            _hasLastHealth = false;
            _lastHealth = -1;

            _armedFreshArrival = true;
            _hadCloseSlime = false;
            _lastClosePlayerPos = Vector3.zero;

            LastAction = TsunderePlayerAction.None;
        }

        public static void Tick()
        {
            if (!IsActiveGameplayScene())
            {
                if (_wasInGame)
                {
                    _wasInGame = false;
                    _cachedPlayer = null;
                    _controller = null;
                    _lastPlayerPtr = IntPtr.Zero;
                    _lastCamRootPtr = IntPtr.Zero;
                    _playerLights.Clear();
                    _seenLightPtrs.Clear();
                    _hasPrevSample = false;
                    _hasFrameState = false;
                    _hasPrevFrameCam = false;
                    _hasLastHealth = false;
                    _armedFreshArrival = true;
                }
                return;
            }

            if (Time.timeScale <= 0f || IsPauseMenuOpen()) return;

            try
            {
                GameObject player = World.Player;
                if (player == null) return;

                EnsurePlayerAttached(player);

                // Lightweight per-frame capture for short edges (jumps, MMB pulse wave rising edge) & camera yaw
                CaptureFrameSignals(player);

                float now = Time.time;
                if (now < _nextSampleAt) return;

                float sampleDt = _hasPrevSample ? (now - _lastSampleTime) : PollInterval;
                if (sampleDt <= 0.001f) sampleDt = PollInterval;
                _lastSampleTime = now;
                _nextSampleAt = now + PollInterval;

                EvaluateSample(player, now, sampleDt);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.watcher.tick", "TsunderePlayerWatcher.Tick: " + e.Message);
            }
        }

        // ------------------------------------------------------------------ Setup & Frame Edge Capture

        static void EnsurePlayerAttached(GameObject player)
        {
            IntPtr ptr = player.Pointer;
            if (_wasInGame && ptr == _lastPlayerPtr && _cachedPlayer != null) return;

            _wasInGame = true;
            _lastPlayerPtr = ptr;
            _lastCamRootPtr = IntPtr.Zero;
            _cachedPlayer = player;
            _playerAttachedAt = Time.time;
            _nextLightRescanAt = 0f;
            _playerLights.Clear();
            _seenLightPtrs.Clear();

            _controller = player.GetComponent<SRCharacterController>();
            if (_controller == null)
                _controller = player.GetComponentInChildren<SRCharacterController>(true);

            _prevPlayerPos = player.transform.position;
            _lastSampleTime = Time.time;
            _hasPrevSample = true;
            _hasFrameState = false;
            _hasPrevFrameCam = false;
            _hasPrevFrameCamYaw = false;
            _frameSignedYawAccumDeg = 0f;
            _frameCamAngleAccumDeg = 0f;
            _wasPulsingFrame = false;
            _pendingPulseWaveUntil = 0f;

            _sprintTimer = 0f;
            _jetpackHoverTimer = 0f;
            _sneakTimer = 0f;
            _idleAfkTimer = 0f;
            _flashlightTimer = 0f;
            _photoFramingTimer = 0f;
            _nightVisitTimer = 0f;
            _jumpTimes.Clear();
            _orbitSamples.Clear();
            _yawSamples.Clear();
            _orbitTargetPtr = IntPtr.Zero;
            _hasPrevOrbitAngle = false;

            int hp = ReadCurrHealth();
            if (hp >= 0)
            {
                _lastHealth = hp;
                _hasLastHealth = true;
            }
            else
            {
                _hasLastHealth = false;
            }

            // Scene load / respawn re-arms FreshArrival (subject to its > 25s cooldown)
            _armedFreshArrival = true;
        }

        static void CaptureFrameSignals(GameObject player)
        {
            float now = Time.time;

            // 1) Controller jump takeoff & Middle-Mouse Pulse Wave rising-edge detection ONLY (NEVER VacPack.Shot)
            if (_controller != null)
            {
                try
                {
                    bool grounded = _controller.IsGrounded;
                    var airState = _controller.GetAnimationAirborneState();
                    Vector3 vel = _controller.Velocity;

                    if (_hasFrameState)
                    {
                        bool enteredJumpState = airState == SRCharacterController.AnimationAirborneState.JUMPING
                            && _prevAirborneState != SRCharacterController.AnimationAirborneState.JUMPING;
                        bool launchedUpward = _wasGroundedFrame && !grounded && vel.y > 1.65f;

                        if ((enteredJumpState || launchedUpward) && now - _lastJumpRecordedAt >= 0.28f)
                        {
                            _lastJumpRecordedAt = now;
                            _jumpTimes.Add(now);
                        }
                    }

                    _wasGroundedFrame = grounded;
                    _prevAirborneState = airState;
                    _hasFrameState = true;

                    bool pulsing = _controller.IsUsingPulseWave;
                    if (pulsing && !_wasPulsingFrame)
                    {
                        _pendingPulseWaveUntil = now + 0.40f;
                    }
                    _wasPulsingFrame = pulsing;
                }
                catch { }
            }

            // 2) Alias-free per-frame camera rotation delta
            Camera cam = Camera.main;
            Transform lookTr = cam != null ? cam.transform : player.transform;
            Vector3 fwd = lookTr.forward;
            if (fwd.sqrMagnitude > 1e-4f)
            {
                fwd.Normalize();
                if (_hasPrevFrameCam)
                {
                    _frameCamAngleAccumDeg += Vector3.Angle(_prevFrameCamFwd, fwd);
                }
                _prevFrameCamFwd = fwd;
                _hasPrevFrameCam = true;

                Vector2 flat = new Vector2(fwd.x, fwd.z);
                if (flat.sqrMagnitude > 0.02f)
                {
                    float yawDeg = Mathf.Atan2(flat.x, flat.y) * Mathf.Rad2Deg;
                    if (_hasPrevFrameCamYaw)
                    {
                        _frameSignedYawAccumDeg += Mathf.DeltaAngle(_prevFrameCamYawDeg, yawDeg);
                    }
                    _prevFrameCamYawDeg = yawDeg;
                    _hasPrevFrameCamYaw = true;
                }
            }
        }

        // ------------------------------------------------------------------ 0.12s Sensor Evaluation

        static void EvaluateSample(GameObject player, float now, float sampleDt)
        {
            Vector3 playerPos = player.transform.position;
            Vector3 disp = playerPos - _prevPlayerPos;
            _prevPlayerPos = playerPos;

            // Guard against teleports or long pause hiccups
            bool teleported = sampleDt > 0.65f || disp.sqrMagnitude > 6.5f * 6.5f;
            float clampedDt = Mathf.Clamp(sampleDt, 0.02f, 0.35f);

            Vector2 horizDisp = new Vector2(disp.x, disp.z);
            float dispHorizSpeed = teleported ? 0f : (horizDisp.magnitude / clampedDt);
            float dispTotalSpeed = teleported ? 0f : (disp.magnitude / clampedDt);

            bool ctrlGrounded = true;
            bool ctrlSprinting = false;
            float ctrlHorizSpeed = dispHorizSpeed;
            float ctrlVertSpeed = teleported ? 0f : (disp.y / clampedDt);

            if (_controller != null)
            {
                try
                {
                    ctrlGrounded = _controller.IsGrounded;
                    ctrlSprinting = _controller.IsSprinting;
                    Vector3 v = _controller.Velocity;
                    ctrlHorizSpeed = new Vector2(v.x, v.z).magnitude;
                    ctrlVertSpeed = v.y;
                }
                catch { }
            }
            else
            {
                ctrlGrounded = World.Grounded(player.transform, 1f);
                if (!teleported && _wasGroundedFrame && !ctrlGrounded && ctrlVertSpeed > 1.8f && now - _lastJumpRecordedAt >= 0.32f)
                {
                    _lastJumpRecordedAt = now;
                    _jumpTimes.Add(now);
                }
                _wasGroundedFrame = ctrlGrounded;
            }

            float horizSpeed = teleported ? 0f : Mathf.Max(dispHorizSpeed, ctrlHorizSpeed);
            float gentleSpeed = teleported ? 0f : dispHorizSpeed;

            // Consume per-frame camera deltas accumulated over this 0.12s window
            float sampleSignedYawDeg = teleported ? 0f : _frameSignedYawAccumDeg;
            float sampleCamAngleDeg = teleported ? 0f : _frameCamAngleAccumDeg;
            _frameSignedYawAccumDeg = 0f;
            _frameCamAngleAccumDeg = 0f;

            // Ground height check via Physics.Raycast down with World.GroundMask
            float heightAboveGround = MeasureHeightAboveGround(playerPos, ctrlGrounded);

            // Nearest free world Tsundere slime
            PruneSlimeCacheIfNeeded();
            float hearLimit = GetHearLimit();
            Camera cam = Camera.main;
            TsundereSlimeBehaviour nearestAny = FindNearestFreeSlime(float.MaxValue, float.MaxValue, out float nearestDist, allowSleeping: false);
            bool hasFreeSlime = nearestAny != null;

            // Update FreshArrival far/close arming state before checking triggers
            bool readyAfterAttach = now - _playerAttachedAt >= 0.5f;
            bool triggeredFreshArrival = readyAfterAttach && UpdateFreshArrivalState(playerPos, hasFreeSlime, nearestDist);

            // 1) Health tracking (always update _lastHealth so old damage never fires late)
            bool tookDamageNow = CheckHealthDropped();

            // 2) Sleep wake-up window maintenance
            if (_hasPendingWakeUp)
            {
                if (_wakeUpWindowExpiresAt < 0f)
                    _wakeUpWindowExpiresAt = now + 45.0f;
                else if (now > _wakeUpWindowExpiresAt)
                    _hasPendingWakeUp = false;
            }

            // 3) Sprinting state + Vacpack shaken sustain
            bool isSprintingNow = !teleported && ((ctrlSprinting && horizSpeed > 3.5f) || horizSpeed > 8.5f);
            if (isSprintingNow)
            {
                if (hasFreeSlime && nearestDist <= RadiusSprint)
                    _sprintTimer += clampedDt;
                else
                    _sprintTimer = Mathf.Max(0f, _sprintTimer - clampedDt * 2f);

                _vacSprintTimer += clampedDt;
            }
            else
            {
                _sprintTimer = 0f;
                _vacSprintTimer = Mathf.Max(0f, _vacSprintTimer - clampedDt * 2f);
            }

            // 4) Jetpack hover state (y - groundY > 2.2m for > 0.65s) + Vacpack shaken sustain
            bool isHoveringHigh = !teleported && !ctrlGrounded && heightAboveGround > 2.2f;
            if (isHoveringHigh)
            {
                _jetpackHoverTimer += clampedDt;
                _vacJetpackTimer += clampedDt;
            }
            else
            {
                _jetpackHoverTimer = 0f;
                _vacJetpackTimer = Mathf.Max(0f, _vacJetpackTimer - clampedDt * 2f);
            }

            // Notify inventory chat if sprinting or jetpack hover sustains while carrying Tsundere in vacpack
            if ((_vacSprintTimer >= 1.30f || _vacJetpackTimer >= 0.80f) && now >= _nextVacShakenAt)
            {
                if (TsundereInventoryChat.HasTsundereInVacpack(out int vacCount, out _) && vacCount > 0)
                {
                    _nextVacShakenAt = now + 16.0f;
                    _vacSprintTimer = 0f;
                    _vacJetpackTimer = 0f;
                    TsundereInventoryChat.Trigger(TsundereInventoryTrigger.ShakenSprintJetpack, false);
                }
            }

            // 5) Prune airborne jump window (3.5s)
            for (int i = _jumpTimes.Count - 1; i >= 0; i--)
            {
                if (now - _jumpTimes[i] > 3.5f)
                    _jumpTimes.RemoveAt(i);
            }

            // 6) SneakCreep timer (0.35 < speed < 2.2 m/s within 5.5m for > 2.2s)
            if (!teleported && hasFreeSlime && nearestDist <= RadiusSneak
                && !ctrlSprinting && heightAboveGround < 1.1f
                && gentleSpeed > 0.35f && gentleSpeed < 2.2f)
            {
                _sneakTimer += clampedDt;
            }
            else if (!hasFreeSlime || nearestDist > RadiusSneak || horizSpeed >= 3.2f || ctrlSprinting || teleported)
            {
                _sneakTimer = 0f;
            }
            else
            {
                _sneakTimer = Mathf.Max(0f, _sneakTimer - clampedDt * 1.4f);
            }

            // 7) SpinOrbit sliding windows (orbit > 280 deg in 4s around nearest Tsundere OR camera yaw > 480 deg in 2s nearby)
            bool spinOrbitDetected = UpdateSpinOrbit(now, playerPos, nearestAny, nearestDist, sampleSignedYawDeg, teleported);

            // 8) FlashlightShined timer (active child flashlight/spot Light within 26 deg & 7.2m for 0.55s)
            TsundereSlimeBehaviour flashTarget = (!teleported && hasFreeSlime && nearestDist <= RadiusFlashlight + 1.5f)
                ? FindFlashlightTarget(player, cam, hearLimit, now)
                : null;
            if (flashTarget != null)
            {
                _flashlightTimer += clampedDt;
            }
            else
            {
                _flashlightTimer = Mathf.Max(0f, _flashlightTimer - clampedDt * 2.5f);
            }

            // 9) PhotoFraming timer (standing still 1.7..4.5m aiming < 15 deg at Trust >= 0.35f or crouched for 1.8s)
            bool pulseWavePending = now <= _pendingPulseWaveUntil;
            bool steadyForPhoto = !teleported && !pulseWavePending && ctrlGrounded && !ctrlSprinting
                && horizSpeed < 0.22f && dispTotalSpeed < 0.25f && sampleCamAngleDeg < 3.2f;
            TsundereSlimeBehaviour photoTarget = (steadyForPhoto && hasFreeSlime && nearestDist <= PhotoMaxDistance + 1.2f)
                ? FindPhotoFramingTarget(player, playerPos, cam, hearLimit)
                : null;
            if (photoTarget != null)
            {
                _photoFramingTimer += clampedDt;
            }
            else
            {
                _photoFramingTimer = Mathf.Max(0f, _photoFramingTimer - clampedDt * 2.0f);
            }

            // 10) NightVisit timer (within 7.5m between 01:00..05:00)
            float hour = World.Hour;
            bool isLateNight = hour >= 1.0f && hour <= 5.0f;
            TsundereSlimeBehaviour nightTarget = null;
            if (!teleported && isLateNight)
            {
                nightTarget = FindNearestFreeSlime(RadiusNightVisit, hearLimit, out float nightDist, allowSleeping: true);
                if (nightTarget != null && nightDist <= RadiusNightVisit)
                    _nightVisitTimer += clampedDt;
                else
                    _nightVisitTimer = 0f;
            }
            else
            {
                _nightVisitTimer = 0f;
            }

            // 11) IdleAfk timer (speed < 0.1f, camera delta < 1.5 deg within 8m for > 16s)
            if (!teleported && !pulseWavePending && hasFreeSlime && nearestDist <= RadiusIdleAfk
                && dispTotalSpeed < 0.1f && horizSpeed < 0.15f && sampleCamAngleDeg < 1.5f)
            {
                _idleAfkTimer += clampedDt;
            }
            else
            {
                _idleAfkTimer = 0f;
            }

            // 12) Vacpack Plushie Reaction (holding/selecting TsunderePlushToy within 8m, 25s per-slime cd)
            if (!teleported && hasFreeSlime && nearestDist <= RadiusVacpackPlushie)
            {
                EvaluateVacpackPlushieReaction(player, cam, hearLimit, now);
            }

            // ------------------------------------------------------------------ Priority Trigger Dispatch

            // Priority 1: WokeFromSleep (within 12m on next Tick after NotifyPlayerSlept)
            if (_hasPendingWakeUp)
            {
                float wakeHear = Mathf.Max(RadiusWokeSleep, hearLimit);
                TsundereSlimeBehaviour wakeTarget = FindNearestFreeSlime(RadiusWokeSleep, wakeHear, out float wakeDist, allowSleeping: true);
                if (wakeTarget != null && wakeDist <= RadiusWokeSleep && CanFire(TsunderePlayerAction.WokeFromSleep, now))
                {
                    _hasPendingWakeUp = false;
                    _armedFreshArrival = false;
                    DispatchToSlime(TsunderePlayerAction.WokeFromSleep, wakeTarget, now);
                    return;
                }
            }

            // Priority 2: TookDamage (within 10.5m)
            if (tookDamageNow && hasFreeSlime && nearestDist <= RadiusTookDamage)
            {
                if (TryFireAction(TsunderePlayerAction.TookDamage, RadiusTookDamage, hearLimit, now))
                    return;
            }

            // Priority 3: PulseOrShoot (ONLY Middle-Mouse Pulse Wave rising edge within 10.5m, 8.0s cd; NEVER VacPack.Shot)
            if (pulseWavePending)
            {
                TsundereSlimeBehaviour pulseTarget = FindNearestFreeSlime(
                    RadiusPulseWave,
                    hearLimit,
                    out float pulseDist,
                    allowSleeping: true);

                if (pulseTarget != null && pulseDist <= RadiusPulseWave && CanFireExplicitPulse(now))
                {
                    _pendingPulseWaveUntil = 0f;
                    DispatchToSlime(TsunderePlayerAction.PulseOrShoot, pulseTarget, now);
                    return;
                }
            }

            // Priority 4: FlashlightShined (active flashlight/spot Light within 26 deg & 7.2m for 0.55s, 26s cd)
            if (_flashlightTimer >= 0.55f && flashTarget != null)
            {
                if (CanFire(TsunderePlayerAction.FlashlightShined, now))
                {
                    _flashlightTimer = 0f;
                    DispatchToSlime(TsunderePlayerAction.FlashlightShined, flashTarget, now);
                    return;
                }
            }

            // Priority 5: JetpackHover (y - groundY > 2.2m for > 0.65s within 10.5m)
            if (_jetpackHoverTimer > 0.65f && hasFreeSlime && nearestDist <= RadiusJetpack)
            {
                if (TryFireAction(TsunderePlayerAction.JetpackHover, RadiusJetpack, hearLimit, now))
                {
                    _jetpackHoverTimer = 0f;
                    return;
                }
            }

            // Priority 6: BunnyJumping (>= 3 airborne jumps within 3.5s within 9.5m)
            if (_jumpTimes.Count >= 3 && heightAboveGround <= 2.4f && hasFreeSlime && nearestDist <= RadiusBunnyJump)
            {
                if (TryFireAction(TsunderePlayerAction.BunnyJumping, RadiusBunnyJump, hearLimit, now))
                {
                    _jumpTimes.Clear();
                    return;
                }
            }

            // Priority 7: SpinOrbit (orbit > 280 deg in 4s or camera spin > 480 deg in 2s nearby)
            if (spinOrbitDetected && hasFreeSlime && nearestDist <= RadiusSpinOrbit)
            {
                if (TryFireAction(TsunderePlayerAction.SpinOrbit, RadiusSpinOrbit, hearLimit, now))
                {
                    _orbitSamples.Clear();
                    _yawSamples.Clear();
                    return;
                }
            }

            // Priority 8: SprintingBy (IsSprinting or horizSpeed > 8.5 within 7.2m for >= 0.75s)
            if (_sprintTimer >= 0.75f && hasFreeSlime && nearestDist <= RadiusSprint)
            {
                if (TryFireAction(TsunderePlayerAction.SprintingBy, RadiusSprint, hearLimit, now))
                {
                    _sprintTimer = 0f;
                    return;
                }
            }

            // Priority 9: PhotoFraming (standing still 1.7..4.5m aiming < 15 deg at Trust >= 0.35 or crouched for 1.8s, 34s cd)
            if (_photoFramingTimer >= 1.8f && photoTarget != null)
            {
                if (CanFire(TsunderePlayerAction.PhotoFraming, now))
                {
                    _photoFramingTimer = 0f;
                    DispatchToSlime(TsunderePlayerAction.PhotoFraming, photoTarget, now);
                    return;
                }
            }

            // Priority 10: SneakCreep (0.35 < speed < 2.2 within 5.5m for > 2.2s)
            if (_sneakTimer > 2.2f && hasFreeSlime && nearestDist <= RadiusSneak)
            {
                if (TryFireAction(TsunderePlayerAction.SneakCreep, RadiusSneak, hearLimit, now))
                {
                    _sneakTimer = 0f;
                    return;
                }
            }

            // Priority 11: NightVisit (within 7.5m between 01:00..05:00, 65s cd)
            if (_nightVisitTimer >= 0.45f && nightTarget != null)
            {
                if (CanFire(TsunderePlayerAction.NightVisit, now))
                {
                    _nightVisitTimer = 0f;
                    _armedFreshArrival = false;
                    DispatchToSlime(TsunderePlayerAction.NightVisit, nightTarget, now);
                    return;
                }
            }

            // Priority 12: FreshArrival (first enters within 10m after > 28m away or scene load, > 25s cooldown)
            if (triggeredFreshArrival && hasFreeSlime && nearestDist <= RadiusFreshArrival)
            {
                if (TryFireAction(TsunderePlayerAction.FreshArrival, RadiusFreshArrival, hearLimit, now))
                    return;
            }

            // Priority 13: IdleAfk (speed < 0.1, cam delta < 1.5 deg within 8m for > 16s)
            if (_idleAfkTimer > 16.0f && hasFreeSlime && nearestDist <= RadiusIdleAfk)
            {
                if (TryFireAction(TsunderePlayerAction.IdleAfk, RadiusIdleAfk, hearLimit, now))
                {
                    _idleAfkTimer = 0f;
                    return;
                }
            }
        }

        // ------------------------------------------------------------------ Individual Detector Helpers

        static float MeasureHeightAboveGround(Vector3 playerPos, bool isGrounded)
        {
            Vector3 origin = playerPos + Vector3.up * 0.25f;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 60f, World.GroundMask, QueryTriggerInteraction.Ignore))
            {
                return Mathf.Max(0f, playerPos.y - hit.point.y);
            }
            return isGrounded ? 0f : 60f;
        }

        static int ReadCurrHealth()
        {
            var sc = SceneContext.Instance;
            if (sc == null) return -1;
            var ps = sc.PlayerState;
            if (ps == null) return -1;
            try { return ps.GetCurrHealth(); }
            catch { return -1; }
        }

        static bool CheckHealthDropped()
        {
            int hp = ReadCurrHealth();
            if (hp < 0) return false;

            if (!_hasLastHealth)
            {
                _lastHealth = hp;
                _hasLastHealth = true;
                return false;
            }

            bool dropped = _lastHealth > 0 && hp < _lastHealth;
            _lastHealth = hp;
            return dropped;
        }

        static bool UpdateFreshArrivalState(Vector3 playerPos, bool hasFreeSlime, float nearestDist)
        {
            if (hasFreeSlime && nearestDist > FreshArrivalResetDistance)
            {
                _armedFreshArrival = true;
            }
            else if (!hasFreeSlime && _hadCloseSlime)
            {
                if ((playerPos - _lastClosePlayerPos).sqrMagnitude > FreshArrivalResetDistance * FreshArrivalResetDistance)
                    _armedFreshArrival = true;
            }

            if (hasFreeSlime && nearestDist <= RadiusFreshArrival)
            {
                _hadCloseSlime = true;
                _lastClosePlayerPos = playerPos;
                if (_armedFreshArrival)
                {
                    _armedFreshArrival = false;
                    return true;
                }
            }
            return false;
        }

        static bool UpdateSpinOrbit(
            float now,
            Vector3 playerPos,
            TsundereSlimeBehaviour nearest,
            float nearestDist,
            float sampleSignedYawDeg,
            bool teleported)
        {
            if (teleported)
            {
                _orbitSamples.Clear();
                _yawSamples.Clear();
                _hasPrevOrbitAngle = false;
                return false;
            }

            // A) Camera yaw spin (> 480 deg in 2s nearby)
            if (Mathf.Abs(sampleSignedYawDeg) > 0.01f)
            {
                _yawSamples.Add(new AngleSample { Time = now, DeltaDeg = sampleSignedYawDeg });
            }
            float netYawDeg = 0f;
            for (int i = _yawSamples.Count - 1; i >= 0; i--)
            {
                if (now - _yawSamples[i].Time > 2.0f)
                    _yawSamples.RemoveAt(i);
                else
                    netYawDeg += _yawSamples[i].DeltaDeg;
            }

            bool nearby = nearest != null && nearestDist <= RadiusSpinOrbit;
            if (nearby && Mathf.Abs(netYawDeg) > 480f)
            {
                return true;
            }

            // B) Orbiting around nearest Tsundere (> 280 deg in 4s)
            if (!nearby)
            {
                _orbitSamples.Clear();
                _orbitTargetPtr = IntPtr.Zero;
                _hasPrevOrbitAngle = false;
                return false;
            }

            GameObject slimeGo = nearest.gameObject;
            if (slimeGo == null) return false;

            IntPtr ptr = slimeGo.Pointer;
            if (ptr != _orbitTargetPtr)
            {
                _orbitTargetPtr = ptr;
                _orbitSamples.Clear();
                _hasPrevOrbitAngle = false;
            }

            Vector3 slimePos = slimeGo.transform.position;
            Vector2 rel = new Vector2(playerPos.x - slimePos.x, playerPos.z - slimePos.z);
            float horizDist = rel.magnitude;

            if (horizDist >= 0.45f)
            {
                float angleDeg = Mathf.Atan2(rel.y, rel.x) * Mathf.Rad2Deg;
                if (_hasPrevOrbitAngle)
                {
                    float delta = Mathf.DeltaAngle(_prevOrbitAngleDeg, angleDeg);
                    if (Mathf.Abs(delta) < 135f)
                    {
                        _orbitSamples.Add(new AngleSample { Time = now, DeltaDeg = delta });
                    }
                }
                _prevOrbitAngleDeg = angleDeg;
                _hasPrevOrbitAngle = true;
            }

            float netOrbitDeg = 0f;
            for (int i = _orbitSamples.Count - 1; i >= 0; i--)
            {
                if (now - _orbitSamples[i].Time > 4.0f)
                    _orbitSamples.RemoveAt(i);
                else
                    netOrbitDeg += _orbitSamples[i].DeltaDeg;
            }

            return Mathf.Abs(netOrbitDeg) > 280f;
        }

        // ------------------------------------------------------------------ Flashlight & Photo Framing Sensors

        static void RefreshPlayerLightsIfNeeded(GameObject player, Camera cam, float now)
        {
            Transform camRoot = cam != null ? cam.transform.root : null;
            IntPtr camRootPtr = camRoot != null ? camRoot.Pointer : IntPtr.Zero;

            bool needScan = camRootPtr != _lastCamRootPtr || (_playerLights.Count == 0 && now >= _nextLightRescanAt);
            if (!needScan) return;

            _lastCamRootPtr = camRootPtr;
            _nextLightRescanAt = now + 3.0f;
            _playerLights.Clear();
            _seenLightPtrs.Clear();

            CollectCandidateLights(player != null ? player.transform : null);
            if (camRoot != null)
            {
                CollectCandidateLights(camRoot);
            }
            var sc = SceneContext.Instance;
            if (sc != null && sc.Camera != null)
            {
                CollectCandidateLights(sc.Camera.transform.root);
            }
        }

        static void CollectCandidateLights(Transform root)
        {
            if (root == null) return;
            try
            {
                foreach (var light in root.GetComponentsInChildren<Light>(true))
                {
                    if (light == null) continue;
                    IntPtr ptr = light.Pointer;
                    if (!_seenLightPtrs.Add(ptr)) continue;

                    // Ignore lights belonging to any held/nearby IdentifiableActor (e.g. Phosphor slime)
                    if (light.GetComponentInParent<IdentifiableActor>() != null) continue;

                    if (IsCandidateFlashlight(light))
                    {
                        _playerLights.Add(light);
                    }
                }
            }
            catch { }
        }

        static bool IsCandidateFlashlight(Light light)
        {
            if (light == null) return false;
            try
            {
                LightType lt = light.type;
                if (lt == LightType.Directional) return false;
                if (lt == LightType.Spot && light.range >= 3.5f) return true;

                Transform t = light.transform;
                for (int depth = 0; depth < 3 && t != null; depth++)
                {
                    string n = t.name;
                    if (!string.IsNullOrEmpty(n))
                    {
                        if (n.IndexOf("Flash", StringComparison.OrdinalIgnoreCase) >= 0
                            || n.IndexOf("Torch", StringComparison.OrdinalIgnoreCase) >= 0
                            || n.IndexOf("Headlamp", StringComparison.OrdinalIgnoreCase) >= 0
                            || n.IndexOf("Lantern", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return true;
                        }
                    }
                    t = t.parent;
                }
            }
            catch { }
            return false;
        }

        static TsundereSlimeBehaviour FindFlashlightTarget(GameObject player, Camera cam, float maxHearDistance, float now)
        {
            RefreshPlayerLightsIfNeeded(player, cam, now);
            if (_playerLights.Count == 0) return null;

            Light activeLight = null;
            for (int i = _playerLights.Count - 1; i >= 0; i--)
            {
                Light l = _playerLights[i];
                if (l == null)
                {
                    _playerLights.RemoveAt(i);
                    continue;
                }
                try
                {
                    GameObject lGo = l.gameObject;
                    if (lGo == null || !lGo.activeInHierarchy || !l.enabled) continue;
                    if (l.intensity <= 0.05f || l.range < 3.0f) continue;
                    activeLight = l;
                    break;
                }
                catch { }
            }

            if (activeLight == null) return null;

            Vector3 beamOrigin = activeLight.transform.position;
            Vector3 beamFwd = activeLight.transform.forward;
            Vector3 listenerPos = cam != null
                ? cam.transform.position
                : (player.transform.position + Vector3.up * 0.9f);
            Vector3 camFwd = cam != null ? cam.transform.forward : beamFwd;

            TsundereSlimeBehaviour best = null;
            float bestDist = float.MaxValue;

            var all = TsundereSlimeBehaviour.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                TsundereSlimeBehaviour beh = all[i];
                if (!IsEligibleFreeSlime(beh, allowSleeping: false, out GameObject go)) continue;

                float distListener = Vector3.Distance(listenerPos, go.transform.position);
                if (distListener > maxHearDistance) continue;

                float scale = Mathf.Max(0.5f, beh.Scale);
                Vector3 slimeCenter = go.transform.position + Vector3.up * (0.45f * scale);
                Vector3 toSlime = slimeCenter - beamOrigin;
                float beamDist = toSlime.magnitude;
                if (beamDist < 0.25f || beamDist > RadiusFlashlight) continue;

                float beamAngle = Vector3.Angle(beamFwd, toSlime);
                float viewAngle = Vector3.Angle(camFwd, slimeCenter - listenerPos);
                if (Mathf.Min(beamAngle, viewAngle) > FlashlightMaxAngleDeg) continue;

                if (Physics.Linecast(beamOrigin, slimeCenter, World.GroundMask, QueryTriggerInteraction.Ignore))
                    continue;

                if (beamDist < bestDist)
                {
                    bestDist = beamDist;
                    best = beh;
                }
            }

            return best;
        }

        static bool IsPlayerCrouched(Vector3 playerPos, Camera cam)
        {
            if (cam != null)
            {
                float eyeHeight = cam.transform.position.y - playerPos.y;
                if (eyeHeight > 0.15f && eyeHeight < 1.15f)
                    return true;
            }

            try
            {
                Keyboard kb = Keyboard.current;
                if (kb != null)
                {
                    var lCtrl = kb[Key.LeftCtrl];
                    if (lCtrl != null && lCtrl.isPressed) return true;
                    var rCtrl = kb[Key.RightCtrl];
                    if (rCtrl != null && rCtrl.isPressed) return true;
                    var cKey = kb[Key.C];
                    if (cKey != null && cKey.isPressed) return true;
                }
            }
            catch { }

            return false;
        }

        static TsundereSlimeBehaviour FindPhotoFramingTarget(GameObject player, Vector3 playerPos, Camera cam, float maxHearDistance)
        {
            Vector3 aimOrigin = cam != null ? cam.transform.position : (playerPos + Vector3.up * 1.45f);
            Vector3 aimFwd = cam != null ? cam.transform.forward : player.transform.forward;
            bool crouched = IsPlayerCrouched(playerPos, cam);

            TsundereSlimeBehaviour best = null;
            float bestAngle = PhotoMaxAimAngleDeg;

            var all = TsundereSlimeBehaviour.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                TsundereSlimeBehaviour beh = all[i];
                if (!IsEligibleFreeSlime(beh, allowSleeping: false, out GameObject go)) continue;

                if (!crouched && beh.Trust < 0.35f) continue;

                float distListener = Vector3.Distance(aimOrigin, go.transform.position);
                if (distListener > maxHearDistance) continue;

                float scale = Mathf.Max(0.5f, beh.Scale);
                Vector3 slimeCenter = go.transform.position + Vector3.up * (0.45f * scale);
                Vector3 toSlime = slimeCenter - aimOrigin;
                float dist = toSlime.magnitude;
                if (dist < PhotoMinDistance || dist > PhotoMaxDistance) continue;

                float angle = Vector3.Angle(aimFwd, toSlime);
                if (angle >= bestAngle) continue;

                if (Physics.Linecast(aimOrigin, slimeCenter, World.GroundMask, QueryTriggerInteraction.Ignore))
                    continue;

                bestAngle = angle;
                best = beh;
            }

            return best;
        }

        // ------------------------------------------------------------------ Cooldowns & Target Lookup

        static float GetActionCooldown(TsunderePlayerAction action)
        {
            switch (action)
            {
                case TsunderePlayerAction.SprintingBy: return 36.0f;
                case TsunderePlayerAction.BunnyJumping: return 30.0f;
                case TsunderePlayerAction.JetpackHover: return 26.0f;
                case TsunderePlayerAction.SneakCreep: return 18.0f;
                case TsunderePlayerAction.SpinOrbit: return 15.0f;
                case TsunderePlayerAction.PulseOrShoot: return 8.0f;
                case TsunderePlayerAction.IdleAfk: return 40.0f;
                case TsunderePlayerAction.WokeFromSleep: return 15.0f;
                case TsunderePlayerAction.TookDamage: return 10.0f;
                case TsunderePlayerAction.FreshArrival: return 26.0f;
                case TsunderePlayerAction.FlashlightShined: return 26.0f;
                case TsunderePlayerAction.PhotoFraming: return 34.0f;
                case TsunderePlayerAction.NightVisit: return 65.0f;
                default: return 12.0f;
            }
        }

        static float GetHearLimit()
        {
            float maxHear = TsundereAudioPlayer.MaxHearDistance;
            return maxHear > 0.5f ? maxHear : DefaultHearDistance;
        }

        static bool CanFire(TsunderePlayerAction action, float now)
        {
            if (now < _nextGlobalTriggerAt) return false;
            int idx = (int)action;
            if (idx >= 0 && idx < _actionCooldownUntil.Length && now < _actionCooldownUntil[idx])
                return false;
            return true;
        }

        static bool CanFireExplicitPulse(float now)
        {
            if (now - _lastAnyTriggerAt < ExplicitPulseMinSpacing) return false;
            int idx = (int)TsunderePlayerAction.PulseOrShoot;
            if (idx >= 0 && idx < _actionCooldownUntil.Length && now < _actionCooldownUntil[idx])
                return false;
            return true;
        }

        static bool TryFireAction(TsunderePlayerAction action, float actionRadius, float maxHearDistance, float now)
        {
            if (!CanFire(action, now)) return false;

            TsundereSlimeBehaviour target = FindNearestFreeSlime(actionRadius, maxHearDistance, out _, allowSleeping: false);
            if (target == null) return false;

            DispatchToSlime(action, target, now);
            return true;
        }

        static void DispatchToSlime(TsunderePlayerAction action, TsundereSlimeBehaviour slime, float now)
        {
            LastAction = action;
            _lastAnyTriggerAt = now;
            _nextGlobalTriggerAt = now + GlobalTriggerSpacing;
            int idx = (int)action;
            if (idx >= 0 && idx < _actionCooldownUntil.Length)
                _actionCooldownUntil[idx] = now + GetActionCooldown(action);

            slime.OnBeatrixAction(action);
        }

        static bool IsEligibleFreeSlime(TsundereSlimeBehaviour beh, bool allowSleeping, out GameObject go)
        {
            go = null;
            if (beh == null || !beh.isActiveAndEnabled) return false;
            go = beh.gameObject;
            if (go == null || !go.activeInHierarchy) return false;

            CachedSlimeComponents comps = GetSlimeComponents(go, go.Pointer);
            if (comps.Vac != null)
            {
                try
                {
                    if (comps.Vac.IsHeld() || comps.Vac.IsCaptive() || comps.Vac.IsTornadoed())
                        return false;
                }
                catch { return false; }
            }

            if (!allowSleeping && comps.Emotions != null)
            {
                try
                {
                    if (comps.Emotions.IsSleeping()) return false;
                }
                catch { }
            }

            return true;
        }

        static TsundereSlimeBehaviour FindNearestFreeSlime(
            float maxActionDistance,
            float maxHearDistance,
            out float bestDistance,
            bool allowSleeping)
        {
            bestDistance = float.MaxValue;
            GameObject player = World.Player;
            Camera cam = Camera.main;
            if (player == null && cam == null) return null;

            Vector3 playerChest = player != null
                ? (player.transform.position + Vector3.up * 0.9f)
                : cam.transform.position;
            Vector3 listenerPos = cam != null ? cam.transform.position : playerChest;

            TsundereSlimeBehaviour bestAwake = null;
            float bestAwakeDist = float.MaxValue;

            TsundereSlimeBehaviour bestSleeping = null;
            float bestSleepingDist = float.MaxValue;

            var all = TsundereSlimeBehaviour.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                TsundereSlimeBehaviour beh = all[i];
                if (beh == null)
                {
                    all.RemoveAt(i);
                    continue;
                }

                if (!beh.isActiveAndEnabled) continue;
                GameObject go = beh.gameObject;
                if (go == null || !go.activeInHierarchy) continue;

                IntPtr goPtr = go.Pointer;
                CachedSlimeComponents comps = GetSlimeComponents(go, goPtr);
                if (comps.Vac != null)
                {
                    try
                    {
                        if (comps.Vac.IsHeld() || comps.Vac.IsCaptive() || comps.Vac.IsTornadoed())
                            continue;
                    }
                    catch { continue; }
                }

                bool sleeping = false;
                if (comps.Emotions != null)
                {
                    try { sleeping = comps.Emotions.IsSleeping(); }
                    catch { sleeping = false; }
                }

                float scale = Mathf.Max(0.5f, beh.Scale);
                Vector3 slimeCenter = go.transform.position + Vector3.up * (0.45f * scale);
                float distPlayer = Vector3.Distance(playerChest, slimeCenter);
                if (distPlayer > maxActionDistance) continue;

                float distListener = Vector3.Distance(listenerPos, go.transform.position);
                if (distListener > maxHearDistance) continue;

                if (!sleeping)
                {
                    if (distPlayer < bestAwakeDist)
                    {
                        bestAwakeDist = distPlayer;
                        bestAwake = beh;
                    }
                }
                else if (allowSleeping)
                {
                    if (distPlayer < bestSleepingDist)
                    {
                        bestSleepingDist = distPlayer;
                        bestSleeping = beh;
                    }
                }
            }

            if (bestAwake != null)
            {
                bestDistance = bestAwakeDist;
                return bestAwake;
            }
            if (bestSleeping != null)
            {
                bestDistance = bestSleepingDist;
                return bestSleeping;
            }
            return null;
        }

        static CachedSlimeComponents GetSlimeComponents(GameObject go, IntPtr goPtr)
        {
            if (_slimeCache.TryGetValue(goPtr, out CachedSlimeComponents cached))
            {
                if (cached.OwnerGo != null && cached.OwnerGo.Pointer == goPtr)
                    return cached;
            }

            var fresh = new CachedSlimeComponents
            {
                OwnerGo = go,
                Vac = go.GetComponent<Vacuumable>(),
                Emotions = go.GetComponent<SlimeEmotions>()
            };
            _slimeCache[goPtr] = fresh;
            return fresh;
        }

        static void PruneSlimeCacheIfNeeded()
        {
            int cap = TsundereSlimeBehaviour.All.Count + 24;
            if (_slimeCache.Count > cap)
                _slimeCache.Clear();
            if (_plushieSlimeCooldownUntil.Count > cap + 24)
                _plushieSlimeCooldownUntil.Clear();
        }

        // ------------------------------------------------------------------ Scene Guards & Vacpack Plushie Sensor

        static bool IsActiveGameplayScene()
        {
            if (!World.InGame) return false;
            try
            {
                string scene = SceneManager.GetActiveScene().name;
                if (string.IsNullOrEmpty(scene)) return false;
                if (scene.IndexOf("MainMenu", StringComparison.OrdinalIgnoreCase) >= 0) return false;
                if (scene.IndexOf("LoadScene", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            }
            catch { }
            return true;
        }

        static bool IsPauseMenuOpen()
        {
            try
            {
                var sc = SceneContext.Instance;
                if (sc != null)
                {
                    var pmd = sc.PauseMenuDirector;
                    if (pmd != null && pmd.IsPaused())
                        return true;
                }
            }
            catch { }
            return false;
        }

        static bool IsPlayerHoldingOrSelectingPlushie()
        {
            // A) Selected in Beatrix's active vacpack ammo slot (with at least 1 plushie in slot)
            try
            {
                if (VacPack.SelectedCount > 0)
                {
                    IdentifiableType selectedType = VacPack.Selected;
                    if (selectedType != null && TsundereToy.IsTsundereToy(selectedType))
                        return true;
                }
            }
            catch { }

            // B) Held directly on Beatrix's vacpack nozzle beam (standard SR2 toy carry)
            try
            {
                var vac = VacPack.Vacuum;
                if (vac != null)
                {
                    GameObject heldGo = vac.HeldObject();
                    if (heldGo != null)
                    {
                        IdentifiableType heldType = World.IdentOf(heldGo);
                        if (heldType != null && TsundereToy.IsTsundereToy(heldType))
                            return true;
                        if (TsundereToy.IsTsundereToy(heldGo))
                            return true;
                    }
                }
            }
            catch { }

            return false;
        }

        static void EvaluateVacpackPlushieReaction(GameObject player, Camera cam, float maxHearDistance, float now)
        {
            if (now < _nextAnyPlushieReactAt) return;
            if (!IsPlayerHoldingOrSelectingPlushie()) return;

            Vector3 playerChest = player != null
                ? (player.transform.position + Vector3.up * 0.9f)
                : (cam != null ? cam.transform.position : Vector3.zero);
            Vector3 listenerPos = cam != null ? cam.transform.position : playerChest;

            TsundereSlimeBehaviour bestTarget = null;
            GameObject bestGo = null;
            float bestDist = float.MaxValue;

            var all = TsundereSlimeBehaviour.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                TsundereSlimeBehaviour beh = all[i];
                if (!IsEligibleFreeSlime(beh, allowSleeping: false, out GameObject go)) continue;

                try
                {
                    if (beh.IsPetrifiedStatue()) continue;
                }
                catch { }

                IntPtr goPtr = go.Pointer;
                if (_plushieSlimeCooldownUntil.TryGetValue(goPtr, out float nextAt) && now < nextAt)
                    continue;

                float scale = Mathf.Max(0.5f, beh.Scale);
                Vector3 slimeCenter = go.transform.position + Vector3.up * (0.45f * scale);
                float distPlayer = Vector3.Distance(playerChest, slimeCenter);
                if (distPlayer > RadiusVacpackPlushie) continue;

                float distListener = Vector3.Distance(listenerPos, go.transform.position);
                if (distListener > maxHearDistance) continue;

                if (distPlayer < bestDist)
                {
                    bestDist = distPlayer;
                    bestTarget = beh;
                    bestGo = go;
                }
            }

            if (bestTarget == null || bestGo == null) return;

            _plushieSlimeCooldownUntil[bestGo.Pointer] = now + PlushiePerSlimeCooldown;
            _nextAnyPlushieReactAt = now + PlushieMultiSlimeSpacing;

            TriggerVacpackPlushieReaction(bestTarget, bestGo);
        }

        static void TriggerVacpackPlushieReaction(TsundereSlimeBehaviour beh, GameObject slimeGo)
        {
            if (beh == null || slimeGo == null) return;

            bool wasPlayingBefore = false;
            try { wasPlayingBefore = TsundereAudioPlayer.IsPlayingOn(slimeGo); }
            catch { }

            if (!TsundereChoreography.IsPerforming(slimeGo, out _))
            {
                try { beh.ForceMood(TsundereMood.FlusteredBlush, 5.5f); }
                catch { }
            }

            try
            {
                TsundereEmoteProps.Show(slimeGo.transform, TsundereEmoteKind.FloatingHearts, 3.2f, beh.Scale);
            }
            catch { }

            if (!wasPlayingBefore)
            {
                try
                {
                    AudioClip squeakClip = TsundereAudioPlayer.GetClip(TsundereToy.SfxToySqueak);
                    string sfxId = squeakClip != null ? TsundereToy.SfxToySqueak : TsundereVisuals.SfxBlushSteam;
                    TsundereAudioPlayer.PlayOnSlime(slimeGo, sfxId, interruptCurrent: true, pitchJitter: 0.05f);
                }
                catch { }
            }

            try
            {
                TsundereSpeechHud.Say(
                    slimeGo.transform,
                    TsundereTrigger.ToyGift,
                    TsundereMood.FlusteredBlush,
                    beh.Scale,
                    force: false,
                    duration: 3.6f);
            }
            catch { }

            try
            {
                TsundereCurlPhysics.TriggerBounce(slimeGo, 0.68f, 0.45f);
            }
            catch { }
        }
    }
}
