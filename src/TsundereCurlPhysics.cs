using System;
using System.Collections.Generic;
using System.Globalization;
using CottonLibrary.Forge;
using UnityEngine;

namespace TsundereSlime
{
    /// <summary>
    /// Underdamped spring-damper jump, landing, and spin physics for Tsundere Slime's
    /// 4-tier spiral drill-curls (bones 6 and 7) and heart-loop ahoge (bone 8).
    /// Uses pivot-locked child bone proxies on SkinnedMeshRenderer so pure Tsundere
    /// and all 25 Tsundere Largos get bouncy twin-tails without detaching cuffs or bows.
    /// </summary>
    public static class TsundereCurlPhysics
    {
        public static bool Enabled = true;

        private const string TwintailsToken = "tsundere_twintails";
        private const string ProxyNameNegX = "TsunCurlProxy_NegX";
        private const string ProxyNamePosX = "TsunCurlProxy_PosX";
        private const string ProxyNameAhoge = "TsunAhogeProxy";
        private const string DisposedProxyName = "TsunProxy_Disposed";

        // Spring constants for visible 2.5-3 cycle underdamped bouncy overshoot
        private const float StiffnessNegX = 156f;
        private const float DampingNegX = 7.2f;
        private const float StiffnessPosX = 142f;
        private const float DampingPosX = 6.9f;
        private const float StiffnessAhoge = 178f;
        private const float DampingAhoge = 8.4f;

        // Mesh-space hinge points transformed via bindposes[6..8] into parent-bone local space
        private static readonly Vector3 MeshHingeNegX = new Vector3(-0.395f, 0.84f, -0.03f);
        private static readonly Vector3 MeshHingePosX = new Vector3(0.395f, 0.84f, -0.03f);
        private static readonly Vector3 MeshHingeAhoge = new Vector3(0.01f, 0.95f, 0.055f);

        // Anti-clipping bounds in unit slime-mesh space & degrees
        private const float MinDispY = -0.14f;
        private const float MaxDispY = 0.17f;
        private const float MaxOutwardX = 0.055f;
        private const float MaxAbsDispZ = 0.07f;

        private const float MinFlareDeg = -3.5f;
        private const float MaxFlareDeg = 24f;
        private const float MinPitchDeg = -16f;
        private const float MaxPitchDeg = 20f;
        private const float MaxAbsTwistDeg = 18f;

        private const float MinAhogeDispY = -0.055f;
        private const float MaxAhogeDispY = 0.065f;
        private const float MinAhogePitchDeg = -22f;
        private const float MaxAhogePitchDeg = 24f;
        private const float MaxAbsAhogeRollDeg = 20f;

        private const int PeakBucketCount = 8;
        private const float PeakWindowSeconds = 2.0f;

        private sealed class SpringChannel
        {
            public float Stiffness;
            public float Damping;

            public float DispY;
            public float VelY;

            public float FlareDeg;
            public float FlareVel;

            public float PitchDeg;
            public float PitchVel;

            public float TwistDeg;
            public float TwistVel;

            public SpringChannel(float stiffness, float damping)
            {
                Stiffness = stiffness;
                Damping = damping;
            }

            public void ResetAll()
            {
                DispY = 0f;
                VelY = 0f;
                FlareDeg = 0f;
                FlareVel = 0f;
                PitchDeg = 0f;
                PitchVel = 0f;
                TwistDeg = 0f;
                TwistVel = 0f;
            }
        }

        private sealed class CurlRig
        {
            public IntPtr Key;
            public GameObject SlimeGo;
            public Transform SlimeRoot;
            public TsundereSlimeBehaviour Behaviour;
            public SlimeActor Actor;
            public Rigidbody Rb;
            public SkinnedMeshRenderer Smr;

            public Transform ParentNegX;
            public Transform ParentPosX;
            public Transform ParentTop;

            public Transform ProxyNegX;
            public Transform ProxyPosX;
            public Transform ProxyAhoge;

            public IntPtr MeshPtr;
            public bool HingesComputed;
            public Vector3 HingeNegX;
            public Vector3 HingePosX;
            public Vector3 HingeAhoge;

            public bool KinematicsReady;
            public Vector3 PrevPos;
            public float PrevYaw;
            public float PrevScale;
            public float AccumDt;
            public float LastFixedTime;
            public float LandingCooldown;

            public Vector3 WorldVel;
            public Vector3 PrevLocalVel;
            public Vector3 LocalVel;
            public Vector3 LocalAccel;
            public float YawVelDeg;
            public float ScaleVelY;

            // Wind-shockwave ruffle flutter state (~17 Hz -X, ~21 Hz +X, ~23 Hz Ahoge)
            public float RuffleDuration;
            public float RuffleElapsed;
            public float RuffleIntensity;
            public float RufflePhaseSeed;

            // Choreography timed equilibrium target bias
            public float BiasLiftY;
            public float BiasFlareDeg;
            public float BiasPitchDeg;
            public float BiasHoldRemaining;
            public float BiasBlend;

            // Active 3D Absurd Theater skit coupling state
            public string ActiveSkitKey;
            public float SkitElapsed;
            public bool BonkImpactTriggered;
            public bool BonkRecoveryTriggered;
            public float BonkRecoveryAt;
            public bool SkitPulseTriggered;
            public float SkitShockwaveTimer;
            public bool ZaWarudoFrozen;
            public bool ZaWarudoWasFrozen;
            public bool ZaWarudoSnapTriggered;

            // Clamped effective visual pose (spring + high-frequency flutter)
            public float EffNegDispY;
            public float EffPosDispY;
            public float EffNegFlare;
            public float EffPosFlare;
            public float EffNegPitch;
            public float EffPosPitch;
            public float EffNegTwist;
            public float EffPosTwist;
            public float EffAhogePitch;

            public readonly SpringChannel CurlNegX = new SpringChannel(StiffnessNegX, DampingNegX);
            public readonly SpringChannel CurlPosX = new SpringChannel(StiffnessPosX, DampingPosX);
            public readonly SpringChannel Ahoge = new SpringChannel(StiffnessAhoge, DampingAhoge);

            public readonly float[] BucketTimes = new float[PeakBucketCount];
            public readonly float[] BucketMaxAbsDispY = new float[PeakBucketCount];
            public readonly float[] BucketMaxFlareDeg = new float[PeakBucketCount];
            public int LastBucketSlot = -1;
        }

        private static readonly Dictionary<IntPtr, CurlRig> Rigs = new Dictionary<IntPtr, CurlRig>();
        private static readonly List<IntPtr> StaleKeys = new List<IntPtr>(32);
        private static readonly HashSet<IntPtr> SeenKeys = new HashSet<IntPtr>();
        private static int _ruffleSeedCounter;

