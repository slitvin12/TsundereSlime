using System;
using System.Collections.Generic;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.Slime.SquashWobble;
using UnityEngine;

namespace TsundereSlime
{
    /// <summary>
    /// Expressive procedural choreography, squash-and-stretch animation, RubberBone jelly impulses,
    /// backup-dancer synchronization, and Minecraft eating routines for Tsundere Slime v2.0.
    /// </summary>
    public static class TsundereChoreography
    {
        private sealed class ActSession
        {
            public GameObject Go;
            public Transform Transform;
            public SlimeActor Actor;
            public Rigidbody Rb;
            public RubberBoneEffectShader RubberBone;
            public MaterialSwap FaceSwap;

            public Vector3 BaseScale;
            public float StartYaw;
            public float CurrentYaw;
            public float GroundBaseY;

            public TsundereActStyle Style;
            public TsundereFaceExpr Face;
            public bool HasEmote;
            public bool IsBackupDancer;

            public float Duration;
            public float Elapsed;
            public float NextHopAt;
            public float NextWobbleAt;
            public float NextFaceSyncAt;
            public int StepIndex;
            public int SideSign;

            // Minecraft eating state
            public float NextChompAt;
            public int ChompStep;
            public bool BurpTriggered;

            // One-shot sub-stage flags (Eagle launch, Yamete hop, Batia landing thud)
            public bool StageFlagA;
            public bool StageFlagB;
            public float SubTimerA;
        }

        private static readonly Dictionary<IntPtr, ActSession> Active = new Dictionary<IntPtr, ActSession>();
        private static readonly List<IntPtr> ScratchKeys = new List<IntPtr>(32);

        private static readonly Color MinecraftCrumbColor = new Color(1f, 0.45f, 0.65f, 1f);
        private static float _lastLeadDanceStartTime = -1000f;
        private static bool _hasCachedVanillaLargoScale;
        private static Vector3 _cachedVanillaLargoScale = new Vector3(2f, 2f, 2f);

        public static Vector3 ResolveCanonicalBaseScale(GameObject go)
        {
            if (go == null) return Vector3.one;

            try
            {
                IdentifiableType t = World.IdentOf(go);
                if (t == null)
                {
                    Identifiable idComp = go.GetComponent<Identifiable>();
                    if (idComp != null) t = idComp.identType;
                }
                if (t == null)
                {
                    IdentifiableActor iaComp = go.GetComponentInParent<IdentifiableActor>();
                    if (iaComp != null) t = iaComp.identType;
                }

                if (t != null)
                {
                    GameObject pf = t.prefab;
                    if (pf != null)
                    {
                        Transform pfTr = pf.transform;
                        if (pfTr != null)
                        {
                            Vector3 ps = pfTr.localScale;
                            if (IsValidPrefabScale(ps))
                                return ps;
                        }
                    }

                    SlimeDefinition sd = t.TryCast<SlimeDefinition>();
                    if (sd != null && sd.IsLargo)
                        return ResolveVanillaLargoFallbackScale();
                }
            }
            catch { }

            return Vector3.one;
        }

        public static bool IsBusyWithVacuum(GameObject go)
        {
            if (go == null) return false;

            try
            {
                Vacuumable vac = go.GetComponent<Vacuumable>();
                if (vac == null)
                {
                    GameObject rootGo = ResolveActorRoot(go);
                    if (rootGo != null && rootGo.Pointer != go.Pointer)
                        vac = rootGo.GetComponent<Vacuumable>();
                }
                if (vac == null) return false;
                return vac.IsHeld() || vac.IsCaptive() || vac.IsLaunched();
            }
            catch
            {
                return false;
            }
        }

        public static void Perform(
            GameObject slimeGo,
            TsundereActStyle style,
            float duration,
            TsundereFaceExpr face = TsundereFaceExpr.Auto,
            TsundereEmoteKind emote = TsundereEmoteKind.None,
            bool isBackupDancer = false)
        {
            if (slimeGo == null) return;

            try
            {
                GameObject rootGo = ResolveActorRoot(slimeGo);
                if (rootGo == null) return;

                IntPtr key = rootGo.Pointer;
                if (style == TsundereActStyle.None && face == TsundereFaceExpr.Auto && emote == TsundereEmoteKind.None)
                {
                    StopByKey(key);
                    return;
                }

                if (IsBusyWithVacuum(rootGo))
                {
                    StopByKey(key, forceClearEmotes: true);
                    return;
                }

                TsundereSlimeBehaviour beh = rootGo.GetComponent<TsundereSlimeBehaviour>();
                if (beh != null && !beh.CanStartChoreography)
                {
                    return;
                }

                SlimeActor actor = new SlimeActor(rootGo);
                if (!actor.Alive || actor.Held || actor.Captive || actor.Launched || !rootGo.activeInHierarchy)
                {
                    StopByKey(key, forceClearEmotes: true);
                    return;
                }

                Transform tr = rootGo.transform;
                if (tr == null) return;

                float clampedDuration = duration > 0.05f ? Mathf.Clamp(duration, 0.2f, 35f) : DefaultDurationFor(style);
                TsundereFaceExpr resolvedFace = face != TsundereFaceExpr.Auto ? face : DefaultFaceFor(style);
                TsundereEmoteKind resolvedEmote = emote != TsundereEmoteKind.None ? emote : DefaultEmoteFor(style);
                Vector3 canonicalBaseScale = ResolveCanonicalBaseScale(rootGo);

                ActSession session;
                if (Active.TryGetValue(key, out session) && session != null && session.Go != null)
                {
                    // Always reset to canonical prefab BaseScale and preserve original FaceSwap slots across chained acts!
                    session.BaseScale = canonicalBaseScale;
                    tr.localScale = canonicalBaseScale;
                    tr.rotation = Quaternion.Euler(0f, session.CurrentYaw, 0f);
                    SafeCurlBias(rootGo, 0f, 0f, 0f, 0f);
                    if (session.HasEmote)
                    {
                        try { TsundereEmoteProps.ClearOn(tr); } catch { }
                        session.HasEmote = false;
                    }
                }
                else
                {
                    session = new ActSession();
                    session.Go = rootGo;
                    session.Transform = tr;
                    session.Actor = actor;
                    session.Rb = actor.Rb;
                    session.RubberBone = rootGo.GetComponentInChildren<RubberBoneEffectShader>(true);
                    session.FaceSwap = new MaterialSwap();
                    session.BaseScale = canonicalBaseScale;
                    tr.localScale = canonicalBaseScale;
                    Active[key] = session;
                }

                session.Go = rootGo;
                session.Transform = tr;
                session.Actor = actor;
                session.Rb = actor.Rb;
                if (session.RubberBone == null)
                    session.RubberBone = rootGo.GetComponentInChildren<RubberBoneEffectShader>(true);

                float yawNow = tr.eulerAngles.y;
                session.StartYaw = yawNow;
                session.CurrentYaw = yawNow;
                session.GroundBaseY = SampleGroundY(tr.position, session.BaseScale.x);

                session.Style = style;
                session.Face = resolvedFace;
                session.IsBackupDancer = isBackupDancer;
                session.Duration = clampedDuration;
                session.Elapsed = 0f;
                session.NextHopAt = 0f;
                session.NextWobbleAt = 0f;
                session.NextFaceSyncAt = 0.14f;
                session.StepIndex = -999999;
                session.SideSign = World.Rand(0, 2) == 0 ? 1 : -1;

                session.NextChompAt = 0f;
                session.ChompStep = 0;
                session.BurpTriggered = false;
                session.StageFlagA = false;
                session.StageFlagB = false;
                session.SubTimerA = 0f;

                if (!isBackupDancer && IsRhythmicDance(style))
                {
                    _lastLeadDanceStartTime = Time.time;
                }

                // Apply face override immediately (or restore to Auto if this act uses Auto face)
                ApplySessionFace(session, resolvedFace);

                // Trigger 3D emote prop if configured
                if (resolvedEmote != TsundereEmoteKind.None)
                {
                    session.HasEmote = true;
                    try
                    {
                        TsundereEmoteProps.Show(tr, resolvedEmote, clampedDuration, Mathf.Max(0.5f, session.BaseScale.x));
                    }
                    catch (Exception e)
                    {
                        ForgeLog.WarnOnce("tsun.choreo.emote", "TsundereChoreography Show emote: " + e.Message);
                    }
                }
                else
                {
                    session.HasEmote = false;
                }

                // Initial tactile jelly kick for expressive snappy onset
                TriggerOnsetImpulse(session);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.choreo.perform", "TsundereChoreography.Perform: " + e.Message);
            }
        }

        public static void StartMinecraftEat(GameObject slimeGo, float duration = 1.65f)
        {
            if (slimeGo == null) return;
            float eatDur = duration > 0.35f ? duration : 1.65f;
            Perform(slimeGo, TsundereActStyle.MinecraftChomp, eatDur, TsundereFaceExpr.Elated, TsundereEmoteKind.None, false);
        }

        public static bool IsPerforming(GameObject slimeGo, out TsundereActStyle activeStyle)
        {
            activeStyle = TsundereActStyle.None;
            if (slimeGo == null || Active.Count == 0) return false;

            GameObject rootGo = ResolveActorRoot(slimeGo);
            if (rootGo == null) return false;

            ActSession session;
            if (!Active.TryGetValue(rootGo.Pointer, out session) || session == null) return false;

            if (session.Go == null || session.Actor == null || !session.Actor.Alive ||
                session.Actor.Held || session.Actor.Captive || session.Actor.Launched ||
                !session.Go.activeInHierarchy || IsBusyWithVacuum(session.Go))
            {
                StopByKey(rootGo.Pointer, forceClearEmotes: true);
                return false;
            }

            activeStyle = session.Style;
            return true;
        }

        public static void Stop(GameObject slimeGo)
        {
            if (slimeGo == null || Active.Count == 0) return;

            GameObject rootGo = ResolveActorRoot(slimeGo);
            IntPtr key = rootGo != null ? rootGo.Pointer : slimeGo.Pointer;
            StopByKey(key, forceClearEmotes: true);
        }

        public static void ClearAll()
        {
            if (Active.Count == 0) return;

            ScratchKeys.Clear();
            foreach (KeyValuePair<IntPtr, ActSession> kv in Active)
            {
                ScratchKeys.Add(kv.Key);
            }

            for (int i = 0; i < ScratchKeys.Count; i++)
            {
                StopByKey(ScratchKeys[i], forceClearEmotes: true);
            }

            Active.Clear();
            ScratchKeys.Clear();
        }

