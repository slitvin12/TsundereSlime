using System;
using System.Collections.Generic;
using System.Globalization;
using CottonLibrary.Forge;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TsundereSlime
{
    public enum TsundereEmoteKind
    {
        None = 0, AngerVein = 1, FloatingHearts = 2, MusicNotes = 3, SweatDrop = 4, FoodCrumbs = 5
    }

    public static class TsundereEmoteProps
    {
        private const int CrumbBurstCount = 7;
        private const float CrumbDuration = 0.55f;
        private const int MaxLiveCrumbs = 84;
        private const int MaxCachedCrumbMaterials = 28;

        private sealed class ActiveEmote
        {
            public IntPtr HostPtr;
            public Transform Host;
            public TsundereEmoteKind Kind;
            public float StartTime;
            public float Duration;
            public float RequestedScale;
            public float SeedPhase;
            public GameObject[] Props;
        }

        private sealed class ActiveCrumb
        {
            public IntPtr HostPtr;
            public Transform Host;
            public GameObject Go;
            public Transform Tr;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 SpinAxis;
            public float SpinSpeed;
            public float Angle;
            public float Age;
            public float Lifetime;
            public float TargetScale;
            public float Gravity;
        }

        private static readonly List<ActiveEmote> ActiveEmotes = new List<ActiveEmote>();
        private static readonly List<ActiveCrumb> ActiveCrumbs = new List<ActiveCrumb>();
        private static readonly List<Material> PinnedMaterials = new List<Material>();
        private static readonly Dictionary<int, Material> CrumbMaterialCache = new Dictionary<int, Material>();

        private static GameObject _worldHolder;
        private static Camera _cachedCam;
        private static int _cachedCamFrame = -1;
        private static uint _rngState = 0x9E3779B9u;

        private static Mesh _meshAnger;
        private static Mesh _meshHeart;
        private static Mesh _meshNote;
        private static Mesh _meshSweat;
        private static Mesh _meshCrystalMorsel;

        private static Material _matAnger;
        private static Material _matHeartRose;
        private static Material _matHeartSakura;
        private static Material _matHeartRuby;
        private static Material _matNoteGold;
        private static Material _matNoteCyan;
        private static Material _matNoteMagenta;
        private static Material _matSweat;
        private static Material _matCrumbBerry;
        private static Material _matCrumbGoldPulp;

        private static Shader _cachedNoWobbleShader;
        private static Texture2D _whiteUnlitTex;

        private static ModAssets Assets
        {
            get { return ModAssets.Of(typeof(TsundereEmoteProps).Assembly); }
        }

        public static void Show(Transform slimeRoot, TsundereEmoteKind kind, float duration = 2.5f, float slimeScale = 1f)
        {
            if (slimeRoot == null) return;

            if (kind == TsundereEmoteKind.None)
            {
                ClearOn(slimeRoot);
                return;
            }

            if (kind == TsundereEmoteKind.FoodCrumbs)
            {
                BurstCrumbs(slimeRoot, new Color(1.00f, 0.44f, 0.66f, 1.00f), slimeScale);
                return;
            }

            try
            {
                ClearEmoteOnlyOn(slimeRoot.Pointer);

                float safeDuration = duration > 0.20f ? duration : 0.20f;
                float safeScale = slimeScale > 0.05f ? slimeScale : 1f;
                int layer = 0;

                GameObject[] spawned = SpawnPropObjectsForKind(kind, layer);
                if (spawned == null || spawned.Length == 0) return;

                var entry = new ActiveEmote
                {
                    HostPtr = slimeRoot.Pointer,
                    Host = slimeRoot,
                    Kind = kind,
                    StartTime = Time.time,
                    Duration = safeDuration,
                    RequestedScale = safeScale,
                    SeedPhase = NextFloat(0f, Mathf.PI * 2f),
                    Props = spawned
                };

                ActiveEmotes.Add(entry);
                UpdateEmoteTransform(entry, 0f, GetMainCamera());
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsundere.emote.show", "TsundereEmoteProps.Show: " + e.Message);
            }
        }

        public static void BurstCrumbs(Transform slimeRoot, Color crumbColor, float slimeScale = 1f)
        {
            if (slimeRoot == null) return;

            try
            {
                EnsureCrumbAssets();
                Mesh heartMesh = EnsureHeartMesh();
                Mesh gemMesh = EnsureCrystalMorselMesh();
                if (heartMesh == null && gemMesh == null) return;

                Material primaryMat = GetOrCreateCrumbMaterial(crumbColor);
                if (primaryMat == null) return;

                float rootScale = ComputeAverageLossyScale(slimeRoot);
                float effScale = ResolveEffectiveScale(slimeScale, rootScale);
                float localRatio = effScale / Mathf.Max(0.25f, rootScale);

                Vector3 mouthWorld = slimeRoot.TransformPoint(new Vector3(0f, 0.46f, 0.52f) * localRatio);
                Vector3 fwd = slimeRoot.forward;
                if (fwd.sqrMagnitude < 1e-5f) fwd = Vector3.forward;
                else fwd.Normalize();

                Vector3 right = slimeRoot.right;
                if (right.sqrMagnitude < 1e-5f) right = Vector3.right;
                else right.Normalize();

                int layer = 0;
                Transform holder = EnsureWorldHolder();

                // Enforce live crumb cap so mass corral feeding stays ultra-lightweight
                while (ActiveCrumbs.Count + CrumbBurstCount > MaxLiveCrumbs && ActiveCrumbs.Count > 0)
                {
                    DestroyCrumbAt(0);
                }

                for (int i = 0; i < CrumbBurstCount; i++)
                {
                    bool useHeart = (i & 1) == 0;
                    Mesh chosenMesh = useHeart
                        ? (heartMesh != null ? heartMesh : gemMesh)
                        : (gemMesh != null ? gemMesh : heartMesh);

                    Material chosenMat = primaryMat;
                    if (i == 2 && _matCrumbGoldPulp != null)
                    {
                        chosenMat = _matCrumbGoldPulp;
                    }
                    else if (i == 5 && _matCrumbBerry != null)
                    {
                        chosenMat = _matCrumbBerry;
                    }

                    var go = CreatePropObject("TsundereCrumb", holder, layer, chosenMesh, chosenMat);
                    if (go == null) continue;

                    // Fan out across [-54..+54] degrees in front of her mouth in miniature ballistic arcs
                    float fanNorm = CrumbBurstCount > 1 ? (i / (float)(CrumbBurstCount - 1)) * 2f - 1f : 0f;
                    float spreadAngle = (fanNorm * 52f + NextFloat(-9f, 9f)) * Mathf.Deg2Rad;
                    float sinA = Mathf.Sin(spreadAngle);
                    float cosA = Mathf.Cos(spreadAngle);

                    Vector3 horizDir = (fwd * cosA + right * sinA).normalized;
                    float outSpeed = NextFloat(1.10f, 1.95f) * effScale;
                    float upSpeed = NextFloat(1.30f, 2.35f) * effScale;

                    Vector3 jitterPos = right * (fanNorm * 0.055f * effScale)
                                      + Vector3.up * (NextFloat(-0.025f, 0.035f) * effScale)
                                      + fwd * (NextFloat(0.01f, 0.05f) * effScale);

                    Vector3 startPos = mouthWorld + jitterPos;
                    Vector3 startVel = horizDir * outSpeed + Vector3.up * upSpeed;

                    Vector3 axis = new Vector3(NextFloat(-1f, 1f), NextFloat(-1f, 1f), NextFloat(-1f, 1f));
                    if (axis.sqrMagnitude < 1e-4f) axis = Vector3.up;
                    else axis.Normalize();

                    float targetScale = NextFloat(0.165f, 0.235f) * effScale;
                    float life = CrumbDuration * NextFloat(0.92f, 1.08f);

                    Transform tr = go.transform;
                    tr.position = startPos;
                    tr.rotation = Quaternion.AngleAxis(NextFloat(0f, 360f), axis);
                    tr.localScale = Vector3.one * (targetScale * 0.35f);

                    var crumb = new ActiveCrumb
                    {
                        HostPtr = slimeRoot.Pointer,
                        Host = slimeRoot,
                        Go = go,
                        Tr = tr,
                        Position = startPos,
                        Velocity = startVel,
                        SpinAxis = axis,
                        SpinSpeed = NextFloat(340f, 640f),
                        Angle = NextFloat(0f, 360f),
                        Age = 0f,
                        Lifetime = life,
                        TargetScale = targetScale,
                        Gravity = 9.8f * effScale
                    };
                    ActiveCrumbs.Add(crumb);
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsundere.emote.crumbs", "TsundereEmoteProps.BurstCrumbs: " + e.Message);
            }
        }

        public static void ClearOn(Transform slimeRoot)
        {
            if (slimeRoot == null) return;
            IntPtr ptr = slimeRoot.Pointer;
            ClearEmoteOnlyOn(ptr);
            if (!slimeRoot.gameObject.activeInHierarchy)
            {
                ClearCrumbsOn(ptr);
            }
        }

        public static void Tick()
        {
            if (!World.InGame)
            {
                if (ActiveEmotes.Count > 0 || ActiveCrumbs.Count > 0 || _worldHolder != null)
                {
                    ClearAll();
                }
                return;
            }

            if (ActiveEmotes.Count == 0 && ActiveCrumbs.Count == 0) return;

            float dt = Time.deltaTime;
            float now = Time.time;
            Camera cam = GetMainCamera();

            // 1. Update active head/aura 3D emotes
            for (int i = ActiveEmotes.Count - 1; i >= 0; i--)
            {
                ActiveEmote entry = ActiveEmotes[i];
                if (entry == null || entry.Host == null || !entry.Host.gameObject.activeInHierarchy)
                {
                    DestroyEmoteObjects(entry);
                    ActiveEmotes.RemoveAt(i);
                    continue;
                }

                float elapsed = now - entry.StartTime;
                if (elapsed >= entry.Duration)
                {
                    DestroyEmoteObjects(entry);
                    ActiveEmotes.RemoveAt(i);
                    continue;
                }

                if (dt <= 0f) continue;

                try
                {
                    UpdateEmoteTransform(entry, elapsed, cam);
                }
                catch (Exception e)
                {
                    ForgeLog.WarnOnce("tsundere.emote.tick", "TsundereEmoteProps.Tick emote: " + e.Message);
                    DestroyEmoteObjects(entry);
                    ActiveEmotes.RemoveAt(i);
                }
            }

            // 2. Update active ballistic 3D food crumbs
            for (int i = ActiveCrumbs.Count - 1; i >= 0; i--)
            {
                ActiveCrumb c = ActiveCrumbs[i];
                if (c == null || c.Go == null || c.Tr == null || c.Host == null)
                {
                    DestroyCrumbAt(i);
                    continue;
                }

                if (dt <= 0f) continue;

                c.Age += dt;
                if (c.Age >= c.Lifetime)
                {
                    DestroyCrumbAt(i);
                    continue;
                }

                c.Velocity.y -= c.Gravity * dt;
                c.Position += c.Velocity * dt;
                c.Angle += c.SpinSpeed * dt;

                float tNorm = c.Age / Mathf.Max(0.05f, c.Lifetime);
                float env;
                if (tNorm < 0.12f)
                {
                    float u = tNorm / 0.12f;
                    env = 0.35f + 0.65f * Mathf.Sin(u * Mathf.PI * 0.5f);
                }
                else if (tNorm > 0.70f)
                {
                    float u = (tNorm - 0.70f) / 0.30f;
                    env = Mathf.Max(0f, 1f - u * u);
                }
                else
                {
                    env = 1f;
                }

                c.Tr.position = c.Position;
                c.Tr.rotation = Quaternion.AngleAxis(c.Angle, c.SpinAxis);
                c.Tr.localScale = Vector3.one * (c.TargetScale * env);
            }
        }

        public static void ClearAll()
        {
            for (int i = ActiveEmotes.Count - 1; i >= 0; i--)
            {
                DestroyEmoteObjects(ActiveEmotes[i]);
            }
            ActiveEmotes.Clear();

            for (int i = ActiveCrumbs.Count - 1; i >= 0; i--)
            {
                ActiveCrumb c = ActiveCrumbs[i];
                if (c != null && c.Go != null)
                {
                    Object.Destroy(c.Go);
                }
            }
            ActiveCrumbs.Clear();

            if (_worldHolder != null)
            {
                Object.Destroy(_worldHolder);
                _worldHolder = null;
            }

            // Sweep any stray root holder in case a scene reload occurred mid-frame
            for (int k = 0; k < 4; k++)
            {
                GameObject stray = GameObject.Find("TsundereEmotePropsRoot");
                if (stray == null) break;
                stray.name = "TsundereEmotePropsRoot_Dead";
                Object.Destroy(stray);
            }

            _cachedCam = null;
            _cachedCamFrame = -1;
        }

        // ------------------------------------------------------------------ Emote Spawning & Per-Frame Motion

        private static GameObject[] SpawnPropObjectsForKind(TsundereEmoteKind kind, int layer)
        {
            Transform holder = EnsureWorldHolder();
            switch (kind)
            {
                case TsundereEmoteKind.AngerVein:
                {
                    Mesh mesh = EnsureAngerMesh();
                    Material mat = EnsureAngerMaterial();
                    if (mesh == null || mat == null) return null;
                    GameObject go = CreatePropObject("TsundereProp_AngerVein", holder, layer, mesh, mat);
                    return go != null ? new GameObject[] { go } : null;
                }

                case TsundereEmoteKind.FloatingHearts:
                {
                    Mesh mesh = EnsureHeartMesh();
                    EnsureHeartMaterials();
                    if (mesh == null || _matHeartRose == null) return null;
                    Material[] mats = new Material[]
                    {
                        _matHeartRose,
                        _matHeartSakura != null ? _matHeartSakura : _matHeartRose,
                        _matHeartRuby != null ? _matHeartRuby : _matHeartRose
                    };
                    var arr = new GameObject[3];
                    for (int i = 0; i < 3; i++)
                    {
                        arr[i] = CreatePropObject("TsundereProp_Heart_" + i, holder, layer, mesh, mats[i]);
                        if (arr[i] == null)
                        {
                            DestroyPartialArray(arr, i);
                            return null;
                        }
                    }
                    return arr;
                }

                case TsundereEmoteKind.MusicNotes:
                {
                    Mesh mesh = EnsureNoteMesh();
                    EnsureNoteMaterials();
                    if (mesh == null || _matNoteGold == null) return null;
                    Material[] mats = new Material[]
                    {
                        _matNoteGold,
                        _matNoteCyan != null ? _matNoteCyan : _matNoteGold,
                        _matNoteMagenta != null ? _matNoteMagenta : _matNoteGold
                    };
                    var arr = new GameObject[3];
                    for (int i = 0; i < 3; i++)
                    {
                        arr[i] = CreatePropObject("TsundereProp_Note_" + i, holder, layer, mesh, mats[i]);
                        if (arr[i] == null)
                        {
                            DestroyPartialArray(arr, i);
                            return null;
                        }
                    }
                    return arr;
                }

                case TsundereEmoteKind.SweatDrop:
                {
                    Mesh mesh = EnsureSweatMesh();
                    Material mat = EnsureSweatMaterial();
                    if (mesh == null || mat == null) return null;
                    GameObject go = CreatePropObject("TsundereProp_SweatDrop", holder, layer, mesh, mat);
                    return go != null ? new GameObject[] { go } : null;
                }

                default:
                    return null;
            }
        }

        private static void UpdateEmoteTransform(ActiveEmote entry, float elapsed, Camera cam)
        {
            Transform host = entry.Host;
            if (host == null || entry.Props == null) return;

            float rootScale = ComputeAverageLossyScale(host);
            float effScale = ResolveEffectiveScale(entry.RequestedScale, rootScale);
            float localRatio = effScale / Mathf.Max(0.25f, rootScale);
            float env = ComputeLifeEnvelope(elapsed, entry.Duration, 0.11f, 0.16f);

            switch (entry.Kind)
            {
                case TsundereEmoteKind.AngerVein:
                {
                    GameObject go = entry.Props[0];
                    if (go == null) return;

                    // Upper-right head anchor (0.38, 0.96, 0.28) relative to slimeRoot, pulsing 0.85 <-> 1.22 at 9 Hz
                    Vector3 worldPos = host.TransformPoint(new Vector3(0.38f, 0.96f, 0.28f) * localRatio);
                    float wave = 0.5f + 0.5f * Mathf.Sin(elapsed * 9.0f * Mathf.PI * 2.0f);
                    float snappyWave = Mathf.Pow(wave, 0.78f);
                    float pulse = Mathf.Lerp(0.85f, 1.22f, snappyWave);
                    float rollDeg = Mathf.Sin(elapsed * 9.0f * Mathf.PI * 2.0f) * 5.5f;

                    Transform tr = go.transform;
                    tr.position = worldPos;
                    tr.rotation = FaceCameraRotation(worldPos, host, cam, rollDeg);
                    tr.localScale = Vector3.one * (0.78f * effScale * pulse * env);
                    break;
                }

                case TsundereEmoteKind.FloatingHearts:
                {
                    // Elevated above crown + widened halo radius so hearts never clip into twin-tails, pleated bows, or ahoge
                    Vector3 headTop = host.TransformPoint(new Vector3(0f, 1.18f, 0f) * localRatio);
                    float minCrownY = host.position.y + 1.22f * effScale;
                    Vector3 crownCenter = new Vector3(host.position.x, Mathf.Max(minCrownY, headTop.y), host.position.z);

                    for (int i = 0; i < entry.Props.Length; i++)
                    {
                        GameObject go = entry.Props[i];
                        if (go == null) continue;

                        float phase = entry.SeedPhase + i * (Mathf.PI * 2.0f / 3.0f);
                        float orbitAng = elapsed * 1.82f + phase + 0.14f * Mathf.Sin(elapsed * 3.1f + i);
                        float riseCycle = Mathf.Repeat(elapsed * 0.64f + i * 0.3333f, 1.0f);
                        float smoothRise = riseCycle * riseCycle * (3f - 2f * riseCycle);

                        // Flares from 0.45 -> 0.57 * effScale (well clear of central ahoge |x|<=0.12 and lower bows y<=1.03)
                        float orbitRadius = (0.45f + 0.11f * smoothRise + 0.045f * Mathf.Sin(elapsed * 2.8f + phase)) * effScale;
                        float buoyantBounce = Mathf.Abs(Mathf.Sin(elapsed * 3.65f + phase * 1.3f)) * 0.085f * effScale;
                        float heightOffset = (0.05f + 0.44f * smoothRise) * effScale + buoyantBounce;

                        Vector3 worldPos = crownCenter + new Vector3(
                            Mathf.Cos(orbitAng) * orbitRadius,
                            heightOffset,
                            Mathf.Sin(orbitAng) * orbitRadius);

                        float cycleScale = 1f;
                        if (riseCycle < 0.16f)
                        {
                            float u = riseCycle / 0.16f;
                            // Snappy elastic pop-in twinkle on each rising cycle
                            cycleScale = Mathf.Sin(u * Mathf.PI * 0.5f) * (1f + 0.14f * Mathf.Sin(u * Mathf.PI));
                        }
                        else if (riseCycle > 0.78f)
                        {
                            float u = (riseCycle - 0.78f) / 0.22f;
                            cycleScale = Mathf.Max(0f, 1f - u * u);
                        }

                        // Double-beat anime "lub-dub" cuddle twinkle curve
                        float beatCycle = Mathf.Repeat(elapsed * 1.48f + i * 0.3333f, 1.0f);
                        float lub = beatCycle < 0.18f ? Mathf.Sin((beatCycle / 0.18f) * Mathf.PI) : 0f;
                        float dub = (beatCycle >= 0.22f && beatCycle < 0.40f)
                            ? Mathf.Sin(((beatCycle - 0.22f) / 0.18f) * Mathf.PI)
                            : 0f;
                        float twinklePulse = 0.22f * lub + 0.14f * dub;

                        float flutterRoll = Mathf.Sin(elapsed * 4.2f + phase) * 16f + (lub - dub) * 7f;
                        float gleamYaw = Mathf.Sin(elapsed * 2.75f + phase) * 23f;
                        float baseHeartScale = (i == 1 ? 0.80f : 0.72f) * effScale;
                        float s = baseHeartScale * cycleScale * env;

                        float stretchY = 1.0f + twinklePulse * 1.15f;
                        float flareXZ = 1.0f + twinklePulse * 0.85f;

                        Transform tr = go.transform;
                        tr.position = worldPos;
                        tr.rotation = FaceCameraRotation(worldPos, host, cam, flutterRoll)
                                    * Quaternion.Euler(0f, gleamYaw, 0f);
                        tr.localScale = new Vector3(s * flareXZ, s * stretchY, s * flareXZ);
                    }
                    break;
                }

                case TsundereEmoteKind.MusicNotes:
                {
                    Vector3 stageCenter = host.position + Vector3.up * (0.84f * effScale);
                    for (int i = 0; i < entry.Props.Length; i++)
                    {
                        GameObject go = entry.Props[i];
                        if (go == null) continue;

                        float phase = entry.SeedPhase + i * (Mathf.PI * 2.0f / 3.0f);
                        float orbitAng = elapsed * 2.25f + phase;
                        float orbitRadius = 0.58f * effScale;

                        // Upbeat 138 BPM (2.3 Hz) rhythmic idol note hop
                        float beatArg = elapsed * 2.30f * Mathf.PI + i * 1.0472f;
                        float hop = Mathf.Abs(Mathf.Sin(beatArg));
                        float yHop = hop * 0.28f * effScale;

                        Vector3 worldPos = stageCenter + new Vector3(
                            Mathf.Cos(orbitAng) * orbitRadius,
                            yHop + (i - 1) * 0.06f * effScale,
                            Mathf.Sin(orbitAng) * orbitRadius);

                        float tiltRoll = Mathf.Sin(beatArg) * 17f;
                        float stretchY = 0.92f + 0.18f * hop;
                        float squashXZ = 1.06f - 0.08f * hop;
                        float s = 0.74f * effScale * env;

                        Transform tr = go.transform;
                        tr.position = worldPos;
                        tr.rotation = FaceCameraRotation(worldPos, host, cam, tiltRoll);
                        tr.localScale = new Vector3(s * squashXZ, s * stretchY, s * squashXZ);
                    }
                    break;
                }

                case TsundereEmoteKind.SweatDrop:
                {
                    GameObject go = entry.Props[0];
                    if (go == null) return;

                    float slideProgress = entry.Duration <= 3.1f
                        ? Mathf.Clamp01(elapsed / Mathf.Max(0.30f, entry.Duration))
                        : Mathf.Repeat(elapsed / 1.85f, 1.0f);

                    float smoothSlide = slideProgress * slideProgress * (3f - 2f * slideProgress);
                    float localY = Mathf.Lerp(0.94f, 0.58f, smoothSlide);
                    float localX = Mathf.Lerp(-0.35f, -0.41f, smoothSlide);
                    float localZ = Mathf.Lerp(0.29f, 0.32f, smoothSlide);

                    Vector3 worldPos = host.TransformPoint(new Vector3(localX, localY, localZ) * localRatio);

                    float cycleFade = 1f;
                    if (entry.Duration > 3.1f)
                    {
                        if (slideProgress < 0.12f) cycleFade = slideProgress / 0.12f;
                        else if (slideProgress > 0.85f) cycleFade = (1f - slideProgress) / 0.15f;
                    }

                    float stretchY = 1.0f + 0.12f * Mathf.Sin(smoothSlide * Mathf.PI);
                    float squashXZ = 1.0f - 0.05f * Mathf.Sin(smoothSlide * Mathf.PI);
                    float s = 0.78f * effScale * env * cycleFade;

                    Transform tr = go.transform;
                    tr.position = worldPos;
                    tr.rotation = FaceCameraRotation(worldPos, host, cam, 0f);
                    tr.localScale = new Vector3(s * squashXZ, s * stretchY, s * squashXZ);
                    break;
                }
            }
        }

        private static Quaternion FaceCameraRotation(Vector3 propWorldPos, Transform fallbackHost, Camera cam, float rollDeg)
        {
            Vector3 awayFromCam;
            if (cam != null)
            {
                // Local -Z faces camera so local +X points to viewer's right and local +Y points up
                awayFromCam = propWorldPos - cam.transform.position;
            }
            else
            {
                awayFromCam = fallbackHost != null ? -fallbackHost.forward : Vector3.forward;
            }

            if (awayFromCam.sqrMagnitude < 1e-6f)
            {
                awayFromCam = Vector3.forward;
            }
            else
            {
                awayFromCam.Normalize();
            }

            Quaternion baseRot = Quaternion.LookRotation(awayFromCam, Vector3.up);
            if (Mathf.Abs(rollDeg) > 1e-3f)
            {
                return baseRot * Quaternion.Euler(0f, 0f, rollDeg);
            }
            return baseRot;
        }

        private static float ComputeLifeEnvelope(float elapsed, float duration, float fadeInSec, float fadeOutSec)
        {
            if (elapsed < fadeInSec && fadeInSec > 1e-4f)
            {
                float u = Mathf.Clamp01(elapsed / fadeInSec);
                // Elastic anime pop-in overshoot (peaks gently at ~1.08 before settling to 1.0)
                return Mathf.Sin(u * Mathf.PI * 0.5f) * (1f + 0.12f * Mathf.Sin(u * Mathf.PI));
            }

            float rem = duration - elapsed;
            if (rem < fadeOutSec && fadeOutSec > 1e-4f)
            {
                float u = Mathf.Clamp01(rem / fadeOutSec);
                return u * u * (3f - 2f * u);
            }

            return 1f;
        }

        private static float ComputeAverageLossyScale(Transform tr)
        {
            if (tr == null) return 1f;
            Vector3 ls = tr.lossyScale;
            float avg = (Mathf.Abs(ls.x) + Mathf.Abs(ls.y) + Mathf.Abs(ls.z)) / 3f;
            return avg > 0.10f ? avg : 1f;
        }

        private static float ResolveEffectiveScale(float requestedScale, float rootLossyScale)
        {
            float req = requestedScale > 0.05f ? requestedScale : 1f;
            if (Mathf.Abs(req - 1f) > 0.06f)
            {
                return req;
            }
            return Mathf.Max(req, rootLossyScale);
        }

        // ------------------------------------------------------------------ Meshes (CSM1 + Beveled Crystal Morsel)

        private static Mesh EnsureAngerMesh()
        {
            if (_meshAnger == null) _meshAnger = Assets.Mesh("tsundere_prop_anger");
            return _meshAnger;
        }

        private static Mesh EnsureHeartMesh()
        {
            if (_meshHeart == null) _meshHeart = Assets.Mesh("tsundere_prop_heart");
            return _meshHeart;
        }

        private static Mesh EnsureNoteMesh()
        {
            if (_meshNote == null) _meshNote = Assets.Mesh("tsundere_prop_note");
            return _meshNote;
        }

        private static Mesh EnsureSweatMesh()
        {
            if (_meshSweat == null) _meshSweat = Assets.Mesh("tsundere_prop_sweat");
            return _meshSweat;
        }

        /// <summary>
        /// Builds a crisp 7-sided beveled gem/fruit-crystal morsel mesh (radius ~0.185 m, 100% outward faceted normals,
        /// white vertex colours) paired with <c>tsundere_prop_heart</c> during Minecraft Eating crumb bursts.
        /// </summary>
        private static Mesh EnsureCrystalMorselMesh()
        {
            if (_meshCrystalMorsel != null) return _meshCrystalMorsel;

            const int sides = 7;
            const float rGirdle = 0.175f;
            const float rCrown = 0.112f;
            const float yCrown = 0.105f;
            const float yApexTop = 0.155f;
            const float yPavilion = -0.075f;
            const float yApexBot = -0.165f;

            var verts = new List<Vector3>(168);
            var norms = new List<Vector3>(168);
            var uvs = new List<Vector2>(168);
            var cols = new List<Color>(168);
            var tris = new List<int>(168);

            var topRing = new Vector3[sides];
            var girdleTop = new Vector3[sides];
            var girdleBot = new Vector3[sides];

            for (int i = 0; i < sides; i++)
            {
                float a = (Mathf.PI * 2f * i) / sides;
                float aHalf = a + (Mathf.PI / sides) * 0.35f;
                topRing[i] = new Vector3(Mathf.Cos(a) * rCrown, yCrown, Mathf.Sin(a) * rCrown);
                girdleTop[i] = new Vector3(Mathf.Cos(aHalf) * rGirdle, 0.025f, Mathf.Sin(aHalf) * rGirdle);
                girdleBot[i] = new Vector3(Mathf.Cos(aHalf) * (rGirdle * 0.90f), yPavilion, Mathf.Sin(aHalf) * (rGirdle * 0.90f));
            }

            Vector3 apexTop = new Vector3(0f, yApexTop, 0f);
            Vector3 apexBot = new Vector3(0f, yApexBot, 0f);

            for (int i = 0; i < sides; i++)
            {
                int inext = (i + 1) % sides;
                // Upper table bevel triangles (clockwise outward in Unity left-handed space)
                AddFacetTri(verts, norms, uvs, cols, tris, apexTop, topRing[inext], topRing[i]);
                // Upper crown bevel quads
                AddFacetQuad(verts, norms, uvs, cols, tris, topRing[i], topRing[inext], girdleTop[inext], girdleTop[i]);
                // Mid girdle bevel quads
                AddFacetQuad(verts, norms, uvs, cols, tris, girdleTop[i], girdleTop[inext], girdleBot[inext], girdleBot[i]);
                // Lower pavilion point triangles
                AddFacetTri(verts, norms, uvs, cols, tris, apexBot, girdleBot[i], girdleBot[inext]);
            }

            var mesh = new Mesh { name = "Tsundere_CrystalMorsel" };
            mesh.vertices = verts.ToArray();
            mesh.normals = norms.ToArray();
            mesh.uv = uvs.ToArray();
            mesh.colors = cols.ToArray();
            mesh.triangles = tris.ToArray();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mesh.hideFlags = HideFlags.HideAndDontSave;
            Object.DontDestroyOnLoad(mesh);
            _meshCrystalMorsel = mesh;
            return _meshCrystalMorsel;
        }

        private static void AddFacetTri(
            List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<Color> cols, List<int> tris,
            Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            Vector3 center = (a + b + c) * (1f / 3f);
            if (Vector3.Dot(n, center) < 0f)
            {
                Vector3 tmp = b;
                b = c;
                c = tmp;
                n = -n;
            }
            if (n.sqrMagnitude > 1e-10f) n.Normalize();
            else n = Vector3.up;

            int baseIdx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            norms.Add(n); norms.Add(n); norms.Add(n);
            uvs.Add(new Vector2(0.2f, 0.2f));
            uvs.Add(new Vector2(0.8f, 0.2f));
            uvs.Add(new Vector2(0.5f, 0.8f));
            cols.Add(Color.white); cols.Add(Color.white); cols.Add(Color.white);
            tris.Add(baseIdx);
            tris.Add(baseIdx + 1);
            tris.Add(baseIdx + 2);
        }

        private static void AddFacetQuad(
            List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<Color> cols, List<int> tris,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            AddFacetTri(verts, norms, uvs, cols, tris, a, b, c);
            AddFacetTri(verts, norms, uvs, cols, tris, a, c, d);
        }

        // ------------------------------------------------------------------ HDRP Lit/Unlit Cached Materials

        private static bool IsShaderHealthy(Shader sh)
        {
            if (sh == null || !sh.isSupported) return false;
            string n = sh.name;
            if (string.IsNullOrEmpty(n)) return false;
            return !n.StartsWith("Hidden/InternalError", StringComparison.Ordinal)
                && n.IndexOf("Error", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static bool IsMaterialHealthy(Material m)
        {
            return m != null && IsShaderHealthy(m.shader);
        }

        private static Material EnsureAngerMaterial()
        {
            if (IsMaterialHealthy(_matAnger)) return _matAnger;
            _matAnger = BuildPropMaterial(
                "TsundereEmote_AngerVein",
                ParseHex("#FF4A6A"),
                ParseHex("#E60830"),
                ParseHex("#870018"),
                new Color(1.92f, 0.16f, 0.34f, 1f),
                0.90f,
                0.56f);
            return _matAnger;
        }

        private static void EnsureHeartMaterials()
        {
            if (!IsMaterialHealthy(_matHeartRose))
            {
                _matHeartRose = BuildPropMaterial(
                    "TsundereEmote_HeartRose",
                    ParseHex("#FFB0D4"),
                    ParseHex("#FF4290"),
                    ParseHex("#C2125A"),
                    new Color(1.85f, 0.44f, 0.88f, 1f),
                    0.95f,
                    0.54f);
            }
            if (!IsMaterialHealthy(_matHeartSakura))
            {
                _matHeartSakura = BuildPropMaterial(
                    "TsundereEmote_HeartSakura",
                    ParseHex("#FFD1E8"),
                    ParseHex("#FF6EAC"),
                    ParseHex("#D62672"),
                    new Color(1.92f, 0.64f, 1.04f, 1f),
                    0.95f,
                    0.54f);
            }
            if (!IsMaterialHealthy(_matHeartRuby))
            {
                _matHeartRuby = BuildPropMaterial(
                    "TsundereEmote_HeartRuby",
                    ParseHex("#FF9EC4"),
                    ParseHex("#F52878"),
                    ParseHex("#AD0A4C"),
                    new Color(1.88f, 0.34f, 0.78f, 1f),
                    0.95f,
                    0.54f);
            }
        }

        private static void EnsureNoteMaterials()
        {
            if (!IsMaterialHealthy(_matNoteGold))
            {
                _matNoteGold = BuildPropMaterial(
                    "TsundereEmote_NoteGold",
                    ParseHex("#FFF49E"),
                    ParseHex("#FFC818"),
                    ParseHex("#CC7400"),
                    new Color(1.90f, 1.40f, 0.24f, 1f),
                    0.93f,
                    0.54f);
            }
            if (!IsMaterialHealthy(_matNoteCyan))
            {
                _matNoteCyan = BuildPropMaterial(
                    "TsundereEmote_NoteCyan",
                    ParseHex("#ADFAFF"),
                    ParseHex("#18DCFF"),
                    ParseHex("#007AB8"),
                    new Color(0.28f, 1.72f, 1.98f, 1f),
                    0.93f,
                    0.54f);
            }
            if (!IsMaterialHealthy(_matNoteMagenta))
            {
                _matNoteMagenta = BuildPropMaterial(
                    "TsundereEmote_NoteMagenta",
                    ParseHex("#FFA8F2"),
                    ParseHex("#FF28BE"),
                    ParseHex("#A80674"),
                    new Color(1.90f, 0.32f, 1.44f, 1f),
                    0.93f,
                    0.54f);
            }
        }

        private static Material EnsureSweatMaterial()
        {
            if (IsMaterialHealthy(_matSweat)) return _matSweat;
            _matSweat = BuildPropMaterial(
                "TsundereEmote_SweatDrop",
                ParseHex("#C9F2FF"),
                ParseHex("#32B6FF"),
                ParseHex("#0664C4"),
                new Color(0.44f, 1.46f, 1.98f, 1f),
                0.97f,
                0.50f);
            return _matSweat;
        }

        private static void EnsureCrumbAssets()
        {
            if (!IsMaterialHealthy(_matCrumbBerry))
            {
                _matCrumbBerry = BuildPropMaterial(
                    "TsundereEmote_CrumbBerry",
                    ParseHex("#FF9EC4"),
                    ParseHex("#F5387A"),
                    ParseHex("#A80E46"),
                    new Color(1.68f, 0.38f, 0.78f, 1f),
                    0.91f,
                    0.44f);
            }
            if (!IsMaterialHealthy(_matCrumbGoldPulp))
            {
                _matCrumbGoldPulp = BuildPropMaterial(
                    "TsundereEmote_CrumbGoldPulp",
                    ParseHex("#FFE6A2"),
                    ParseHex("#FFA82E"),
                    ParseHex("#C95E08"),
                    new Color(1.72f, 1.08f, 0.30f, 1f),
                    0.91f,
                    0.44f);
            }
        }

        private static Material GetOrCreateCrumbMaterial(Color crumbColor)
        {
            int r4 = Mathf.Clamp(Mathf.RoundToInt(crumbColor.r * 15f), 0, 15);
            int g4 = Mathf.Clamp(Mathf.RoundToInt(crumbColor.g * 15f), 0, 15);
            int b4 = Mathf.Clamp(Mathf.RoundToInt(crumbColor.b * 15f), 0, 15);
            int key = (r4 << 8) | (g4 << 4) | b4;

            Material existing;
            if (CrumbMaterialCache.TryGetValue(key, out existing) && IsMaterialHealthy(existing))
            {
                return existing;
            }

            if (!CrumbMaterialCache.ContainsKey(key) && CrumbMaterialCache.Count >= MaxCachedCrumbMaterials)
            {
                return IsMaterialHealthy(_matCrumbBerry) ? _matCrumbBerry : EnsureAngerMaterial();
            }

            Color mid = new Color(Mathf.Clamp01(crumbColor.r), Mathf.Clamp01(crumbColor.g), Mathf.Clamp01(crumbColor.b), 1f);
            Color top = Color.Lerp(mid, Color.white, 0.36f);
            Color bot = new Color(mid.r * 0.62f, mid.g * 0.56f, mid.b * 0.62f, 1f);
            Color glow = new Color(mid.r * 1.60f + 0.10f, mid.g * 1.60f + 0.08f, mid.b * 1.60f + 0.10f, 1f);

            Material created = BuildPropMaterial(
                "TsundereEmote_Crumb_" + key.ToString("X3", CultureInfo.InvariantCulture),
                top,
                mid,
                bot,
                glow,
                0.91f,
                0.45f);

            if (created != null)
            {
                CrumbMaterialCache[key] = created;
            }
            return created;
        }

        private static Material BuildPropMaterial(
            string matName,
            Color top,
            Color mid,
            Color bot,
            Color hdrGlow,
            float gloss,
            float glowStrength)
        {
            // Prefer native Body_NoWobble templates first (opaque rq=2000 GBuffer state, zero SquashWobbleViaShader warp),
            // then slimeGoldBase/slimePhosphorBase/slimePinkBase/plortPinkBase, then HDRP Lit/Unlit fallbacks.
            Material m = Mat.Clone(
                matName,
                "slimeRockSpikecrown_NoWobble",
                "slimeRockSpikeball",
                "slimeGoldBase",
                "slimePhosphorBase",
                "slimePinkBase",
                "plortPinkBase",
                "DefaultHDMaterial",
                "DefaultHDParticleMaterial");
            if (m == null)
            {
                m = Mat.CloneByShader(matName, "SR/AMP/Slime/Body_NoWobble");
            }
            if (m == null)
            {
                m = Mat.CloneByShader(matName, "HDRP/Lit");
            }
            if (m == null)
            {
                m = Mat.CloneByShader(matName, "HDRP/Unlit");
            }
            if (m == null) return null;

            m.hideFlags = HideFlags.DontUnloadUnusedAsset;

            // Switch static MeshRenderer props off SR/AMP/Slime/Body onto SR/AMP/Slime/Body_NoWobble
            // so global SquashWobbleViaShader slot 0 never warps floating emotes or world-space crumbs!
            Shader sh = m.shader;
            if (sh != null && sh.name == "SR/AMP/Slime/Body")
            {
                Shader noWobble = FindNoWobbleShader();
                if (noWobble != null)
                {
                    m.SetShaderKeepQueue(noWobble);
                    sh = noWobble;
                }
            }

            // Enforce crisp opaque HDRP GBuffer depth/cull states (prevents alpha-prepass ZTest Equal drops)
            m.Kw("_ALPHATEST_ON", false);
            m.Flt("_AlphaCutoffEnable", 0f);
            m.Flt("_AlphaVertexOffset", 0f);
            m.Kw("_SURFACE_TYPE_TRANSPARENT", false);
            m.Flt("_SurfaceType", 0f);
            m.Flt("_ZWrite", 1f);
            m.Flt("_ZTestGBuffer", 4f);
            m.Flt("_ZTestDepthEqualForOpaque", 4f);
            m.Flt("_CullMode", 2f);
            m.Flt("_CullModeForward", 2f);
            m.Flt("_OpaqueCullMode", 2f);

            m.Kw("_BODYCOLORING_MULTI", false);
            m.Kw("_BODYCOLORING_SLOOMBER", false);
            m.Kw("_BODYCOLORING_DEFAULT", true);
            m.Flt("_BodyColoring", 0f);
            m.Flt("_BodyLightingContribution", 1f);
            m.Kw("_ENABLEHYPEREFFECT_ON", false);
            m.Flt("_EnableHyperEffect", 0f);
            m.Kw("_ENABLETWINEFFECT_ON", false);
            m.Flt("_EnableTwinEffect", 0f);
            m.Kw("_ENABLEVORTEX_ON", false);
            m.Flt("_EnableVortex", 0f);
            m.Kw("_ENABLENORMALS_ON", false);
            m.Flt("_EnableNormals", 0f);
            m.Kw("_ENABLESTRIPES_ON", false);
            m.Flt("_EnableStripes", 0f);
            m.Kw("_ENABLEMATCAP_ON", false);
            m.Flt("_EnableMatcap", 0f);
            m.Kw("_ENABLEBOOMCRACKS_ON", false);
            m.Flt("_EnableBoomCracks", 0f);
            m.Kw("_ENABLERADIANTEFFECT_ON", false);
            m.Flt("_EnableRadiantEffect", 0f);
            m.Flt("_ForceRadiantEffect", 0f);

            Mat.NeutralScatter(m);
            m.Palette(top, mid, bot);
            m.Flt("_GlossPower", gloss);
            m.Flt("_Smoothness", gloss);
            m.Flt("_SmoothnessRemapMin", gloss);
            m.Flt("_SmoothnessRemapMax", gloss);
            m.Flt("_Metallic", 0.04f);

            m.Kw("_ENABLEPHOSCORE_ON", true);
            m.Flt("_EnablePhosCore", 1f);
            m.Col("_GlowTop", hdrGlow);
            m.Flt("_GlowStrength", glowStrength);
            m.Flt("_GlowSpeed", 1.35f);
            m.Flt("_GlowMin", 0.62f);
            m.Flt("_GlowMax", 0.98f);

            // Fallback compatibility if DefaultHDMaterial (HDRP/Lit) or DefaultHDParticleMaterial (HDRP/Unlit) was cloned
            m.Col("_BaseColor", mid);
            m.Col("_Color", mid);
            m.Col("_EmissiveColor", hdrGlow * 0.22f);
            if (sh != null && sh.name == "HDRP/Unlit")
            {
                Texture2D white = EnsureWhiteUnlitTex();
                if (white != null)
                {
                    m.Tx("_UnlitColorMap", white);
                }
                m.Col("_UnlitColor", Color.Lerp(mid, hdrGlow, 0.35f));
            }

            m.renderQueue = 2000;
            Mat.Track(m);
            if (!PinnedMaterials.Contains(m))
            {
                PinnedMaterials.Add(m);
            }
            return m;
        }

        private static Shader FindNoWobbleShader()
        {
            if (IsShaderHealthy(_cachedNoWobbleShader)) return _cachedNoWobbleShader;
            _cachedNoWobbleShader = null;

            Material rockMat = Mat.Find("slimeRockSpikecrown_NoWobble");
            if (rockMat == null) rockMat = Mat.Find("slimeRockSpikeball");
            if (rockMat != null)
            {
                Shader rsh = rockMat.shader;
                if (IsShaderHealthy(rsh) && rsh.name == "SR/AMP/Slime/Body_NoWobble")
                {
                    _cachedNoWobbleShader = rsh;
                    return _cachedNoWobbleShader;
                }
            }

            Shader[] allShaders = Resources.FindObjectsOfTypeAll<Shader>();
            if (allShaders != null)
            {
                for (int i = 0; i < allShaders.Length; i++)
                {
                    Shader s = allShaders[i];
                    if (IsShaderHealthy(s) && s.name == "SR/AMP/Slime/Body_NoWobble")
                    {
                        _cachedNoWobbleShader = s;
                        return _cachedNoWobbleShader;
                    }
                }
            }
            return null;
        }

        private static Texture2D EnsureWhiteUnlitTex()
        {
            if (_whiteUnlitTex != null) return _whiteUnlitTex;
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            t.name = "TsundereEmote_White4x4";
            var px = new Color[16];
            for (int i = 0; i < 16; i++) px[i] = Color.white;
            t.SetPixels(px);
            t.Apply(false, true);
            t.hideFlags = HideFlags.HideAndDontSave;
            Object.DontDestroyOnLoad(t);
            _whiteUnlitTex = t;
            return _whiteUnlitTex;
        }

        // ------------------------------------------------------------------ Scene Object & Cleanup Helpers

        private static Transform EnsureWorldHolder()
        {
            if (_worldHolder == null)
            {
                _worldHolder = new GameObject("TsundereEmotePropsRoot");
            }
            return _worldHolder.transform;
        }

        private static GameObject CreatePropObject(string name, Transform parent, int layer, Mesh mesh, Material mat)
        {
            if (mesh == null || mat == null) return null;
            var go = new GameObject(name);
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }
            go.layer = layer;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private static void ClearEmoteOnlyOn(IntPtr hostPtr)
        {
            for (int i = ActiveEmotes.Count - 1; i >= 0; i--)
            {
                ActiveEmote entry = ActiveEmotes[i];
                if (entry == null || entry.HostPtr == hostPtr || entry.Host == null)
                {
                    DestroyEmoteObjects(entry);
                    ActiveEmotes.RemoveAt(i);
                }
            }
        }

        private static void ClearCrumbsOn(IntPtr hostPtr)
        {
            for (int i = ActiveCrumbs.Count - 1; i >= 0; i--)
            {
                ActiveCrumb c = ActiveCrumbs[i];
                if (c == null || c.HostPtr == hostPtr)
                {
                    DestroyCrumbAt(i);
                }
            }
        }

        private static void DestroyEmoteObjects(ActiveEmote entry)
        {
            if (entry == null || entry.Props == null) return;
            for (int i = 0; i < entry.Props.Length; i++)
            {
                GameObject go = entry.Props[i];
                if (go != null)
                {
                    Object.Destroy(go);
                }
            }
            entry.Props = null;
        }

        private static void DestroyPartialArray(GameObject[] arr, int count)
        {
            if (arr == null) return;
            for (int i = 0; i < count && i < arr.Length; i++)
            {
                GameObject go = arr[i];
                if (go != null)
                {
                    Object.Destroy(go);
                    arr[i] = null;
                }
            }
        }

        private static void DestroyCrumbAt(int idx)
        {
            if (idx < 0 || idx >= ActiveCrumbs.Count) return;
            ActiveCrumb c = ActiveCrumbs[idx];
            if (c != null && c.Go != null)
            {
                Object.Destroy(c.Go);
            }
            ActiveCrumbs.RemoveAt(idx);
        }

        private static Camera GetMainCamera()
        {
            int frame = Time.frameCount;
            if (_cachedCamFrame != frame)
            {
                _cachedCamFrame = frame;
                if (_cachedCam == null || !_cachedCam.isActiveAndEnabled)
                {
                    _cachedCam = Camera.main;
                }
            }
            return _cachedCam;
        }

        private static float NextFloat(float min, float max)
        {
            uint x = _rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rngState = x != 0u ? x : 0x6D2B79F5u;
            float u = (x & 0x00FFFFFFu) / 16777215f;
            return min + (max - min) * u;
        }

        private static Color ParseHex(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return new Color(1f, 0.36f, 0.60f, 1f);
            string s = hex[0] == '#' ? hex.Substring(1) : hex;
            byte r;
            byte g;
            byte b;
            if (s.Length >= 6 &&
                byte.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r) &&
                byte.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g) &&
                byte.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
            {
                byte a = 255;
                if (s.Length >= 8)
                {
                    byte.TryParse(s.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out a);
                }
                return new Color(r / 255f, g / 255f, b / 255f, a / 255f);
            }
            return new Color(1f, 0.36f, 0.60f, 1f);
        }
    }
}