        public static int ActiveRigCount
        {
            get
            {
                int count = 0;
                foreach (var kv in Rigs)
                {
                    CurlRig rig = kv.Value;
                    if (rig != null &&
                        rig.SlimeGo != null &&
                        rig.SlimeGo.activeInHierarchy &&
                        rig.ProxyNegX != null &&
                        rig.ProxyPosX != null &&
                        rig.ProxyAhoge != null)
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        public static void Tick()
        {
            if (!Enabled)
            {
                if (Rigs.Count > 0)
                {
                    ClearAll();
                }
                return;
            }

            float dt = Time.deltaTime;
            float now = Time.time;

            SeenKeys.Clear();

            var all = TsundereSlimeBehaviour.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                TsundereSlimeBehaviour beh = all[i];
                if (beh == null)
                {
                    continue;
                }

                GameObject go = beh.gameObject;
                if (go == null || !go.activeInHierarchy)
                {
                    continue;
                }

                IntPtr key = go.Pointer;
                SeenKeys.Add(key);

                CurlRig rig = EnsureRig(beh, go);
                if (rig == null)
                {
                    continue;
                }

                StepRig(rig, dt, now);
            }

            if (Rigs.Count > SeenKeys.Count)
            {
                StaleKeys.Clear();
                foreach (var kv in Rigs)
                {
                    if (!SeenKeys.Contains(kv.Key))
                    {
                        StaleKeys.Add(kv.Key);
                    }
                }

                for (int i = 0; i < StaleKeys.Count; i++)
                {
                    IntPtr staleKey = StaleKeys[i];
                    CurlRig staleRig;
                    if (Rigs.TryGetValue(staleKey, out staleRig))
                    {
                        Rigs.Remove(staleKey);
                        RestoreAndDestroyRig(staleRig);
                    }
                }
            }
        }

        public static void TriggerBounce(GameObject slimeGo, float upwardImpulse = 1.0f, float flareImpulse = 0.5f)
        {
            if (!Enabled || slimeGo == null)
            {
                return;
            }

            TsundereSlimeBehaviour beh = ResolveBehaviour(slimeGo);
            GameObject rootGo = beh != null ? beh.gameObject : slimeGo;
            if (rootGo == null || !rootGo.activeInHierarchy)
            {
                return;
            }

            CurlRig rig = EnsureRig(beh, rootGo);
            if (rig == null)
            {
                return;
            }

            float vyKick = Mathf.Clamp(upwardImpulse * 1.65f, -2.6f, 2.6f);
            float flareKick = Mathf.Clamp(flareImpulse * 135f, -85f, 185f);
            float pitchKick = Mathf.Clamp(flareImpulse * 48f, -75f, 75f);

            rig.CurlNegX.VelY = Mathf.Clamp(rig.CurlNegX.VelY + vyKick, -2.85f, 2.85f);
            rig.CurlPosX.VelY = Mathf.Clamp(rig.CurlPosX.VelY + vyKick * 0.94f, -2.85f, 2.85f);

            rig.CurlNegX.FlareVel = Mathf.Clamp(rig.CurlNegX.FlareVel + flareKick, -190f, 210f);
            rig.CurlPosX.FlareVel = Mathf.Clamp(rig.CurlPosX.FlareVel + flareKick * 1.05f, -190f, 210f);

            rig.CurlNegX.PitchVel = Mathf.Clamp(rig.CurlNegX.PitchVel + pitchKick, -150f, 150f);
            rig.CurlPosX.PitchVel = Mathf.Clamp(rig.CurlPosX.PitchVel + pitchKick * 0.92f, -150f, 150f);

            rig.Ahoge.VelY = Mathf.Clamp(rig.Ahoge.VelY + vyKick * 0.55f, -1.6f, 1.6f);
            rig.Ahoge.PitchVel = Mathf.Clamp(rig.Ahoge.PitchVel - vyKick * 46f, -180f, 180f);
            rig.Ahoge.FlareVel = Mathf.Clamp(rig.Ahoge.FlareVel + flareKick * 0.35f, -140f, 140f);
        }

        public static void TriggerRuffle(GameObject slimeGo, float duration = 1.35f, float intensity = 1.0f)
        {
            if (!Enabled || slimeGo == null)
            {
                return;
            }

            TsundereSlimeBehaviour beh = ResolveBehaviour(slimeGo);
            GameObject rootGo = beh != null ? beh.gameObject : slimeGo;
            if (rootGo == null || !rootGo.activeInHierarchy)
            {
                return;
            }

            CurlRig rig = EnsureRig(beh, rootGo);
            if (rig == null)
            {
                return;
            }

            float safeDur = Mathf.Clamp(duration, 0.15f, 6.0f);
            float safeInt = Mathf.Clamp(intensity, 0.10f, 2.5f);

            // Guard against double-stacking velocity kicks if two hooks trigger on the same frame
            bool alreadyJustStarted = rig.RuffleDuration > 0f && rig.RuffleElapsed < 0.08f;
            if (alreadyJustStarted)
            {
                if (safeDur > rig.RuffleDuration) rig.RuffleDuration = safeDur;
                if (safeInt > rig.RuffleIntensity) rig.RuffleIntensity = safeInt;
                return;
            }

            _ruffleSeedCounter++;
            rig.RuffleDuration = safeDur;
            rig.RuffleElapsed = 0f;
            rig.RuffleIntensity = safeInt;
            rig.RufflePhaseSeed = (_ruffleSeedCounter * 1.618034f) % (Mathf.PI * 2f);

            float upKick = Mathf.Clamp(1.85f * safeInt, 0.30f, 2.75f);
            float flareKick = Mathf.Clamp(165f * safeInt, 25f, 215f);

            rig.CurlNegX.VelY = Mathf.Clamp(rig.CurlNegX.VelY + upKick, -2.85f, 2.85f);
            rig.CurlPosX.VelY = Mathf.Clamp(rig.CurlPosX.VelY + upKick * 0.88f, -2.85f, 2.85f);

            rig.CurlNegX.FlareVel = Mathf.Clamp(rig.CurlNegX.FlareVel + flareKick, -190f, 220f);
            rig.CurlPosX.FlareVel = Mathf.Clamp(rig.CurlPosX.FlareVel + flareKick * 1.12f, -190f, 220f);

            rig.CurlNegX.PitchVel = Mathf.Clamp(rig.CurlNegX.PitchVel + 92f * safeInt, -160f, 160f);
            rig.CurlPosX.PitchVel = Mathf.Clamp(rig.CurlPosX.PitchVel + 70f * safeInt, -160f, 160f);

            rig.CurlNegX.TwistVel = Mathf.Clamp(rig.CurlNegX.TwistVel - 108f * safeInt, -160f, 160f);
            rig.CurlPosX.TwistVel = Mathf.Clamp(rig.CurlPosX.TwistVel + 122f * safeInt, -160f, 160f);

            rig.Ahoge.VelY = Mathf.Clamp(rig.Ahoge.VelY + upKick * 0.65f, -1.7f, 1.7f);
            rig.Ahoge.PitchVel = Mathf.Clamp(rig.Ahoge.PitchVel - 135f * safeInt, -200f, 200f);
            rig.Ahoge.FlareVel = Mathf.Clamp(rig.Ahoge.FlareVel + 115f * safeInt, -170f, 170f);
        }

        public static void SetChoreoBias(
            GameObject slimeGo,
            float liftY,
            float flareDeg,
            float pitchDeg,
            float holdSeconds = 0.25f)
        {
            if (!Enabled || slimeGo == null)
            {
                return;
            }

            TsundereSlimeBehaviour beh = ResolveBehaviour(slimeGo);
            GameObject rootGo = beh != null ? beh.gameObject : slimeGo;
            if (rootGo == null || !rootGo.activeInHierarchy)
            {
                return;
            }

            CurlRig rig = EnsureRig(beh, rootGo);
            if (rig == null)
            {
                return;
            }

            if (holdSeconds <= 0f)
            {
                rig.BiasHoldRemaining = 0f;
                return;
            }

            rig.BiasLiftY = Mathf.Clamp(liftY, MinDispY, MaxDispY);
            rig.BiasFlareDeg = Mathf.Clamp(flareDeg, MinFlareDeg, MaxFlareDeg);
            rig.BiasPitchDeg = Mathf.Clamp(pitchDeg, MinPitchDeg, MaxPitchDeg);
            rig.BiasHoldRemaining = Mathf.Clamp(holdSeconds, 0.01f, 10.0f);
            rig.BiasBlend = 1.0f;
        }

        public static string DescribeNearest(GameObject slimeGo)
        {
            CurlRig rig = FindNearestOrMatchingRig(slimeGo);
            if (rig == null || rig.SlimeGo == null)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "rig=none enabled={0} activeRigs={1}",
                    Enabled,
                    ActiveRigCount);
            }

            float now = Time.time;
            float maxAbsDispY;
            float maxFlareDeg;
            ReadPeakWindow(rig, now, out maxAbsDispY, out maxFlareDeg);

            float scale = 1f;
            if (rig.SlimeRoot != null)
            {
                scale = Mathf.Max(0.4f, rig.SlimeRoot.lossyScale.y);
            }

            float dispY = 0.5f * (rig.EffNegDispY + rig.EffPosDispY);
            float flareDeg = 0.5f * (rig.EffNegFlare + rig.EffPosFlare);
            float pitchDeg = 0.5f * (rig.EffNegPitch + rig.EffPosPitch);
            float twistDeg = 0.5f * (rig.EffNegTwist + rig.EffPosTwist);
            float velY = 0.5f * (rig.CurlNegX.VelY + rig.CurlPosX.VelY);
            float ruffleRem = rig.RuffleDuration > rig.RuffleElapsed ? (rig.RuffleDuration - rig.RuffleElapsed) : 0f;
            string skitLabel = !string.IsNullOrEmpty(rig.ActiveSkitKey) ? rig.ActiveSkitKey : "none";

            return string.Format(
                CultureInfo.InvariantCulture,
                "rig={0} scale={1:F2} dispY={2:F4} (L={3:F4},R={4:F4}) flareDeg={5:F2} (L={6:F2},R={7:F2}) pitchDeg={8:F2} twistDeg={9:F2} velY={10:F3} ahogePitch={11:F2} ruffle={12:F2}s bias={13:F2} skit={14} maxAbsDispY={15:F4} maxFlareDeg={16:F2}",
                rig.SlimeGo.name,
                scale,
                dispY,
                rig.EffNegDispY,
                rig.EffPosDispY,
                flareDeg,
                rig.EffNegFlare,
                rig.EffPosFlare,
                pitchDeg,
                twistDeg,
                velY,
                rig.EffAhogePitch,
                ruffleRem,
                rig.BiasBlend,
                skitLabel,
                maxAbsDispY,
                maxFlareDeg);
        }

        public static void Detach(GameObject slimeGo)
        {
            if (slimeGo == null || Rigs.Count == 0)
            {
                return;
            }

            IntPtr directKey = slimeGo.Pointer;
            CurlRig rig;
            if (Rigs.TryGetValue(directKey, out rig))
            {
                Rigs.Remove(directKey);
                RestoreAndDestroyRig(rig);
                return;
            }

            TsundereSlimeBehaviour beh = ResolveBehaviour(slimeGo);
            if (beh != null && beh.gameObject != null)
            {
                IntPtr rootKey = beh.gameObject.Pointer;
                if (Rigs.TryGetValue(rootKey, out rig))
                {
                    Rigs.Remove(rootKey);
                    RestoreAndDestroyRig(rig);
                }
            }
        }

        public static void ClearAll()
        {
            if (Rigs.Count == 0)
            {
                return;
            }

            StaleKeys.Clear();
            foreach (var kv in Rigs)
            {
                StaleKeys.Add(kv.Key);
            }

            for (int i = 0; i < StaleKeys.Count; i++)
            {
                IntPtr key = StaleKeys[i];
                CurlRig rig;
                if (Rigs.TryGetValue(key, out rig))
                {
                    Rigs.Remove(key);
                    RestoreAndDestroyRig(rig);
                }
            }

            Rigs.Clear();
        }

        private static CurlRig EnsureRig(TsundereSlimeBehaviour beh, GameObject rootGo)
        {
            if (rootGo == null || !rootGo.activeInHierarchy)
            {
                return null;
            }

            Transform rootTr = rootGo.transform;
            if (rootTr == null)
            {
                return null;
            }

            IntPtr key = rootGo.Pointer;
            CurlRig rig;
            if (!Rigs.TryGetValue(key, out rig) || rig == null)
            {
                SkinnedMeshRenderer initialSmr = FindTwintailsSmr(rootGo);
                if (initialSmr == null)
                {
                    return null;
                }

                rig = new CurlRig();
                rig.Key = key;
                rig.SlimeGo = rootGo;
                rig.SlimeRoot = rootTr;
                rig.Behaviour = beh;
                rig.Smr = initialSmr;
                rig.Actor = new SlimeActor(rootGo);
                rig.Rb = rig.Actor.Rb;
                if (rig.Rb == null)
                {
                    rig.Rb = rootGo.GetComponent<Rigidbody>();
                }

                for (int b = 0; b < PeakBucketCount; b++)
                {
                    rig.BucketTimes[b] = -1000f;
                }

                Rigs[key] = rig;
            }
            else
            {
                rig.SlimeGo = rootGo;
                rig.SlimeRoot = rootTr;
                if (beh != null)
                {
                    rig.Behaviour = beh;
                }
                if (rig.Actor == null)
                {
                    rig.Actor = new SlimeActor(rootGo);
                }
                if (rig.Rb == null)
                {
                    rig.Rb = rig.Actor.Rb;
                    if (rig.Rb == null)
                    {
                        rig.Rb = rootGo.GetComponent<Rigidbody>();
                    }
                }
            }

            if (!SyncRigBones(rig))
            {
                Rigs.Remove(key);
                RestoreAndDestroyRig(rig);
                return null;
            }

            return rig;
        }

        private static bool SyncRigBones(CurlRig rig)
        {
            if (rig == null || rig.SlimeGo == null)
            {
                return false;
            }

            if (rig.Smr == null || !IsValidTwintailsSmr(rig.Smr))
            {
                rig.Smr = FindTwintailsSmr(rig.SlimeGo);
                if (rig.Smr == null)
                {
                    return false;
                }
            }

            var curBones = rig.Smr.bones;
            if (curBones == null || curBones.Length < 9)
            {
                return false;
            }

            Transform pNeg = curBones[0];
            Transform pPos = curBones[3];
            Transform pTop = curBones[5];
            if (pNeg == null || pPos == null || pTop == null)
            {
                return false;
            }

            rig.ParentNegX = pNeg;
            rig.ParentPosX = pPos;
            rig.ParentTop = pTop;

            int layer = rig.SlimeGo.layer;
            rig.ProxyNegX = EnsureProxy(rig.ProxyNegX, pNeg, ProxyNameNegX, layer);
            rig.ProxyPosX = EnsureProxy(rig.ProxyPosX, pPos, ProxyNamePosX, layer);
            rig.ProxyAhoge = EnsureProxy(rig.ProxyAhoge, pTop, ProxyNameAhoge, layer);

            if (rig.ProxyNegX == null || rig.ProxyPosX == null || rig.ProxyAhoge == null)
            {
                return false;
            }

            Mesh sharedMesh = rig.Smr.sharedMesh;
            if (sharedMesh == null)
            {
                return false;
            }

            if (!rig.HingesComputed || rig.MeshPtr != sharedMesh.Pointer)
            {
                var bindposes = sharedMesh.bindposes;
                if (bindposes == null || bindposes.Length < 9)
                {
                    return false;
                }

                rig.HingeNegX = bindposes[6].MultiplyPoint3x4(MeshHingeNegX);
                rig.HingePosX = bindposes[7].MultiplyPoint3x4(MeshHingePosX);
                rig.HingeAhoge = bindposes[8].MultiplyPoint3x4(MeshHingeAhoge);
                rig.MeshPtr = sharedMesh.Pointer;
                rig.HingesComputed = true;
            }

            if (curBones[6] == null || curBones[6].Pointer != rig.ProxyNegX.Pointer ||
                curBones[7] == null || curBones[7].Pointer != rig.ProxyPosX.Pointer ||
                curBones[8] == null || curBones[8].Pointer != rig.ProxyAhoge.Pointer)
            {
                var list = new List<Transform>(curBones.Length);
                for (int i = 0; i < 6; i++)
                {
                    list.Add(curBones[i]);
                }
                list.Add(rig.ProxyNegX);
                list.Add(rig.ProxyPosX);
                list.Add(rig.ProxyAhoge);
                for (int i = 9; i < curBones.Length; i++)
                {
                    list.Add(curBones[i]);
                }
                rig.Smr.bones = Gc.Array(list);
            }

            return true;
        }