        public static void Tick()
        {
            if (Active.Count == 0) return;

            float rawDt = Time.deltaTime;
            if (rawDt <= 0f || Time.timeScale <= 0f) return;
            float dt = Mathf.Min(rawDt, 0.08f);

            ScratchKeys.Clear();
            foreach (KeyValuePair<IntPtr, ActSession> kv in Active)
            {
                ScratchKeys.Add(kv.Key);
            }

            for (int i = 0; i < ScratchKeys.Count; i++)
            {
                IntPtr key = ScratchKeys[i];
                ActSession s;
                if (!Active.TryGetValue(key, out s) || s == null) continue;

                try
                {
                    if (s.Go == null || s.Transform == null || s.Actor == null || !s.Actor.Alive)
                    {
                        Active.Remove(key);
                        continue;
                    }

                    // Immediately abort without clobbering nozzle shrink tween if held, launched, snared, or sucked into vacpack
                    if (!s.Go.activeInHierarchy || s.Actor.Held || s.Actor.Captive || s.Actor.Launched || IsBusyWithVacuum(s.Go))
                    {
                        StopByKey(key, forceClearEmotes: true);
                        continue;
                    }

                    s.Elapsed += dt;

                    // Keep face override locked against SR2 auto-blinks during active expressions
                    if (s.Face != TsundereFaceExpr.Auto && s.Elapsed >= s.NextFaceSyncAt)
                    {
                        s.NextFaceSyncAt = s.Elapsed + 0.15f;
                        ApplySessionFace(s, s.Face);
                    }

                    if (s.Elapsed >= s.Duration)
                    {
                        // Ensure final Minecraft burp fires even if a large dt step crossed the end boundary
                        if (s.Style == TsundereActStyle.MinecraftChomp && !s.BurpTriggered)
                        {
                            s.BurpTriggered = true;
                            PlaySlimeSoundSafe(s.Go, TsundereSoundCatalog.IdMinecraftBurp, true, 0.02f);
                            Wobble(s, new Vector3(0f, 2.6f, 0.8f));
                        }

                        StopByKey(key, forceClearEmotes: false);
                        continue;
                    }

                    StepRoutine(s, dt);
                }
                catch (Exception e)
                {
                    ForgeLog.WarnOnce("tsun.choreo.tick." + s.Style, "TsundereChoreography.Tick (" + s.Style + "): " + e.Message);
                    StopByKey(key, forceClearEmotes: true);
                }
            }
        }

        // ------------------------------------------------------------------ 19 Choreography Routines

        private static void StepRoutine(ActSession s, float dt)
        {
            float env = ComputeEnvelope(s.Elapsed, s.Duration, 0.06f, 0.14f);

            switch (s.Style)
            {
                case TsundereActStyle.TalkBounce:
                    StepTalkBounce(s, dt, env);
                    break;

                case TsundereActStyle.MinecraftChomp:
                    StepMinecraftChomp(s, dt);
                    break;

                case TsundereActStyle.IdolTsunDance:
                    StepIdolTsunDance(s, dt, env);
                    break;

                case TsundereActStyle.PhonkDriftSpin:
                    StepPhonkDriftSpin(s, dt, env);
                    break;

                case TsundereActStyle.ChekushkaFolkHop:
                    StepChekushkaFolkHop(s, dt, env);
                    break;

                case TsundereActStyle.ElmoGodAscension:
                    StepElmoGodAscension(s, dt, env);
                    break;

                case TsundereActStyle.JoJoMenacingPose:
                    StepJoJoMenacingPose(s, dt, env);
                    break;

                case TsundereActStyle.EagleDiveScream:
                    StepEagleDiveScream(s, dt, env);
                    break;

                case TsundereActStyle.PanicZhenshchina:
                    StepPanicZhenshchina(s, dt, env);
                    break;

                case TsundereActStyle.BobuliatsiiaChaos:
                    StepBobuliatsiiaChaos(s, dt, env);
                    break;

                case TsundereActStyle.StealthNinjaSquat:
                    StepStealthNinjaSquat(s, dt);
                    break;

                case TsundereActStyle.MorningAlarmTantrum:
                    StepMorningAlarmTantrum(s, dt, env);
                    break;

                case TsundereActStyle.SadViolinPuddle:
                    StepSadViolinPuddle(s, dt);
                    break;

                case TsundereActStyle.YameteShiver:
                    StepYameteShiver(s, dt, env);
                    break;

                case TsundereActStyle.BatiaSwagger:
                    StepBatiaSwagger(s, dt, env);
                    break;

                case TsundereActStyle.SaxophoneRomance:
                    StepSaxophoneRomance(s, dt, env);
                    break;

                case TsundereActStyle.LobotomyTwitch:
                    StepLobotomyTwitch(s, env);
                    break;

                case TsundereActStyle.MarchParade:
                    StepMarchParade(s, dt, env);
                    break;

                case TsundereActStyle.LaughGiggle:
                    StepLaughGiggle(s, dt, env);
                    break;

                case TsundereActStyle.HairRuffleFix:
                    StepHairRuffleFix(s, dt, env);
                    break;

                case TsundereActStyle.PickyFoodKick:
                    StepPickyFoodKick(s, dt, env);
                    break;

                case TsundereActStyle.DazzledShield:
                    StepDazzledShield(s, dt, env);
                    break;

                case TsundereActStyle.SleepyHeadNod:
                    StepSleepyHeadNod(s, dt, env);
                    break;

                case TsundereActStyle.CameraIdolPose:
                    StepCameraIdolPose(s, dt, env);
                    break;

                case TsundereActStyle.None:
                default:
                    ApplyScale(s, 1f, 1f, 1f);
                    break;
            }
        }

        private static void StepTalkBounce(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;
            float phrase = 0.72f + 0.28f * Mathf.Sin(t * 2.3f * Mathf.PI * 2f);
            float syllable = Mathf.Abs(Mathf.Sin(t * 6.4f * Mathf.PI)) * phrase;

            float sy = 1f + (0.12f * syllable - 0.04f) * env;
            float sxz = InvSqrtScale(sy);
            ApplyScale(s, sxz, sy, sxz);

            float roll = Mathf.Sin(t * 3.2f * Mathf.PI * 2f) * 7.5f * env;
            float pitch = -5.5f * syllable * env;
            SteerYawTowardPlayer(s, dt, 5.5f);
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);

            if (t >= s.NextWobbleAt)
            {
                s.NextWobbleAt = t + 0.17f;
                Wobble(s, new Vector3(0f, 1.15f, 0.35f));
            }

            if (!s.StageFlagA && CanMovePhysics(s) && IsGrounded(s))
            {
                s.StageFlagA = true;
                s.Rb.AddForce(Vector3.up * 1.45f, ForceMode.VelocityChange);
            }
        }