        private static Transform EnsureProxy(Transform existing, Transform parent, string proxyName, int layer)
        {
            if (parent == null)
            {
                return null;
            }

            if (existing != null && existing.gameObject != null)
            {
                Transform curParent = existing.parent;
                if (curParent == null || curParent.Pointer != parent.Pointer)
                {
                    existing.SetParent(parent, false);
                    existing.localPosition = Vector3.zero;
                    existing.localRotation = Quaternion.identity;
                    existing.localScale = Vector3.one;
                }
                return existing;
            }

            Transform found = parent.Find(proxyName);
            if (found != null && found.gameObject != null)
            {
                found.gameObject.hideFlags = HideFlags.HideAndDontSave;
                found.gameObject.layer = layer;
                found.localScale = Vector3.one;
                return found;
            }

            GameObject proxyGo = new GameObject(proxyName);
            proxyGo.hideFlags = HideFlags.HideAndDontSave;
            proxyGo.layer = layer;

            Transform proxyTr = proxyGo.transform;
            proxyTr.SetParent(parent, false);
            proxyTr.localPosition = Vector3.zero;
            proxyTr.localRotation = Quaternion.identity;
            proxyTr.localScale = Vector3.one;
            return proxyTr;
        }

        private static void StepRig(CurlRig rig, float dt, float now)
        {
            Transform slimeRoot = rig.SlimeRoot;
            if (slimeRoot == null)
            {
                return;
            }

            Vector3 posNow = slimeRoot.position;
            float curYaw = slimeRoot.eulerAngles.y;
            float scale = Mathf.Max(0.4f, slimeRoot.lossyScale.y);

            bool isHeld = rig.Actor != null && rig.Actor.Held;
            if (!Enabled || isHeld)
            {
                ResetRigFull(rig, posNow, curYaw, scale);
                return;
            }

            if (!rig.KinematicsReady)
            {
                ResetVelocityState(rig, posNow, curYaw, scale);
                ApplyProxyTransforms(rig);
                RecordPeakSample(rig, now);
                return;
            }

            Vector3 deltaPos = posNow - rig.PrevPos;
            if (deltaPos.sqrMagnitude > 16f)
            {
                ResetRigFull(rig, posNow, curYaw, scale);
                return;
            }

            if (dt <= 1e-5f)
            {
                ResetVelocityState(rig, posNow, curYaw, scale);
                return;
            }

            if (rig.LandingCooldown > 0f)
            {
                rig.LandingCooldown -= dt;
                if (rig.LandingCooldown < 0f)
                {
                    rig.LandingCooldown = 0f;
                }
            }

            rig.AccumDt += dt;
            Rigidbody rb = rig.Rb;
            bool stepSample = rb == null ||
                              rb.isKinematic ||
                              Time.fixedTime != rig.LastFixedTime ||
                              deltaPos.sqrMagnitude > 1e-10f ||
                              rig.AccumDt >= 0.028f;

            if (stepSample)
            {
                float sampleDt = rig.AccumDt > dt ? rig.AccumDt : dt;
                Vector3 worldVel = deltaPos / sampleDt;
                Vector3 prevLocalVel = rig.LocalVel;
                Vector3 localVel = slimeRoot.InverseTransformDirection(worldVel) / scale;
                Vector3 localAccel = (localVel - prevLocalVel) / sampleDt;
                float yawVelDeg = Mathf.DeltaAngle(rig.PrevYaw, curYaw) / sampleDt;
                float scaleVelY = Mathf.Clamp((scale - rig.PrevScale) / sampleDt, -1.4f, 1.4f) * 0.25f;

                // Landing impact: inject crisp downward-then-rebound velocity kick for 2.5-3 boing-boing cycles
                if (prevLocalVel.y < -0.85f && localVel.y >= -0.25f && rig.LandingCooldown <= 0f)
                {
                    float downKick = Mathf.Clamp(-prevLocalVel.y * 0.62f, 0.50f, 2.35f);
                    float flareKick = Mathf.Clamp(-prevLocalVel.y * 55f, 25f, 130f);
                    float fwdImpact = Mathf.Clamp(-localVel.z * 16f, -40f, 40f);

                    rig.CurlNegX.VelY -= downKick;
                    rig.CurlPosX.VelY -= downKick * 0.96f;

                    rig.CurlNegX.FlareVel += flareKick;
                    rig.CurlPosX.FlareVel += flareKick * 1.04f;

                    rig.CurlNegX.PitchVel += fwdImpact - downKick * 16f;
                    rig.CurlPosX.PitchVel += fwdImpact - downKick * 14f;

                    rig.Ahoge.VelY -= downKick * 0.55f;
                    rig.Ahoge.PitchVel += downKick * 65f;
                    rig.LandingCooldown = 0.10f;
                }

                rig.PrevPos = posNow;
                rig.PrevYaw = curYaw;
                rig.PrevScale = scale;
                rig.AccumDt = 0f;
                rig.LastFixedTime = Time.fixedTime;

                rig.WorldVel = worldVel;
                rig.PrevLocalVel = prevLocalVel;
                rig.LocalVel = localVel;
                rig.LocalAccel = localAccel;
                rig.YawVelDeg = yawVelDeg;
                rig.ScaleVelY = scaleVelY;
            }

            Vector3 lv = rig.LocalVel;
            Vector3 la = rig.LocalAccel;
            float yv = rig.YawVelDeg;

            // Advance choreography equilibrium bias timer & smooth decay back to neutral
            float biasWeight = 0f;
            if (rig.BiasHoldRemaining > 0f)
            {
                rig.BiasHoldRemaining -= dt;
                if (rig.BiasHoldRemaining < 0f)
                {
                    rig.BiasHoldRemaining = 0f;
                }
                rig.BiasBlend = 1.0f;
                biasWeight = 1.0f;
            }
            else if (rig.BiasBlend > 0f)
            {
                rig.BiasBlend = Mathf.MoveTowards(rig.BiasBlend * Mathf.Exp(-dt * 8.0f), 0f, dt * 0.9f);
                if (rig.BiasBlend <= 1e-4f)
                {
                    rig.BiasBlend = 0f;
                    rig.BiasLiftY = 0f;
                    rig.BiasFlareDeg = 0f;
                    rig.BiasPitchDeg = 0f;
                }
                biasWeight = rig.BiasBlend;
            }

            // Advance wind-shockwave ruffle flutter timer
            float ruffleEnv = 0f;
            if (rig.RuffleDuration > 0f)
            {
                rig.RuffleElapsed += dt;
                if (rig.RuffleElapsed >= rig.RuffleDuration)
                {
                    rig.RuffleDuration = 0f;
                    rig.RuffleElapsed = 0f;
                    rig.RuffleIntensity = 0f;
                }
                else
                {
                    float u = Mathf.Clamp01(rig.RuffleElapsed / rig.RuffleDuration);
                    ruffleEnv = (1f - u) * (1f - u * 0.65f) * rig.RuffleIntensity;
                }
            }

            float targetY = -rig.ScaleVelY * 0.08f + rig.BiasLiftY * biasWeight;
            float flareTarget = rig.BiasFlareDeg * biasWeight;
            float pitchBias = rig.BiasPitchDeg * biasWeight;

            // Query 3D Absurd Prop Theater so drill-curls & ahoge physically react to active 3D skits
            string activeSkitKey = null;
            bool hasTheaterSkit = false;
            if (rig.SlimeGo != null)
            {
                try
                {
                    hasTheaterSkit = TsundereAbsurdTheater.IsActiveOn(rig.SlimeGo, out activeSkitKey);
                }
                catch
                {
                    hasTheaterSkit = false;
                    activeSkitKey = null;
                }
            }

            bool suppressGravityTakeoff = false;
            bool zaWarudoFreeze = false;
            float skitNegLiftAdd = 0f;
            float skitPosLiftAdd = 0f;
            float skitNegFlareAdd = 0f;
            float skitPosFlareAdd = 0f;
            float skitPitchAdd = 0f;
            float skitNegTwistAdd = 0f;
            float skitPosTwistAdd = 0f;
            float skitAhogeLiftAdd = 0f;
            float skitAhogePitchAdd = 0f;
            float skitAhogeRollAdd = 0f;
            float airplaneJetTurb = 0f;
            float helicopterRotorTurb = 0f;
            float shockwaveTremor = 0f;
            float bonkSpringWobble = 0f;

            if (hasTheaterSkit && !string.IsNullOrEmpty(activeSkitKey))
            {
                if (!string.Equals(rig.ActiveSkitKey, activeSkitKey, StringComparison.Ordinal))
                {
                    rig.ActiveSkitKey = activeSkitKey;
                    rig.SkitElapsed = 0f;
                    rig.BonkImpactTriggered = false;
                    rig.BonkRecoveryTriggered = false;
                    rig.BonkRecoveryAt = 0f;
                    rig.SkitPulseTriggered = false;
                    rig.SkitShockwaveTimer = 0f;
                    rig.ZaWarudoFrozen = false;
                    rig.ZaWarudoWasFrozen = false;
                    rig.ZaWarudoSnapTriggered = false;
                }
                else
                {
                    rig.SkitElapsed += dt;
                }

                if (rig.SkitShockwaveTimer > 0f)
                {
                    rig.SkitShockwaveTimer -= dt;
                    if (rig.SkitShockwaveTimer < 0f)
                    {
                        rig.SkitShockwaveTimer = 0f;
                    }
                }

                if (string.Equals(activeSkitKey, "airplane", StringComparison.Ordinal))
                {
                    // High-frequency jet-wash turbulence whipping curls backward during dive & crash impact
                    float rawScaleY = Mathf.Max(0.15f, slimeRoot.lossyScale.y);
                    Vector3 canonScale = TsundereChoreography.ResolveCanonicalBaseScale(rig.SlimeGo);
                    float canonY = Mathf.Max(0.5f, canonScale.y);
                    float crashSquash = Mathf.Clamp01((0.92f * canonY - rawScaleY) / (0.40f * canonY));
                    float diveRamp = Mathf.Clamp01(0.45f + rig.SkitElapsed * 0.28f);
                    float jetWash = Mathf.Clamp(diveRamp + crashSquash * 0.75f + (ruffleEnv > 0f ? 0.35f : 0f), 0f, 1.35f);

                    skitPitchAdd = 15.5f * Mathf.Min(1.15f, jetWash);
                    skitNegLiftAdd = 0.062f * jetWash;
                    skitPosLiftAdd = 0.056f * jetWash;
                    skitNegFlareAdd = 10.5f * jetWash;
                    skitPosFlareAdd = 12.0f * jetWash;
                    skitAhogePitchAdd = -16.5f * Mathf.Min(1.15f, jetWash);
                    airplaneJetTurb = jetWash;
                }
                else if (string.Equals(activeSkitKey, "ufo", StringComparison.Ordinal))
                {
                    // Zero-gravity tractor-beam buoyancy lifting curls & ahoge gently upward
                    suppressGravityTakeoff = true;
                    float beamRamp = Mathf.Clamp01(rig.SkitElapsed / 0.45f);
                    float waveNeg = Mathf.Sin(rig.SkitElapsed * (2f * Mathf.PI * 2.10f));
                    float wavePos = Mathf.Sin(rig.SkitElapsed * (2f * Mathf.PI * 2.45f) + 1.35f);
                    float waveAh = Mathf.Sin(rig.SkitElapsed * (2f * Mathf.PI * 2.80f) + 0.70f);

                    skitNegLiftAdd = (0.095f + 0.028f * waveNeg) * beamRamp;
                    skitPosLiftAdd = (0.092f + 0.028f * wavePos) * beamRamp;
                    skitNegFlareAdd = (9.5f + 4.2f * waveNeg) * beamRamp;
                    skitPosFlareAdd = (9.5f + 4.2f * wavePos) * beamRamp;
                    skitNegTwistAdd = 6.5f * Mathf.Cos(rig.SkitElapsed * 3.8f) * beamRamp;
                    skitPosTwistAdd = -6.5f * Mathf.Cos(rig.SkitElapsed * 4.1f + 0.9f) * beamRamp;
                    skitAhogeLiftAdd = (0.044f + 0.014f * waveAh) * beamRamp;
                    skitAhogeRollAdd = 8.5f * waveAh * beamRamp;
                }
                else if (string.Equals(activeSkitKey, "scooter", StringComparison.Ordinal))
                {
                    // Centrifugal outward curve sweep while leaning through drift laps
                    float rawRoll = Mathf.DeltaAngle(0f, slimeRoot.eulerAngles.z);
                    float leanNorm = Mathf.Clamp(Mathf.Abs(rawRoll) / 25f, 0f, 1.25f);
                    float spinNorm = Mathf.Clamp(Mathf.Abs(yv) / 310f, 0f, 1.50f);
                    float driftIntensity = leanNorm > spinNorm ? leanNorm : Mathf.Min(1.25f, spinNorm);
                    float turnSign = yv >= 0f ? 1f : -1f;
                    float deckRipple = Mathf.Sin(rig.SkitElapsed * (2f * Mathf.PI * 11.5f)) * Mathf.Min(1f, driftIntensity);

                    skitNegFlareAdd = (turnSign > 0f ? 12.5f : 7.5f) * driftIntensity;
                    skitPosFlareAdd = (turnSign < 0f ? 12.5f : 7.5f) * driftIntensity;
                    skitNegLiftAdd = 0.048f * driftIntensity + 0.015f * deckRipple;
                    skitPosLiftAdd = 0.042f * driftIntensity - 0.013f * deckRipple;
                    skitPitchAdd = 21.0f * Mathf.Min(1.0f, driftIntensity);
                    skitNegTwistAdd = -turnSign * 11.0f * Mathf.Min(1.2f, driftIntensity);
                    skitPosTwistAdd = -turnSign * 11.0f * Mathf.Min(1.2f, driftIntensity);
                    skitAhogePitchAdd = -10.5f * Mathf.Min(1.0f, driftIntensity);
                    skitAhogeRollAdd = turnSign * 12.0f * Mathf.Min(1.1f, driftIntensity);
                }
                else if (string.Equals(activeSkitKey, "bonk", StringComparison.Ordinal) ||
                         string.Equals(activeSkitKey, "anvil", StringComparison.Ordinal) ||
                         string.Equals(activeSkitKey, "metalpipe", StringComparison.Ordinal))
                {
                    // Sharp radial outward impact splay + springy wobble on bonk / 100t anvil crush / steel pipe clang!
                    bool isPipe = string.Equals(activeSkitKey, "metalpipe", StringComparison.Ordinal);
                    float rawScaleY = Mathf.Max(0.15f, slimeRoot.lossyScale.y);
                    Vector3 canonScale = TsundereChoreography.ResolveCanonicalBaseScale(rig.SlimeGo);
                    float canonY = Mathf.Max(0.5f, canonScale.y);
                    float pancakeFlat = Mathf.Clamp01((0.88f * canonY - rawScaleY) / (0.48f * canonY));

                    bool impactReady = isPipe
                        ? (pancakeFlat > 0.14f || rig.SkitElapsed >= 0.36f)
                        : (pancakeFlat > 0.28f || rig.SkitElapsed >= 0.52f);

                    if (!rig.BonkImpactTriggered && impactReady)
                    {
                        rig.BonkImpactTriggered = true;
                        if (isPipe)
                        {
                            rig.BonkRecoveryAt = rig.SkitElapsed;
                        }
                        float downScale = isPipe ? 1.55f : 1.95f;
                        float splayKick = isPipe ? 210f : 200f;
                        rig.CurlNegX.VelY = Mathf.Clamp(rig.CurlNegX.VelY - downScale, -2.85f, 2.85f);
                        rig.CurlPosX.VelY = Mathf.Clamp(rig.CurlPosX.VelY - downScale * 0.96f, -2.85f, 2.85f);
                        rig.CurlNegX.FlareVel = Mathf.Clamp(rig.CurlNegX.FlareVel + splayKick, -190f, 220f);
                        rig.CurlPosX.FlareVel = Mathf.Clamp(rig.CurlPosX.FlareVel + splayKick * 1.05f, -190f, 220f);
                        rig.CurlNegX.TwistVel = Mathf.Clamp(rig.CurlNegX.TwistVel - 112f, -160f, 160f);
                        rig.CurlPosX.TwistVel = Mathf.Clamp(rig.CurlPosX.TwistVel + 112f, -160f, 160f);
                        rig.Ahoge.VelY = Mathf.Clamp(rig.Ahoge.VelY - 1.35f, -1.7f, 1.7f);
                        rig.Ahoge.PitchVel = Mathf.Clamp(rig.Ahoge.PitchVel + 145f, -200f, 200f);
                    }

                    if (pancakeFlat > 0.05f)
                    {
                        float dizzy = Mathf.Sin(rig.SkitElapsed * (2f * Mathf.PI * 3.8f));
                        skitNegFlareAdd = 18.5f * pancakeFlat + 3.0f * dizzy * pancakeFlat;
                        skitPosFlareAdd = 18.5f * pancakeFlat - 3.0f * dizzy * pancakeFlat;
                        skitNegLiftAdd = -0.065f * pancakeFlat;
                        skitPosLiftAdd = -0.065f * pancakeFlat;
                        skitNegTwistAdd = (-10.0f + 5.5f * dizzy) * pancakeFlat;
                        skitPosTwistAdd = (10.0f + 5.5f * dizzy) * pancakeFlat;
                        skitAhogeLiftAdd = -0.045f * pancakeFlat;
                        skitAhogePitchAdd = 16.0f * pancakeFlat;
                        skitAhogeRollAdd = 11.0f * dizzy * pancakeFlat;
                    }

                    if (isPipe && rig.BonkImpactTriggered)
                    {
                        // Crisp acoustic steel-pipe clang ringing wobble (14.5 Hz decaying ring)
                        float clangAge = rig.SkitElapsed - rig.BonkRecoveryAt;
                        if (clangAge >= 0f && clangAge < 1.15f)
                        {
                            bonkSpringWobble = 1.15f * Mathf.Exp(-clangAge * 3.4f) * Mathf.Sin(clangAge * (2f * Mathf.PI * 14.5f));
                        }
                    }
                    else
                    {
                        if (rig.BonkImpactTriggered && !rig.BonkRecoveryTriggered && pancakeFlat < 0.18f && rig.SkitElapsed > 0.65f)
                        {
                            rig.BonkRecoveryTriggered = true;
                            rig.BonkRecoveryAt = rig.SkitElapsed;
                            rig.CurlNegX.VelY = Mathf.Clamp(rig.CurlNegX.VelY + 2.15f, -2.85f, 2.85f);
                            rig.CurlPosX.VelY = Mathf.Clamp(rig.CurlPosX.VelY + 2.02f, -2.85f, 2.85f);
                            rig.CurlNegX.FlareVel = Mathf.Clamp(rig.CurlNegX.FlareVel - 95f, -190f, 220f);
                            rig.CurlPosX.FlareVel = Mathf.Clamp(rig.CurlPosX.FlareVel - 88f, -190f, 220f);
                            rig.Ahoge.VelY = Mathf.Clamp(rig.Ahoge.VelY + 1.25f, -1.7f, 1.7f);
                            rig.Ahoge.PitchVel = Mathf.Clamp(rig.Ahoge.PitchVel - 130f, -200f, 200f);
                        }

                        if (rig.BonkRecoveryTriggered)
                        {
                            float recAge = rig.SkitElapsed - rig.BonkRecoveryAt;
                            if (recAge >= 0f && recAge < 0.75f)
                            {
                                bonkSpringWobble = Mathf.Exp(-recAge * 4.6f) * Mathf.Sin(recAge * (2f * Mathf.PI * 9.5f));
                            }
                        }
                    }
                }
                else if (string.Equals(activeSkitKey, "helicopter", StringComparison.Ordinal))
                {
                    // Fast rotor-downwash centrifugal outward splay + high-frequency 28 Hz flutter
                    suppressGravityTakeoff = true;
                    float rotorRamp = Mathf.Clamp01(rig.SkitElapsed / 0.32f);

                    skitNegFlareAdd = 17.5f * rotorRamp;
                    skitPosFlareAdd = 18.2f * rotorRamp;
                    skitNegLiftAdd = 0.046f * rotorRamp;
                    skitPosLiftAdd = 0.042f * rotorRamp;
                    skitPitchAdd = 5.5f * rotorRamp;
                    skitNegTwistAdd = -11.5f * rotorRamp;
                    skitPosTwistAdd = -11.5f * rotorRamp;
                    skitAhogeLiftAdd = -0.025f * rotorRamp;
                    skitAhogePitchAdd = -8.5f * rotorRamp;
                    helicopterRotorTurb = rotorRamp;
                }
                else if (string.Equals(activeSkitKey, "zawarudo", StringComparison.Ordinal))
                {
                    // Crisp time-stop freeze: dramatic launch billow -> mid-skit motionless freeze -> snap-back on resume!
                    if (!rig.SkitPulseTriggered && rig.SkitElapsed < 0.24f)
                    {
                        rig.SkitPulseTriggered = true;
                        rig.CurlNegX.VelY = Mathf.Clamp(rig.CurlNegX.VelY + 1.45f, -2.85f, 2.85f);
                        rig.CurlPosX.VelY = Mathf.Clamp(rig.CurlPosX.VelY + 1.38f, -2.85f, 2.85f);
                        rig.CurlNegX.FlareVel = Mathf.Clamp(rig.CurlNegX.FlareVel + 155f, -190f, 220f);
                        rig.CurlPosX.FlareVel = Mathf.Clamp(rig.CurlPosX.FlareVel + 165f, -190f, 220f);
                        rig.CurlNegX.PitchVel = Mathf.Clamp(rig.CurlNegX.PitchVel + 58f, -160f, 160f);
                        rig.CurlPosX.PitchVel = Mathf.Clamp(rig.CurlPosX.PitchVel + 52f, -160f, 160f);
                        rig.Ahoge.PitchVel = Mathf.Clamp(rig.Ahoge.PitchVel - 85f, -200f, 200f);
                    }

                    float linSpeedSq = lv.sqrMagnitude;
                    bool steadyZeroVel = rig.SkitElapsed >= 0.24f && linSpeedSq < 0.10f && Mathf.Abs(yv) < 18f;
                    bool midWindowFallback = !rig.ZaWarudoSnapTriggered &&
                                             rig.SkitElapsed >= 0.72f &&
                                             rig.SkitElapsed <= 2.85f &&
                                             linSpeedSq < 0.75f;

                    if (!rig.ZaWarudoSnapTriggered && (steadyZeroVel || midWindowFallback))
                    {
                        zaWarudoFreeze = true;
                        rig.ZaWarudoFrozen = true;
                        rig.ZaWarudoWasFrozen = true;
                        suppressGravityTakeoff = true;
                    }
                    else if (rig.ZaWarudoWasFrozen && rig.ZaWarudoFrozen && !rig.ZaWarudoSnapTriggered)
                    {
                        // Time resumes: snap curls sharply back into live motion!
                        rig.ZaWarudoFrozen = false;
                        rig.ZaWarudoSnapTriggered = true;
                        rig.BonkRecoveryAt = rig.SkitElapsed;

                        rig.CurlNegX.VelY = Mathf.Clamp(rig.CurlNegX.VelY - 1.50f, -2.85f, 2.85f);
                        rig.CurlPosX.VelY = Mathf.Clamp(rig.CurlPosX.VelY - 1.42f, -2.85f, 2.85f);
                        rig.CurlNegX.FlareVel = Mathf.Clamp(rig.CurlNegX.FlareVel + 130f, -190f, 220f);
                        rig.CurlPosX.FlareVel = Mathf.Clamp(rig.CurlPosX.FlareVel + 138f, -190f, 220f);
                        rig.CurlNegX.PitchVel = Mathf.Clamp(rig.CurlNegX.PitchVel - 72f, -160f, 160f);
                        rig.CurlPosX.PitchVel = Mathf.Clamp(rig.CurlPosX.PitchVel - 66f, -160f, 160f);
                        rig.Ahoge.VelY = Mathf.Clamp(rig.Ahoge.VelY - 0.85f, -1.7f, 1.7f);
                        rig.Ahoge.PitchVel = Mathf.Clamp(rig.Ahoge.PitchVel + 105f, -200f, 200f);
                    }

                    if (rig.ZaWarudoSnapTriggered)
                    {
                        float snapAge = rig.SkitElapsed - rig.BonkRecoveryAt;
                        if (snapAge >= 0f && snapAge < 0.55f)
                        {
                            bonkSpringWobble = 0.75f * Mathf.Exp(-snapAge * 5.2f) * Mathf.Sin(snapAge * (2f * Mathf.PI * 10.5f));
                        }
                    }
                }
                else if (string.Equals(activeSkitKey, "wings", StringComparison.Ordinal))
                {
                    // Soft buoyant magical-girl anti-gravity lift & gentle fairy-wing flutter sway
                    suppressGravityTakeoff = true;
                    float wingRamp = Mathf.Clamp01(rig.SkitElapsed / 0.40f);
                    float flap = Mathf.Sin(rig.SkitElapsed * (2f * Mathf.PI * 3.2f));
                    float shimmer = Mathf.Sin(rig.SkitElapsed * (2f * Mathf.PI * 6.4f) + 0.8f);

                    skitNegLiftAdd = (0.102f + 0.026f * flap) * wingRamp;
                    skitPosLiftAdd = (0.102f + 0.026f * flap) * wingRamp;
                    skitNegFlareAdd = (13.0f + 4.8f * flap + 1.6f * shimmer) * wingRamp;
                    skitPosFlareAdd = (13.0f + 4.8f * flap - 1.6f * shimmer) * wingRamp;
                    skitPitchAdd = (4.5f + 3.5f * Mathf.Cos(rig.SkitElapsed * (2f * Mathf.PI * 3.2f))) * wingRamp;
                    skitNegTwistAdd = 5.5f * shimmer * wingRamp;
                    skitPosTwistAdd = -5.5f * shimmer * wingRamp;
                    skitAhogeLiftAdd = (0.042f + 0.012f * flap) * wingRamp;
                    skitAhogeRollAdd = 7.0f * shimmer * wingRamp;
                }
                else if (string.Equals(activeSkitKey, "titan", StringComparison.Ordinal) ||
                         string.Equals(activeSkitKey, "nuke", StringComparison.Ordinal))
                {
                    // Dramatic upward shockwave blowback pulse on lightning strike / nuclear button detonation
                    bool isTitan = string.Equals(activeSkitKey, "titan", StringComparison.Ordinal);
                    float rawScaleY = Mathf.Max(0.15f, slimeRoot.lossyScale.y);
                    Vector3 canonScale = TsundereChoreography.ResolveCanonicalBaseScale(rig.SlimeGo);
                    float canonY = Mathf.Max(0.5f, canonScale.y);

                    bool triggerBlast = isTitan
                        ? (rawScaleY > 1.07f * canonY || rig.SkitElapsed >= 0.22f)
                        : (rig.SkitElapsed >= 0.48f);

                    if (!rig.SkitPulseTriggered && triggerBlast)
                    {
                        rig.SkitPulseTriggered = true;
                        rig.SkitShockwaveTimer = 1.25f;

                        rig.CurlNegX.VelY = Mathf.Clamp(rig.CurlNegX.VelY + 2.45f, -2.85f, 2.85f);
                        rig.CurlPosX.VelY = Mathf.Clamp(rig.CurlPosX.VelY + 2.32f, -2.85f, 2.85f);
                        rig.CurlNegX.FlareVel = Mathf.Clamp(rig.CurlNegX.FlareVel + 205f, -190f, 220f);
                        rig.CurlPosX.FlareVel = Mathf.Clamp(rig.CurlPosX.FlareVel + 215f, -190f, 220f);
                        rig.CurlNegX.PitchVel = Mathf.Clamp(rig.CurlNegX.PitchVel + 118f, -160f, 160f);
                        rig.CurlPosX.PitchVel = Mathf.Clamp(rig.CurlPosX.PitchVel + 108f, -160f, 160f);
                        rig.Ahoge.VelY = Mathf.Clamp(rig.Ahoge.VelY + 1.45f, -1.7f, 1.7f);
                        rig.Ahoge.PitchVel = Mathf.Clamp(rig.Ahoge.PitchVel - 165f, -200f, 200f);
                    }

                    float blastPulse = rig.SkitShockwaveTimer > 0f ? Mathf.Clamp01(rig.SkitShockwaveTimer / 1.25f) : 0f;
                    float steamUpdraft = rig.SkitPulseTriggered ? (0.35f + 0.65f * blastPulse) : 0f;

                    skitNegLiftAdd = 0.125f * steamUpdraft;
                    skitPosLiftAdd = 0.120f * steamUpdraft;
                    skitNegFlareAdd = 19.0f * steamUpdraft;
                    skitPosFlareAdd = 19.8f * steamUpdraft;
                    skitPitchAdd = 16.5f * steamUpdraft;
                    skitAhogeLiftAdd = 0.048f * steamUpdraft;
                    skitAhogePitchAdd = -18.5f * steamUpdraft;
                    shockwaveTremor = steamUpdraft;
                }
                else if (string.Equals(activeSkitKey, "raincloud", StringComparison.Ordinal))
                {
                    // Sad heavy rain-soaked curl droop (-12 deg downward droop + slow cold shiver)
                    float rainRamp = Mathf.Clamp01(rig.SkitElapsed / 0.45f);
                    float shiverBurst = 0.45f + 0.55f * Mathf.Max(0f, Mathf.Sin(rig.SkitElapsed * (2f * Mathf.PI * 0.90f)));
                    float shiverWave = Mathf.Sin(rig.SkitElapsed * (2f * Mathf.PI * 5.5f)) * shiverBurst * rainRamp;

                    skitNegLiftAdd = (-0.105f + 0.008f * shiverWave) * rainRamp;
                    skitPosLiftAdd = (-0.105f - 0.008f * shiverWave) * rainRamp;
                    skitNegFlareAdd = -3.0f * rainRamp + 1.6f * shiverWave;
                    skitPosFlareAdd = -3.0f * rainRamp - 1.6f * shiverWave;
                    skitPitchAdd = -12.0f * rainRamp;
                    skitNegTwistAdd = 2.8f * shiverWave;
                    skitPosTwistAdd = -2.8f * shiverWave;
                    skitAhogeLiftAdd = -0.045f * rainRamp;
                    skitAhogePitchAdd = 15.0f * rainRamp;
                    skitAhogeRollAdd = 3.5f * shiverWave;
                }
            }
            else
            {
                rig.ActiveSkitKey = null;
                rig.SkitElapsed = 0f;
                rig.BonkImpactTriggered = false;
                rig.BonkRecoveryTriggered = false;
                rig.BonkRecoveryAt = 0f;
                rig.SkitPulseTriggered = false;
                rig.SkitShockwaveTimer = 0f;
                rig.ZaWarudoFrozen = false;
                rig.ZaWarudoWasFrozen = false;
                rig.ZaWarudoSnapTriggered = false;
            }

            // Jump takeoff: curls lag downward & tuck slightly inward
            if (!suppressGravityTakeoff)
            {
                if (la.y > 0f && lv.y > 0.4f)
                {
                    float accelFactor = Mathf.Clamp01(la.y * 0.045f);
                    float velFactor = Mathf.Clamp01((lv.y - 0.4f) * 0.45f) * 0.65f;
                    float takeoffBlend = accelFactor > velFactor ? accelFactor : velFactor;
                    targetY -= 0.09f * takeoffBlend;
                    flareTarget -= 2.5f * takeoffBlend;
                }
                else if (lv.y > 0.4f)
                {
                    float riseBlend = Mathf.Clamp01((lv.y - 0.4f) * 0.28f);
                    targetY -= 0.05f * riseBlend;
                    flareTarget -= 1.4f * riseBlend;
                }
            }

            // Airborne / Falling: curls lift upward & flare outward
            if (lv.y < -0.25f && !suppressGravityTakeoff)
            {
                targetY += Mathf.Clamp(-lv.y * 0.055f, 0f, 0.15f);
                flareTarget += Mathf.Clamp(-lv.y * 6.5f, 0f, 21f);
            }

            // Centrifugal outward flare when spinning
            flareTarget += Mathf.Clamp(Mathf.Abs(yv) * 0.045f, 0f, 16f);

            // Sustained aerodynamic lift & outward billow during wind-shockwave ruffle
            float negTargetY = targetY + skitNegLiftAdd;
            float posTargetY = targetY + skitPosLiftAdd;
            float negRuffleFlare = skitNegFlareAdd;
            float posRuffleFlare = skitPosFlareAdd;
            if (ruffleEnv > 0f)
            {
                negTargetY += 0.075f * ruffleEnv;
                posTargetY += 0.068f * ruffleEnv;
                negRuffleFlare += 13.5f * ruffleEnv;
                posRuffleFlare += 15.0f * ruffleEnv;
            }

            // Horizontal forward/backward acceleration & drag drive X-pitch; yaw velocity drives Y-twist
            float pitchTarget = Mathf.Clamp(la.z * 0.52f + lv.z * 1.55f + pitchBias + skitPitchAdd, MinPitchDeg, MaxPitchDeg);
            float baseTwistTarget = -yv * 0.055f;
            float negTwistTarget = Mathf.Clamp(baseTwistTarget + skitNegTwistAdd, -MaxAbsTwistDeg, MaxAbsTwistDeg);
            float posTwistTarget = Mathf.Clamp(baseTwistTarget + skitPosTwistAdd, -MaxAbsTwistDeg, MaxAbsTwistDeg);

            // Mild lateral acceleration sway per side
            float negFlareTarget = Mathf.Clamp(flareTarget + negRuffleFlare + Mathf.Clamp(la.x * 0.32f, -2.0f, 6.0f), MinFlareDeg, MaxFlareDeg);
            float posFlareTarget = Mathf.Clamp(flareTarget + posRuffleFlare + Mathf.Clamp(-la.x * 0.32f, -2.0f, 6.0f), MinFlareDeg, MaxFlareDeg);
            float clampedNegTargetY = Mathf.Clamp(negTargetY, MinDispY, MaxDispY);
            float clampedPosTargetY = Mathf.Clamp(posTargetY, MinDispY, MaxDispY);

            // Ahoge targets (upright crown tuft: +Pitch tilts forward +Z, +Roll tilts toward -X)
            float ahogeTargetY = Mathf.Clamp(targetY * 0.45f + 0.024f * ruffleEnv + skitAhogeLiftAdd, MinAhogeDispY, MaxAhogeDispY);
            float ahogePitchTarget = Mathf.Clamp(
                -la.z * 0.48f - lv.z * 1.4f - lv.y * 2.1f + pitchBias * 0.7f - 11.0f * ruffleEnv + skitAhogePitchAdd,
                MinAhogePitchDeg,
                MaxAhogePitchDeg);
            float ahogeRollTarget = Mathf.Clamp(la.x * 0.55f + yv * 0.038f + skitAhogeRollAdd, -MaxAbsAhogeRollDeg, MaxAbsAhogeRollDeg);
            float ahogeTwistTarget = Mathf.Clamp(baseTwistTarget * 0.5f, -MaxAbsTwistDeg, MaxAbsTwistDeg);

            // Substep twice when dt > 0.018f (h = Mathf.Min(dt, 0.04f) * 0.5f)
            float clampedDt = Mathf.Min(dt, 0.04f);
            int substeps = dt > 0.018f ? 2 : 1;
            float h = substeps == 2 ? clampedDt * 0.5f : clampedDt;

            if (zaWarudoFreeze)
            {
                // Damp all curl & ahoge velocities smoothly to near-zero and lock suspended mid-air pose
                float freezeDamp = Mathf.Exp(-clampedDt * 36f);
                DampChannelForTimeStop(rig.CurlNegX, freezeDamp, clampedDt, MinDispY, MaxDispY, MinFlareDeg, MaxFlareDeg, MinPitchDeg, MaxPitchDeg);
                DampChannelForTimeStop(rig.CurlPosX, freezeDamp, clampedDt, MinDispY, MaxDispY, MinFlareDeg, MaxFlareDeg, MinPitchDeg, MaxPitchDeg);
                DampChannelForTimeStop(rig.Ahoge, freezeDamp, clampedDt, MinAhogeDispY, MaxAhogeDispY, -MaxAbsAhogeRollDeg, MaxAbsAhogeRollDeg, MinAhogePitchDeg, MaxAhogePitchDeg);
                ruffleEnv = 0f;
            }
            else
            {
                for (int step = 0; step < substeps; step++)
                {
                    IntegrateCurl(rig.CurlNegX, clampedNegTargetY, negFlareTarget, pitchTarget, negTwistTarget, h);
                    IntegrateCurl(rig.CurlPosX, clampedPosTargetY, posFlareTarget, pitchTarget, posTwistTarget, h);
                    IntegrateAhoge(rig.Ahoge, ahogeTargetY, ahogeRollTarget, ahogePitchTarget, ahogeTwistTarget, h);
                }
            }

            ApplyProxyTransforms(rig, ruffleEnv, airplaneJetTurb, bonkSpringWobble, helicopterRotorTurb, shockwaveTremor);
            RecordPeakSample(rig, now);
        }

        private static void DampChannelForTimeStop(
            SpringChannel ch,
            float dampFactor,
            float dt,
            float minY,
            float maxY,
            float minFlare,
            float maxFlare,
            float minPitch,
            float maxPitch)
        {
            ch.VelY *= dampFactor;
            ch.FlareVel *= dampFactor;
            ch.PitchVel *= dampFactor;
            ch.TwistVel *= dampFactor;

            ch.DispY = Mathf.Clamp(ch.DispY + ch.VelY * dt, minY, maxY);
            ch.FlareDeg = Mathf.Clamp(ch.FlareDeg + ch.FlareVel * dt, minFlare, maxFlare);
            ch.PitchDeg = Mathf.Clamp(ch.PitchDeg + ch.PitchVel * dt, minPitch, maxPitch);
            ch.TwistDeg = Mathf.Clamp(ch.TwistDeg + ch.TwistVel * dt, -MaxAbsTwistDeg, MaxAbsTwistDeg);
        }

        private static void IntegrateCurl(
            SpringChannel ch,
            float targetY,
            float flareTarget,
            float pitchTarget,
            float twistTarget,
            float h)
        {
            float k = ch.Stiffness;
            float c = ch.Damping;

            ch.VelY += (k * (targetY - ch.DispY) - c * ch.VelY) * h;
            ch.DispY += ch.VelY * h;
            if (ch.DispY < MinDispY)
            {
                ch.DispY = MinDispY;
                if (ch.VelY < 0f) ch.VelY = 0f;
            }
            else if (ch.DispY > MaxDispY)
            {
                ch.DispY = MaxDispY;
                if (ch.VelY > 0f) ch.VelY = 0f;
            }

            ch.FlareVel += (k * (flareTarget - ch.FlareDeg) - c * ch.FlareVel) * h;
            ch.FlareDeg += ch.FlareVel * h;
            if (ch.FlareDeg < MinFlareDeg)
            {
                ch.FlareDeg = MinFlareDeg;
                if (ch.FlareVel < 0f) ch.FlareVel = -ch.FlareVel * 0.2f;
            }
            else if (ch.FlareDeg > MaxFlareDeg)
            {
                ch.FlareDeg = MaxFlareDeg;
                if (ch.FlareVel > 0f) ch.FlareVel = 0f;
            }

            float kRot = k * 0.88f;
            float cRot = c * 1.06f;

            ch.PitchVel += (kRot * (pitchTarget - ch.PitchDeg) - cRot * ch.PitchVel) * h;
            ch.PitchDeg += ch.PitchVel * h;
            if (ch.PitchDeg < MinPitchDeg)
            {
                ch.PitchDeg = MinPitchDeg;
                if (ch.PitchVel < 0f) ch.PitchVel = 0f;
            }
            else if (ch.PitchDeg > MaxPitchDeg)
            {
                ch.PitchDeg = MaxPitchDeg;
                if (ch.PitchVel > 0f) ch.PitchVel = 0f;
            }

            ch.TwistVel += (kRot * (twistTarget - ch.TwistDeg) - cRot * ch.TwistVel) * h;
            ch.TwistDeg += ch.TwistVel * h;
            if (ch.TwistDeg < -MaxAbsTwistDeg)
            {
                ch.TwistDeg = -MaxAbsTwistDeg;
                if (ch.TwistVel < 0f) ch.TwistVel = 0f;
            }
            else if (ch.TwistDeg > MaxAbsTwistDeg)
            {
                ch.TwistDeg = MaxAbsTwistDeg;
                if (ch.TwistVel > 0f) ch.TwistVel = 0f;
            }
        }