        private static void StepMinecraftChomp(ActSession s, float dt)
        {
            float t = s.Elapsed;
            float burpWindow = Mathf.Min(0.24f, s.Duration * 0.22f);
            float chompEnd = Mathf.Max(0.20f, s.Duration - burpWindow);
            SteerYawTowardPlayer(s, dt, 4.0f);

            if (t < chompEnd)
            {
                // Fire crisp Minecraft chomp SFX + 3D crumbs every 0.26s (5-6 chomps over 1.65s)
                if (t >= s.NextChompAt && s.ChompStep < 8)
                {
                    string chompId = null;
                    try { chompId = TsundereSoundCatalog.PickMinecraftChompId(s.ChompStep); } catch { }
                    if (!string.IsNullOrEmpty(chompId))
                    {
                        PlaySlimeSoundSafe(s.Go, chompId, true, 0.045f);
                    }

                    try
                    {
                        TsundereEmoteProps.BurstCrumbs(s.Transform, MinecraftCrumbColor, Mathf.Max(0.5f, s.BaseScale.x));
                    }
                    catch { }

                    Wobble(s, new Vector3(0f, -1.85f, 1.15f));
                    if (CanMovePhysics(s) && IsGrounded(s))
                    {
                        Vector3 fwd = HorizontalForward(s.Transform);
                        s.Rb.AddForce(fwd * 0.45f + Vector3.up * 0.95f, ForceMode.VelocityChange);
                    }

                    s.ChompStep++;
                    s.NextChompAt += 0.26f;
                }

                // Snappy 7.5 Hz chomping squash & head nods
                float wave = Mathf.Sin(t * 7.5f * Mathf.PI * 2f);
                float biteDown = Mathf.Max(0f, wave);
                float liftUp = Mathf.Max(0f, -wave);

                float sy = 1f - 0.15f * biteDown + 0.07f * liftUp;
                float sxz = InvSqrtScale(sy);
                ApplyScale(s, sxz, sy, sxz);

                float pitch = 14.5f * biteDown - 5.0f * liftUp;
                float roll = Mathf.Sin(t * 3.75f * Mathf.PI * 2f) * 5.0f;
                ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);
            }
            else
            {
                // Final plump 1.16x belly pop + iconic Minecraft burp!
                if (!s.BurpTriggered)
                {
                    s.BurpTriggered = true;
                    PlaySlimeSoundSafe(s.Go, TsundereSoundCatalog.IdMinecraftBurp, true, 0.02f);
                    Wobble(s, new Vector3(0f, 2.95f, 0.95f));
                    TransitionSessionFace(s, TsundereFaceExpr.Smug);

                    if (CanMovePhysics(s) && IsGrounded(s))
                    {
                        s.Rb.AddForce(Vector3.up * 1.65f, ForceMode.VelocityChange);
                    }
                }

                float u = Mathf.Clamp01((t - chompEnd) / Mathf.Max(0.05f, burpWindow));
                float popCurve = Mathf.Sin(u * Mathf.PI);
                float sxz = 1f + 0.16f * popCurve;
                float sy = 1f + 0.12f * popCurve;
                ApplyScale(s, sxz, sy, sxz);

                float pitch = -11.0f * popCurve;
                ApplyPoseRotation(s, pitch, s.CurrentYaw, 0f);
            }
        }

        private static void StepIdolTsunDance(ActSession s, float dt, float env)
        {
            // Sync phase across lead and backup dancers via shared stage clock / Time.time
            float beatTime = GetSyncedDanceClock(s);
            const float beatHz = 2.2f; // 132 BPM idol pop tempo

            float bounceWave = Mathf.Abs(Mathf.Sin(beatTime * beatHz * Mathf.PI));
            float swayWave = Mathf.Sin(beatTime * (beatHz * 0.5f) * Mathf.PI * 2f);

            float sy = 1f + (0.18f * bounceWave - 0.08f) * env;
            float sxz = InvSqrtScale(sy);
            ApplyScale(s, sxz, sy, sxz);

            // Alternating 25-degree ear-wiggle tilt + idol sway toward Beatrix
            float baseYaw = YawTowardPlayerOrCurrent(s);
            s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, baseYaw + swayWave * 20f * env, Mathf.Clamp01(dt * 12f));
            float roll = swayWave * 25f * env;
            float pitch = (-7f * bounceWave + 3f) * env;
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);

            SafeCurlBias(
                s.Go,
                (0.06f + 0.05f * bounceWave) * env,
                (10f + 6f * Mathf.Abs(swayWave)) * env,
                -4f * bounceWave * env,
                0.22f);

            int beatIndex = Mathf.FloorToInt(beatTime * beatHz);
            if (beatIndex != s.StepIndex)
            {
                s.StepIndex = beatIndex;
                float side = (beatIndex & 1) == 0 ? 1f : -1f;
                Wobble(s, new Vector3(side * 2.35f, 2.15f, 0.35f));
                SafeCurlBounce(s.Go, 0.80f, 0.65f);

                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    Vector3 right = RightFromYaw(baseYaw);
                    s.Rb.AddForce(Vector3.up * 2.75f + right * (side * 1.25f), ForceMode.VelocityChange);
                }
            }
        }

        private static void StepPhonkDriftSpin(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;
            float bassKick = Mathf.Pow(Mathf.Abs(Mathf.Sin(t * 2.5f * Mathf.PI)), 3f);

            // Low wide drift-car squat + punchy phonk bass bounce
            float sy = 1f + (-0.18f + 0.15f * bassKick) * env;
            float sxz = InvSqrtScale(sy);
            ApplyScale(s, sxz, sy, sxz);

            // High-speed continuous yaw spin (840 deg/s) + drift bank lean
            float spinDir = s.SideSign;
            s.CurrentYaw = Mathf.Repeat(s.CurrentYaw + spinDir * 840f * dt, 360f);
            float roll = -spinDir * 17f * env;
            float pitch = 6f * env;
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);

            if (t >= s.NextWobbleAt)
            {
                s.NextWobbleAt = t + 0.14f;
                Wobble(s, new Vector3(spinDir * 2.6f, 1.3f, 1.4f));
            }

            // Drift lateral impulses while grounded and non-kinematic
            if (t >= s.NextHopAt)
            {
                s.NextHopAt = t + 0.24f;
                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    float orbitAngle = t * spinDir * 4.2f;
                    Vector3 driftDir = new Vector3(Mathf.Cos(orbitAngle), 0f, Mathf.Sin(orbitAngle));
                    Vector3 v = s.Rb.linearVelocity;
                    Vector2 horiz = new Vector2(v.x, v.z);
                    if (horiz.magnitude < 5.2f)
                    {
                        s.Rb.AddForce(driftDir * 3.35f + Vector3.up * 1.05f, ForceMode.VelocityChange);
                    }
                }
            }
        }

        private static void StepChekushkaFolkHop(ActSession s, float dt, float env)
        {
            float beatTime = GetSyncedDanceClock(s);
            const float beatHz = 140f / 60f; // 140 BPM folk hop

            float phase = beatTime * beatHz;
            float cycle = phase - Mathf.Floor(phase);

            // Deep Cossack squat on off-beat (0..0.45) snapping to tall kick-stretch (0.45..1.0)
            float kickWave = Mathf.Sin(cycle * Mathf.PI * 2f);
            float sy = 1f + (kickWave >= 0f ? 0.23f * kickWave : 0.28f * kickWave) * env;
            float sxz = InvSqrtScale(sy);
            ApplyScale(s, sxz, sy, sxz);

            int beatIdx = Mathf.FloorToInt(phase);
            float side = (beatIdx & 1) == 0 ? 1f : -1f;

            float baseYaw = YawTowardPlayerOrCurrent(s);
            s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, baseYaw + side * 22f * env, Mathf.Clamp01(dt * 14f));
            float roll = -side * 19f * Mathf.Max(0f, kickWave) * env;
            float pitch = -9f * Mathf.Max(0f, kickWave) * env;
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);

            float curlLift = kickWave >= 0f ? 0.09f * kickWave : 0.06f * kickWave;
            SafeCurlBias(
                s.Go,
                curlLift * env,
                (8f + 9f * Mathf.Max(0f, kickWave)) * env,
                -5f * Mathf.Max(0f, kickWave) * env,
                0.22f);

            if (beatIdx != s.StepIndex)
            {
                s.StepIndex = beatIdx;
                Wobble(s, new Vector3(side * 2.5f, 2.8f, 0.5f));
                SafeCurlBounce(s.Go, 0.95f, 0.75f);

                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    Vector3 right = RightFromYaw(baseYaw);
                    s.Rb.AddForce(Vector3.up * 3.25f + right * (side * 1.9f), ForceMode.VelocityChange);
                }
            }
        }

        private static void StepElmoGodAscension(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;

            // Regal divine breathing swell + slow 360-degree spin + floating curl halo (+0.13f, +20f)
            float breathe = Mathf.Sin(t * 1.35f * Mathf.PI * 2f);
            float sy = 1f + (0.08f + 0.045f * breathe) * env;
            float sxz = InvSqrtScale(sy);
            ApplyScale(s, sxz, sy, sxz);

            float spinRate = 360f / Mathf.Max(2.2f, Mathf.Min(s.Duration, 6.0f));
            s.CurrentYaw = Mathf.Repeat(s.CurrentYaw + spinRate * dt, 360f);
            float pitch = -9.5f * env; // Haughty chin-up gaze down upon mortals
            float roll = Mathf.Sin(t * 0.9f * Mathf.PI * 2f) * 5.0f * env;
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);

            SafeCurlBias(s.Go, 0.13f * env, 20f * env, -6f * env, 0.25f);

            if (t >= s.NextWobbleAt)
            {
                s.NextWobbleAt = t + 0.45f;
                Wobble(s, new Vector3(0f, 1.35f, 0f));
            }

            // Dramatic 0.85m levitation above ground with smooth counter-gravity + vertical hover
            if (CanMovePhysics(s))
            {
                float riseIn = Mathf.Clamp01(t / 0.65f);
                riseIn = riseIn * riseIn * (3f - 2f * riseIn);
                float descendOut = Mathf.Clamp01((s.Duration - t) / 0.45f);
                descendOut = descendOut * descendOut * (3f - 2f * descendOut);

                float hoverOffset = Mathf.Sin(t * 1.25f * Mathf.PI * 2f) * 0.065f;
                float targetAltitude = (0.85f + hoverOffset) * riseIn * descendOut;

                float groundY = SampleGroundYFallback(s.Transform.position, s.BaseScale.x, s.GroundBaseY);
                s.GroundBaseY = groundY;
                float currentAltitude = s.Transform.position.y - groundY;

                float heightError = targetAltitude - currentAltitude;
                float desiredVy = Mathf.Clamp(heightError * 5.4f, -2.4f, 3.6f);

                Vector3 v = s.Rb.linearVelocity;
                float gravityComp = -Physics.gravity.y * dt;
                float newVy = Mathf.MoveTowards(v.y + gravityComp, desiredVy, 19.0f * dt);
                float horizDamp = Mathf.Exp(-6.5f * dt);

                s.Rb.linearVelocity = new Vector3(v.x * horizDamp, newVy, v.z * horizDamp);
                s.Rb.angularVelocity = Vector3.zero;
            }
        }

        private static void StepJoJoMenacingPose(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;
            const float flexPeriod = 0.85f;
            int poseBeat = Mathf.FloorToInt(t / flexPeriod);
            float beatLocal = (t - poseBeat * flexPeriod) / flexPeriod;

            if (poseBeat != s.StepIndex)
            {
                s.StepIndex = poseBeat;
                if (poseBeat % 2 == 1) s.SideSign = -s.SideSign;
                Wobble(s, new Vector3(s.SideSign * 3.4f, 2.85f, 1.35f));
                SafeCurlBounce(s.Go, 0.95f, 0.85f);
            }

            // Powerful periodic jelly flex burst that settles into a sculpted statue freeze
            float flexBurst = Mathf.Exp(-beatLocal * 6.5f) * Mathf.Sin(beatLocal * Mathf.PI * 3.0f);
            float sxz = 1f + (0.06f + 0.14f * Mathf.Abs(flexBurst)) * env;
            float sy = 1f + (0.05f - 0.08f * flexBurst) * env;
            ApplyScale(s, sxz, sy, sxz);

            SafeCurlBias(
                s.Go,
                (0.09f + 0.04f * Mathf.Abs(flexBurst)) * env,
                (17f + 5f * Mathf.Abs(flexBurst)) * env,
                -7f * env,
                0.25f);

            // Dramatic 35-degree JoJo lean freeze!
            float baseYaw = YawTowardPlayerOrCurrent(s);
            float targetYaw = baseYaw + s.SideSign * 28f;
            s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, targetYaw, Mathf.Clamp01(dt * 18f));
            float roll = s.SideSign * 35f * env;
            float pitch = -14f * env;
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);

            if (CanMovePhysics(s) && IsGrounded(s))
            {
                Vector3 v = s.Rb.linearVelocity;
                float damp = Mathf.Exp(-10f * dt);
                s.Rb.linearVelocity = new Vector3(v.x * damp, v.y, v.z * damp);
                s.Rb.angularVelocity = Vector3.zero;
            }
        }

        private static void StepEagleDiveScream(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;

            if (t < 0.11f)
            {
                // Pre-jump windup crouch
                SteerYawTowardPlayer(s, dt, 14f);
                ApplyScale(s, 1.18f, 0.72f, 1.18f);
                ApplyPoseRotation(s, 10f * env, s.CurrentYaw, 0f);
                return;
            }

            if (!s.StageFlagA)
            {
                s.StageFlagA = true;
                Wobble(s, new Vector3(0f, 4.2f, 1.6f));
                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    Vector3 toPlayer = DirTowardPlayer(s.Transform.position, s.Transform);
                    s.Rb.AddForce(Vector3.up * 6.45f + toPlayer * 1.45f, ForceMode.VelocityChange);
                }
            }

            // High sky-hop stretch -> soaring wing-spread + midair 360-degree spin!
            float airTime = t - 0.11f;
            float airNorm = Mathf.Clamp01(airTime / Mathf.Max(0.35f, s.Duration - 0.11f));

            float spinDegrees = 360f * Mathf.Clamp01(airTime / Mathf.Min(1.15f, Mathf.Max(0.45f, s.Duration - 0.2f)));
            float yaw = s.StartYaw + s.SideSign * spinDegrees;
            s.CurrentYaw = yaw;

            float sx = 1f + (airNorm < 0.25f ? -0.10f : 0.20f) * env;
            float sy = 1f + (airNorm < 0.25f ? 0.26f : -0.09f) * env;
            float sz = 1f + (airNorm < 0.25f ? -0.10f : 0.06f) * env;
            ApplyScale(s, sx, sy, sz);

            float divePitch = Mathf.Lerp(-16f, 24f, airNorm) * env;
            float bankRoll = Mathf.Sin(airNorm * Mathf.PI) * s.SideSign * 16f * env;
            ApplyPoseRotation(s, divePitch, yaw, bankRoll);
        }

        private static void StepPanicZhenshchina(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;

            // Phase 1: Brief 0.25s startled shock freeze
            if (t < 0.25f)
            {
                SteerYawTowardPlayer(s, dt, 20f);
                ApplyScale(s, 0.88f, 1.24f, 0.88f);
                ApplyPoseRotation(s, -8f, s.CurrentYaw, 0f);

                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    Vector3 v = s.Rb.linearVelocity;
                    s.Rb.linearVelocity = new Vector3(v.x * 0.5f, v.y, v.z * 0.5f);
                }
                return;
            }

            // Phase 2: Frantic zig-zag panic hops!
            float panicT = t - 0.25f;
            float flutter = Mathf.Sin(panicT * 12.0f * Mathf.PI * 2f);
            float sy = 1f + 0.15f * flutter * env;
            float sxz = InvSqrtScale(sy);
            ApplyScale(s, sxz, sy, sxz);

            Vector3 away = -DirTowardPlayer(s.Transform.position, s.Transform);
            float awayYaw = Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg;

            if (t >= s.NextHopAt)
            {
                s.NextHopAt = t + 0.23f;
                s.SideSign = -s.SideSign;
                Wobble(s, new Vector3(s.SideSign * 2.8f, 2.4f, -1.5f));

                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    Vector3 zigDir = Quaternion.Euler(0f, s.SideSign * 52f, 0f) * away;
                    s.Rb.AddForce(zigDir.normalized * 3.35f + Vector3.up * 2.85f, ForceMode.VelocityChange);
                }
            }

            float targetYaw = awayYaw + s.SideSign * 52f;
            s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, targetYaw, Mathf.Clamp01(dt * 22f));
            float roll = -s.SideSign * 18f * env;
            ApplyPoseRotation(s, 9f * env, s.CurrentYaw, roll);
        }

        private static void StepBobuliatsiiaChaos(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;

            // Triple micro-pounce burst (3 rapid cat/dog/chicken pounces + playful wiggle crouch)
            const float cycleLen = 0.88f;
            float inCycle = t - Mathf.Floor(t / cycleLen) * cycleLen;

            float bounce = Mathf.Sin(t * 9.5f * Mathf.PI * 2f);
            float sy;
            float pitch;
            float roll;

            if (inCycle < 0.60f)
            {
                int subPounce = Mathf.FloorToInt(inCycle / 0.20f); // 0 = cat left, 1 = dog right, 2 = chicken peck
                int globalSub = Mathf.FloorToInt(t / cycleLen) * 3 + subPounce + 1;

                if (globalSub != s.StepIndex)
                {
                    s.StepIndex = globalSub;
                    float pounceSide = subPounce == 0 ? -1f : (subPounce == 1 ? 1f : 0f);
                    Wobble(s, new Vector3(pounceSide * 2.1f, 2.2f, 1.4f));

                    if (CanMovePhysics(s) && IsGrounded(s))
                    {
                        Vector3 toP = DirTowardPlayer(s.Transform.position, s.Transform);
                        Vector3 hopDir = Quaternion.Euler(0f, pounceSide * 38f, 0f) * toP;
                        s.Rb.AddForce(hopDir.normalized * 1.95f + Vector3.up * 2.25f, ForceMode.VelocityChange);
                    }
                }

                sy = 1f + 0.16f * bounce * env;
                pitch = (subPounce == 2 ? 19f * Mathf.Abs(bounce) : -6f * bounce) * env;
                roll = (subPounce == 0 ? 18f : (subPounce == 1 ? -18f : 0f)) * env;
                float targetYaw = YawTowardPlayerOrCurrent(s) + (subPounce == 0 ? -24f : (subPounce == 1 ? 24f : 0f));
                s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, targetYaw, Mathf.Clamp01(dt * 18f));
            }
            else
            {
                // Tail-wag play-bow crouch between triple pounces!
                sy = 1f - 0.18f * env;
                pitch = 11f * env;
                roll = Mathf.Sin(t * 16f * Mathf.PI * 2f) * 14f * env;
                SteerYawTowardPlayer(s, dt, 10f);
            }

            float sxz = InvSqrtScale(sy);
            ApplyScale(s, sxz, sy, sxz);
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);
        }

        private static void StepStealthNinjaSquat(ActSession s, float dt)
        {
            float t = s.Elapsed;

            // Pancake flatten: exact y = 0.56x, xz = 1.24x at full envelope (with subtle sneaky breath ripple)
            float stealthEnv = ComputeEnvelope(t, s.Duration, 0.10f, 0.16f);
            float breath = Mathf.Sin(t * 1.6f * Mathf.PI * 2f) * 0.015f;
            float sy = Mathf.Lerp(1f, 0.56f + breath, stealthEnv);
            float sxz = Mathf.Lerp(1f, 1.24f - breath * 0.8f, stealthEnv);
            ApplyScale(s, sxz, sy, sxz);

            // Sneaky stepped left-right scout scan (-48 deg -> +48 deg -> -48 deg)
            float scoutPhase = t * 1.15f;
            int scoutStep = Mathf.FloorToInt(scoutPhase);
            float frac = scoutPhase - scoutStep;

            float fromAngle = (scoutStep % 2 == 0) ? -48f : 48f;
            float toAngle = -fromAngle;
            // Hold look at each corner for first 55% of step, then dart eyes/body to opposite side!
            float holdDart = frac < 0.55f ? 0f : Mathf.Clamp01((frac - 0.55f) / 0.45f);
            holdDart = holdDart * holdDart * (3f - 2f * holdDart);
            float lookOffset = Mathf.Lerp(fromAngle, toAngle, holdDart);

            float baseYaw = YawTowardPlayerOrCurrent(s);
            s.CurrentYaw = baseYaw + lookOffset * stealthEnv;
            float roll = (lookOffset / 48f) * 7f * stealthEnv;
            ApplyPoseRotation(s, 4f * stealthEnv, s.CurrentYaw, roll);

            if (CanMovePhysics(s) && IsGrounded(s))
            {
                Vector3 v = s.Rb.linearVelocity;
                float damp = Mathf.Exp(-12f * dt);
                s.Rb.linearVelocity = new Vector3(v.x * damp, v.y, v.z * damp);
            }
        }

        private static void StepMorningAlarmTantrum(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;

            // Rapid 35 Hz alarm-clock vibration shiver!
            float ring = Mathf.Sin(t * 35.0f * Mathf.PI * 2f);
            float ringOrtho = Mathf.Cos(t * 35.0f * Mathf.PI * 2f);

            float sx = 1f + 0.075f * ring * env;
            float sy = 1f - 0.065f * ring * env;
            float sz = 1f + 0.065f * ringOrtho * env;
            ApplyScale(s, sx, sy, sz);

            SteerYawTowardPlayer(s, dt, 14f);
            float roll = ring * 10.5f * env;
            float pitch = (-5f + ringOrtho * 4f) * env;
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);

            if (t >= s.NextWobbleAt)
            {
                s.NextWobbleAt = t + 0.11f;
                Wobble(s, new Vector3(ring * 2.2f, 2.0f, 0.8f));
            }

            // Insistent wake-up mini-hops straight toward Beatrix
            if (t >= s.NextHopAt)
            {
                s.NextHopAt = t + 0.31f;
                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    Vector3 toPlayer = DirTowardPlayer(s.Transform.position, s.Transform);
                    s.Rb.AddForce(toPlayer * 1.85f + Vector3.up * 2.55f, ForceMode.VelocityChange);
                }
            }
        }

        private static void StepSadViolinPuddle(ActSession s, float dt)
        {
            float t = s.Elapsed;

            // Droopy low puddle squash (y = 0.64x, xz = 1.22x) + periodic sad sniffle quiver
            float puddleEnv = ComputeEnvelope(t, s.Duration, 0.14f, 0.18f);
            float sniffleCycle = t - Mathf.Floor(t / 1.15f) * 1.15f;
            float sniffle = sniffleCycle < 0.16f ? Mathf.Sin((sniffleCycle / 0.16f) * Mathf.PI) * 0.045f : 0f;

            float sy = Mathf.Lerp(1f, 0.64f + sniffle, puddleEnv);
            float sxz = Mathf.Lerp(1f, 1.22f - sniffle * 0.7f, puddleEnv);
            ApplyScale(s, sxz, sy, sxz);

            // Slow mournful violin sway + droopy downcast pitch + wilted twin-tails (-0.09f, -2.5f)
            float swayRoll = Mathf.Sin(t * 0.62f * Mathf.PI * 2f) * 11.5f * puddleEnv;
            float swayYaw = s.StartYaw + Mathf.Sin(t * 0.42f * Mathf.PI * 2f) * 18f * puddleEnv;
            s.CurrentYaw = swayYaw;
            float pitch = (12.5f - sniffle * 65f) * puddleEnv;
            ApplyPoseRotation(s, pitch, swayYaw, swayRoll);

            SafeCurlBias(s.Go, -0.09f * puddleEnv, -2.5f * puddleEnv, 10f * puddleEnv, 0.25f);

            if (t >= s.NextWobbleAt)
            {
                s.NextWobbleAt = t + 1.15f;
                Wobble(s, new Vector3(0f, -0.95f, 0.25f));
            }

            if (CanMovePhysics(s) && IsGrounded(s))
            {
                Vector3 v = s.Rb.linearVelocity;
                float damp = Mathf.Exp(-8f * dt);
                s.Rb.linearVelocity = new Vector3(v.x * damp, v.y, v.z * damp);
            }
        }

        private static void StepYameteShiver(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;

            // Initial bashful startle hop + compute 160-degree turn-away target from Beatrix
            if (!s.StageFlagA)
            {
                s.StageFlagA = true;
                Vector3 toP = DirTowardPlayer(s.Transform.position, s.Transform);
                float playerYaw = Mathf.Atan2(toP.x, toP.z) * Mathf.Rad2Deg;
                // 160 degrees away from Beatrix (shy over-the-shoulder peek!)
                s.SubTimerA = playerYaw + s.SideSign * 160f;
                Wobble(s, new Vector3(0f, 2.7f, -1.6f));

                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    s.Rb.AddForce((-toP) * 1.65f + Vector3.up * 2.35f, ForceMode.VelocityChange);
                }
            }

            // Smooth whip-turn to 160 degrees away over ~0.28s
            s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, s.SubTimerA, Mathf.Clamp01(dt * 14f));

            // Shy rapid 26 Hz flustered tremble in huddled posture
            float tremble = Mathf.Sin(t * 26.0f * Mathf.PI * 2f);
            float sx = 1f + (0.04f + 0.055f * tremble) * env;
            float sy = 1f + (-0.08f - 0.045f * tremble) * env;
            float sz = 1f + (0.04f - 0.045f * tremble) * env;
            ApplyScale(s, sx, sy, sz);

            float shyYawJitter = tremble * 3.5f * env;
            float roll = (s.SideSign * 7f + tremble * 5.5f) * env;
            float pitch = 7f * env;
            ApplyPoseRotation(s, pitch, s.CurrentYaw + shyYawJitter, roll);

            if (t >= s.NextWobbleAt)
            {
                s.NextWobbleAt = t + 0.15f;
                Wobble(s, new Vector3(tremble * 1.4f, 1.25f, -0.5f));
            }
        }

        private static void StepBatiaSwagger(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;

            // Confident wide-chested boss swagger side-to-side tilt + heavy thud hop
            const float stepFreq = 1.55f;
            float strut = Mathf.Sin(t * stepFreq * Mathf.PI * 2f);
            float impactSquash = s.SubTimerA > t ? Mathf.Sin(((s.SubTimerA - t) / 0.18f) * Mathf.PI) * 0.20f : 0f;

            float sx = 1f + (0.11f + impactSquash * 0.8f) * env;
            float sy = 1f + (-0.04f - impactSquash) * env;
            float sz = 1f + (0.08f + impactSquash * 0.8f) * env;
            ApplyScale(s, sx, sy, sz);

            float baseYaw = YawTowardPlayerOrCurrent(s);
            s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, baseYaw + strut * 16f * env, Mathf.Clamp01(dt * 10f));
            float roll = -strut * 21f * env;
            float pitch = -9.5f * env;
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);

            if (t >= s.NextHopAt)
            {
                s.NextHopAt = t + 0.64f;
                s.StageFlagB = true;
                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    Vector3 toPlayer = DirTowardPlayer(s.Transform.position, s.Transform);
                    s.Rb.AddForce(toPlayer * 1.35f + Vector3.up * 2.75f, ForceMode.VelocityChange);
                }
                else
                {
                    // Kinematic pose fallback: trigger heavy thud squash rhythmically
                    s.SubTimerA = t + 0.18f;
                    Wobble(s, new Vector3(0f, -3.3f, 0.9f));
                }
            }
            else if (s.StageFlagB && t >= s.NextHopAt - 0.34f && IsGrounded(s))
            {
                // Heavy landing thud!
                s.StageFlagB = false;
                s.SubTimerA = t + 0.18f;
                Wobble(s, new Vector3(0f, -3.4f, 0.9f));
            }
        }

        private static void StepSaxophoneRomance(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;

            // Dreamy slow ballet pirouette + gentle romantic waltz bob
            float bob = Mathf.Sin(t * 1.35f * Mathf.PI * 2f);
            float sy = 1f + 0.095f * bob * env;
            float sxz = InvSqrtScale(sy);
            ApplyScale(s, sxz, sy, sxz);

            s.CurrentYaw = Mathf.Repeat(s.CurrentYaw + s.SideSign * 96f * dt, 360f);
            float roll = Mathf.Sin(t * 0.85f * Mathf.PI * 2f) * 11f * env;
            float pitch = -6.5f * env;
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);

            if (t >= s.NextWobbleAt)
            {
                s.NextWobbleAt = t + 0.38f;
                Wobble(s, new Vector3(Mathf.Cos(t * 2f) * 1.1f, 1.25f, Mathf.Sin(t * 2f) * 1.1f));
            }

            if (t >= s.NextHopAt)
            {
                s.NextHopAt = t + 0.92f;
                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    s.Rb.AddForce(Vector3.up * 1.85f, ForceMode.VelocityChange);
                }
            }
        }

        private static void StepLobotomyTwitch(ActSession s, float env)
        {
            float t = s.Elapsed;

            // Quantized 14 Hz brainrot glitch frames for comic asymmetric scale & roll snaps!
            int glitchFrame = Mathf.FloorToInt(t * 14f);
            float h1 = HashSigned(glitchFrame * 31 + 7);
            float h2 = HashSigned(glitchFrame * 59 + 19);
            float h3 = HashSigned(glitchFrame * 97 + 43);

            float sx = 1f + h1 * 0.22f * env;
            float sy = 1f + h2 * 0.20f * env;
            float sz = 1f - (h1 + h2) * 0.11f * env;
            ApplyScale(s, sx, sy, sz);

            float roll = h3 * 32f * env;
            float pitch = h1 * 15f * env;
            float yaw = s.StartYaw + h2 * 38f * env;
            s.CurrentYaw = yaw;
            ApplyPoseRotation(s, pitch, yaw, roll);

            if (glitchFrame != s.StepIndex)
            {
                s.StepIndex = glitchFrame;
                if ((glitchFrame & 1) == 0)
                {
                    Wobble(s, new Vector3(h1 * 3.1f, h2 * 2.8f, h3 * 2.4f));
                }

                if ((glitchFrame % 5) == 0 && CanMovePhysics(s) && IsGrounded(s))
                {
                    Vector3 jolt = new Vector3(h1, 0f, h3);
                    if (jolt.sqrMagnitude > 0.01f) jolt.Normalize();
                    s.Rb.AddForce(jolt * 1.8f + Vector3.up * 1.95f, ForceMode.VelocityChange);
                }
            }
        }

        private static void StepMarchParade(ActSession s, float dt, float env)
        {
            float beatTime = GetSyncedDanceClock(s);
            const float marchHz = 2.0f; // Crisp 120 BPM parade cadence

            float phase = beatTime * marchHz;
            int stepIdx = Mathf.FloorToInt(phase);
            float frac = phase - stepIdx;
            float marchPulse = Mathf.Sin(frac * Mathf.PI);

            // Disciplined tall upright posture + crisp rhythmic step bounce
            float sy = 1f + (0.09f + 0.11f * marchPulse) * env;
            float sxz = InvSqrtScale(sy);
            ApplyScale(s, sxz, sy, sxz);

            float side = (stepIdx & 1) == 0 ? 1f : -1f;
            SteerYawTowardPlayer(s, dt, 8f);
            float roll = side * 11.5f * marchPulse * env;
            float pitch = -6.5f * env; // Proud upright chin-high posture
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);

            if (stepIdx != s.StepIndex)
            {
                s.StepIndex = stepIdx;
                Wobble(s, new Vector3(side * 1.2f, 2.25f, 0.6f));

                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    Vector3 fwd = DirTowardPlayer(s.Transform.position, s.Transform);
                    s.Rb.AddForce(Vector3.up * 2.55f + fwd * 1.15f, ForceMode.VelocityChange);
                }
            }
        }

        private static void StepLaughGiggle(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;

            // 9 Hz smug ojou-sama chuckle bounce!
            float chuckle = Mathf.Sin(t * 9.0f * Mathf.PI * 2f);
            float sy = 1f + 0.115f * chuckle * env;
            float sxz = InvSqrtScale(sy);
            ApplyScale(s, sxz, sy, sxz);

            SteerYawTowardPlayer(s, dt, 8f);
            float shoulderShake = Mathf.Sin(t * 4.5f * Mathf.PI * 2f) * 8.5f * env;
            float pitch = (-8.0f - 3.5f * chuckle) * env;
            ApplyPoseRotation(s, pitch, s.CurrentYaw, shoulderShake);

            if (t >= s.NextWobbleAt)
            {
                s.NextWobbleAt = t + 0.11f;
                Wobble(s, new Vector3(0f, 1.65f, 0.45f));
            }

            if (t >= s.NextHopAt)
            {
                s.NextHopAt = t + 0.44f;
                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    s.Rb.AddForce(Vector3.up * 1.75f, ForceMode.VelocityChange);
                }
            }
        }

        // ------------------------------------------------------------------ v3.0 Multi-Stage Acts (20..24)

        private static void StepHairRuffleFix(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;
            float dur = Mathf.Max(0.5f, s.Duration);
            float u = Mathf.Clamp01(t / dur);

            // Stage 1 (0..34%): Pulse-wave knockback + wild 9-bone curl ruffle + Shock!
            if (u < 0.34f)
            {
                if (!s.StageFlagA)
                {
                    s.StageFlagA = true;
                    TransitionSessionFace(s, TsundereFaceExpr.Shock);
                    SafeCurlRuffle(s.Go, 1.35f, 1.2f);
                    Wobble(s, new Vector3(0f, 2.85f, -2.6f));

                    if (CanMovePhysics(s) && IsGrounded(s))
                    {
                        Vector3 away = -DirTowardPlayer(s.Transform.position, s.Transform);
                        s.Rb.AddForce(away * 2.55f + Vector3.up * 1.95f, ForceMode.VelocityChange);
                    }
                }

                float stageU = u / 0.34f;
                float buffet = Mathf.Sin(t * 19f * Mathf.PI * 2f);
                float sy = 1f + (0.14f * (1f - stageU) - 0.08f * stageU) * env;
                float sxz = InvSqrtScale(sy);
                ApplyScale(s, sxz, sy, sxz);

                SteerYawTowardPlayer(s, dt, 12f);
                float pitch = -18f * (1f - 0.4f * stageU) * env;
                float roll = buffet * 9.5f * env;
                ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);
                return;
            }

            // Stage 2 (34..74%): Angry 3-beat anime head-shake snapping her curls neat!
            if (u < 0.74f)
            {
                TransitionSessionFace(s, TsundereFaceExpr.Angry);

                float shakeNorm = (u - 0.34f) / 0.40f;
                float shakeCycles = shakeNorm * 3.0f;
                int shakeBeat = Mathf.Clamp(Mathf.FloorToInt(shakeCycles), 0, 2);
                float shakeWave = Mathf.Sin(shakeCycles * Mathf.PI * 2f);

                if (shakeBeat != s.StepIndex)
                {
                    s.StepIndex = shakeBeat;
                    float beatSide = (shakeBeat & 1) == 0 ? 1f : -1f;
                    Wobble(s, new Vector3(beatSide * 2.45f, 1.75f, 0.55f));
                    SafeCurlBounce(s.Go, 0.58f, 0.48f);
                }

                float sy = 1f - 0.07f * Mathf.Abs(shakeWave) * env;
                float sxz = InvSqrtScale(sy);
                ApplyScale(s, sxz, sy, sxz);

                float baseYaw = YawTowardPlayerOrCurrent(s);
                float yaw = baseYaw + shakeWave * 34f * env;
                s.CurrentYaw = yaw;
                float roll = -shakeWave * 16f * env;
                float pitch = 8.5f * env;
                ApplyPoseRotation(s, pitch, yaw, roll);

                if (shakeNorm > 0.72f)
                {
                    SafeCurlBias(s.Go, 0.05f * env, 7f * env, -2f * env, 0.22f);
                }
                return;
            }

            // Stage 3 (74..100%): Proud Smug chin-up huff with freshly fixed drill-curls!
            if (!s.StageFlagB)
            {
                s.StageFlagB = true;
                TransitionSessionFace(s, TsundereFaceExpr.Smug);
                Wobble(s, new Vector3(0f, 1.95f, 0.65f));

                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    s.Rb.AddForce(Vector3.up * 1.45f, ForceMode.VelocityChange);
                }
            }

            float huffU = (u - 0.74f) / 0.26f;
            float chestPuff = Mathf.Sin(Mathf.Clamp01(huffU * 1.4f) * Mathf.PI * 0.5f);
            float huffSy = 1f + 0.095f * chestPuff * env;
            float huffSxz = InvSqrtScale(huffSy);
            ApplyScale(s, huffSxz, huffSy, huffSxz);

            float proudYaw = YawTowardPlayerOrCurrent(s) + s.SideSign * 22f * env;
            s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, proudYaw, Mathf.Clamp01(dt * 14f));
            ApplyPoseRotation(s, -12.5f * env, s.CurrentYaw, s.SideSign * 8f * env);
            SafeCurlBias(s.Go, 0.08f * env, 10f * env, -5f * env, 0.25f);
        }

        private static void StepPickyFoodKick(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;
            float dur = Mathf.Max(0.5f, s.Duration);
            float u = Mathf.Clamp01(t / dur);

            // Stage 1 (0..28%): Curious forward sniff-sniff
            if (u < 0.28f)
            {
                TransitionSessionFace(s, TsundereFaceExpr.Happy);
                SteerYawTowardPlayer(s, dt, 16f);

                float sniff = Mathf.Sin(t * 7.5f * Mathf.PI * 2f);
                float sx = 1f - 0.04f * env;
                float sy = 1f + (-0.12f + 0.04f * sniff) * env;
                float sz = 1f + (0.12f + 0.04f * Mathf.Max(0f, sniff)) * env;
                ApplyScale(s, sx, sy, sz);

                float pitch = (17f + 4f * sniff) * env;
                ApplyPoseRotation(s, pitch, s.CurrentYaw, 0f);
                SafeCurlBias(s.Go, -0.03f * env, 3f * env, 10f * env, 0.20f);
                return;
            }

            // Stage 2 (28..56%): Disgusted recoil (Shock -> Angry shudder!)
            if (u < 0.56f)
            {
                TransitionSessionFace(s, u < 0.40f ? TsundereFaceExpr.Shock : TsundereFaceExpr.Angry);

                if (!s.StageFlagA)
                {
                    s.StageFlagA = true;
                    Wobble(s, new Vector3(0f, 2.55f, -2.05f));
                    SafeCurlBounce(s.Go, 0.95f, 0.65f);

                    if (CanMovePhysics(s) && IsGrounded(s))
                    {
                        Vector3 away = -DirTowardPlayer(s.Transform.position, s.Transform);
                        s.Rb.AddForce(away * 1.55f + Vector3.up * 1.95f, ForceMode.VelocityChange);
                    }
                }

                float shudder = Mathf.Sin(t * 22f * Mathf.PI * 2f);
                float sy = 1f + (0.18f - 0.08f * ((u - 0.28f) / 0.28f)) * env;
                float sxz = InvSqrtScale(sy);
                ApplyScale(s, sxz, sy, sxz);

                SteerYawTowardPlayer(s, dt, 12f);
                ApplyPoseRotation(s, -14.5f * env, s.CurrentYaw, shudder * 9.5f * env);
                SafeCurlBias(s.Go, 0.07f * env, 12f * env, -7f * env, 0.22f);
                return;
            }

            // Stage 3 (56..100%): Snappy 180-degree hip-flick kick + proud Smug snub!
            if (!s.StageFlagB)
            {
                s.StageFlagB = true;
                TransitionSessionFace(s, TsundereFaceExpr.Smug);
                s.SubTimerA = YawTowardPlayerOrCurrent(s) + 180f;
                Wobble(s, new Vector3(s.SideSign * 3.15f, 2.25f, -1.85f));
                SafeCurlBounce(s.Go, 1.15f, 0.85f);

                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    s.Rb.AddForce(Vector3.up * 2.25f, ForceMode.VelocityChange);
                }
            }

            s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, s.SubTimerA, Mathf.Clamp01(dt * 20f));

            if (u < 0.74f)
            {
                // Hip-flick backward kick arc
                float kickPulse = Mathf.Sin(((u - 0.56f) / 0.18f) * Mathf.PI);
                ApplyScale(s, 1f - 0.05f * kickPulse * env, 1f - 0.08f * kickPulse * env, 1f + 0.15f * kickPulse * env);
                ApplyPoseRotation(s, 15.5f * kickPulse * env, s.CurrentYaw, s.SideSign * 20f * kickPulse * env);
            }
            else
            {
                // Proud snub posture with nose in the air
                float snubSy = 1f + 0.07f * env;
                float snubSxz = InvSqrtScale(snubSy);
                ApplyScale(s, snubSxz, snubSy, snubSxz);
                ApplyPoseRotation(s, -9.5f * env, s.CurrentYaw, s.SideSign * 6f * env);
            }

            SafeCurlBias(s.Go, 0.06f * env, 9f * env, -4f * env, 0.22f);
        }

        private static void StepDazzledShield(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;
            float dur = Mathf.Max(0.5f, s.Duration);
            float u = Mathf.Clamp01(t / dur);

            // Lift and flare her twin-tail curls high to shield her face from the flashlight beam!
            SafeCurlBias(s.Go, 0.11f * env, 18f * env, -8f * env, 0.25f);

            if (!s.StageFlagA)
            {
                s.StageFlagA = true;
                TransitionSessionFace(s, TsundereFaceExpr.Blink);
                Wobble(s, new Vector3(s.SideSign * 2.25f, 2.1f, -2.05f));
                SafeCurlBounce(s.Go, 0.85f, 0.75f);

                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    Vector3 away = -DirTowardPlayer(s.Transform.position, s.Transform);
                    s.Rb.AddForce(away * 1.45f + Vector3.up * 1.75f, ForceMode.VelocityChange);
                }
            }

            // Squeeze eyes shut (Blink) initially, then glare indignantly (Angry) from behind lifted curls
            TransitionSessionFace(s, u < 0.45f ? TsundereFaceExpr.Blink : TsundereFaceExpr.Angry);

            float grumble = u >= 0.45f ? Mathf.Sin(t * 5.5f * Mathf.PI * 2f) * 0.045f : 0f;
            float sy = 1f + (0.06f + grumble) * env;
            float sxz = InvSqrtScale(sy);
            ApplyScale(s, sxz, sy, sxz);

            float playerYaw = YawTowardPlayerOrCurrent(s);
            float shieldYawOffset = u < 0.45f ? 46f : 34f;
            float targetYaw = playerYaw + s.SideSign * shieldYawOffset;
            s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, targetYaw, Mathf.Clamp01(dt * 15f));

            // Startled lean-back + 26-degree protective head-tilt behind lifted curl
            float pitch = (u < 0.45f ? -17f : -13.5f) * env;
            float roll = s.SideSign * 26f * env;
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);
        }

        private static void StepSleepyHeadNod(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;
            float dur = Mathf.Max(0.6f, s.Duration);
            float u = Mathf.Clamp01(t / dur);

            // Stage 1 (0..60%): Slow drowsy head-nod droop (sy = 0.84, pitch +22 deg, Blink, drooping curls)
            if (u < 0.60f)
            {
                TransitionSessionFace(s, TsundereFaceExpr.Blink);
                SafeCurlBias(s.Go, -0.08f * env, -2f * env, 12f * env, 0.25f);

                float droopProgress = Mathf.Clamp01(u / 0.55f);
                droopProgress = droopProgress * droopProgress * (3f - 2f * droopProgress);
                // Two heavy sleepy head-bobs sinking deeper toward +22 deg
                float nodDip = 0.72f + 0.28f * Mathf.Abs(Mathf.Sin(droopProgress * Mathf.PI * 1.5f));
                float droopWeight = droopProgress * nodDip;

                float sy = Mathf.Lerp(1f, 0.84f, droopWeight * env);
                float sxz = InvSqrtScale(sy);
                ApplyScale(s, sxz, sy, sxz);

                SteerYawTowardPlayer(s, dt, 3.5f);
                float pitch = 22f * droopWeight * env;
                float roll = Mathf.Sin(t * 0.9f * Mathf.PI * 2f) * 6.5f * droopProgress * env;
                ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);

                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    Vector3 v = s.Rb.linearVelocity;
                    float damp = Mathf.Exp(-8f * dt);
                    s.Rb.linearVelocity = new Vector3(v.x * damp, v.y, v.z * damp);
                }
                return;
            }

            // Stage 2 (60..78%): Sudden startled 1.22x jump-awake! (Shock + TriggerBounce(1.3f, 0.9f))
            if (!s.StageFlagA)
            {
                s.StageFlagA = true;
                TransitionSessionFace(s, TsundereFaceExpr.Shock);
                SafeCurlBias(s.Go, 0.05f, 8f, -4f, 0.20f);
                SafeCurlBounce(s.Go, 1.3f, 0.9f);
                Wobble(s, new Vector3(0f, 3.65f, 0.9f));

                if (CanMovePhysics(s) && IsGrounded(s))
                {
                    s.Rb.AddForce(Vector3.up * 3.15f, ForceMode.VelocityChange);
                }
            }

            if (u < 0.78f)
            {
                TransitionSessionFace(s, TsundereFaceExpr.Shock);
                float popLocal = (u - 0.60f) / 0.18f;
                float joltStretch = Mathf.Sin(Mathf.Clamp01(1f - popLocal * 0.45f) * Mathf.PI * 0.5f);
                float sy = Mathf.Lerp(1f, 1.22f, joltStretch);
                float sxz = InvSqrtScale(sy);
                ApplyScale(s, sxz, sy, sxz);

                SteerYawTowardPlayer(s, dt, 16f);
                ApplyPoseRotation(s, -10.5f * joltStretch, s.CurrentYaw, 0f);
                return;
            }

            // Stage 3 (78..100%): Flustered Blush ("I-I wasn't sleeping, baka!")
            TransitionSessionFace(s, TsundereFaceExpr.Blush);
            float fluster = Mathf.Sin(t * 18f * Mathf.PI * 2f);
            float blushSy = 1f + (0.03f + 0.035f * fluster) * env;
            float blushSxz = InvSqrtScale(blushSy);
            ApplyScale(s, blushSxz, blushSy, blushSxz);

            SteerYawTowardPlayer(s, dt, 12f);
            ApplyPoseRotation(s, -4f * env, s.CurrentYaw, fluster * 8.5f * env);
            SafeCurlBias(s.Go, 0.03f * env, 5f * env, -2f * env, 0.20f);
        }

        private static void StepCameraIdolPose(ActSession s, float dt, float env)
        {
            float t = s.Elapsed;
            float dur = Mathf.Max(0.5f, s.Duration);
            float u = Mathf.Clamp01(t / dur);

            SafeCurlBias(s.Go, 0.10f * env, 16f * env, -6f * env, 0.3f);

            // Stage 1 (0..35%): Perky setup hop facing Beatrix with teasing Smug grin
            if (u < 0.35f)
            {
                if (!s.StageFlagA)
                {
                    s.StageFlagA = true;
                    TransitionSessionFace(s, TsundereFaceExpr.Smug);
                    Wobble(s, new Vector3(s.SideSign * 2.15f, 2.75f, 0.7f));
                    SafeCurlBounce(s.Go, 1.05f, 0.75f);

                    if (CanMovePhysics(s) && IsGrounded(s))
                    {
                        s.Rb.AddForce(Vector3.up * 2.85f, ForceMode.VelocityChange);
                    }
                }

                float hopArc = Mathf.Sin((u / 0.35f) * Mathf.PI);
                float sy = 1f + 0.15f * hopArc * env;
                float sxz = InvSqrtScale(sy);
                ApplyScale(s, sxz, sy, sxz);

                SteerYawTowardPlayer(s, dt, 18f);
                ApplyPoseRotation(s, -7f * hopArc * env, s.CurrentYaw, s.SideSign * 12f * hopArc * env);
                return;
            }

            // Stage 2 (35..100%): Cheeky 22-degree idol head-tilt freeze facing Beatrix (Elated!)
            if (!s.StageFlagB)
            {
                s.StageFlagB = true;
                TransitionSessionFace(s, TsundereFaceExpr.Elated);
                Wobble(s, new Vector3(s.SideSign * 1.85f, 1.6f, 0.5f));
                SafeCurlBounce(s.Go, 0.48f, 0.52f);
            }

            float breathe = Mathf.Sin(t * 1.6f * Mathf.PI * 2f) * 0.015f;
            float poseSy = 1f + (0.05f + breathe) * env;
            float poseSxz = InvSqrtScale(poseSy);
            ApplyScale(s, poseSxz, poseSy, poseSxz);

            float targetYaw = YawTowardPlayerOrCurrent(s) + s.SideSign * 10f * env;
            s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, targetYaw, Mathf.Clamp01(dt * 16f));
            float roll = s.SideSign * 22f * env;
            float pitch = -8.5f * env;
            ApplyPoseRotation(s, pitch, s.CurrentYaw, roll);

            if (CanMovePhysics(s) && IsGrounded(s))
            {
                Vector3 v = s.Rb.linearVelocity;
                float damp = Mathf.Exp(-12f * dt);
                s.Rb.linearVelocity = new Vector3(v.x * damp, v.y, v.z * damp);
                s.Rb.angularVelocity = Vector3.zero;
            }
        }

        // ------------------------------------------------------------------ Session Teardown & Helpers

        private static void StopByKey(IntPtr key, bool forceClearEmotes = true)
        {
            ActSession s;
            if (!Active.TryGetValue(key, out s)) return;
            Active.Remove(key);
            if (s == null) return;

            bool busyWithVac = s.Go != null && IsBusyWithVacuum(s.Go);

            try
            {
                if (s.Transform != null)
                {
                    // Never overwrite localScale while Vacuumable is actively shrinking/launching the slime!
                    if (!busyWithVac)
                    {
                        GameObject scaleOwner = s.Go != null ? s.Go : s.Transform.gameObject;
                        s.Transform.localScale = ResolveCanonicalBaseScale(scaleOwner);
                        s.Transform.rotation = Quaternion.Euler(0f, s.CurrentYaw, 0f);
                    }

                    if (forceClearEmotes || s.HasEmote)
                    {
                        try { TsundereEmoteProps.ClearOn(s.Transform); } catch { }
                    }
                }
            }
            catch { }

            try
            {
                if (s.Go != null)
                {
                    SafeCurlBias(s.Go, 0f, 0f, 0f, 0f);
                }

                if (s.Go != null && s.FaceSwap != null)
                {
                    try { TsundereVisuals.ApplyFaceOverride(s.Go, s.FaceSwap, TsundereFaceExpr.Auto); } catch { }
                    if (s.FaceSwap.Active)
                    {
                        try { s.FaceSwap.RestoreAll(); } catch { }
                    }
                }
            }
            catch { }
        }

        private static void TransitionSessionFace(ActSession s, TsundereFaceExpr newExpr)
        {
            if (s == null || s.Face == newExpr) return;
            s.Face = newExpr;
            s.NextFaceSyncAt = s.Elapsed + 0.15f;
            ApplySessionFace(s, newExpr);
        }

        private static void ApplySessionFace(ActSession s, TsundereFaceExpr expr)
        {
            if (s == null || s.Go == null || s.FaceSwap == null) return;
            try
            {
                TsundereVisuals.ApplyFaceOverride(s.Go, s.FaceSwap, expr);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.choreo.face", "TsundereChoreography ApplyFaceOverride: " + e.Message);
            }
        }

        private static void SafeCurlRuffle(GameObject slimeGo, float duration, float intensity)
        {
            if (slimeGo == null) return;
            try
            {
                TsundereCurlPhysics.TriggerRuffle(slimeGo, duration, intensity);
            }
            catch { }
        }

        private static void SafeCurlBias(GameObject slimeGo, float liftY, float flareDeg, float pitchDeg, float holdSeconds)
        {
            if (slimeGo == null) return;
            try
            {
                TsundereCurlPhysics.SetChoreoBias(slimeGo, liftY, flareDeg, pitchDeg, holdSeconds);
            }
            catch { }
        }

        private static void SafeCurlBounce(GameObject slimeGo, float upwardImpulse, float flareImpulse)
        {
            if (slimeGo == null) return;
            try
            {
                TsundereCurlPhysics.TriggerBounce(slimeGo, upwardImpulse, flareImpulse);
            }
            catch { }
        }

        private static void TriggerOnsetImpulse(ActSession s)
        {
            switch (s.Style)
            {
                case TsundereActStyle.JoJoMenacingPose:
                    Wobble(s, new Vector3(s.SideSign * 3.2f, 2.6f, 1.2f));
                    break;
                case TsundereActStyle.PanicZhenshchina:
                    Wobble(s, new Vector3(0f, 3.3f, -1.2f));
                    break;
                case TsundereActStyle.ElmoGodAscension:
                    Wobble(s, new Vector3(0f, 2.4f, 0f));
                    break;
                case TsundereActStyle.SadViolinPuddle:
                    Wobble(s, new Vector3(0f, -2.1f, 0.3f));
                    break;
                case TsundereActStyle.StealthNinjaSquat:
                    Wobble(s, new Vector3(0f, -2.5f, 0f));
                    break;
                case TsundereActStyle.HairRuffleFix:
                    Wobble(s, new Vector3(0f, 2.6f, -2.2f));
                    break;
                case TsundereActStyle.SleepyHeadNod:
                    Wobble(s, new Vector3(0f, -1.1f, 0.4f));
                    break;
                default:
                    Wobble(s, new Vector3(0f, 1.8f, 0.5f));
                    break;
            }
        }

        private static TsundereFaceExpr DefaultFaceFor(TsundereActStyle style)
        {
            switch (style)
            {
                case TsundereActStyle.PickyFoodKick:
                    return TsundereFaceExpr.Happy;

                case TsundereActStyle.DazzledShield:
                case TsundereActStyle.SleepyHeadNod:
                    return TsundereFaceExpr.Blink;

                case TsundereActStyle.MinecraftChomp:
                case TsundereActStyle.IdolTsunDance:
                case TsundereActStyle.ChekushkaFolkHop:
                case TsundereActStyle.BobuliatsiiaChaos:
                    return TsundereFaceExpr.Elated;

                case TsundereActStyle.PhonkDriftSpin:
                case TsundereActStyle.ElmoGodAscension:
                case TsundereActStyle.JoJoMenacingPose:
                case TsundereActStyle.StealthNinjaSquat:
                case TsundereActStyle.BatiaSwagger:
                case TsundereActStyle.LaughGiggle:
                case TsundereActStyle.CameraIdolPose:
                    return TsundereFaceExpr.Smug;

                case TsundereActStyle.EagleDiveScream:
                case TsundereActStyle.PanicZhenshchina:
                case TsundereActStyle.LobotomyTwitch:
                case TsundereActStyle.HairRuffleFix:
                    return TsundereFaceExpr.Shock;

                case TsundereActStyle.SadViolinPuddle:
                    return TsundereFaceExpr.Cry;

                case TsundereActStyle.YameteShiver:
                case TsundereActStyle.SaxophoneRomance:
                    return TsundereFaceExpr.Blush;

                case TsundereActStyle.MorningAlarmTantrum:
                case TsundereActStyle.MarchParade:
                    return TsundereFaceExpr.Angry;

                case TsundereActStyle.TalkBounce:
                case TsundereActStyle.None:
                default:
                    return TsundereFaceExpr.Auto;
            }
        }

        private static TsundereEmoteKind DefaultEmoteFor(TsundereActStyle style)
        {
            switch (style)
            {
                case TsundereActStyle.IdolTsunDance:
                case TsundereActStyle.PhonkDriftSpin:
                case TsundereActStyle.ChekushkaFolkHop:
                    return TsundereEmoteKind.MusicNotes;

                case TsundereActStyle.SaxophoneRomance:
                case TsundereActStyle.CameraIdolPose:
                    return TsundereEmoteKind.FloatingHearts;

                case TsundereActStyle.PanicZhenshchina:
                case TsundereActStyle.SadViolinPuddle:
                case TsundereActStyle.YameteShiver:
                case TsundereActStyle.SleepyHeadNod:
                    return TsundereEmoteKind.SweatDrop;

                case TsundereActStyle.MorningAlarmTantrum:
                case TsundereActStyle.HairRuffleFix:
                case TsundereActStyle.PickyFoodKick:
                case TsundereActStyle.DazzledShield:
                    return TsundereEmoteKind.AngerVein;

                default:
                    return TsundereEmoteKind.None;
            }
        }

        private static float DefaultDurationFor(TsundereActStyle style)
        {
            switch (style)
            {
                case TsundereActStyle.TalkBounce: return 1.15f;
                case TsundereActStyle.MinecraftChomp: return 1.65f;
                case TsundereActStyle.IdolTsunDance: return 6.0f;
                case TsundereActStyle.SaxophoneRomance: return 5.5f;
                case TsundereActStyle.ElmoGodAscension: return 4.5f;
                case TsundereActStyle.JoJoMenacingPose: return 4.5f;
                case TsundereActStyle.HairRuffleFix: return 2.5f;
                case TsundereActStyle.PickyFoodKick: return 2.4f;
                case TsundereActStyle.DazzledShield: return 2.3f;
                case TsundereActStyle.SleepyHeadNod: return 2.9f;
                case TsundereActStyle.CameraIdolPose: return 2.7f;
                default: return 3.2f;
            }
        }

        private static bool IsRhythmicDance(TsundereActStyle style)
        {
            return style == TsundereActStyle.IdolTsunDance ||
                   style == TsundereActStyle.ChekushkaFolkHop ||
                   style == TsundereActStyle.PhonkDriftSpin ||
                   style == TsundereActStyle.MarchParade;
        }

        private static float GetSyncedDanceClock(ActSession s)
        {
            if (s.IsBackupDancer)
            {
                if (_lastLeadDanceStartTime > 0f && (Time.time - _lastLeadDanceStartTime) < 35f)
                    return Time.time - _lastLeadDanceStartTime;
                return Time.time;
            }

            if (_lastLeadDanceStartTime > 0f && (Time.time - _lastLeadDanceStartTime) < 35f)
                return Time.time - _lastLeadDanceStartTime;

            return s.Elapsed;
        }

        private static GameObject ResolveActorRoot(GameObject go)
        {
            if (go == null) return null;
            IdentifiableActor ident = go.GetComponentInParent<IdentifiableActor>();
            return ident != null ? ident.gameObject : go;
        }

        private static bool CanMovePhysics(ActSession s)
        {
            return s != null &&
                   s.Rb != null &&
                   !s.Rb.isKinematic &&
                   s.Actor != null &&
                   s.Actor.Alive &&
                   !s.Actor.Held &&
                   !s.Actor.Captive &&
                   !s.Actor.Launched &&
                   !IsBusyWithVacuum(s.Go);
        }

        private static bool IsGrounded(ActSession s)
        {
            if (s == null || s.Transform == null) return false;
            float sc = Mathf.Max(0.5f, s.BaseScale.x);
            Vector3 origin = s.Transform.position + Vector3.up * (0.20f * sc);
            return Physics.Raycast(origin, Vector3.down, 0.95f * sc, World.GroundMask, QueryTriggerInteraction.Ignore);
        }

        private static float SampleGroundY(Vector3 pos, float scale)
        {
            float sc = Mathf.Max(0.5f, scale);
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up * (0.5f * sc), Vector3.down, out hit, 6.0f * sc, World.GroundMask, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return pos.y;
        }

        private static float SampleGroundYFallback(Vector3 pos, float scale, float fallbackY)
        {
            float sc = Mathf.Max(0.5f, scale);
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up * (0.5f * sc), Vector3.down, out hit, 6.0f * sc, World.GroundMask, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return fallbackY;
        }

        private static void ApplyScale(ActSession s, float sx, float sy, float sz)
        {
            if (s == null || s.Transform == null) return;
            float cx = Mathf.Clamp(sx, 0.42f, 1.55f);
            float cy = Mathf.Clamp(sy, 0.42f, 1.55f);
            float cz = Mathf.Clamp(sz, 0.42f, 1.55f);
            s.Transform.localScale = new Vector3(s.BaseScale.x * cx, s.BaseScale.y * cy, s.BaseScale.z * cz);
        }

        private static void ApplyPoseRotation(ActSession s, float pitch, float yaw, float roll)
        {
            if (s == null || s.Transform == null) return;
            s.Transform.rotation = Quaternion.Euler(pitch, yaw, roll);
        }

        private static float InvSqrtScale(float sy)
        {
            return 1f / Mathf.Sqrt(Mathf.Max(0.45f, sy));
        }

        private static bool IsValidPrefabScale(Vector3 ps)
        {
            if (float.IsNaN(ps.x) || float.IsInfinity(ps.x) ||
                float.IsNaN(ps.y) || float.IsInfinity(ps.y) ||
                float.IsNaN(ps.z) || float.IsInfinity(ps.z))
            {
                return false;
            }
            return ps.x >= 0.5f && ps.x <= 5.0f &&
                   ps.y >= 0.5f && ps.y <= 5.0f &&
                   ps.z >= 0.5f && ps.z <= 5.0f;
        }

        private static Vector3 ResolveVanillaLargoFallbackScale()
        {
            if (_hasCachedVanillaLargoScale)
                return _cachedVanillaLargoScale;

            try
            {
                IdentifiableType pinkRock = Idents.Find("PinkRock");
                if (pinkRock != null && pinkRock.prefab != null && pinkRock.prefab.transform != null)
                {
                    Vector3 prs = pinkRock.prefab.transform.localScale;
                    if (IsValidPrefabScale(prs))
                    {
                        _cachedVanillaLargoScale = prs;
                        _hasCachedVanillaLargoScale = true;
                        return prs;
                    }
                }

                var allDefs = Resources.FindObjectsOfTypeAll<SlimeDefinition>();
                if (allDefs != null)
                {
                    for (int i = 0; i < allDefs.Length; i++)
                    {
                        SlimeDefinition d = allDefs[i];
                        if (d == null || !d.IsLargo) continue;
                        GameObject pf = d.prefab;
                        if (pf == null || pf.transform == null) continue;
                        Vector3 ds = pf.transform.localScale;
                        if (IsValidPrefabScale(ds))
                        {
                            _cachedVanillaLargoScale = ds;
                            _hasCachedVanillaLargoScale = true;
                            return ds;
                        }
                    }
                }
            }
            catch { }

            return _cachedVanillaLargoScale;
        }

        private static float ComputeEnvelope(float elapsed, float duration, float fadeIn, float fadeOut)
        {
            float a = fadeIn > 0.001f ? Mathf.Clamp01(elapsed / fadeIn) : 1f;
            float b = fadeOut > 0.001f ? Mathf.Clamp01((duration - elapsed) / fadeOut) : 1f;
            float m = Mathf.Min(a, b);
            return m * m * (3f - 2f * m);
        }

        private static Vector3 DirTowardPlayer(Vector3 fromPos, Transform fallbackTr)
        {
            Vector3 target = Vector3.zero;
            bool hasTarget = false;

            Camera cam = Camera.main;
            if (cam != null)
            {
                target = cam.transform.position;
                hasTarget = true;
            }
            else if (World.InGame)
            {
                target = World.PlayerPos;
                hasTarget = true;
            }

            if (hasTarget)
            {
                Vector3 d = target - fromPos;
                d.y = 0f;
                if (d.sqrMagnitude > 1e-4f)
                    return d.normalized;
            }

            return HorizontalForward(fallbackTr);
        }

        private static Vector3 HorizontalForward(Transform tr)
        {
            if (tr == null) return Vector3.forward;
            Vector3 f = tr.forward;
            f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) return Vector3.forward;
            return f.normalized;
        }

        private static Vector3 RightFromYaw(float yawDeg)
        {
            float rad = (yawDeg + 90f) * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
        }

        private static float YawTowardPlayerOrCurrent(ActSession s)
        {
            if (s == null || s.Transform == null) return 0f;
            Vector3 dir = DirTowardPlayer(s.Transform.position, s.Transform);
            if (dir.sqrMagnitude < 1e-4f) return s.CurrentYaw;
            return Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        }

        private static void SteerYawTowardPlayer(ActSession s, float dt, float speed)
        {
            float targetYaw = YawTowardPlayerOrCurrent(s);
            s.CurrentYaw = Mathf.LerpAngle(s.CurrentYaw, targetYaw, Mathf.Clamp01(dt * speed));
        }

        private static void Wobble(ActSession s, Vector3 impulse)
        {
            if (s == null || s.RubberBone == null) return;
            try
            {
                s.RubberBone.AddImpulseForce(impulse);
            }
            catch { }
        }

        private static void PlaySlimeSoundSafe(GameObject slimeGo, string soundId, bool interrupt, float pitchJitter)
        {
            if (slimeGo == null || string.IsNullOrEmpty(soundId)) return;
            try
            {
                TsundereAudioPlayer.PlayOnSlime(slimeGo, soundId, interrupt, pitchJitter);
            }
            catch { }
        }

        private static float HashSigned(int seed)
        {
            unchecked
            {
                uint x = (uint)seed;
                x ^= x >> 16;
                x *= 0x7feb352du;
                x ^= x >> 15;
                x *= 0x846ca68bu;
                x ^= x >> 16;
                return ((x & 0xFFFFu) / 32767.5f) - 1f;
            }
        }
    }
}