        private static void IntegrateAhoge(
            SpringChannel ch,
            float targetY,
            float rollTarget,
            float pitchTarget,
            float twistTarget,
            float h)
        {
            float k = ch.Stiffness;
            float c = ch.Damping;

            ch.VelY += (k * (targetY - ch.DispY) - c * ch.VelY) * h;
            ch.DispY += ch.VelY * h;
            if (ch.DispY < MinAhogeDispY)
            {
                ch.DispY = MinAhogeDispY;
                if (ch.VelY < 0f) ch.VelY = 0f;
            }
            else if (ch.DispY > MaxAhogeDispY)
            {
                ch.DispY = MaxAhogeDispY;
                if (ch.VelY > 0f) ch.VelY = 0f;
            }

            ch.FlareVel += (k * (rollTarget - ch.FlareDeg) - c * ch.FlareVel) * h;
            ch.FlareDeg += ch.FlareVel * h;
            if (ch.FlareDeg < -MaxAbsAhogeRollDeg)
            {
                ch.FlareDeg = -MaxAbsAhogeRollDeg;
                if (ch.FlareVel < 0f) ch.FlareVel = 0f;
            }
            else if (ch.FlareDeg > MaxAbsAhogeRollDeg)
            {
                ch.FlareDeg = MaxAbsAhogeRollDeg;
                if (ch.FlareVel > 0f) ch.FlareVel = 0f;
            }

            ch.PitchVel += (k * (pitchTarget - ch.PitchDeg) - c * ch.PitchVel) * h;
            ch.PitchDeg += ch.PitchVel * h;
            if (ch.PitchDeg < MinAhogePitchDeg)
            {
                ch.PitchDeg = MinAhogePitchDeg;
                if (ch.PitchVel < 0f) ch.PitchVel = 0f;
            }
            else if (ch.PitchDeg > MaxAhogePitchDeg)
            {
                ch.PitchDeg = MaxAhogePitchDeg;
                if (ch.PitchVel > 0f) ch.PitchVel = 0f;
            }

            ch.TwistVel += (k * (twistTarget - ch.TwistDeg) - c * ch.TwistVel) * h;
            ch.TwistDeg += ch.TwistVel * h;
            if (ch.TwistDeg < -MaxAbsTwistDeg)
            {
                ch.TwistDeg = -MaxAbsTwistDeg;
                if (ch.TwistVel < 0f) ch.TwistVel = 0f;
            }
            else if (ch.TwistDeg > MaxAbsTwistDeg)
            {
                ch.TwistDeg = MaxAbsTwistDeg;
                if (ch.TwistVel > 0f) ch.TwistVel = 0f;
            }
        }

        private static void ApplyProxyTransforms(
            CurlRig rig,
            float ruffleEnv = 0f,
            float airplaneJetTurb = 0f,
            float bonkSpringWobble = 0f,
            float helicopterRotorTurb = 0f,
            float shockwaveTremor = 0f)
        {
            float flutNegY = 0f;
            float flutNegFlare = 0f;
            float flutNegPitch = 0f;
            float flutNegTwist = 0f;

            float flutPosY = 0f;
            float flutPosFlare = 0f;
            float flutPosPitch = 0f;
            float flutPosTwist = 0f;

            float flutAhY = 0f;
            float flutAhRoll = 0f;
            float flutAhPitch = 0f;

            if (ruffleEnv > 0f)
            {
                float t = rig.RuffleElapsed;
                float seed = rig.RufflePhaseSeed;

                // Asymmetric high-frequency shockwave flutter: ~17 Hz (-X), ~21 Hz (+X), ~23 Hz (Ahoge)
                float wNeg = t * (2f * Mathf.PI * 17.0f) + seed;
                float wPos = t * (2f * Mathf.PI * 21.0f) + seed + 1.9f;
                float wAh = t * (2f * Mathf.PI * 23.0f) + seed + 3.4f;

                flutNegY += Mathf.Sin(wNeg) * 0.034f * ruffleEnv;
                flutNegFlare += Mathf.Sin(wNeg + 0.7f) * 7.5f * ruffleEnv;
                flutNegPitch += Mathf.Cos(wNeg * 0.85f) * 6.5f * ruffleEnv;
                flutNegTwist += Mathf.Sin(wNeg * 1.15f + 1.1f) * 9.0f * ruffleEnv;

                flutPosY += Mathf.Sin(wPos) * 0.032f * ruffleEnv;
                flutPosFlare += Mathf.Sin(wPos + 1.3f) * 8.0f * ruffleEnv;
                flutPosPitch += Mathf.Cos(wPos * 0.82f + 0.6f) * 6.8f * ruffleEnv;
                flutPosTwist += Mathf.Sin(wPos * 1.12f + 2.2f) * 9.5f * ruffleEnv;

                flutAhY += Mathf.Sin(wAh) * 0.018f * ruffleEnv;
                flutAhRoll += Mathf.Sin(wAh + 0.5f) * 11.5f * ruffleEnv;
                flutAhPitch += Mathf.Cos(wAh * 0.92f) * 10.5f * ruffleEnv;
            }

            if (airplaneJetTurb > 0f)
            {
                float jt = rig.SkitElapsed;
                float jNeg = jt * (2f * Mathf.PI * 26.0f);
                float jPos = jt * (2f * Mathf.PI * 31.0f) + 1.4f;
                float jAh = jt * (2f * Mathf.PI * 34.0f) + 2.7f;

                flutNegY += Mathf.Sin(jNeg) * 0.022f * airplaneJetTurb;
                flutNegFlare += Mathf.Sin(jNeg + 0.9f) * 5.0f * airplaneJetTurb;
                flutNegPitch += (1.8f + Mathf.Cos(jNeg * 0.93f) * 5.2f) * airplaneJetTurb;
                flutNegTwist += Mathf.Sin(jNeg * 1.11f + 0.4f) * 6.5f * airplaneJetTurb;

                flutPosY += Mathf.Sin(jPos) * 0.020f * airplaneJetTurb;
                flutPosFlare += Mathf.Sin(jPos + 1.5f) * 5.4f * airplaneJetTurb;
                flutPosPitch += (1.8f + Mathf.Cos(jPos * 0.89f + 0.5f) * 5.5f) * airplaneJetTurb;
                flutPosTwist += Mathf.Sin(jPos * 1.07f + 1.8f) * 6.8f * airplaneJetTurb;

                flutAhY += Mathf.Sin(jAh) * 0.014f * airplaneJetTurb;
                flutAhRoll += Mathf.Sin(jAh + 0.6f) * 8.5f * airplaneJetTurb;
                flutAhPitch -= (2.2f + Mathf.Abs(Mathf.Cos(jAh * 0.95f)) * 7.5f) * airplaneJetTurb;
            }

            if (Mathf.Abs(bonkSpringWobble) > 1e-4f)
            {
                flutNegY += 0.036f * bonkSpringWobble;
                flutPosY += 0.033f * bonkSpringWobble;
                flutNegFlare -= 6.5f * bonkSpringWobble;
                flutPosFlare -= 6.0f * bonkSpringWobble;
                flutAhY += 0.018f * bonkSpringWobble;
                flutAhPitch -= 8.0f * bonkSpringWobble;
            }

            if (helicopterRotorTurb > 0f)
            {
                // High-frequency 28 Hz rotor-downwash flutter
                float ht = rig.SkitElapsed;
                float hNeg = ht * (2f * Mathf.PI * 28.0f);
                float hPos = ht * (2f * Mathf.PI * 28.8f) + 1.6f;
                float hAh = ht * (2f * Mathf.PI * 30.5f) + 2.9f;

                flutNegY += Mathf.Sin(hNeg) * 0.024f * helicopterRotorTurb;
                flutNegFlare += Mathf.Sin(hNeg + 0.8f) * 5.8f * helicopterRotorTurb;
                flutNegPitch += Mathf.Cos(hNeg * 0.94f) * 4.8f * helicopterRotorTurb;
                flutNegTwist += Mathf.Sin(hNeg * 1.06f + 0.5f) * 6.2f * helicopterRotorTurb;

                flutPosY += Mathf.Sin(hPos) * 0.023f * helicopterRotorTurb;
                flutPosFlare += Mathf.Sin(hPos + 1.4f) * 6.0f * helicopterRotorTurb;
                flutPosPitch += Mathf.Cos(hPos * 0.91f + 0.4f) * 5.0f * helicopterRotorTurb;
                flutPosTwist += Mathf.Sin(hPos * 1.04f + 1.9f) * 6.4f * helicopterRotorTurb;

                flutAhY += Mathf.Sin(hAh) * 0.012f * helicopterRotorTurb;
                flutAhRoll += Mathf.Sin(hAh + 0.7f) * 7.5f * helicopterRotorTurb;
                flutAhPitch += Mathf.Cos(hAh * 0.96f) * 6.0f * helicopterRotorTurb;
            }

            if (shockwaveTremor > 0f)
            {
                // Titan lightning / nuclear blast upward thermal shockwave tremor (22 Hz)
                float st = rig.SkitElapsed;
                float sNeg = st * (2f * Mathf.PI * 22.0f);
                float sPos = st * (2f * Mathf.PI * 24.5f) + 1.2f;
                float sAh = st * (2f * Mathf.PI * 26.5f) + 2.3f;

                flutNegY += Mathf.Sin(sNeg) * 0.026f * shockwaveTremor;
                flutNegFlare += Mathf.Sin(sNeg + 0.6f) * 6.0f * shockwaveTremor;
                flutNegPitch += (1.5f + Mathf.Cos(sNeg * 0.92f) * 5.0f) * shockwaveTremor;

                flutPosY += Mathf.Sin(sPos) * 0.025f * shockwaveTremor;
                flutPosFlare += Mathf.Sin(sPos + 1.1f) * 6.2f * shockwaveTremor;
                flutPosPitch += (1.5f + Mathf.Cos(sPos * 0.90f + 0.5f) * 5.2f) * shockwaveTremor;

                flutAhY += Mathf.Sin(sAh) * 0.015f * shockwaveTremor;
                flutAhRoll += Mathf.Sin(sAh + 0.4f) * 8.0f * shockwaveTremor;
                flutAhPitch -= (2.0f + Mathf.Abs(Mathf.Cos(sAh)) * 7.0f) * shockwaveTremor;
            }

            float negDispY = Mathf.Clamp(rig.CurlNegX.DispY + flutNegY, MinDispY, MaxDispY);
            float negFlare = Mathf.Clamp(rig.CurlNegX.FlareDeg + flutNegFlare, MinFlareDeg, MaxFlareDeg);
            float negPitch = Mathf.Clamp(rig.CurlNegX.PitchDeg + flutNegPitch, MinPitchDeg, MaxPitchDeg);
            float negTwist = Mathf.Clamp(rig.CurlNegX.TwistDeg + flutNegTwist, -MaxAbsTwistDeg, MaxAbsTwistDeg);

            float posDispY = Mathf.Clamp(rig.CurlPosX.DispY + flutPosY, MinDispY, MaxDispY);
            float posFlare = Mathf.Clamp(rig.CurlPosX.FlareDeg + flutPosFlare, MinFlareDeg, MaxFlareDeg);
            float posPitch = Mathf.Clamp(rig.CurlPosX.PitchDeg + flutPosPitch, MinPitchDeg, MaxPitchDeg);
            float posTwist = Mathf.Clamp(rig.CurlPosX.TwistDeg + flutPosTwist, -MaxAbsTwistDeg, MaxAbsTwistDeg);

            float ahDispY = Mathf.Clamp(rig.Ahoge.DispY + flutAhY, MinAhogeDispY, MaxAhogeDispY);
            float ahRoll = Mathf.Clamp(rig.Ahoge.FlareDeg + flutAhRoll, -MaxAbsAhogeRollDeg, MaxAbsAhogeRollDeg);
            float ahPitch = Mathf.Clamp(rig.Ahoge.PitchDeg + flutAhPitch, MinAhogePitchDeg, MaxAhogePitchDeg);
            float ahTwist = Mathf.Clamp(rig.Ahoge.TwistDeg, -MaxAbsTwistDeg, MaxAbsTwistDeg);

            rig.EffNegDispY = negDispY;
            rig.EffPosDispY = posDispY;
            rig.EffNegFlare = negFlare;
            rig.EffPosFlare = posFlare;
            rig.EffNegPitch = negPitch;
            rig.EffPosPitch = posPitch;
            rig.EffNegTwist = negTwist;
            rig.EffPosTwist = posTwist;
            rig.EffAhogePitch = ahPitch;

            if (rig.ProxyNegX != null)
            {
                // Unity left-handed Z-rotation sign for outward flare: zDeg = sideSign * flareDeg (-flareDeg for -X)
                Quaternion rotNeg = Quaternion.Euler(negPitch, negTwist, -1f * negFlare);
                Vector3 dispNeg = ComputeCurlDisplacementValues(negDispY, negFlare, negPitch, -1f);
                rig.ProxyNegX.localRotation = rotNeg;
                rig.ProxyNegX.localPosition = rig.HingeNegX - (rotNeg * rig.HingeNegX) + dispNeg;
            }

            if (rig.ProxyPosX != null)
            {
                // Unity left-handed Z-rotation sign for outward flare: zDeg = sideSign * flareDeg (+flareDeg for +X)
                Quaternion rotPos = Quaternion.Euler(posPitch, posTwist, 1f * posFlare);
                Vector3 dispPos = ComputeCurlDisplacementValues(posDispY, posFlare, posPitch, 1f);
                rig.ProxyPosX.localRotation = rotPos;
                rig.ProxyPosX.localPosition = rig.HingePosX - (rotPos * rig.HingePosX) + dispPos;
            }

            if (rig.ProxyAhoge != null)
            {
                Quaternion rotAh = Quaternion.Euler(ahPitch, ahTwist, ahRoll);
                Vector3 dispAh = new Vector3(0f, ahDispY, 0f);
                rig.ProxyAhoge.localRotation = rotAh;
                rig.ProxyAhoge.localPosition = rig.HingeAhoge - (rotAh * rig.HingeAhoge) + dispAh;
            }
        }

        private static Vector3 ComputeCurlDisplacementValues(float dispY, float flareDeg, float pitchDeg, float sideSign)
        {
            float clampedY = Mathf.Clamp(dispY, MinDispY, MaxDispY);
            float outwardX = Mathf.Max(0f, flareDeg) * 0.0020f + Mathf.Max(0f, -clampedY) * 0.14f;
            float dispX = sideSign * Mathf.Clamp(outwardX, 0f, MaxOutwardX);
            float dispZ = Mathf.Clamp(-pitchDeg * 0.0022f, -MaxAbsDispZ, MaxAbsDispZ);
            return new Vector3(dispX, clampedY, dispZ);
        }

        private static void ResetVelocityState(CurlRig rig, Vector3 posNow, float curYaw, float scale)
        {
            rig.KinematicsReady = true;
            rig.PrevPos = posNow;
            rig.PrevYaw = curYaw;
            rig.PrevScale = scale;
            rig.AccumDt = 0f;
            rig.LastFixedTime = Time.fixedTime;
            rig.WorldVel = Vector3.zero;
            rig.PrevLocalVel = Vector3.zero;
            rig.LocalVel = Vector3.zero;
            rig.LocalAccel = Vector3.zero;
            rig.YawVelDeg = 0f;
            rig.ScaleVelY = 0f;
        }

        private static void ResetRigFull(CurlRig rig, Vector3 posNow, float curYaw, float scale)
        {
            ResetVelocityState(rig, posNow, curYaw, scale);
            rig.LandingCooldown = 0f;
            rig.RuffleDuration = 0f;
            rig.RuffleElapsed = 0f;
            rig.RuffleIntensity = 0f;
            rig.BiasLiftY = 0f;
            rig.BiasFlareDeg = 0f;
            rig.BiasPitchDeg = 0f;
            rig.BiasHoldRemaining = 0f;
            rig.BiasBlend = 0f;
            rig.ActiveSkitKey = null;
            rig.SkitElapsed = 0f;
            rig.BonkImpactTriggered = false;
            rig.BonkRecoveryTriggered = false;
            rig.BonkRecoveryAt = 0f;
            rig.SkitPulseTriggered = false;
            rig.SkitShockwaveTimer = 0f;
            rig.ZaWarudoFrozen = false;
            rig.ZaWarudoWasFrozen = false;
            rig.ZaWarudoSnapTriggered = false;

            rig.EffNegDispY = 0f;
            rig.EffPosDispY = 0f;
            rig.EffNegFlare = 0f;
            rig.EffPosFlare = 0f;
            rig.EffNegPitch = 0f;
            rig.EffPosPitch = 0f;
            rig.EffNegTwist = 0f;
            rig.EffPosTwist = 0f;
            rig.EffAhogePitch = 0f;

            rig.CurlNegX.ResetAll();
            rig.CurlPosX.ResetAll();
            rig.Ahoge.ResetAll();

            if (rig.ProxyNegX != null)
            {
                rig.ProxyNegX.localRotation = Quaternion.identity;
                rig.ProxyNegX.localPosition = Vector3.zero;
            }
            if (rig.ProxyPosX != null)
            {
                rig.ProxyPosX.localRotation = Quaternion.identity;
                rig.ProxyPosX.localPosition = Vector3.zero;
            }
            if (rig.ProxyAhoge != null)
            {
                rig.ProxyAhoge.localRotation = Quaternion.identity;
                rig.ProxyAhoge.localPosition = Vector3.zero;
            }
        }

        private static void RecordPeakSample(CurlRig rig, float now)
        {
            int slot = ((int)(now * 4f)) & (PeakBucketCount - 1);
            if (slot != rig.LastBucketSlot || now - rig.BucketTimes[slot] > 0.35f)
            {
                rig.BucketMaxAbsDispY[slot] = 0f;
                rig.BucketMaxFlareDeg[slot] = 0f;
                rig.LastBucketSlot = slot;
            }

            rig.BucketTimes[slot] = now;

            float absNegY = Mathf.Abs(rig.EffNegDispY);
            float absPosY = Mathf.Abs(rig.EffPosDispY);
            float curAbsY = absNegY > absPosY ? absNegY : absPosY;

            float absNegFlare = Mathf.Abs(rig.EffNegFlare);
            float absPosFlare = Mathf.Abs(rig.EffPosFlare);
            float curFlare = absNegFlare > absPosFlare ? absNegFlare : absPosFlare;

            if (curAbsY > rig.BucketMaxAbsDispY[slot])
            {
                rig.BucketMaxAbsDispY[slot] = curAbsY;
            }
            if (curFlare > rig.BucketMaxFlareDeg[slot])
            {
                rig.BucketMaxFlareDeg[slot] = curFlare;
            }
        }

        private static void ReadPeakWindow(CurlRig rig, float now, out float maxAbsDispY, out float maxFlareDeg)
        {
            float bestY = Mathf.Max(Mathf.Abs(rig.EffNegDispY), Mathf.Abs(rig.EffPosDispY));
            float bestFlare = Mathf.Max(Mathf.Abs(rig.EffNegFlare), Mathf.Abs(rig.EffPosFlare));

            for (int i = 0; i < PeakBucketCount; i++)
            {
                if (now - rig.BucketTimes[i] <= PeakWindowSeconds)
                {
                    if (rig.BucketMaxAbsDispY[i] > bestY)
                    {
                        bestY = rig.BucketMaxAbsDispY[i];
                    }
                    if (rig.BucketMaxFlareDeg[i] > bestFlare)
                    {
                        bestFlare = rig.BucketMaxFlareDeg[i];
                    }
                }
            }

            maxAbsDispY = bestY;
            maxFlareDeg = bestFlare;
        }

        private static void RestoreAndDestroyRig(CurlRig rig)
        {
            if (rig == null)
            {
                return;
            }

            if (rig.Smr != null)
            {
                try
                {
                    var curBones = rig.Smr.bones;
                    if (curBones != null && curBones.Length >= 9)
                    {
                        Transform pNeg = curBones[0] != null ? curBones[0] : rig.ParentNegX;
                        Transform pPos = curBones[3] != null ? curBones[3] : rig.ParentPosX;
                        Transform pTop = curBones[5] != null ? curBones[5] : rig.ParentTop;

                        if (pNeg != null && pPos != null && pTop != null)
                        {
                            var restored = new List<Transform>(curBones.Length);
                            for (int i = 0; i < 6; i++)
                            {
                                restored.Add(curBones[i]);
                            }
                            restored.Add(pNeg);
                            restored.Add(pPos);
                            restored.Add(pTop);
                            for (int i = 9; i < curBones.Length; i++)
                            {
                                restored.Add(curBones[i]);
                            }
                            rig.Smr.bones = Gc.Array(restored);
                        }
                    }
                }
                catch
                {
                }
            }

            DestroyProxy(rig.ProxyNegX);
            DestroyProxy(rig.ProxyPosX);
            DestroyProxy(rig.ProxyAhoge);

            rig.ProxyNegX = null;
            rig.ProxyPosX = null;
            rig.ProxyAhoge = null;
            rig.Smr = null;
        }

        private static void DestroyProxy(Transform proxy)
        {
            if (proxy == null)
            {
                return;
            }

            try
            {
                GameObject go = proxy.gameObject;
                if (go != null)
                {
                    go.name = DisposedProxyName;
                    UnityEngine.Object.Destroy(go);
                }
            }
            catch
            {
            }
        }

        private static SkinnedMeshRenderer FindTwintailsSmr(GameObject rootGo)
        {
            if (rootGo == null)
            {
                return null;
            }

            var renderers = rootGo.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                return null;
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                SkinnedMeshRenderer smr = renderers[i];
                if (smr == null)
                {
                    continue;
                }

                Mesh mesh = smr.sharedMesh;
                if (mesh == null)
                {
                    continue;
                }

                string meshName = mesh.name;
                if (!string.IsNullOrEmpty(meshName) &&
                    meshName.IndexOf(TwintailsToken, StringComparison.OrdinalIgnoreCase) >= 0 &&
                    IsValidTwintailsSmr(smr))
                {
                    return smr;
                }
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                SkinnedMeshRenderer smr = renderers[i];
                if (smr == null)
                {
                    continue;
                }

                GameObject go = smr.gameObject;
                if (go == null)
                {
                    continue;
                }

                string goName = go.name;
                if (!string.IsNullOrEmpty(goName) &&
                    goName.IndexOf(TwintailsToken, StringComparison.OrdinalIgnoreCase) >= 0 &&
                    IsValidTwintailsSmr(smr))
                {
                    return smr;
                }
            }

            return null;
        }

        private static bool IsValidTwintailsSmr(SkinnedMeshRenderer smr)
        {
            if (smr == null)
            {
                return false;
            }

            Mesh mesh = smr.sharedMesh;
            if (mesh == null)
            {
                return false;
            }

            var bindposes = mesh.bindposes;
            if (bindposes == null || bindposes.Length < 9)
            {
                return false;
            }

            var bones = smr.bones;
            if (bones == null || bones.Length < 9)
            {
                return false;
            }

            if (bones[0] == null || bones[3] == null || bones[5] == null)
            {
                return false;
            }

            return true;
        }

        private static TsundereSlimeBehaviour ResolveBehaviour(GameObject go)
        {
            if (go == null)
            {
                return null;
            }

            TsundereSlimeBehaviour beh = go.GetComponent<TsundereSlimeBehaviour>();
            if (beh != null)
            {
                return beh;
            }

            return go.GetComponentInParent<TsundereSlimeBehaviour>();
        }

        private static CurlRig FindNearestOrMatchingRig(GameObject slimeGo)
        {
            if (slimeGo != null)
            {
                CurlRig directRig;
                if (Rigs.TryGetValue(slimeGo.Pointer, out directRig) && directRig != null && directRig.SlimeGo != null)
                {
                    return directRig;
                }

                TsundereSlimeBehaviour beh = ResolveBehaviour(slimeGo);
                if (beh != null && beh.gameObject != null)
                {
                    CurlRig rootRig;
                    if (Rigs.TryGetValue(beh.gameObject.Pointer, out rootRig) && rootRig != null && rootRig.SlimeGo != null)
                    {
                        return rootRig;
                    }

                    if (Enabled && beh.gameObject.activeInHierarchy)
                    {
                        CurlRig created = EnsureRig(beh, beh.gameObject);
                        if (created != null)
                        {
                            return created;
                        }
                    }
                }
            }

            Vector3 refPos = Vector3.zero;
            bool hasRefPos = false;
            if (slimeGo != null && slimeGo.transform != null)
            {
                refPos = slimeGo.transform.position;
                hasRefPos = true;
            }
            else
            {
                Camera cam = Camera.main;
                if (cam != null && cam.transform != null)
                {
                    refPos = cam.transform.position;
                    hasRefPos = true;
                }
            }

            CurlRig best = null;
            float bestDistSq = float.MaxValue;

            foreach (var kv in Rigs)
            {
                CurlRig candidate = kv.Value;
                if (candidate == null || candidate.SlimeGo == null || candidate.SlimeRoot == null)
                {
                    continue;
                }

                if (!hasRefPos)
                {
                    return candidate;
                }

                float d2 = (candidate.SlimeRoot.position - refPos).sqrMagnitude;
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    best = candidate;
                }
            }

            return best;
        }
    }
}
