using System;
using System.Collections.Generic;
using System.Globalization;
using CottonLibrary.Forge;
using Il2Cpp;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TsundereSlime
{
    /// <summary>
    /// v4.2.0 Absurd 3D Prop Theater for Tsundere Slime:
    /// Loads 25 custom Blender-sculpted CSM1 prop meshes + tex_absurd_props.png & tex_absurd_props_v2.png
    /// onto tracked HDRP materials (zero CreatePrimitive cubes, zero TextMesh, zero colliders) and drives
    /// 23 frame-by-frame choreographed 3D prop skits in lockstep with TsundereChoreography.
    /// </summary>
    public static class TsundereAbsurdTheater
    {
        public static bool Enabled = true;

        private const int MaxConcurrentSessions = 4;
        private const int MaxLivePuffs = 64;

        private static readonly string[] CanonicalSkitKeys =
        {
            "airplane",
            "scooter",
            "tank",
            "helm",
            "bonk",
            "ufo",
            "sax",
            "jojo",
            "alarm",
            "metalpipe",
            "zawarudo",
            "titan",
            "nuke",
            "siren",
            "yippee",
            "wings",
            "pacifier",
            "boombox",
            "raincloud",
            "crown",
            "helicopter",
            "anvil",
            "radar"
        };

        public static IReadOnlyList<string> SkitKeys
        {
            get { return CanonicalSkitKeys; }
        }

        private sealed class TheaterSession
        {
            public IntPtr Key;
            public GameObject SlimeGo;
            public Transform SlimeTr;
            public TsundereActStyle Style;
            public string SkitKey;

            public float StartTime;
            public float Elapsed;
            public float Duration;
            public float SlimeScale;

            public Vector3 OriginPos;
            public Vector3 ForwardDir;
            public Vector3 RightDir;
            public float OriginYaw;
            public float GroundY;

            public float NextPuffAt;
            public bool StageA;
            public bool StageB;
            public Vector3 AuxStartPos;
            public Vector3 AuxVel;
            public Vector3 AuxSpin;

            public GameObject PrimaryGo;
            public Transform PrimaryTr;
            public GameObject SecondaryGo;
            public Transform SecondaryTr;
            public GameObject[] ExtraGos;
            public Transform[] ExtraTrs;
        }

        private sealed class TransientPuff
        {
            public IntPtr OwnerKey;
            public GameObject Go;
            public Transform Tr;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 SpinEulerVel;
            public Vector3 Euler;
            public float Age;
            public float Lifetime;
            public float StartScale;
            public float EndScale;
            public float Buoyancy;
        }

        private static readonly Dictionary<IntPtr, TheaterSession> Sessions = new Dictionary<IntPtr, TheaterSession>();
        private static readonly List<IntPtr> SessionOrder = new List<IntPtr>(8);
        private static readonly List<IntPtr> ScratchKeys = new List<IntPtr>(8);
        private static readonly List<TransientPuff> ActivePuffs = new List<TransientPuff>(64);
        private static readonly List<Material> PinnedMaterials = new List<Material>(24);

        private static GameObject _theaterRootGo;
        private static int _lastSceneHandle = -1;
        private static int _lastTickFrame = -1;
        private static uint _rng = 0xC4A19E37u;

        // Cached 25 absurd prop meshes + emote meshes + procedural beveled 3D star mesh
        private static Mesh _meshAirplaneBody;
        private static Mesh _meshAirplaneProp;
        private static Mesh _meshExplosionPuff;
        private static Mesh _meshScooter;
        private static Mesh _meshMiniTank;
        private static Mesh _meshShipHelm;
        private static Mesh _meshBonkHammer;
        private static Mesh _meshUfoSaucer;
        private static Mesh _meshUfoBeam;
        private static Mesh _meshSaxophone;
        private static Mesh _meshJoJoGo;
        private static Mesh _meshAlarmClock;
        private static Mesh _meshMetalPipe;
        private static Mesh _meshZaWarudoClock;
        private static Mesh _meshLightningBolt;
        private static Mesh _meshNukeBriefcase;
        private static Mesh _meshSirenBeacon;
        private static Mesh _meshPartyHat;
        private static Mesh _meshFairyWings;
        private static Mesh _meshPacifier;
        private static Mesh _meshBoombox;
        private static Mesh _meshRainCloud;
        private static Mesh _meshRoyalCrown;
        private static Mesh _meshHelicopterRotor;
        private static Mesh _meshAnvil;
        private static Mesh _meshRadarHolo;
        private static Mesh _meshEmoteHeart;
        private static Mesh _meshEmoteNote;
        private static Mesh _meshEmoteSweat;
        private static Mesh _meshBonkStar3D;

        // Cached materials
        private static Material _matAtlasLit;
        private static Material _matAtlasLitV2;
        private static Material _matLightningV2;
        private static Material _matSmokeDark;
        private static Material _matSmokeWhite;
        private static Material _matExplosionFlash;
        private static Material _matUfoBeam;
        private static Material _matGoldStar;
        private static Material _matCyanStar;
        private static Material _matRaindropBlue;
        private static Material _matJoJoGlyph;
        private static Material _matHeartProp;
        private static Material _matNoteProp;

        private static Texture2D _beamGradTex;
        private static Texture2D _flashTex;
        private static Shader _cachedNoWobbleShader;
        private static bool _searchedNoWobble;

        private static ModAssets Assets
        {
            get { return ModAssets.Of(typeof(TsundereAbsurdTheater).Assembly); }
        }

        public static int ActiveCount
        {
            get { return Sessions.Count; }
        }

        public static bool IsTheaterStyle(TsundereActStyle style)
        {
            switch (style)
            {
                case TsundereActStyle.AirplaneCrash:
                case TsundereActStyle.ScooterDrift:
                case TsundereActStyle.TankProbitie:
                case TsundereActStyle.CaptainHelm:
                case TsundereActStyle.GiantBonkHammer:
                case TsundereActStyle.UfoAbduction:
                case TsundereActStyle.AlarmClockKick:
                case TsundereActStyle.SaxophoneRomance:
                case TsundereActStyle.JoJoMenacingPose:
                case TsundereActStyle.MetalPipeDrop:
                case TsundereActStyle.ZaWarudoStop:
                case TsundereActStyle.TitanLightning:
                case TsundereActStyle.NuclearButton:
                case TsundereActStyle.EmergencySiren:
                case TsundereActStyle.YippeeParty:
                case TsundereActStyle.FairyWingsFly:
                case TsundereActStyle.BabyPacifier:
                case TsundereActStyle.BoomboxSquat:
                case TsundereActStyle.RaincloudStorm:
                case TsundereActStyle.RoyalCrownOjou:
                case TsundereActStyle.HelicopterSpin:
                case TsundereActStyle.AnvilCrush:
                case TsundereActStyle.RadarHoloScan:
                    return true;
                default:
                    return false;
            }
        }

        public static TsundereActStyle StyleForSkitKey(string skitKey)
        {
            if (string.IsNullOrWhiteSpace(skitKey)) return TsundereActStyle.None;
            string k = skitKey.Trim().ToLowerInvariant();
            switch (k)
            {
                case "airplane":
                case "plane":
                case "turbina":
                case "crash":
                case "airplanecrash":
                    return TsundereActStyle.AirplaneCrash;

                case "scooter":
                case "samokat":
                case "scooterdrift":
                    return TsundereActStyle.ScooterDrift;

                case "tank":
                case "probitie":
                case "minitank":
                case "tankprobitie":
                    return TsundereActStyle.TankProbitie;

                case "helm":
                case "shturval":
                case "wheel":
                case "captain":
                case "captainhelm":
                    return TsundereActStyle.CaptainHelm;

                case "bonk":
                case "hammer":
                case "mallet":
                case "punch":
                case "giantbonkhammer":
                    return TsundereActStyle.GiantBonkHammer;

                case "ufo":
                case "saucer":
                case "alien":
                case "abduction":
                case "ufoabduction":
                    return TsundereActStyle.UfoAbduction;

                case "sax":
                case "saxophone":
                case "romance":
                case "saxophoneromance":
                    return TsundereActStyle.SaxophoneRomance;

                case "jojo":
                case "menacing":
                case "gogogo":
                case "jojomenacingpose":
                    return TsundereActStyle.JoJoMenacingPose;

                case "alarm":
                case "clock":
                case "budilnik":
                case "alarmclock":
                case "alarmclockkick":
                    return TsundereActStyle.AlarmClockKick;

                case "metalpipe":
                case "pipe":
                case "metalpipedrop":
                    return TsundereActStyle.MetalPipeDrop;

                case "zawarudo":
                case "timestop":
                case "dio":
                case "zawarudostop":
                    return TsundereActStyle.ZaWarudoStop;

                case "titan":
                case "aot":
                case "lightning":
                case "titanlightning":
                    return TsundereActStyle.TitanLightning;

                case "nuke":
                case "nuclear":
                case "briefcase":
                case "button":
                case "nuclearbutton":
                    return TsundereActStyle.NuclearButton;

                case "siren":
                case "police":
                case "eas":
                case "firealarm":
                case "emergencysiren":
                    return TsundereActStyle.EmergencySiren;

                case "yippee":
                case "party":
                case "confetti":
                case "yippeeparty":
                    return TsundereActStyle.YippeeParty;

                case "wings":
                case "fairy":
                case "mahou":
                case "winx":
                case "fairywings":
                case "fairywingsfly":
                    return TsundereActStyle.FairyWingsFly;

                case "pacifier":
                case "baby":
                case "gugugaga":
                case "aguliatsiia":
                case "babypacifier":
                    return TsundereActStyle.BabyPacifier;

                case "boombox":
                case "dj":
                case "squat":
                case "hardbass":
                case "boomboxsquat":
                    return TsundereActStyle.BoomboxSquat;

                case "raincloud":
                case "rain":
                case "storm":
                case "cloud":
                case "raincloudstorm":
                    return TsundereActStyle.RaincloudStorm;

                case "crown":
                case "ojou":
                case "royal":
                case "princess":
                case "royalcrown":
                case "royalcrownojou":
                    return TsundereActStyle.RoyalCrownOjou;

                case "helicopter":
                case "copter":
                case "rotor":
                case "helicopterspin":
                    return TsundereActStyle.HelicopterSpin;

                case "anvil":
                case "crush":
                case "100t":
                case "anvilcrush":
                    return TsundereActStyle.AnvilCrush;

                case "radar":
                case "holo":
                case "scan":
                case "search":
                case "radarholo":
                case "radarholoscan":
                    return TsundereActStyle.RadarHoloScan;

                default:
                    return TsundereActStyle.None;
            }
        }

        public static string SkitKeyForStyle(TsundereActStyle style)
        {
            switch (style)
            {
                case TsundereActStyle.AirplaneCrash: return "airplane";
                case TsundereActStyle.ScooterDrift: return "scooter";
                case TsundereActStyle.TankProbitie: return "tank";
                case TsundereActStyle.CaptainHelm: return "helm";
                case TsundereActStyle.GiantBonkHammer: return "bonk";
                case TsundereActStyle.UfoAbduction: return "ufo";
                case TsundereActStyle.SaxophoneRomance: return "sax";
                case TsundereActStyle.JoJoMenacingPose: return "jojo";
                case TsundereActStyle.AlarmClockKick: return "alarm";
                case TsundereActStyle.MetalPipeDrop: return "metalpipe";
                case TsundereActStyle.ZaWarudoStop: return "zawarudo";
                case TsundereActStyle.TitanLightning: return "titan";
                case TsundereActStyle.NuclearButton: return "nuke";
                case TsundereActStyle.EmergencySiren: return "siren";
                case TsundereActStyle.YippeeParty: return "yippee";
                case TsundereActStyle.FairyWingsFly: return "wings";
                case TsundereActStyle.BabyPacifier: return "pacifier";
                case TsundereActStyle.BoomboxSquat: return "boombox";
                case TsundereActStyle.RaincloudStorm: return "raincloud";
                case TsundereActStyle.RoyalCrownOjou: return "crown";
                case TsundereActStyle.HelicopterSpin: return "helicopter";
                case TsundereActStyle.AnvilCrush: return "anvil";
                case TsundereActStyle.RadarHoloScan: return "radar";
                default: return null;
            }
        }

        public static string DefaultAudioIdForStyle(TsundereActStyle style)
        {
            switch (style)
            {
                case TsundereActStyle.AirplaneCrash:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_meme_turbina", "snd_meme_bomba_vzryv", "snd_meme_zvuk_orla");
                case TsundereActStyle.ScooterDrift:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_meme_samokat", "snd_meme_max_verstappen");
                case TsundereActStyle.TankProbitie:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_meme_est_probitie", "snd_meme_monster_kill", "snd_meme_goida");
                case TsundereActStyle.CaptainHelm:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_meme_shturval", TsundereSoundCatalog.IdQuestCallHotline);
                case TsundereActStyle.GiantBonkHammer:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_meme_punch", "snd_meme_wrong_buzzer", "snd_meme_shchibonka");
                case TsundereActStyle.UfoAbduction:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_meme_elmo_god", "snd_dl_sucked_vortex", "snd_meme_weird_route");
                case TsundereActStyle.SaxophoneRomance:
                    return TsundereSlimeBehaviour.ResolveSoundId(TsundereSoundCatalog.IdRomance, "romance");
                case TsundereActStyle.JoJoMenacingPose:
                    return TsundereSlimeBehaviour.ResolveSoundId(TsundereSoundCatalog.IdJoJo, "jojo");
                case TsundereActStyle.AlarmClockKick:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_meme_budilnik", TsundereSoundCatalog.IdWakeup, TsundereSoundCatalog.IdQuestCallKill);
                case TsundereActStyle.MetalPipeDrop:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_dl_metal_pipe", "snd_meme_punch");
                case TsundereActStyle.ZaWarudoStop:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_dl_za_warudo", "snd_el_jp_new_timestop", "snd_dl_made_in_heaven");
                case TsundereActStyle.TitanLightning:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_dl_titan_roar", "snd_dl_aot_theme", "snd_dl_colossal_steps");
                case TsundereActStyle.NuclearButton:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_dl_pult_iaderki", "snd_el_ru_new_nuke", "snd_meme_bomba_vzryv");
                case TsundereActStyle.EmergencySiren:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_new_police_siren", "snd_el_ru_new_police", "snd_dl_pozharnaia", "snd_dl_eas_alarm");
                case TsundereActStyle.YippeeParty:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_dl_yippee", "snd_new_confetti_pop");
                case TsundereActStyle.FairyWingsFly:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_new_magical_wings", "snd_el_jp_new_mahou", "snd_dl_ichi_ni_san_nya");
                case TsundereActStyle.BabyPacifier:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_dl_gugugaga_1", "snd_dl_aguliatsiia", "snd_dl_gugugaga_2");
                case TsundereActStyle.BoomboxSquat:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_new_dj_airhorn", "snd_el_ru_new_dj", "snd_dl_1738_boombox", "snd_dl_chiki_briki");
                case TsundereActStyle.RaincloudStorm:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_new_storm_violin", "snd_el_ru_new_rain", "snd_meme_sad_meow");
                case TsundereActStyle.RoyalCrownOjou:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_new_royal_fanfare", "snd_el_jp_new_ojou");
                case TsundereActStyle.HelicopterSpin:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_new_helicopter", "snd_el_jp_new_copter");
                case TsundereActStyle.AnvilCrush:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_new_anvil_drop", "snd_dl_ty_sho", "snd_meme_punch");
                case TsundereActStyle.RadarHoloScan:
                    return TsundereSlimeBehaviour.ResolveSoundId("snd_dl_sistema_poiska", "snd_dl_robloks", "snd_dl_skachai_maks");
                default:
                    return null;
            }
        }

        public static bool TriggerSkit(GameObject slimeGo, string skitKey, bool playAudio, out string message)
        {
            string rawKey = skitKey != null ? skitKey.Trim() : "";
            if (string.IsNullOrEmpty(rawKey) || string.Equals(rawKey, "list", StringComparison.OrdinalIgnoreCase))
            {
                message = "skits (23): " + string.Join(", ", CanonicalSkitKeys) + " | stop";
                return true;
            }

            if (string.Equals(rawKey, "stop", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(rawKey, "clear", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(rawKey, "off", StringComparison.OrdinalIgnoreCase))
            {
                if (slimeGo != null)
                {
                    TsundereChoreography.Stop(slimeGo);
                    ClearOn(slimeGo);
                    message = "stopped theater skit on " + slimeGo.name;
                }
                else
                {
                    int cleared = Sessions.Count;
                    ClearAll();
                    TsundereChoreography.ClearAll();
                    message = "cleared all theater skits (" + cleared.ToString(CultureInfo.InvariantCulture) + ")";
                }
                return true;
            }

            TsundereActStyle style = StyleForSkitKey(rawKey);
            if (style == TsundereActStyle.None)
            {
                message = "unknown skit '" + rawKey + "' (expected: " + string.Join(", ", CanonicalSkitKeys) + ", list, stop)";
                return false;
            }

            if (!Enabled)
            {
                message = "absurd theater is disabled";
                return false;
            }

            GameObject targetGo = ResolveTargetSlime(slimeGo);
            if (targetGo == null)
            {
                message = "no active Tsundere slime nearby for skit '" + rawKey + "'";
                return false;
            }

            if (TsundereChoreography.IsBusyWithVacuum(targetGo))
            {
                message = "slime is busy with vacpack";
                return false;
            }

            TsundereSlimeBehaviour beh = targetGo.GetComponent<TsundereSlimeBehaviour>();
            if (beh != null && !beh.CanStartChoreography)
            {
                message = "slime cannot start choreography right now";
                return false;
            }

            string canonicalKey = SkitKeyForStyle(style);
            string soundId = DefaultAudioIdForStyle(style);
            float duration = DefaultSilentDuration(style);
            bool audioStarted = false;

            if (playAudio && !string.IsNullOrEmpty(soundId))
            {
                try
                {
                    audioStarted = TsundereAudioPlayer.PlayOnSlime(targetGo, soundId, interruptCurrent: true, pitchJitter: 0.0f);
                }
                catch { audioStarted = false; }

                AudioClip clip = null;
                try { clip = TsundereAudioPlayer.GetClip(soundId); } catch { clip = null; }
                if (clip != null && clip.length > 0.4f)
                {
                    duration = Mathf.Clamp(clip.length, 2.8f, 18.8f);
                }
                else
                {
                    TsundereSoundEntry entry = TsundereSoundCatalog.Get(soundId);
                    if (entry != null && entry.EstDuration > 0.4f)
                        duration = Mathf.Clamp(entry.EstDuration, 2.8f, 18.8f);
                }

                if (audioStarted)
                {
                    try { TsundereMod.NoteDirectVoicePlayed(targetGo, duration); } catch { }
                }
            }

            TsundereChoreography.Perform(targetGo, style, duration);

            bool activeNow;
            string verifyKey;
            activeNow = IsActiveOn(targetGo, out verifyKey);
            message = string.Format(
                CultureInfo.InvariantCulture,
                "skit={0} style={1} dur={2:F2}s audio={3} ({4}) propsActive={5}",
                canonicalKey != null ? canonicalKey : rawKey,
                style,
                duration,
                audioStarted,
                soundId != null ? soundId : "none",
                activeNow);
            return activeNow;
        }

        public static bool StartForAct(GameObject slimeGo, TsundereActStyle style, float duration)
        {
            if (!Enabled || slimeGo == null || !IsTheaterStyle(style) || !World.InGame)
                return false;

            try
            {
                GameObject rootGo = ResolveActorRoot(slimeGo);
                if (rootGo == null || !rootGo.activeInHierarchy || TsundereChoreography.IsBusyWithVacuum(rootGo))
                    return false;

                Transform slimeTr = rootGo.transform;
                if (slimeTr == null) return false;

                IntPtr key = rootGo.Pointer;
                ClearOnKey(key, clearPuffs: true);

                // Enforce max 4 concurrent theater sessions
                while (Sessions.Count >= MaxConcurrentSessions && SessionOrder.Count > 0)
                {
                    IntPtr oldest = SessionOrder[0];
                    ClearOnKey(oldest, clearPuffs: true);
                }

                EnsureAssetsAndMaterials();

                Vector3 canonicalScale = TsundereChoreography.ResolveCanonicalBaseScale(rootGo);
                float sc = Mathf.Max(0.5f, canonicalScale.x);

                Vector3 pos = slimeTr.position;
                Vector3 fwd = DirTowardViewerOrForward(pos, slimeTr);
                Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
                else right.Normalize();

                float groundY = SampleGroundY(pos, sc);
                int layer = 0; // Default visual layer so props never trigger slime/actor physics masks

                var sess = new TheaterSession
                {
                    Key = key,
                    SlimeGo = rootGo,
                    SlimeTr = slimeTr,
                    Style = style,
                    SkitKey = SkitKeyForStyle(style),
                    StartTime = Time.time,
                    Elapsed = 0f,
                    Duration = Mathf.Clamp(duration, 0.4f, 25f),
                    SlimeScale = sc,
                    OriginPos = pos,
                    ForwardDir = fwd,
                    RightDir = right,
                    OriginYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg,
                    GroundY = groundY,
                    NextPuffAt = 0f,
                    StageA = false,
                    StageB = false
                };

                if (!SpawnSessionProps(sess, layer))
                    return false;

                Sessions[key] = sess;
                SessionOrder.Add(key);

                StepSession(sess, 0f);
                return true;
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.theater.start", "TsundereAbsurdTheater.StartForAct: " + e.Message);
                return false;
            }
        }

        public static bool IsActiveOn(GameObject slimeGo, out string activeSkitKey)
        {
            activeSkitKey = null;
            if (slimeGo == null || Sessions.Count == 0) return false;

            GameObject rootGo = ResolveActorRoot(slimeGo);
            if (rootGo == null) return false;

            TheaterSession sess;
            if (!Sessions.TryGetValue(rootGo.Pointer, out sess) || sess == null)
                return false;

            if (sess.SlimeGo == null || !sess.SlimeGo.activeInHierarchy || TsundereChoreography.IsBusyWithVacuum(sess.SlimeGo))
            {
                ClearOnKey(rootGo.Pointer, clearPuffs: true);
                return false;
            }

            activeSkitKey = sess.SkitKey;
            return true;
        }

        public static bool InspectActiveSkit(
            GameObject slimeGo,
            out string activeKey,
            out int meshCount,
            out int totalVertices,
            out int validMaterialCount)
        {
            activeKey = null;
            meshCount = 0;
            totalVertices = 0;
            validMaterialCount = 0;

            if (Sessions.Count == 0) return false;

            TheaterSession sess = null;
            if (slimeGo != null)
            {
                GameObject rootGo = ResolveActorRoot(slimeGo);
                if (rootGo != null)
                {
                    Sessions.TryGetValue(rootGo.Pointer, out sess);
                }
            }
            else if (SessionOrder.Count > 0)
            {
                IntPtr lastKey = SessionOrder[SessionOrder.Count - 1];
                Sessions.TryGetValue(lastKey, out sess);
            }

            if (sess == null || sess.SlimeGo == null || !sess.SlimeGo.activeInHierarchy)
                return false;

            activeKey = sess.SkitKey;
            AccumulatePropRenderStats(sess.PrimaryGo, ref meshCount, ref totalVertices, ref validMaterialCount);
            AccumulatePropRenderStats(sess.SecondaryGo, ref meshCount, ref totalVertices, ref validMaterialCount);

            if (sess.ExtraGos != null)
            {
                for (int i = 0; i < sess.ExtraGos.Length; i++)
                {
                    AccumulatePropRenderStats(sess.ExtraGos[i], ref meshCount, ref totalVertices, ref validMaterialCount);
                }
            }

            return meshCount > 0 && totalVertices > 0 && validMaterialCount > 0;
        }

        private static void AccumulatePropRenderStats(
            GameObject go,
            ref int meshCount,
            ref int totalVertices,
            ref int validMaterialCount)
        {
            if (go == null) return;

            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf != null)
            {
                Mesh shared = mf.sharedMesh;
                if (shared != null && shared.vertexCount > 0)
                {
                    meshCount++;
                    totalVertices += shared.vertexCount;
                }
            }

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                Material mat = mr.sharedMaterial;
                if (mat != null)
                {
                    Shader sh = mat.shader;
                    if (sh != null && sh.isSupported)
                    {
                        validMaterialCount++;
                    }
                }
            }
        }

        public static void ClearOn(Transform slimeRoot)
        {
            if (slimeRoot == null) return;
            GameObject rootGo = ResolveActorRoot(slimeRoot.gameObject);
            IntPtr key = rootGo != null ? rootGo.Pointer : slimeRoot.gameObject.Pointer;
            ClearOnKey(key, clearPuffs: false);
        }

        public static void ClearOn(GameObject slimeGo)
        {
            if (slimeGo == null) return;
            GameObject rootGo = ResolveActorRoot(slimeGo);
            IntPtr key = rootGo != null ? rootGo.Pointer : slimeGo.Pointer;
            ClearOnKey(key, clearPuffs: false);
        }

        public static void ClearAll()
        {
            if (Sessions.Count > 0)
            {
                ScratchKeys.Clear();
                foreach (KeyValuePair<IntPtr, TheaterSession> kv in Sessions)
                {
                    ScratchKeys.Add(kv.Key);
                }
                for (int i = 0; i < ScratchKeys.Count; i++)
                {
                    ClearOnKey(ScratchKeys[i], clearPuffs: true);
                }
                Sessions.Clear();
                SessionOrder.Clear();
                ScratchKeys.Clear();
            }

            for (int i = ActivePuffs.Count - 1; i >= 0; i--)
            {
                DestroyPuffAt(i);
            }
            ActivePuffs.Clear();

            if (_theaterRootGo != null)
            {
                Object.Destroy(_theaterRootGo);
                _theaterRootGo = null;
            }
        }

        public static string DescribeStatus()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "theaterEnabled={0} activeSkits={1}/{2} puffs={3}",
                Enabled,
                Sessions.Count,
                MaxConcurrentSessions,
                ActivePuffs.Count);
        }

        public static void Tick()
        {
            int frame = Time.frameCount;
            if (_lastTickFrame == frame) return;
            _lastTickFrame = frame;

            if (!Enabled || !World.InGame)
            {
                if (Sessions.Count > 0 || ActivePuffs.Count > 0)
                    ClearAll();
                return;
            }

            Scene activeScene = SceneManager.GetActiveScene();
            if (_lastSceneHandle != -1 && activeScene.handle != _lastSceneHandle)
            {
                ClearAll();
            }
            _lastSceneHandle = activeScene.handle;

            if (Sessions.Count == 0 && ActivePuffs.Count == 0) return;

            float rawDt = Time.deltaTime;
            if (rawDt <= 0f || Time.timeScale <= 0f) return;
            float dt = Mathf.Min(rawDt, 0.08f);

            if (Sessions.Count > 0)
            {
                ScratchKeys.Clear();
                foreach (KeyValuePair<IntPtr, TheaterSession> kv in Sessions)
                {
                    ScratchKeys.Add(kv.Key);
                }

                for (int i = 0; i < ScratchKeys.Count; i++)
                {
                    IntPtr key = ScratchKeys[i];
                    TheaterSession sess;
                    if (!Sessions.TryGetValue(key, out sess) || sess == null) continue;

                    if (sess.SlimeGo == null || sess.SlimeTr == null || !sess.SlimeGo.activeInHierarchy ||
                        TsundereChoreography.IsBusyWithVacuum(sess.SlimeGo))
                    {
                        ClearOnKey(key, clearPuffs: true);
                        continue;
                    }

                    sess.Elapsed += dt;
                    if (sess.Elapsed >= sess.Duration)
                    {
                        ClearOnKey(key, clearPuffs: false);
                        continue;
                    }

                    try
                    {
                        StepSession(sess, dt);
                    }
                    catch (Exception e)
                    {
                        ForgeLog.WarnOnce("tsun.theater.tick." + sess.Style, "TsundereAbsurdTheater.Tick (" + sess.Style + "): " + e.Message);
                        ClearOnKey(key, clearPuffs: true);
                    }
                }
            }

            TickPuffs(dt);
        }

        // ------------------------------------------------------------------ Prop Spawning per Skit

        private static bool SpawnSessionProps(TheaterSession s, int layer)
        {
            Transform root = EnsureTheaterRoot();
            Material atlasMat = EnsureAtlasMaterial();

            switch (s.Style)
            {
                case TsundereActStyle.AirplaneCrash:
                {
                    if (_meshAirplaneBody == null || atlasMat == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_AirplaneBody", root, layer, _meshAirplaneBody, atlasMat, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;

                    if (_meshAirplaneProp != null)
                    {
                        s.SecondaryGo = CreatePropGo("TsunProp_AirplaneProp", s.PrimaryTr, layer, _meshAirplaneProp, atlasMat, false);
                        if (s.SecondaryGo != null)
                        {
                            s.SecondaryTr = s.SecondaryGo.transform;
                            float noseZ = ResolveAirplanePropMountZ(_meshAirplaneBody);
                            s.SecondaryTr.localPosition = new Vector3(0f, 0f, noseZ);
                            s.SecondaryTr.localRotation = Quaternion.identity;
                            s.SecondaryTr.localScale = Vector3.one;
                        }
                    }
                    return true;
                }

                case TsundereActStyle.ScooterDrift:
                {
                    if (_meshScooter == null || atlasMat == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_Scooter", root, layer, _meshScooter, atlasMat, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;
                    return true;
                }

                case TsundereActStyle.TankProbitie:
                {
                    if (_meshMiniTank == null || atlasMat == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_MiniTank", root, layer, _meshMiniTank, atlasMat, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;
                    return true;
                }

                case TsundereActStyle.CaptainHelm:
                {
                    if (_meshShipHelm == null || atlasMat == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_ShipHelm", root, layer, _meshShipHelm, atlasMat, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;
                    return true;
                }

                case TsundereActStyle.GiantBonkHammer:
                {
                    if (_meshBonkHammer == null || atlasMat == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_BonkHammer", root, layer, _meshBonkHammer, atlasMat, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;

                    Mesh starMesh = EnsureBonkStarMesh();
                    Material starMat = EnsureGoldStarMaterial();
                    if (starMesh != null && starMat != null)
                    {
                        s.ExtraGos = new GameObject[3];
                        s.ExtraTrs = new Transform[3];
                        for (int i = 0; i < 3; i++)
                        {
                            GameObject starGo = CreatePropGo("TsunProp_BonkStar_" + i, root, layer, starMesh, starMat, false);
                            if (starGo != null)
                            {
                                s.ExtraGos[i] = starGo;
                                s.ExtraTrs[i] = starGo.transform;
                                s.ExtraTrs[i].localScale = Vector3.zero;
                            }
                        }
                    }
                    return true;
                }

                case TsundereActStyle.UfoAbduction:
                {
                    if (_meshUfoSaucer == null || atlasMat == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_UfoSaucer", root, layer, _meshUfoSaucer, atlasMat, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;

                    Material beamMat = EnsureUfoBeamMaterial();
                    if (_meshUfoBeam != null && beamMat != null)
                    {
                        s.SecondaryGo = CreatePropGo("TsunProp_UfoBeam", root, layer, _meshUfoBeam, beamMat, false);
                        if (s.SecondaryGo != null)
                            s.SecondaryTr = s.SecondaryGo.transform;
                    }
                    return true;
                }

                case TsundereActStyle.SaxophoneRomance:
                {
                    if (_meshSaxophone == null || atlasMat == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_Saxophone", root, layer, _meshSaxophone, atlasMat, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;

                    Material heartMat = EnsureHeartPropMaterial();
                    Material noteMat = EnsureNotePropMaterial();
                    if ((_meshEmoteHeart != null && heartMat != null) || (_meshEmoteNote != null && noteMat != null))
                    {
                        s.ExtraGos = new GameObject[4];
                        s.ExtraTrs = new Transform[4];
                        for (int i = 0; i < 4; i++)
                        {
                            bool useHeart = (i & 1) == 0;
                            Mesh m = useHeart
                                ? (_meshEmoteHeart != null ? _meshEmoteHeart : _meshEmoteNote)
                                : (_meshEmoteNote != null ? _meshEmoteNote : _meshEmoteHeart);
                            Material mat = useHeart
                                ? (heartMat != null ? heartMat : noteMat)
                                : (noteMat != null ? noteMat : heartMat);
                            if (m != null && mat != null)
                            {
                                GameObject pGo = CreatePropGo("TsunProp_SaxAura_" + i, root, layer, m, mat, false);
                                if (pGo != null)
                                {
                                    s.ExtraGos[i] = pGo;
                                    s.ExtraTrs[i] = pGo.transform;
                                }
                            }
                        }
                    }
                    return true;
                }

                case TsundereActStyle.JoJoMenacingPose:
                {
                    Material jojoMat = EnsureJoJoGlyphMaterial(atlasMat);
                    if (_meshJoJoGo == null || jojoMat == null) return false;

                    s.ExtraGos = new GameObject[4];
                    s.ExtraTrs = new Transform[4];
                    int created = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        GameObject gGo = CreatePropGo("TsunProp_JoJoGo_" + i, root, layer, _meshJoJoGo, jojoMat, false);
                        if (gGo != null)
                        {
                            s.ExtraGos[i] = gGo;
                            s.ExtraTrs[i] = gGo.transform;
                            created++;
                        }
                    }
                    return created > 0;
                }

                case TsundereActStyle.AlarmClockKick:
                {
                    if (_meshAlarmClock == null || atlasMat == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_AlarmClock", root, layer, _meshAlarmClock, atlasMat, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;
                    return true;
                }

                case TsundereActStyle.MetalPipeDrop:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshMetalPipe == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_MetalPipe", root, layer, _meshMetalPipe, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;
                    return true;
                }

                case TsundereActStyle.ZaWarudoStop:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshZaWarudoClock == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_ZaWarudoClock", root, layer, _meshZaWarudoClock, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;
                    return true;
                }

                case TsundereActStyle.TitanLightning:
                {
                    Material boltMat = EnsureLightningV2Material(EnsureAtlasV2Material());
                    if (_meshLightningBolt == null || boltMat == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_TitanLightning", root, layer, _meshLightningBolt, boltMat, false);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;
                    return true;
                }

                case TsundereActStyle.NuclearButton:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshNukeBriefcase == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_NukeBriefcase", root, layer, _meshNukeBriefcase, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;
                    return true;
                }

                case TsundereActStyle.EmergencySiren:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshSirenBeacon == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_SirenBeacon", root, layer, _meshSirenBeacon, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;
                    return true;
                }

                case TsundereActStyle.YippeeParty:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshPartyHat == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_PartyHat", root, layer, _meshPartyHat, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;

                    Mesh starMesh = EnsureBonkStarMesh();
                    Material goldMat = EnsureGoldStarMaterial();
                    Material cyanMat = EnsureCyanStarMaterial();
                    Material heartMat = EnsureHeartPropMaterial();
                    if (starMesh != null && goldMat != null)
                    {
                        s.ExtraGos = new GameObject[6];
                        s.ExtraTrs = new Transform[6];
                        for (int i = 0; i < 6; i++)
                        {
                            int mod = i % 3;
                            Mesh cm = (mod == 1 && _meshEmoteHeart != null) ? _meshEmoteHeart : starMesh;
                            Material cmat;
                            if (mod == 1 && heartMat != null) cmat = heartMat;
                            else if (mod == 2 && cyanMat != null) cmat = cyanMat;
                            else cmat = goldMat;

                            GameObject cGo = CreatePropGo("TsunProp_YippeeConfetti_" + i, root, layer, cm, cmat, false);
                            if (cGo != null)
                            {
                                s.ExtraGos[i] = cGo;
                                s.ExtraTrs[i] = cGo.transform;
                            }
                        }
                    }
                    return true;
                }

                case TsundereActStyle.FairyWingsFly:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshFairyWings == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_FairyWings", root, layer, _meshFairyWings, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;

                    Material heartMat = EnsureHeartPropMaterial();
                    Material noteMat = EnsureNotePropMaterial();
                    if ((_meshEmoteHeart != null && heartMat != null) || (_meshEmoteNote != null && noteMat != null))
                    {
                        s.ExtraGos = new GameObject[4];
                        s.ExtraTrs = new Transform[4];
                        for (int i = 0; i < 4; i++)
                        {
                            bool useHeart = (i & 1) == 0;
                            Mesh m = useHeart
                                ? (_meshEmoteHeart != null ? _meshEmoteHeart : _meshEmoteNote)
                                : (_meshEmoteNote != null ? _meshEmoteNote : _meshEmoteHeart);
                            Material mat = useHeart
                                ? (heartMat != null ? heartMat : noteMat)
                                : (noteMat != null ? noteMat : heartMat);
                            if (m != null && mat != null)
                            {
                                GameObject pGo = CreatePropGo("TsunProp_WingsSparkle_" + i, root, layer, m, mat, false);
                                if (pGo != null)
                                {
                                    s.ExtraGos[i] = pGo;
                                    s.ExtraTrs[i] = pGo.transform;
                                }
                            }
                        }
                    }
                    return true;
                }

                case TsundereActStyle.BabyPacifier:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshPacifier == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_Pacifier", root, layer, _meshPacifier, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;
                    return true;
                }

                case TsundereActStyle.BoomboxSquat:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshBoombox == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_Boombox", root, layer, _meshBoombox, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;

                    Material noteMat = EnsureNotePropMaterial();
                    Mesh noteMesh = _meshEmoteNote != null ? _meshEmoteNote : EnsureBonkStarMesh();
                    if (noteMesh != null && noteMat != null)
                    {
                        s.ExtraGos = new GameObject[4];
                        s.ExtraTrs = new Transform[4];
                        for (int i = 0; i < 4; i++)
                        {
                            GameObject nGo = CreatePropGo("TsunProp_BoomboxNote_" + i, root, layer, noteMesh, noteMat, false);
                            if (nGo != null)
                            {
                                s.ExtraGos[i] = nGo;
                                s.ExtraTrs[i] = nGo.transform;
                            }
                        }
                    }
                    return true;
                }

                case TsundereActStyle.RaincloudStorm:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshRainCloud == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_RainCloud", root, layer, _meshRainCloud, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;

                    Mesh dropMesh = _meshEmoteSweat != null ? _meshEmoteSweat : _meshExplosionPuff;
                    Material dropMat = EnsureBlueRaindropMaterial();
                    if (dropMesh != null && dropMat != null)
                    {
                        s.ExtraGos = new GameObject[6];
                        s.ExtraTrs = new Transform[6];
                        for (int i = 0; i < 6; i++)
                        {
                            GameObject dGo = CreatePropGo("TsunProp_Raindrop_" + i, root, layer, dropMesh, dropMat, false);
                            if (dGo != null)
                            {
                                s.ExtraGos[i] = dGo;
                                s.ExtraTrs[i] = dGo.transform;
                            }
                        }
                    }
                    return true;
                }

                case TsundereActStyle.RoyalCrownOjou:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshRoyalCrown == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_RoyalCrown", root, layer, _meshRoyalCrown, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;

                    Mesh starMesh = EnsureBonkStarMesh();
                    Material starMat = EnsureGoldStarMaterial();
                    if (starMesh != null && starMat != null)
                    {
                        s.ExtraGos = new GameObject[4];
                        s.ExtraTrs = new Transform[4];
                        for (int i = 0; i < 4; i++)
                        {
                            GameObject stGo = CreatePropGo("TsunProp_RoyalStar_" + i, root, layer, starMesh, starMat, false);
                            if (stGo != null)
                            {
                                s.ExtraGos[i] = stGo;
                                s.ExtraTrs[i] = stGo.transform;
                            }
                        }
                    }
                    return true;
                }

                case TsundereActStyle.HelicopterSpin:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshHelicopterRotor == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_HelicopterRotor", root, layer, _meshHelicopterRotor, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;
                    return true;
                }

                case TsundereActStyle.AnvilCrush:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshAnvil == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_Anvil", root, layer, _meshAnvil, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;

                    Mesh starMesh = EnsureBonkStarMesh();
                    Material starMat = EnsureGoldStarMaterial();
                    if (starMesh != null && starMat != null)
                    {
                        s.ExtraGos = new GameObject[3];
                        s.ExtraTrs = new Transform[3];
                        for (int i = 0; i < 3; i++)
                        {
                            GameObject stGo = CreatePropGo("TsunProp_AnvilStar_" + i, root, layer, starMesh, starMat, false);
                            if (stGo != null)
                            {
                                s.ExtraGos[i] = stGo;
                                s.ExtraTrs[i] = stGo.transform;
                                s.ExtraTrs[i].localScale = Vector3.zero;
                            }
                        }
                    }
                    return true;
                }

                case TsundereActStyle.RadarHoloScan:
                {
                    Material atlasV2 = EnsureAtlasV2Material();
                    if (_meshRadarHolo == null || atlasV2 == null) return false;
                    s.PrimaryGo = CreatePropGo("TsunProp_RadarHolo", root, layer, _meshRadarHolo, atlasV2, true);
                    if (s.PrimaryGo == null) return false;
                    s.PrimaryTr = s.PrimaryGo.transform;
                    return true;
                }

                default:
                    return false;
            }
        }

        // ------------------------------------------------------------------ 23 Frame-by-Frame Prop Skit Routines

        private static void StepSession(TheaterSession s, float dt)
        {
            float u = Mathf.Clamp01(s.Elapsed / Mathf.Max(0.25f, s.Duration));

            switch (s.Style)
            {
                case TsundereActStyle.AirplaneCrash:
                    StepAirplaneSkit(s, dt, u);
                    break;

                case TsundereActStyle.ScooterDrift:
                    StepScooterSkit(s, dt, u);
                    break;

                case TsundereActStyle.TankProbitie:
                    StepTankSkit(s, dt, u);
                    break;

                case TsundereActStyle.CaptainHelm:
                    StepHelmSkit(s, u);
                    break;

                case TsundereActStyle.GiantBonkHammer:
                    StepBonkSkit(s, u);
                    break;

                case TsundereActStyle.UfoAbduction:
                    StepUfoSkit(s, u);
                    break;

                case TsundereActStyle.SaxophoneRomance:
                    StepSaxSkit(s, u);
                    break;

                case TsundereActStyle.JoJoMenacingPose:
                    StepJoJoSkit(s, u);
                    break;

                case TsundereActStyle.AlarmClockKick:
                    StepAlarmSkit(s, dt, u);
                    break;

                case TsundereActStyle.MetalPipeDrop:
                    StepMetalPipeSkit(s, u);
                    break;

                case TsundereActStyle.ZaWarudoStop:
                    StepZaWarudoSkit(s, u);
                    break;

                case TsundereActStyle.TitanLightning:
                    StepTitanSkit(s, u);
                    break;

                case TsundereActStyle.NuclearButton:
                    StepNukeSkit(s, u);
                    break;

                case TsundereActStyle.EmergencySiren:
                    StepSirenSkit(s, u);
                    break;

                case TsundereActStyle.YippeeParty:
                    StepYippeeSkit(s, u);
                    break;

                case TsundereActStyle.FairyWingsFly:
                    StepWingsSkit(s, u);
                    break;

                case TsundereActStyle.BabyPacifier:
                    StepPacifierSkit(s, u);
                    break;

                case TsundereActStyle.BoomboxSquat:
                    StepBoomboxSkit(s, u);
                    break;

                case TsundereActStyle.RaincloudStorm:
                    StepRaincloudSkit(s, u);
                    break;

                case TsundereActStyle.RoyalCrownOjou:
                    StepCrownSkit(s, u);
                    break;

                case TsundereActStyle.HelicopterSpin:
                    StepHelicopterSkit(s, dt, u);
                    break;

                case TsundereActStyle.AnvilCrush:
                    StepAnvilSkit(s, u);
                    break;

                case TsundereActStyle.RadarHoloScan:
                    StepRadarSkit(s, u);
                    break;
            }
        }

        private static void StepAirplaneSkit(TheaterSession s, float dt, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            Vector3 slimePos = s.SlimeTr.position;
            const float crashU = 0.56f;

            // Crash point 1.30m laterally beside the slime so nose-planted 3D airplane & slime sit side-by-side
            if (!s.StageB)
            {
                s.StageB = true;
                Vector3 rawCrash = slimePos + s.RightDir * (1.30f * sc) - s.ForwardDir * (0.12f * sc);
                rawCrash.y = SampleGroundYFallback(rawCrash, sc, s.GroundY);
                s.AuxStartPos = rawCrash;
            }
            Vector3 crashPos = s.AuxStartPos;
            float planeScale = 1.06f * sc;

            if (u < crashU)
            {
                // Banked curved diving approach from +5.5m Y, 7.5m out -> nose-first impact at crashPos!
                float p = Mathf.Clamp01(u / crashU);
                Vector3 planePos = EvaluateAirplaneFlightPoint(crashPos, s.ForwardDir, s.RightDir, sc, p);
                Vector3 aheadPos = EvaluateAirplaneFlightPoint(crashPos, s.ForwardDir, s.RightDir, sc, Mathf.Min(1f, p + 0.015f));
                Vector3 tangent = aheadPos - planePos;
                if (tangent.sqrMagnitude < 1e-6f) tangent = -Vector3.up + s.ForwardDir;
                tangent.Normalize();

                float stallJitter = p > 0.55f ? Mathf.Sin(s.Elapsed * 32f) * 11f * ((p - 0.55f) / 0.45f) : 0f;
                float bankRoll = 36f * (1f - 0.35f * p) + stallJitter;
                Quaternion flightRot = Quaternion.LookRotation(tangent, Vector3.up) * Quaternion.Euler(0f, 0f, bankRoll);

                float fadeIn = Smooth01(u / 0.06f);
                s.PrimaryTr.position = planePos;
                s.PrimaryTr.rotation = flightRot;
                s.PrimaryTr.localScale = Vector3.one * (planeScale * fadeIn);

                if (s.SecondaryTr != null)
                {
                    float propSpeed = p > 0.65f ? 1500f : 2750f;
                    s.SecondaryTr.Rotate(0f, 0f, propSpeed * dt, Space.Self);
                }

                // Trail billowing dark turbine smoke from under-wing engine!
                if (s.Elapsed >= s.NextPuffAt)
                {
                    s.NextPuffAt = s.Elapsed + 0.085f;
                    Vector3 turbinePos = planePos - tangent * (0.35f * planeScale) + (flightRot * new Vector3(0.32f * planeScale, -0.10f * planeScale, 0f));
                    SpawnPuff(
                        s.Key,
                        EnsureDarkSmokeMaterial(),
                        turbinePos,
                        -tangent * (1.2f * sc) + Vector3.up * (0.95f * sc) + RandomInsideSphere(0.35f * sc),
                        0.68f,
                        0.22f * sc,
                        0.58f * sc,
                        1.1f * sc);
                }
            }
            else
            {
                // CRASH IMPACT! Nose buried at pitch ~ +58 deg + multi-puff glowing explosion burst!
                if (!s.StageA)
                {
                    s.StageA = true;
                    s.NextPuffAt = s.Elapsed + 0.16f;

                    Material flashMat = EnsureExplosionFlashMaterial();
                    Material darkMat = EnsureDarkSmokeMaterial();
                    Vector3 fireOrigin = crashPos + Vector3.up * (0.46f * sc) - s.ForwardDir * (0.28f * sc);
                    Vector3 smokeOrigin = fireOrigin + Vector3.up * (0.12f * sc) - s.ForwardDir * (0.12f * sc);

                    // 5 compact HDR fireball lobes offset behind/above the engine so the 3D airplane stays unobstructed
                    for (int i = 0; i < 5; i++)
                    {
                        float ang = (i / 5f) * Mathf.PI * 2f + NextFloat(-0.25f, 0.25f);
                        Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                        SpawnPuff(
                            s.Key,
                            flashMat,
                            fireOrigin + radial * (0.10f * sc),
                            radial * (NextFloat(0.9f, 1.8f) * sc) + Vector3.up * (NextFloat(1.2f, 2.3f) * sc),
                            NextFloat(0.34f, 0.46f),
                            0.24f * sc,
                            0.56f * sc,
                            0.4f * sc);
                    }

                    // 7 compact dark crash-smoke clouds rising behind the tail/wing
                    for (int i = 0; i < 7; i++)
                    {
                        float ang = (i / 7f) * Mathf.PI * 2f + NextFloat(-0.3f, 0.3f);
                        Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                        SpawnPuff(
                            s.Key,
                            darkMat,
                            smokeOrigin + radial * (0.14f * sc),
                            radial * (NextFloat(0.8f, 1.7f) * sc) + Vector3.up * (NextFloat(1.3f, 2.5f) * sc),
                            NextFloat(0.65f, 0.98f),
                            0.22f * sc,
                            0.62f * sc,
                            1.3f * sc);
                    }
                }

                float postNorm = (u - crashU) / Mathf.Max(0.05f, 1f - crashU);
                float impactShake = postNorm < 0.18f ? Mathf.Sin(postNorm * 90f) * (1f - postNorm / 0.18f) * 7f : 0f;
                float shrinkOut = u > 0.88f ? 1f - Smooth01((u - 0.88f) / 0.12f) : 1f;

                float wreckYaw = s.OriginYaw + 145f;
                Quaternion wreckRot = Quaternion.Euler(58f + impactShake, wreckYaw, 21f - impactShake * 0.6f);

                s.PrimaryTr.position = crashPos + Vector3.up * (0.34f * planeScale * shrinkOut);
                s.PrimaryTr.rotation = wreckRot;
                s.PrimaryTr.localScale = Vector3.one * (planeScale * shrinkOut);

                if (s.SecondaryTr != null && postNorm < 0.35f)
                {
                    float dyingSpin = (1f - postNorm / 0.35f) * 420f;
                    s.SecondaryTr.Rotate(0f, 0f, dyingSpin * dt, Space.Self);
                }

                // Rising black smoke wisps from the wrecked turbine while Tsundere fumes!
                if (u < 0.88f && s.Elapsed >= s.NextPuffAt)
                {
                    s.NextPuffAt = s.Elapsed + 0.22f;
                    SpawnPuff(
                        s.Key,
                        EnsureDarkSmokeMaterial(),
                        crashPos + Vector3.up * (0.35f * sc) + RandomInsideSphere(0.12f * sc),
                        Vector3.up * (1.35f * sc) + RandomInsideSphere(0.28f * sc),
                        0.85f,
                        0.18f * sc,
                        0.52f * sc,
                        0.9f * sc);
                }
            }
        }

        private static Vector3 EvaluateAirplaneFlightPoint(Vector3 crashPos, Vector3 fwd, Vector3 right, float sc, float p)
        {
            float inv = 1f - Mathf.Clamp01(p);
            float radius = 7.5f * sc * Mathf.Pow(inv, 1.08f);
            float angle = Mathf.Lerp(2.35f, 0.15f, p * p * (3f - 2f * p));
            float height = (5.5f * Mathf.Pow(inv, 1.32f) + 0.20f) * sc;

            Vector3 horiz = (fwd * Mathf.Cos(angle) + right * Mathf.Sin(angle)) * radius;
            return crashPos + horiz + Vector3.up * height;
        }

        private static void StepScooterSkit(TheaterSession s, float dt, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            Vector3 slimePos = s.SlimeTr.position;
            float groundY = SampleGroundYFallback(slimePos, sc, s.GroundY);
            float propScale = 1.48f * sc;
            float wheelLift = GetGroundLift(_meshScooter, propScale);

            if (u < 0.76f)
            {
                // Mounted under lifted slime, offset forward so front wheel, stem, headlamp & T-bar handlebars protrude clearly!
                float popIn = Smooth01(u / 0.08f);
                float slimeYaw = s.SlimeTr.eulerAngles.y;
                Vector3 scooterFwd = Quaternion.Euler(0f, slimeYaw, 0f) * Vector3.forward;
                Quaternion driftRot = Quaternion.Euler(0f, slimeYaw, -25f * popIn);

                s.PrimaryTr.position = new Vector3(slimePos.x, groundY + wheelLift, slimePos.z) + scooterFwd * (0.26f * sc);
                s.PrimaryTr.rotation = driftRot;
                s.PrimaryTr.localScale = Vector3.one * (propScale * popIn);
                s.AuxStartPos = s.PrimaryTr.position;

                if (s.Elapsed >= s.NextPuffAt)
                {
                    s.NextPuffAt = s.Elapsed + 0.105f;
                    Vector3 rearWheel = s.PrimaryTr.position - scooterFwd * (0.44f * propScale) + Vector3.up * (0.10f * sc);
                    SpawnPuff(
                        s.Key,
                        EnsureWhiteSmokeMaterial(),
                        rearWheel,
                        -scooterFwd * (1.1f * sc) + Vector3.up * (0.75f * sc) + RandomInsideSphere(0.32f * sc),
                        0.52f,
                        0.16f * sc,
                        0.46f * sc,
                        0.6f * sc);
                }
            }
            else
            {
                // Comedic wipeout spin: scooter skids sideways & tumbles on its side!
                if (!s.StageA)
                {
                    s.StageA = true;
                    float yawRad = s.SlimeTr.eulerAngles.y * Mathf.Deg2Rad;
                    Vector3 skidDir = new Vector3(Mathf.Cos(yawRad), 0f, -Mathf.Sin(yawRad));
                    s.AuxVel = skidDir * (3.2f * sc) + Vector3.up * (1.6f * sc);

                    for (int i = 0; i < 4; i++)
                    {
                        SpawnPuff(
                            s.Key,
                            EnsureWhiteSmokeMaterial(),
                            s.AuxStartPos + Vector3.up * (0.15f * sc),
                            RandomInsideSphere(1.6f * sc) + Vector3.up * (1.2f * sc),
                            0.60f,
                            0.22f * sc,
                            0.62f * sc,
                            0.5f * sc);
                    }
                }

                float wNorm = (u - 0.76f) / 0.24f;
                float shrink = u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f;

                s.AuxVel.y -= 9.8f * sc * dt;
                s.AuxStartPos += s.AuxVel * dt;
                float floorY = groundY + 0.14f * propScale;
                if (s.AuxStartPos.y < floorY)
                {
                    s.AuxStartPos.y = floorY;
                    s.AuxVel.y = 0f;
                    s.AuxVel.x *= Mathf.Exp(-6f * dt);
                    s.AuxVel.z *= Mathf.Exp(-6f * dt);
                }

                s.PrimaryTr.position = s.AuxStartPos;
                s.PrimaryTr.rotation = Quaternion.Euler(18f, s.OriginYaw + wNorm * 620f, 82f);
                s.PrimaryTr.localScale = Vector3.one * (propScale * shrink);
            }
        }

        private static void StepTankSkit(TheaterSession s, float dt, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            Vector3 slimePos = s.SlimeTr.position;
            float groundY = SampleGroundYFallback(slimePos, sc, s.GroundY);
            float tankScale = 1.12f * sc;
            float treadLift = GetGroundLift(_meshMiniTank, tankScale);

            float popIn = Smooth01(u / 0.09f);
            float fadeOut = u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f;
            float env = popIn * fadeOut;

            // Slew tank & barrel smoothly toward camera/target
            Vector3 aimDir = DirTowardViewerOrForward(slimePos, s.SlimeTr);
            float targetYaw = Mathf.Atan2(aimDir.x, aimDir.z) * Mathf.Rad2Deg;
            s.OriginYaw = Mathf.LerpAngle(s.OriginYaw, targetYaw, Mathf.Clamp01(dt * 9.5f));
            Vector3 barrelFwd = Quaternion.Euler(0f, s.OriginYaw, 0f) * Vector3.forward;

            // Fire cannon at u = 0.44 with sharp recoil kick + glowing muzzle flash!
            float recoilBack = 0f;
            float recoilPitch = 0f;
            if (u >= 0.44f)
            {
                if (!s.StageA)
                {
                    s.StageA = true;
                    Vector3 muzzlePos = new Vector3(slimePos.x, groundY + treadLift, slimePos.z)
                                      + barrelFwd * (0.78f * tankScale)
                                      + Vector3.up * (0.42f * tankScale);

                    for (int i = 0; i < 3; i++)
                    {
                        SpawnPuff(
                            s.Key,
                            EnsureExplosionFlashMaterial(),
                            muzzlePos + barrelFwd * (i * 0.14f * sc),
                            barrelFwd * ((2.6f + i * 1.1f) * sc) + RandomInsideSphere(0.45f * sc),
                            0.36f + i * 0.06f,
                            0.26f * sc,
                            0.78f * sc,
                            0.25f * sc);
                    }

                    for (int i = 0; i < 4; i++)
                    {
                        SpawnPuff(
                            s.Key,
                            EnsureWhiteSmokeMaterial(),
                            muzzlePos,
                            barrelFwd * (NextFloat(1.4f, 2.8f) * sc) + Vector3.up * (0.8f * sc) + RandomInsideSphere(0.75f * sc),
                            0.68f,
                            0.20f * sc,
                            0.68f * sc,
                            0.85f * sc);
                    }
                }

                float rT = (u - 0.44f) / 0.24f;
                if (rT < 1f)
                {
                    float kick = Mathf.Exp(-rT * 5.2f) * Mathf.Sin(Mathf.Clamp01(rT * 3.5f) * Mathf.PI * 0.5f);
                    recoilBack = 0.26f * sc * kick;
                    recoilPitch = -9.5f * kick;
                }
            }

            float rumbleY = Mathf.Sin(s.Elapsed * 28f * Mathf.PI * 2f) * 0.008f * sc;
            Vector3 tankPos = new Vector3(slimePos.x, groundY + treadLift + rumbleY, slimePos.z) - barrelFwd * recoilBack;

            s.PrimaryTr.position = tankPos;
            s.PrimaryTr.rotation = Quaternion.Euler(recoilPitch, s.OriginYaw, 0f);
            s.PrimaryTr.localScale = Vector3.one * (tankScale * env);
        }

        private static void StepHelmSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float riseIn = Smooth01(u / 0.10f);
            float sinkOut = u > 0.88f ? 1f - Smooth01((u - 0.88f) / 0.12f) : 1f;
            float env = riseIn * sinkOut;

            Vector3 slimePos = s.SlimeTr.position;
            float slimeYaw = s.SlimeTr.eulerAngles.y;
            Quaternion yawRot = Quaternion.Euler(0f, slimeYaw, 0f);
            Vector3 fwd = yawRot * Vector3.forward;

            // Rise right in front of the slime and spin rapidly back and forth (+-540 deg) around local Z!
            Vector3 helmPos = slimePos + fwd * (0.58f * sc) + Vector3.up * ((0.18f + 0.36f * env) * sc);
            float spinAngle = Mathf.Sin(s.Elapsed * 1.35f * Mathf.PI * 2f) * 540f;

            s.PrimaryTr.position = helmPos;
            s.PrimaryTr.rotation = yawRot * Quaternion.Euler(0f, 0f, spinAngle);
            s.PrimaryTr.localScale = Vector3.one * (0.94f * sc * env);
        }

        private static void StepBonkSkit(TheaterSession s, float u)
        {
            float sc = s.SlimeScale;
            Vector3 slimePos = s.SlimeTr.position;
            Vector3 fwd = DirTowardViewerOrForward(slimePos, s.SlimeTr);
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x).normalized;

            // Hammer grip positioned beside/behind so +X swing brings the barrel head directly onto her crown!
            if (s.PrimaryTr != null)
            {
                Vector3 swingForward = (-right * 0.82f - fwd * 0.57f).normalized;
                Quaternion gripBaseRot = Quaternion.LookRotation(swingForward, Vector3.up);
                Vector3 gripPos = slimePos - swingForward * (0.92f * sc) + Vector3.up * (0.34f * sc);

                float hammerAngleX;
                float hammerVis;

                if (u < 0.28f)
                {
                    // Cock back to -75 degrees
                    float w = Smooth01(u / 0.28f);
                    hammerAngleX = Mathf.Lerp(-20f, -75f, w);
                    hammerVis = Smooth01(u / 0.08f);
                }
                else if (u < 0.36f)
                {
                    // Whip slam *BONK!* down onto her head (+78 deg)
                    float slam = (u - 0.28f) / 0.08f;
                    slam = slam * slam;
                    hammerAngleX = Mathf.Lerp(-75f, 78f, slam);
                    hammerVis = 1f;
                }
                else if (u < 0.62f)
                {
                    if (!s.StageA)
                    {
                        s.StageA = true;
                        for (int i = 0; i < 4; i++)
                        {
                            SpawnPuff(
                                s.Key,
                                EnsureWhiteSmokeMaterial(),
                                slimePos + Vector3.up * (0.42f * sc) + RandomInsideSphere(0.18f * sc),
                                RandomInsideSphere(1.5f * sc) + Vector3.up * (0.9f * sc),
                                0.45f,
                                0.18f * sc,
                                0.50f * sc,
                                0.4f * sc);
                        }
                    }

                    // Squeaky mallet recoil bounce & fade out
                    float rec = (u - 0.36f) / 0.26f;
                    hammerAngleX = 78f - Mathf.Sin(Mathf.Min(1f, rec * 1.4f) * Mathf.PI) * 28f;
                    hammerVis = 1f - Smooth01(Mathf.Max(0f, (u - 0.46f) / 0.16f));
                }
                else
                {
                    hammerAngleX = 55f;
                    hammerVis = 0f;
                }

                s.PrimaryTr.position = gripPos;
                s.PrimaryTr.rotation = gripBaseRot * Quaternion.Euler(hammerAngleX, 0f, 0f);
                s.PrimaryTr.localScale = Vector3.one * (0.96f * sc * hammerVis);
            }

            // 3 orbiting golden 3D stars above her flattened pancake crown after impact (u = 0.35 .. 0.96)
            if (s.ExtraTrs != null)
            {
                float starVis = 0f;
                if (u >= 0.35f)
                {
                    float sIn = Smooth01((u - 0.35f) / 0.06f);
                    float sOut = u > 0.85f ? 1f - Smooth01((u - 0.85f) / 0.15f) : 1f;
                    starVis = sIn * sOut;
                }

                float crownHeight = u < 0.78f ? 0.52f * sc : 0.96f * sc;
                Vector3 haloCenter = slimePos + Vector3.up * crownHeight;

                for (int i = 0; i < s.ExtraTrs.Length; i++)
                {
                    Transform st = s.ExtraTrs[i];
                    if (st == null) continue;

                    if (starVis <= 0.001f)
                    {
                        st.localScale = Vector3.zero;
                        continue;
                    }

                    float orbitAng = s.Elapsed * 5.4f + i * (Mathf.PI * 2f / 3f);
                    float orbitR = 0.46f * sc;
                    Vector3 offset = new Vector3(
                        Mathf.Cos(orbitAng) * orbitR,
                        Mathf.Sin(orbitAng * 2f) * (0.055f * sc),
                        Mathf.Sin(orbitAng) * orbitR);

                    st.position = haloCenter + offset;
                    st.rotation = Quaternion.Euler(18f, s.Elapsed * 320f + i * 120f, 15f);
                    st.localScale = Vector3.one * (0.155f * sc * starVis);
                }
            }
        }

        private static void StepUfoSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            Vector3 slimePos = s.SlimeTr.position;
            float groundY = SampleGroundYFallback(slimePos, sc, s.GroundY);

            float flyIn = Smooth01(u / 0.11f);
            float flyOut = u > 0.88f ? 1f - Smooth01((u - 0.88f) / 0.12f) : 1f;
            float saucerVis = flyIn * flyOut;

            // Hover >= 3.30m above ground (and >= 1.95m above slime pivot) so ahoge & curls have a ~0.85m beam gap
            float hoverBob = Mathf.Sin(s.Elapsed * 2.1f * Mathf.PI * 2f) * (0.06f * sc);
            float extraAscent = (1f - saucerVis) * (2.2f * sc);
            float baseSaucerY = Mathf.Max(groundY + 3.30f * sc, slimePos.y + 1.95f * sc);
            Vector3 saucerPos = new Vector3(slimePos.x, baseSaucerY + hoverBob + extraAscent, slimePos.z);

            float tiltX = Mathf.Sin(s.Elapsed * 1.4f * Mathf.PI * 2f) * 5.5f;
            float tiltZ = Mathf.Cos(s.Elapsed * 1.4f * Mathf.PI * 2f) * 5.5f;
            s.PrimaryTr.position = saucerPos;
            s.PrimaryTr.rotation = Quaternion.Euler(tiltX, s.Elapsed * 185f, tiltZ);
            s.PrimaryTr.localScale = Vector3.one * (0.98f * sc * saucerVis);

            if (s.SecondaryTr != null)
            {
                float beamOn = Smooth01((u - 0.08f) / 0.08f) * (u > 0.83f ? 1f - Smooth01((u - 0.83f) / 0.09f) : 1f);
                if (beamOn <= 0.001f)
                {
                    s.SecondaryTr.localScale = Vector3.zero;
                }
                else
                {
                    float saucerBottomOffset = _meshUfoSaucer != null ? _meshUfoSaucer.bounds.min.y * (0.98f * sc) : -0.14f * sc;
                    Vector3 beamApex = saucerPos + Vector3.up * (saucerBottomOffset + 0.05f * sc);
                    float distToGround = Mathf.Max(0.5f, beamApex.y - groundY);
                    float pulseW = 1f + 0.08f * Mathf.Sin(s.Elapsed * 6.5f * Mathf.PI * 2f);

                    s.SecondaryTr.position = beamApex;
                    s.SecondaryTr.rotation = Quaternion.Euler(0f, -s.Elapsed * 95f, 0f);
                    // prop_ufo_beam spans y = 0 down to y = -2.2m
                    s.SecondaryTr.localScale = new Vector3(
                        0.95f * sc * pulseW * beamOn,
                        distToGround / 2.2f,
                        0.95f * sc * pulseW * beamOn);
                }
            }
        }

        private static void StepSaxSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float env = Smooth01(u / 0.10f) * (u > 0.88f ? 1f - Smooth01((u - 0.88f) / 0.12f) : 1f);

            Vector3 slimePos = s.SlimeTr.position;
            float slimeYaw = s.SlimeTr.eulerAngles.y;
            Quaternion yawRot = Quaternion.Euler(0f, slimeYaw, 0f);

            float sway = Mathf.Sin(s.Elapsed * 2.1f * Mathf.PI * 2f);
            float bob = Mathf.Sin(s.Elapsed * 4.2f * Mathf.PI * 2f);

            Vector3 localOff = new Vector3(0.48f * sc, (0.54f + 0.07f * bob) * sc, 0.40f * sc);
            s.PrimaryTr.position = slimePos + yawRot * localOff;
            s.PrimaryTr.rotation = yawRot * Quaternion.Euler(-12f + 9f * bob, 18f + 12f * sway, -14f * sway);
            s.PrimaryTr.localScale = Vector3.one * (0.92f * sc * env);

            // Rising romantic 3D hearts & notes spiraling gently around the saxophone solo!
            if (s.ExtraTrs != null)
            {
                Camera cam = Camera.main;
                for (int i = 0; i < s.ExtraTrs.Length; i++)
                {
                    Transform et = s.ExtraTrs[i];
                    if (et == null) continue;

                    float cycle = (s.Elapsed * 0.65f + i * 0.25f);
                    float frac = cycle - Mathf.Floor(cycle);
                    float pEnv = Mathf.Sin(frac * Mathf.PI) * env;

                    float ang = s.Elapsed * 2.0f + i * (Mathf.PI * 0.5f);
                    float rad = (0.48f + 0.20f * frac) * sc;
                    Vector3 auraPos = slimePos + new Vector3(
                        Mathf.Cos(ang) * rad,
                        (0.45f + 1.05f * frac) * sc,
                        Mathf.Sin(ang) * rad);

                    et.position = auraPos;
                    if (cam != null)
                    {
                        Vector3 toCam = cam.transform.position - auraPos;
                        toCam.y = 0f;
                        if (toCam.sqrMagnitude > 1e-4f)
                            et.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, Mathf.Sin(s.Elapsed * 4f + i) * 16f);
                    }
                    et.localScale = Vector3.one * (0.68f * sc * pEnv);
                }
            }
        }

        private static void StepJoJoSkit(TheaterSession s, float u)
        {
            if (s.ExtraTrs == null) return;

            float sc = s.SlimeScale;
            float env = Smooth01(u / 0.09f) * (u > 0.88f ? 1f - Smooth01((u - 0.88f) / 0.12f) : 1f);
            Vector3 slimePos = s.SlimeTr.position;

            Camera cam = Camera.main;
            Vector3 camRight = cam != null ? cam.transform.right : s.RightDir;
            camRight.y = 0f;
            if (camRight.sqrMagnitude < 1e-4f) camRight = Vector3.right;
            else camRight.Normalize();

            Vector3 camFwd = cam != null ? cam.transform.forward : -s.ForwardDir;
            camFwd.y = 0f;
            if (camFwd.sqrMagnitude < 1e-4f) camFwd = Vector3.forward;
            else camFwd.Normalize();

            // 4 beveled 3D katakana ゴ glyphs rising & vibrating menacingly around her silhouette!
            for (int i = 0; i < s.ExtraTrs.Length; i++)
            {
                Transform gt = s.ExtraTrs[i];
                if (gt == null) continue;

                float cycle = s.Elapsed * 0.58f + i * 0.25f;
                float frac = cycle - Mathf.Floor(cycle);
                float gEnv = Mathf.Sin(frac * Mathf.PI) * env;

                float sideX;
                float baseY;
                float depthZ;
                switch (i)
                {
                    case 0: sideX = -0.68f; baseY = 0.35f; depthZ = 0.12f; break;
                    case 1: sideX = 0.66f; baseY = 0.45f; depthZ = -0.10f; break;
                    case 2: sideX = -0.50f; baseY = 0.78f; depthZ = -0.14f; break;
                    default: sideX = 0.54f; baseY = 0.86f; depthZ = 0.14f; break;
                }

                // High-frequency 28 Hz anime menacing rumble jitter
                float jx = Mathf.Sin(s.Elapsed * 28f * Mathf.PI * 2f + i * 1.9f) * 0.024f * sc;
                float jy = Mathf.Cos(s.Elapsed * 31f * Mathf.PI * 2f + i * 2.7f) * 0.022f * sc;

                Vector3 pos = slimePos
                            + camRight * (sideX * sc + jx)
                            + Vector3.up * ((baseY + 0.58f * frac) * sc + jy)
                            + camFwd * (depthZ * sc);

                gt.position = pos;
                Quaternion faceCam = Quaternion.LookRotation(camFwd, Vector3.up);
                float tilt = (i % 2 == 0 ? -12f : 12f) + Mathf.Sin(s.Elapsed * 24f + i) * 4f;
                gt.rotation = faceCam * Quaternion.Euler(0f, 0f, tilt);
                gt.localScale = Vector3.one * (0.86f * sc * gEnv);
            }
        }

        private static void StepAlarmSkit(TheaterSession s, float dt, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float clockScale = 0.92f * sc;
            float clockLift = GetGroundLift(_meshAlarmClock, clockScale);

            if (!s.StageB)
            {
                s.StageB = true;
                Vector3 place = s.SlimeTr.position + s.ForwardDir * (0.66f * sc) + s.RightDir * (0.24f * sc);
                place.y = SampleGroundYFallback(place, sc, s.GroundY) + clockLift;
                s.AuxStartPos = place;
            }

            if (u < 0.56f)
            {
                // Frantically vibrating twin-bell alarm clock beside her!
                float popIn = Smooth01(u / 0.08f);
                float ring = Mathf.Sin(s.Elapsed * 38f * Mathf.PI * 2f);
                float rattleBounce = Mathf.Abs(ring) * 0.065f * sc;

                s.PrimaryTr.position = s.AuxStartPos + Vector3.up * rattleBounce;
                s.PrimaryTr.rotation = Quaternion.Euler(ring * 8f, s.OriginYaw + 180f + ring * 10f, ring * 18f);
                s.PrimaryTr.localScale = Vector3.one * (clockScale * popIn);
            }
            else
            {
                // *PUNT!* Launched flying away in a high ballistic spinning arc!
                if (!s.StageA)
                {
                    s.StageA = true;
                    Vector3 puntDir = (s.ForwardDir * 0.85f + s.RightDir * 0.52f).normalized;
                    s.AuxVel = puntDir * (8.6f * sc) + Vector3.up * (6.8f * sc);
                    s.AuxSpin = new Vector3(760f, 520f, -940f);

                    for (int i = 0; i < 4; i++)
                    {
                        SpawnPuff(
                            s.Key,
                            EnsureWhiteSmokeMaterial(),
                            s.AuxStartPos + Vector3.up * (0.18f * sc),
                            puntDir * (2.2f * sc) + RandomInsideSphere(1.2f * sc),
                            0.45f,
                            0.18f * sc,
                            0.48f * sc,
                            0.4f * sc);
                    }
                }

                s.AuxVel.y -= 13.5f * sc * dt;
                s.AuxStartPos += s.AuxVel * dt;
                float fadeOut = u > 0.88f ? 1f - Smooth01((u - 0.88f) / 0.12f) : 1f;

                s.PrimaryTr.position = s.AuxStartPos;
                s.PrimaryTr.Rotate(s.AuxSpin * dt, Space.Self);
                s.PrimaryTr.localScale = Vector3.one * (clockScale * fadeOut);
            }
        }

        private static void StepMetalPipeSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float pipeScale = 1.08f * sc;
            float pipeRadius = 0.092f * pipeScale;
            const float clangU = 0.22f;

            if (!s.StageB)
            {
                s.StageB = true;
                Vector3 dropSpot = s.SlimeTr.position + s.RightDir * (0.88f * sc) + s.ForwardDir * (0.22f * sc);
                dropSpot.y = SampleGroundYFallback(dropSpot, sc, s.GroundY) + pipeRadius;
                s.AuxStartPos = dropSpot;
            }

            float fadeOut = u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f;

            if (u < clangU)
            {
                // Fast accelerating drop from +4.6m directly beside the slime!
                float p = Mathf.Clamp01(u / clangU);
                float fallH = (1f - p * p) * (4.60f * sc);
                float popIn = Smooth01(u / 0.04f);

                s.PrimaryTr.position = s.AuxStartPos + Vector3.up * fallH;
                s.PrimaryTr.rotation = Quaternion.Euler(14f * p, s.OriginYaw + 22f, -18f + 36f * p);
                s.PrimaryTr.localScale = Vector3.one * (pipeScale * popIn);
            }
            else
            {
                // *CLANG!!* Dramatic damped +/-28 deg metallic bounce & clatter on the ground!
                if (!s.StageA)
                {
                    s.StageA = true;
                    for (int i = 0; i < 4; i++)
                    {
                        SpawnPuff(
                            s.Key,
                            EnsureWhiteSmokeMaterial(),
                            s.AuxStartPos + RandomInsideSphere(0.18f * sc),
                            RandomInsideSphere(1.8f * sc) + Vector3.up * (1.1f * sc),
                            0.42f,
                            0.16f * sc,
                            0.46f * sc,
                            0.4f * sc);
                    }
                }

                float bT = (u - clangU) / Mathf.Max(0.05f, 1f - clangU);
                float damp = Mathf.Exp(-bT * 3.8f);
                float bounceH = Mathf.Abs(Mathf.Sin(bT * Mathf.PI * 3.6f)) * (0.82f * sc) * damp;
                float clangTiltZ = Mathf.Sin(bT * Mathf.PI * 7.2f) * 28f * damp;
                float clangTiltX = Mathf.Cos(bT * Mathf.PI * 5.4f) * 14f * damp;
                float spinYaw = s.OriginYaw + 22f + (1f - damp) * 58f;

                s.PrimaryTr.position = s.AuxStartPos + Vector3.up * bounceH;
                s.PrimaryTr.rotation = Quaternion.Euler(clangTiltX, spinYaw, clangTiltZ);
                s.PrimaryTr.localScale = Vector3.one * (pipeScale * fadeOut);
            }
        }

        private static void StepZaWarudoSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            Vector3 slimePos = s.SlimeTr.position;
            Vector3 fwd = DirTowardViewerOrForward(slimePos, s.SlimeTr);

            float popIn = Smooth01(u / 0.08f);
            float fadeOut = u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f;
            float env = popIn * fadeOut;

            // Golden Roman clock gear halo + 3 inward throwing daggers framed cleanly behind her elevated silhouette!
            float shockPulse = 0f;
            if (u >= 0.16f && u < 0.30f)
            {
                float sp = (u - 0.16f) / 0.14f;
                shockPulse = Mathf.Sin(sp * Mathf.PI) * 0.24f;
            }

            float dialRoll;
            if (u < 0.18f)
            {
                dialRoll = (u / 0.18f) * 240f;
            }
            else if (u < 0.78f)
            {
                // Time-stop window: crisp stepped second-hand ticks + eerie suspended pulse!
                float fNorm = (u - 0.18f) / 0.60f;
                float steppedTick = Mathf.Floor(fNorm * 6f) * 15f;
                float tickSnap = Mathf.Sin(s.Elapsed * 24f) * 0.8f;
                dialRoll = 240f + steppedTick + tickSnap;
            }
            else
            {
                float rNorm = (u - 0.78f) / 0.22f;
                dialRoll = 330f + rNorm * rNorm * 320f;
            }

            Vector3 haloPos = slimePos - fwd * (0.64f * sc) + Vector3.up * (0.10f * sc);
            Quaternion faceViewer = Quaternion.LookRotation(fwd, Vector3.up);

            s.PrimaryTr.position = haloPos;
            s.PrimaryTr.rotation = faceViewer * Quaternion.Euler(0f, 0f, dialRoll);
            s.PrimaryTr.localScale = Vector3.one * ((1.36f + shockPulse) * sc * env);
        }

        private static void StepTitanSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            Vector3 slimePos = s.SlimeTr.position;
            float groundY = SampleGroundYFallback(slimePos, sc, s.GroundY);

            // Initial golden anime lightning strike + Colossal Titan steam explosion!
            if (!s.StageA)
            {
                s.StageA = true;
                s.NextPuffAt = 0.10f;

                Material flashMat = EnsureExplosionFlashMaterial();
                Material steamMat = EnsureWhiteSmokeMaterial();
                for (int i = 0; i < 6; i++)
                {
                    float ang = (i / 6f) * Mathf.PI * 2f;
                    Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    if (Vector3.Dot(radial, s.ForwardDir) > 0.20f)
                        radial = -radial;
                    SpawnPuff(
                        s.Key,
                        (i & 1) == 0 ? flashMat : steamMat,
                        new Vector3(slimePos.x, groundY + 0.30f * sc, slimePos.z) + radial * (0.38f * sc),
                        radial * (2.4f * sc) + Vector3.up * (2.2f * sc),
                        0.62f,
                        0.28f * sc,
                        0.82f * sc,
                        1.2f * sc);
                }
            }

            // Bolt strikes down into ground behind/beside her crown (u = 0..0.52), flickering electrically!
            Vector3 boltBase = new Vector3(slimePos.x, groundY + 0.10f * sc, slimePos.z)
                             - s.ForwardDir * (0.38f * sc)
                             + s.RightDir * (0.32f * sc);

            float boltVis = u < 0.52f ? (1f - Smooth01(Mathf.Max(0f, (u - 0.36f) / 0.16f))) : 0f;
            float flicker = 0.85f + 0.30f * Mathf.Abs(Mathf.Sin(s.Elapsed * 34f * Mathf.PI));
            s.PrimaryTr.position = boltBase;
            s.PrimaryTr.rotation = Quaternion.Euler(0f, s.OriginYaw + Mathf.Sin(s.Elapsed * 22f) * 8f, 0f);
            s.PrimaryTr.localScale = new Vector3(
                1.18f * sc * flicker * boltVis,
                1.42f * sc * boltVis,
                1.18f * sc * flicker * boltVis);

            // Continuous billowing Colossal Titan steam clouds behind/beside her 1.42x roaring silhouette!
            if (u < 0.88f && s.Elapsed >= s.NextPuffAt)
            {
                s.NextPuffAt = s.Elapsed + 0.14f;
                float ang = NextFloat(0f, Mathf.PI * 2f);
                Vector3 ringDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                if (Vector3.Dot(ringDir, s.ForwardDir) > 0.20f)
                    ringDir = -ringDir;
                Vector3 ring = ringDir * (0.72f * sc);
                SpawnPuff(
                    s.Key,
                    EnsureWhiteSmokeMaterial(),
                    new Vector3(slimePos.x, groundY + 0.24f * sc, slimePos.z) + ring,
                    ring * 1.1f + Vector3.up * (1.85f * sc),
                    0.78f,
                    0.26f * sc,
                    0.76f * sc,
                    1.4f * sc);
            }
        }

        private static void StepNukeSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float caseScale = 1.08f * sc;
            float caseLift = GetGroundLift(_meshNukeBriefcase, caseScale);
            const float pressU = 0.38f;

            if (!s.StageB)
            {
                s.StageB = true;
                Vector3 caseSpot = s.OriginPos + s.ForwardDir * (0.78f * sc) - s.RightDir * (0.42f * sc);
                caseSpot.y = SampleGroundYFallback(caseSpot, sc, s.GroundY) + caseLift;
                s.AuxStartPos = caseSpot;
            }

            float popIn = Smooth01(u / 0.08f);
            float fadeOut = u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f;
            float env = popIn * fadeOut;

            float slamSquash = 0f;
            if (u >= pressU && u < pressU + 0.14f)
            {
                slamSquash = Mathf.Sin(((u - pressU) / 0.14f) * Mathf.PI) * 0.16f;
            }

            s.PrimaryTr.position = s.AuxStartPos;
            s.PrimaryTr.rotation = Quaternion.Euler(0f, s.OriginYaw - 22f, 0f);
            s.PrimaryTr.localScale = new Vector3(
                caseScale * (1f + slamSquash * 0.5f) * env,
                caseScale * (1f - slamSquash) * env,
                caseScale * (1f + slamSquash * 0.5f) * env);

            // Multi-stage rising mushroom cloud pillar beside the open briefcase & slime after button press!
            if (u >= pressU)
            {
                Vector3 mushroomBase = s.OriginPos + s.RightDir * (1.15f * sc) - s.ForwardDir * (0.15f * sc);
                mushroomBase.y = s.AuxStartPos.y;
                if (!s.StageA)
                {
                    s.StageA = true;
                    s.NextPuffAt = s.Elapsed + 0.15f;

                    Material flashMat = EnsureExplosionFlashMaterial();
                    Material darkMat = EnsureDarkSmokeMaterial();
                    Material whiteMat = EnsureWhiteSmokeMaterial();

                    // Ground shockwave ring
                    for (int i = 0; i < 6; i++)
                    {
                        float ang = (i / 6f) * Mathf.PI * 2f;
                        Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                        SpawnPuff(
                            s.Key,
                            whiteMat,
                            mushroomBase + Vector3.up * (0.12f * sc) + radial * (0.18f * sc),
                            radial * (2.6f * sc) + Vector3.up * (0.35f * sc),
                            0.72f,
                            0.24f * sc,
                            0.64f * sc,
                            0.2f * sc);
                    }

                    // Rising glowing mushroom stem
                    for (int i = 0; i < 4; i++)
                    {
                        SpawnPuff(
                            s.Key,
                            flashMat,
                            mushroomBase + Vector3.up * ((0.25f + i * 0.35f) * sc),
                            Vector3.up * ((1.8f + i * 0.45f) * sc) + RandomInsideSphere(0.22f * sc),
                            0.95f,
                            0.26f * sc,
                            0.62f * sc,
                            1.1f * sc);
                    }

                    // Expanding mushroom cap crown
                    for (int i = 0; i < 7; i++)
                    {
                        float ang = (i / 7f) * Mathf.PI * 2f;
                        Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                        SpawnPuff(
                            s.Key,
                            (i & 1) == 0 ? flashMat : darkMat,
                            mushroomBase + Vector3.up * (1.55f * sc) + radial * (0.24f * sc),
                            radial * (1.25f * sc) + Vector3.up * (1.55f * sc),
                            1.15f,
                            0.32f * sc,
                            0.88f * sc,
                            0.85f * sc);
                    }
                }

                if (u < 0.86f && s.Elapsed >= s.NextPuffAt)
                {
                    s.NextPuffAt = s.Elapsed + 0.18f;
                    SpawnPuff(
                        s.Key,
                        EnsureDarkSmokeMaterial(),
                        mushroomBase + Vector3.up * (0.45f * sc) + RandomInsideSphere(0.16f * sc),
                        Vector3.up * (2.15f * sc) + RandomInsideSphere(0.45f * sc),
                        0.92f,
                        0.24f * sc,
                        0.72f * sc,
                        1.0f * sc);
                }
            }
        }

        private static void StepSirenSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float env = Smooth01(u / 0.08f) * (u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f);
            Vector3 slimePos = s.SlimeTr.position;
            Quaternion slimeRot = s.SlimeTr.rotation;
            float headSy = Mathf.Clamp(s.SlimeTr.localScale.y / Mathf.Max(0.25f, sc), 0.55f, 1.45f);

            float flashPulse = 1f + 0.09f * Mathf.Abs(Mathf.Sin(s.Elapsed * 8.5f * Mathf.PI));
            s.PrimaryTr.position = slimePos + slimeRot * new Vector3(0f, 0.48f * sc * headSy, 0f);
            s.PrimaryTr.rotation = slimeRot * Quaternion.Euler(0f, s.Elapsed * 760f, 0f);
            s.PrimaryTr.localScale = Vector3.one * (1.06f * sc * flashPulse * env);
        }

        private static void StepYippeeSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float env = Smooth01(u / 0.07f) * (u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f);
            Vector3 slimePos = s.SlimeTr.position;
            Quaternion slimeRot = s.SlimeTr.rotation;
            float headSy = Mathf.Clamp(s.SlimeTr.localScale.y / Mathf.Max(0.25f, sc), 0.55f, 1.45f);

            // Jaunty candy-striped party hat perched cleanly on her crown!
            s.PrimaryTr.position = slimePos + slimeRot * new Vector3(0.06f * sc, 0.46f * sc * headSy, 0.03f * sc);
            s.PrimaryTr.rotation = slimeRot * Quaternion.Euler(4f, 0f, -11f);
            s.PrimaryTr.localScale = Vector3.one * (0.98f * sc * env);

            // Joyful 3D confetti fountain bursting outward & fluttering around her!
            if (s.ExtraTrs != null)
            {
                for (int i = 0; i < s.ExtraTrs.Length; i++)
                {
                    Transform ct = s.ExtraTrs[i];
                    if (ct == null) continue;

                    float cycle = s.Elapsed * 1.15f + i * (1f / 6f);
                    float frac = cycle - Mathf.Floor(cycle);
                    float cEnv = Mathf.Sin(frac * Mathf.PI) * env;

                    float ang = i * (Mathf.PI * 2f / 6f) + Mathf.Floor(cycle) * 0.85f;
                    float rad = (0.36f + 0.78f * frac) * sc;
                    float arcY = (0.24f + 1.35f * frac - 1.15f * frac * frac) * sc;

                    ct.position = slimePos + new Vector3(Mathf.Cos(ang) * rad, arcY, Mathf.Sin(ang) * rad);
                    ct.rotation = Quaternion.Euler(s.Elapsed * 280f + i * 60f, s.Elapsed * 360f + i * 95f, frac * 180f);
                    float baseSize = (i % 3) == 1 ? 0.58f : 0.17f;
                    ct.localScale = Vector3.one * (baseSize * sc * cEnv);
                }
            }
        }

        private static void StepWingsSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float env = Smooth01(u / 0.09f) * (u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f);
            Vector3 slimePos = s.SlimeTr.position;
            Quaternion slimeRot = s.SlimeTr.rotation;
            float headSy = Mathf.Clamp(s.SlimeTr.localScale.y / Mathf.Max(0.25f, sc), 0.65f, 1.40f);

            // Magical-girl butterfly wings mounted neatly on her back (-Z local), fluttering gracefully at 7.5 Hz!
            float flap = Mathf.Sin(s.Elapsed * 7.5f * Mathf.PI * 2f);
            float wingBase = 1.04f * sc * env;

            s.PrimaryTr.position = slimePos + slimeRot * new Vector3(0f, 0.08f * sc * headSy, -0.48f * sc);
            s.PrimaryTr.rotation = slimeRot * Quaternion.Euler(-8f + 10f * flap, 0f, 0f);
            s.PrimaryTr.localScale = new Vector3(
                wingBase * (1f - 0.15f * flap),
                wingBase * (1f + 0.05f * flap),
                wingBase * (1f + 0.25f * flap));

            // Sparkling 3D hearts & notes trailing around her magical spiral ascent!
            if (s.ExtraTrs != null)
            {
                Camera cam = Camera.main;
                for (int i = 0; i < s.ExtraTrs.Length; i++)
                {
                    Transform et = s.ExtraTrs[i];
                    if (et == null) continue;

                    float cycle = s.Elapsed * 0.80f + i * 0.25f;
                    float frac = cycle - Mathf.Floor(cycle);
                    float pEnv = Mathf.Sin(frac * Mathf.PI) * env;

                    float ang = -s.Elapsed * 2.8f + i * (Mathf.PI * 0.5f);
                    float rad = (0.68f + 0.22f * frac) * sc;
                    Vector3 auraPos = slimePos + new Vector3(
                        Mathf.Cos(ang) * rad,
                        (-0.12f + 0.92f * frac) * sc,
                        Mathf.Sin(ang) * rad);

                    et.position = auraPos;
                    if (cam != null)
                    {
                        Vector3 toCam = cam.transform.position - auraPos;
                        toCam.y = 0f;
                        if (toCam.sqrMagnitude > 1e-4f)
                            et.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
                    }
                    et.localScale = Vector3.one * (0.64f * sc * pEnv);
                }
            }
        }

        private static void StepPacifierSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float env = Smooth01(u / 0.08f) * (u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f);
            Vector3 slimePos = s.SlimeTr.position;
            Quaternion slimeRot = s.SlimeTr.rotation;
            float headSy = Mathf.Clamp(s.SlimeTr.localScale.y / Mathf.Max(0.25f, sc), 0.65f, 1.40f);
            float headSxz = Mathf.Clamp(s.SlimeTr.localScale.x / Mathf.Max(0.25f, sc), 0.65f, 1.40f);

            // Oversized baby pacifier mounted bullseye on her mouth (-0.04m Y, +0.50m Z from sphere center), pulsing at 4.8 Hz!
            float suckle = Mathf.Sin(s.Elapsed * 4.8f * Mathf.PI * 2f);
            float pacScale = 0.86f * sc * (1f + 0.11f * suckle) * env;

            s.PrimaryTr.position = slimePos + slimeRot * new Vector3(0f, -0.04f * sc * headSy, (0.50f - 0.025f * suckle) * sc * headSxz);
            s.PrimaryTr.rotation = slimeRot * Quaternion.Euler(7f * suckle, 0f, Mathf.Sin(s.Elapsed * 9.6f) * 5f);
            s.PrimaryTr.localScale = Vector3.one * pacScale;
        }

        private static void StepBoomboxSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float boxScale = 1.08f * sc;
            float boxLift = GetGroundLift(_meshBoombox, boxScale);

            if (!s.StageB)
            {
                s.StageB = true;
                Vector3 boxSpot = s.OriginPos + s.RightDir * (1.25f * sc) + s.ForwardDir * (0.12f * sc);
                boxSpot.y = SampleGroundYFallback(boxSpot, sc, s.GroundY) + boxLift;
                s.AuxStartPos = boxSpot;
            }

            float dropIn = u < 0.09f ? (1f - Smooth01(u / 0.09f)) * (0.95f * sc) : 0f;
            float popIn = Smooth01(u / 0.07f);
            float fadeOut = u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f;
            float env = popIn * fadeOut;

            // Pumping 135 BPM (2.25 Hz) stereo woofer bounce!
            const float beatHz = 2.25f;
            float beatWave = Mathf.Abs(Mathf.Sin(s.Elapsed * beatHz * Mathf.PI));
            float rockSide = Mathf.Sin(s.Elapsed * beatHz * Mathf.PI) * 6.5f;

            s.PrimaryTr.position = s.AuxStartPos + Vector3.up * (dropIn + 0.045f * sc * beatWave);
            s.PrimaryTr.rotation = Quaternion.Euler(-4f * beatWave, s.OriginYaw - 20f, rockSide);
            s.PrimaryTr.localScale = new Vector3(
                boxScale * (1f + 0.13f * beatWave) * env,
                boxScale * (1f - 0.10f * beatWave) * env,
                boxScale * (1f + 0.13f * beatWave) * env);

            // 3D musical bass notes blasting outward from the dual woofers!
            if (s.ExtraTrs != null)
            {
                Camera cam = Camera.main;
                Vector3 boxFwd = Quaternion.Euler(0f, s.OriginYaw - 20f, 0f) * Vector3.forward;
                Vector3 boxRight = new Vector3(boxFwd.z, 0f, -boxFwd.x);

                for (int i = 0; i < s.ExtraTrs.Length; i++)
                {
                    Transform nt = s.ExtraTrs[i];
                    if (nt == null) continue;

                    float cycle = s.Elapsed * 1.12f + i * 0.25f;
                    float frac = cycle - Mathf.Floor(cycle);
                    float nEnv = Mathf.Sin(frac * Mathf.PI) * env;
                    float side = (i & 1) == 0 ? -0.26f : 0.26f;

                    Vector3 notePos = s.AuxStartPos
                                    + boxRight * ((side + side * 0.9f * frac) * sc)
                                    + boxFwd * ((0.18f + 0.55f * frac) * sc)
                                    + Vector3.up * ((0.36f + 0.88f * frac) * sc);

                    nt.position = notePos;
                    if (cam != null)
                    {
                        Vector3 toCam = cam.transform.position - notePos;
                        toCam.y = 0f;
                        if (toCam.sqrMagnitude > 1e-4f)
                            nt.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, Mathf.Sin(s.Elapsed * 6f + i) * 18f);
                    }
                    nt.localScale = Vector3.one * (0.66f * sc * nEnv);
                }
            }
        }

        private static void StepRaincloudSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            Vector3 slimePos = s.SlimeTr.position;
            float groundY = SampleGroundYFallback(slimePos, sc, s.GroundY);

            float env = Smooth01(u / 0.10f) * (u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f);
            float cloudBob = Mathf.Sin(s.Elapsed * 1.6f * Mathf.PI * 2f) * (0.055f * sc);
            float rumbleX = Mathf.Sin(s.Elapsed * 19f) * (0.015f * sc);
            float cloudY = Mathf.Max(groundY + 2.25f * sc, slimePos.y + 1.85f * sc) + cloudBob;

            Vector3 cloudPos = new Vector3(slimePos.x + rumbleX, cloudY, slimePos.z);
            s.PrimaryTr.position = cloudPos;
            s.PrimaryTr.rotation = Quaternion.Euler(0f, s.OriginYaw + Mathf.Sin(s.Elapsed * 0.9f) * 14f, Mathf.Sin(s.Elapsed * 2.2f) * 4f);
            s.PrimaryTr.localScale = Vector3.one * (1.08f * sc * env);

            // Falling glossy blue 3D tsundere_prop_sweat raindrops showering onto the melted puddle slime!
            if (s.ExtraTrs != null)
            {
                float topY = cloudY - 0.28f * sc;
                float botY = groundY + 0.12f * sc;
                float spanY = Mathf.Max(0.4f, topY - botY);

                for (int i = 0; i < s.ExtraTrs.Length; i++)
                {
                    Transform dtTr = s.ExtraTrs[i];
                    if (dtTr == null) continue;

                    float cycle = s.Elapsed * 1.65f + i * (1f / 6f);
                    float frac = cycle - Mathf.Floor(cycle);
                    float dEnv = Mathf.Sin(frac * Mathf.PI) * env;

                    float ang = i * (Mathf.PI * 2f / 6f) + 0.4f;
                    float rad = ((i & 1) == 0 ? 0.22f : 0.38f) * sc;
                    Vector3 dropPos = new Vector3(
                        slimePos.x + Mathf.Cos(ang) * rad,
                        Mathf.Lerp(topY, botY, frac),
                        slimePos.z + Mathf.Sin(ang) * rad);

                    dtTr.position = dropPos;
                    dtTr.rotation = Quaternion.Euler(0f, s.OriginYaw, 0f);
                    dtTr.localScale = new Vector3(0.42f, 0.62f, 0.42f) * (sc * dEnv * Mathf.Clamp01(spanY));
                }
            }
        }

        private static void StepCrownSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float popIn = Smooth01(u / 0.09f);
            float fadeOut = u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f;
            float env = popIn * fadeOut;

            Vector3 slimePos = s.SlimeTr.position;
            Quaternion slimeRot = s.SlimeTr.rotation;
            float headSy = Mathf.Clamp(s.SlimeTr.localScale.y / Mathf.Max(0.25f, sc), 0.60f, 1.45f);

            // Regal coronation descent onto her crown (+0.46m from sphere center, clear of eyes & bangs)!
            float coronationLift = u < 0.18f ? (1f - Smooth01(u / 0.18f)) * (0.65f * sc) : 0f;
            s.PrimaryTr.position = slimePos + slimeRot * new Vector3(0f, (0.46f * headSy) * sc + coronationLift, 0.02f * sc);
            s.PrimaryTr.rotation = slimeRot;
            s.PrimaryTr.localScale = Vector3.one * (0.98f * sc * env);

            // Sparkling golden royal stars orbiting proudly around Princess Tsundere!
            if (s.ExtraTrs != null)
            {
                for (int i = 0; i < s.ExtraTrs.Length; i++)
                {
                    Transform st = s.ExtraTrs[i];
                    if (st == null) continue;

                    float ang = s.Elapsed * 2.4f + i * (Mathf.PI * 0.5f);
                    float rad = 0.72f * sc;
                    float bobY = (0.26f + 0.18f * Mathf.Sin(s.Elapsed * 3.6f + i * 1.5f)) * sc;

                    st.position = slimePos + new Vector3(Mathf.Cos(ang) * rad, bobY, Mathf.Sin(ang) * rad);
                    st.rotation = Quaternion.Euler(14f, s.Elapsed * 240f + i * 90f, 12f);
                    st.localScale = Vector3.one * (0.16f * sc * env);
                }
            }
        }

        private static void StepHelicopterSkit(TheaterSession s, float dt, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float env = Smooth01(u / 0.07f) * (u > 0.90f ? 1f - Smooth01((u - 0.90f) / 0.10f) : 1f);
            Vector3 slimePos = s.SlimeTr.position;
            Quaternion slimeRot = s.SlimeTr.rotation;
            float headSy = Mathf.Clamp(s.SlimeTr.localScale.y / Mathf.Max(0.25f, sc), 0.60f, 1.45f);

            // Spool up to 2600 deg/s around Y during aerial hover, spool down on touchdown!
            float speedFactor;
            if (u < 0.12f) speedFactor = Smooth01(u / 0.12f);
            else if (u > 0.84f) speedFactor = Mathf.Max(0.20f, 1f - Smooth01((u - 0.84f) / 0.16f));
            else speedFactor = 1f;

            s.AuxSpin.y = Mathf.Repeat(s.AuxSpin.y + 2600f * speedFactor * dt, 360f);

            s.PrimaryTr.position = slimePos + slimeRot * new Vector3(0f, 0.48f * sc * headSy, 0f);
            s.PrimaryTr.rotation = slimeRot * Quaternion.Euler(0f, s.AuxSpin.y, 0f);
            s.PrimaryTr.localScale = Vector3.one * (1.06f * sc * env);

            // Rotor-wash dust puffs on takeoff while low to the ground
            if (u < 0.34f && s.Elapsed >= s.NextPuffAt)
            {
                s.NextPuffAt = s.Elapsed + 0.13f;
                float groundY = SampleGroundYFallback(slimePos, sc, s.GroundY);
                float ang = NextFloat(0f, Mathf.PI * 2f);
                Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                SpawnPuff(
                    s.Key,
                    EnsureWhiteSmokeMaterial(),
                    new Vector3(slimePos.x, groundY + 0.10f * sc, slimePos.z) + radial * (0.45f * sc),
                    radial * (2.1f * sc) + Vector3.up * (0.35f * sc),
                    0.44f,
                    0.16f * sc,
                    0.46f * sc,
                    0.25f * sc);
            }
        }

        private static void StepAnvilSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            Vector3 slimePos = s.SlimeTr.position;
            float anvilScale = 1.12f * sc;
            float anvilLift = GetGroundLift(_meshAnvil, anvilScale);
            const float slamU = 0.28f;

            if (!s.StageB)
            {
                s.StageB = true;
                Vector3 anvilSpot = slimePos + s.RightDir * (0.95f * sc) + s.ForwardDir * (0.08f * sc);
                anvilSpot.y = SampleGroundYFallback(anvilSpot, sc, s.GroundY) + anvilLift;
                s.AuxStartPos = anvilSpot;
            }

            float fadeOut = u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f;

            if (u < slamU)
            {
                // Whistling down from +5.2m beside her!
                float p = Mathf.Clamp01(u / slamU);
                float dropH = (1f - p * p * p) * (5.20f * sc);
                float popIn = Smooth01(u / 0.04f);

                s.PrimaryTr.position = s.AuxStartPos + Vector3.up * dropH;
                s.PrimaryTr.rotation = Quaternion.Euler(0f, s.OriginYaw, Mathf.Sin(p * Mathf.PI * 3f) * 6f);
                s.PrimaryTr.localScale = Vector3.one * (anvilScale * popIn);
            }
            else
            {
                // *100t SLAM!!* Heavy iron impact + radial dust ring!
                if (!s.StageA)
                {
                    s.StageA = true;
                    for (int i = 0; i < 6; i++)
                    {
                        float ang = (i / 6f) * Mathf.PI * 2f;
                        Vector3 radial = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                        SpawnPuff(
                            s.Key,
                            EnsureWhiteSmokeMaterial(),
                            s.AuxStartPos + Vector3.up * (0.10f * sc) + radial * (0.34f * sc),
                            radial * (2.3f * sc) + Vector3.up * (0.55f * sc),
                            0.38f,
                            0.13f * sc,
                            0.34f * sc,
                            0.35f * sc);
                    }
                }

                float post = (u - slamU) / Mathf.Max(0.05f, 1f - slamU);
                float thudHop = post < 0.12f ? Mathf.Sin((post / 0.12f) * Mathf.PI) * (0.10f * sc) : 0f;

                s.PrimaryTr.position = s.AuxStartPos + Vector3.up * thudHop;
                s.PrimaryTr.rotation = Quaternion.Euler(0f, s.OriginYaw, 0f);
                s.PrimaryTr.localScale = Vector3.one * (anvilScale * fadeOut);
            }

            // 3 orbiting golden 3D dizzy stars above her pancake-squashed crown after impact!
            if (s.ExtraTrs != null)
            {
                float starVis = 0f;
                if (u >= slamU)
                {
                    float sIn = Smooth01((u - slamU) / 0.05f);
                    float sOut = u > 0.85f ? 1f - Smooth01((u - 0.85f) / 0.15f) : 1f;
                    starVis = sIn * sOut;
                }

                float crownHeight = u < 0.82f ? 0.24f * sc : 0.56f * sc;
                Vector3 haloCenter = slimePos + Vector3.up * crownHeight;

                for (int i = 0; i < s.ExtraTrs.Length; i++)
                {
                    Transform st = s.ExtraTrs[i];
                    if (st == null) continue;

                    if (starVis <= 0.001f)
                    {
                        st.localScale = Vector3.zero;
                        continue;
                    }

                    float orbitAng = s.Elapsed * 5.8f + i * (Mathf.PI * 2f / 3f);
                    float orbitR = 0.50f * sc;
                    st.position = haloCenter + new Vector3(
                        Mathf.Cos(orbitAng) * orbitR,
                        Mathf.Sin(orbitAng * 2f) * (0.05f * sc),
                        Mathf.Sin(orbitAng) * orbitR);
                    st.rotation = Quaternion.Euler(18f, s.Elapsed * 340f + i * 120f, 15f);
                    st.localScale = Vector3.one * (0.16f * sc * starVis);
                }
            }
        }

        private static void StepRadarSkit(TheaterSession s, float u)
        {
            if (s.PrimaryTr == null) return;

            float sc = s.SlimeScale;
            float radarScale = 1.12f * sc;
            float radarLift = GetGroundLift(_meshRadarHolo, radarScale);

            if (!s.StageB)
            {
                s.StageB = true;
                Vector3 radarSpot = s.OriginPos + s.RightDir * (1.20f * sc) + s.ForwardDir * (0.16f * sc);
                radarSpot.y = SampleGroundYFallback(radarSpot, sc, s.GroundY) + radarLift;
                s.AuxStartPos = radarSpot;
            }

            float env = Smooth01(u / 0.09f) * (u > 0.89f ? 1f - Smooth01((u - 0.89f) / 0.11f) : 1f);
            float scanYaw = s.OriginYaw - 18f + Mathf.Sin(s.Elapsed * 2.4f) * 38f;
            float dishNod = Mathf.Sin(s.Elapsed * 2.8f * Mathf.PI * 2f) * 6f;

            s.PrimaryTr.position = s.AuxStartPos;
            s.PrimaryTr.rotation = Quaternion.Euler(dishNod, scanYaw, 0f);
            s.PrimaryTr.localScale = Vector3.one * (radarScale * env);
        }

        // ------------------------------------------------------------------ Puff VFX Simulation

        private static void SpawnPuff(
            IntPtr ownerKey,
            Material mat,
            Vector3 pos,
            Vector3 vel,
            float lifetime,
            float startScale,
            float endScale,
            float buoyancy)
        {
            if (_meshExplosionPuff == null || mat == null) return;

            while (ActivePuffs.Count >= MaxLivePuffs && ActivePuffs.Count > 0)
            {
                DestroyPuffAt(0);
            }

            Transform root = EnsureTheaterRoot();
            GameObject go = CreatePropGo("TsunTheaterPuff", root, 0, _meshExplosionPuff, mat, false);
            if (go == null) return;

            Transform tr = go.transform;
            Vector3 initEuler = new Vector3(NextFloat(0f, 360f), NextFloat(0f, 360f), NextFloat(0f, 360f));
            tr.position = pos;
            tr.rotation = Quaternion.Euler(initEuler);
            tr.localScale = Vector3.one * startScale;

            var puff = new TransientPuff
            {
                OwnerKey = ownerKey,
                Go = go,
                Tr = tr,
                Position = pos,
                Velocity = vel,
                SpinEulerVel = new Vector3(NextFloat(-160f, 160f), NextFloat(-220f, 220f), NextFloat(-160f, 160f)),
                Euler = initEuler,
                Age = 0f,
                Lifetime = Mathf.Max(0.15f, lifetime),
                StartScale = startScale,
                EndScale = endScale,
                Buoyancy = buoyancy
            };
            ActivePuffs.Add(puff);
        }

        private static void TickPuffs(float dt)
        {
            for (int i = ActivePuffs.Count - 1; i >= 0; i--)
            {
                TransientPuff p = ActivePuffs[i];
                if (p == null || p.Go == null || p.Tr == null)
                {
                    DestroyPuffAt(i);
                    continue;
                }

                p.Age += dt;
                if (p.Age >= p.Lifetime)
                {
                    DestroyPuffAt(i);
                    continue;
                }

                float u = p.Age / p.Lifetime;
                float drag = Mathf.Exp(-2.4f * dt);
                p.Velocity = p.Velocity * drag + Vector3.up * (p.Buoyancy * dt);
                p.Position += p.Velocity * dt;
                p.Euler += p.SpinEulerVel * dt;

                float grow = Mathf.Lerp(p.StartScale, p.EndScale, Smooth01(Mathf.Min(1f, u * 1.4f)));
                float shrinkTail = u > 0.62f ? 1f - Smooth01((u - 0.62f) / 0.38f) : 1f;

                p.Tr.position = p.Position;
                p.Tr.rotation = Quaternion.Euler(p.Euler);
                p.Tr.localScale = Vector3.one * (grow * shrinkTail);
            }
        }

        private static void DestroyPuffAt(int idx)
        {
            if (idx < 0 || idx >= ActivePuffs.Count) return;
            TransientPuff p = ActivePuffs[idx];
            if (p != null && p.Go != null)
            {
                Object.Destroy(p.Go);
            }
            ActivePuffs.RemoveAt(idx);
        }

        // ------------------------------------------------------------------ Mesh & Material Loaders

        private static void EnsureAssetsAndMaterials()
        {
            ModAssets a = Assets;
            if (_meshAirplaneBody == null && a.Has("prop_airplane_body.csm")) _meshAirplaneBody = a.Mesh("prop_airplane_body");
            if (_meshAirplaneProp == null && a.Has("prop_airplane_prop.csm")) _meshAirplaneProp = a.Mesh("prop_airplane_prop");
            if (_meshExplosionPuff == null && a.Has("prop_explosion_puff.csm")) _meshExplosionPuff = a.Mesh("prop_explosion_puff");
            if (_meshScooter == null && a.Has("prop_scooter.csm")) _meshScooter = a.Mesh("prop_scooter");
            if (_meshMiniTank == null && a.Has("prop_mini_tank.csm")) _meshMiniTank = a.Mesh("prop_mini_tank");
            if (_meshShipHelm == null && a.Has("prop_ship_helm.csm")) _meshShipHelm = a.Mesh("prop_ship_helm");
            if (_meshBonkHammer == null && a.Has("prop_bonk_hammer.csm")) _meshBonkHammer = a.Mesh("prop_bonk_hammer");
            if (_meshUfoSaucer == null && a.Has("prop_ufo_saucer.csm")) _meshUfoSaucer = a.Mesh("prop_ufo_saucer");
            if (_meshUfoBeam == null && a.Has("prop_ufo_beam.csm")) _meshUfoBeam = a.Mesh("prop_ufo_beam");
            if (_meshSaxophone == null && a.Has("prop_saxophone.csm")) _meshSaxophone = a.Mesh("prop_saxophone");
            if (_meshJoJoGo == null && a.Has("prop_jojo_go.csm")) _meshJoJoGo = a.Mesh("prop_jojo_go");
            if (_meshAlarmClock == null && a.Has("prop_alarm_clock.csm")) _meshAlarmClock = a.Mesh("prop_alarm_clock");

            if (_meshMetalPipe == null && a.Has("prop_metal_pipe.csm")) _meshMetalPipe = a.Mesh("prop_metal_pipe");
            if (_meshZaWarudoClock == null && a.Has("prop_zawarudo_clock.csm")) _meshZaWarudoClock = a.Mesh("prop_zawarudo_clock");
            if (_meshLightningBolt == null && a.Has("prop_lightning_bolt.csm")) _meshLightningBolt = a.Mesh("prop_lightning_bolt");
            if (_meshNukeBriefcase == null && a.Has("prop_nuke_briefcase.csm")) _meshNukeBriefcase = a.Mesh("prop_nuke_briefcase");
            if (_meshSirenBeacon == null && a.Has("prop_siren_beacon.csm")) _meshSirenBeacon = a.Mesh("prop_siren_beacon");
            if (_meshPartyHat == null && a.Has("prop_party_hat.csm")) _meshPartyHat = a.Mesh("prop_party_hat");
            if (_meshFairyWings == null && a.Has("prop_fairy_wings.csm")) _meshFairyWings = a.Mesh("prop_fairy_wings");
            if (_meshPacifier == null && a.Has("prop_pacifier.csm")) _meshPacifier = a.Mesh("prop_pacifier");
            if (_meshBoombox == null && a.Has("prop_boombox.csm")) _meshBoombox = a.Mesh("prop_boombox");
            if (_meshRainCloud == null && a.Has("prop_rain_cloud.csm")) _meshRainCloud = a.Mesh("prop_rain_cloud");
            if (_meshRoyalCrown == null && a.Has("prop_royal_crown.csm")) _meshRoyalCrown = a.Mesh("prop_royal_crown");
            if (_meshHelicopterRotor == null && a.Has("prop_helicopter_rotor.csm")) _meshHelicopterRotor = a.Mesh("prop_helicopter_rotor");
            if (_meshAnvil == null && a.Has("prop_anvil.csm")) _meshAnvil = a.Mesh("prop_anvil");
            if (_meshRadarHolo == null && a.Has("prop_radar_holo.csm")) _meshRadarHolo = a.Mesh("prop_radar_holo");

            if (_meshEmoteHeart == null && a.Has("tsundere_prop_heart.csm")) _meshEmoteHeart = a.Mesh("tsundere_prop_heart");
            if (_meshEmoteNote == null && a.Has("tsundere_prop_note.csm")) _meshEmoteNote = a.Mesh("tsundere_prop_note");
            if (_meshEmoteSweat == null && a.Has("tsundere_prop_sweat.csm")) _meshEmoteSweat = a.Mesh("tsundere_prop_sweat");

            EnsureAtlasMaterial();
            EnsureAtlasV2Material();
        }

        private static Material EnsureAtlasMaterial()
        {
            if (_matAtlasLit != null) return _matAtlasLit;
            _matAtlasLit = BuildHdrpAtlasMaterial("TsundereTheater_AtlasProps", "tex_absurd_props");
            return _matAtlasLit;
        }

        private static Material EnsureAtlasV2Material()
        {
            if (_matAtlasLitV2 != null) return _matAtlasLitV2;
            _matAtlasLitV2 = BuildHdrpAtlasMaterial("TsundereTheater_AtlasPropsV2", "tex_absurd_props_v2");
            return _matAtlasLitV2;
        }

        private static Material BuildHdrpAtlasMaterial(string matName, string texAssetKey)
        {
            Material m = Mat.Clone(matName, "DefaultHDMaterial", "Newbuck", "WaterShipInBottle_Opaque");
            if (m == null) m = Mat.CloneByShader(matName, "HDRP/Lit");
            if (m == null) m = BuildSolidNoWobbleMaterial(matName + "_Fallback", Color.white, new Color(0.95f, 0.72f, 0.84f, 1f), new Color(0.65f, 0.35f, 0.48f, 1f), Color.black, 0.55f, 0f);
            if (m == null) return null;

            m.hideFlags = HideFlags.DontUnloadUnusedAsset;
            m.Flt("_SurfaceType", 0f);
            m.Kw("_SURFACE_TYPE_TRANSPARENT", false);
            m.Flt("_AlphaCutoffEnable", 0f);
            m.Kw("_ALPHATEST_ON", false);
            m.Kw("_MASKMAP", false);
            if (m.HasProperty("_MaskMap")) m.SetTexture("_MaskMap", null);
            m.Kw("_NORMALMAP", false);
            m.Kw("_NORMALMAP_TANGENT_SPACE", false);
            if (m.HasProperty("_NormalMap")) m.SetTexture("_NormalMap", null);
            m.Kw("_DETAIL_MAP", false);
            if (m.HasProperty("_DetailMap")) m.SetTexture("_DetailMap", null);
            m.Kw("_EMISSIVE_COLOR_MAP", false);
            if (m.HasProperty("_EmissiveColorMap")) m.SetTexture("_EmissiveColorMap", null);

            string pngFile = texAssetKey + ".png";
            Texture2D atlas = Assets.Has(pngFile) ? Assets.Texture(texAssetKey, linear: false, repeat: false) : null;
            if (atlas != null)
            {
                m.Tx("_BaseColorMap", atlas);
                m.Tx("_MainTex", atlas);
                if (m.HasProperty("_BaseColorMap"))
                {
                    m.SetTextureScale("_BaseColorMap", Vector2.one);
                    m.SetTextureOffset("_BaseColorMap", Vector2.zero);
                }
            }

            m.Col("_BaseColor", Color.white);
            m.Col("_Color", Color.white);
            m.Flt("_Metallic", 0.14f);
            m.Flt("_MetallicRemapMin", 0.14f);
            m.Flt("_MetallicRemapMax", 0.14f);
            m.Flt("_Smoothness", 0.56f);
            m.Flt("_SmoothnessRemapMin", 0.56f);
            m.Flt("_SmoothnessRemapMax", 0.56f);
            m.Col("_EmissiveColor", Color.black);
            m.Col("_EmissiveColorLDR", Color.black);
            m.Flt("_UseEmissiveIntensity", 0f);
            m.Flt("_ZWrite", 1f);
            m.renderQueue = 2225;

            Mat.Track(m);
            PinnedMaterials.Add(m);
            return m;
        }

        private static Material EnsureLightningV2Material(Material baseAtlasV2Mat)
        {
            if (_matLightningV2 != null) return _matLightningV2;
            if (baseAtlasV2Mat != null)
            {
                Material m = Mat.Copy(baseAtlasV2Mat, "TsundereTheater_TitanLightning");
                if (m != null)
                {
                    m.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    Color boltGlow = new Color(1.35f, 1.05f, 0.24f, 1f);
                    m.Col("_EmissiveColor", boltGlow);
                    m.Col("_EmissiveColorLDR", boltGlow);
                    PinnedMaterials.Add(m);
                    _matLightningV2 = m;
                    return _matLightningV2;
                }
            }
            return EnsureGoldStarMaterial();
        }

        private static Material EnsureCyanStarMaterial()
        {
            if (_matCyanStar != null) return _matCyanStar;
            _matCyanStar = BuildSolidNoWobbleMaterial(
                "TsundereTheater_ConfettiCyan",
                new Color(0.80f, 0.98f, 1.00f, 1f),
                new Color(0.22f, 0.84f, 0.98f, 1f),
                new Color(0.06f, 0.45f, 0.72f, 1f),
                new Color(0.55f, 1.55f, 1.95f, 1f),
                0.90f,
                0.52f);
            return _matCyanStar;
        }

        private static Material EnsureBlueRaindropMaterial()
        {
            if (_matRaindropBlue != null) return _matRaindropBlue;
            _matRaindropBlue = BuildSolidNoWobbleMaterial(
                "TsundereTheater_RaindropBlue",
                new Color(0.76f, 0.94f, 1.00f, 1f),
                new Color(0.24f, 0.68f, 0.98f, 1f),
                new Color(0.08f, 0.34f, 0.76f, 1f),
                new Color(0.42f, 1.12f, 1.88f, 1f),
                0.95f,
                0.46f);
            return _matRaindropBlue;
        }

        private static Material EnsureJoJoGlyphMaterial(Material baseAtlasMat)
        {
            if (_matJoJoGlyph != null) return _matJoJoGlyph;
            if (baseAtlasMat != null)
            {
                Material m = Mat.Copy(baseAtlasMat, "TsundereTheater_JoJoGlyph");
                if (m != null)
                {
                    m.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    Color menaceGlow = new Color(0.55f, 0.08f, 0.72f, 1f);
                    m.Col("_EmissiveColor", menaceGlow);
                    m.Col("_EmissiveColorLDR", menaceGlow);
                    PinnedMaterials.Add(m);
                    _matJoJoGlyph = m;
                    return _matJoJoGlyph;
                }
            }
            _matJoJoGlyph = BuildSolidNoWobbleMaterial(
                "TsundereTheater_JoJoGlyphFallback",
                new Color(0.95f, 0.35f, 0.92f, 1f),
                new Color(0.56f, 0.08f, 0.68f, 1f),
                new Color(0.18f, 0.02f, 0.28f, 1f),
                new Color(1.45f, 0.25f, 1.65f, 1f),
                0.82f,
                0.55f);
            return _matJoJoGlyph;
        }

        private static Material EnsureDarkSmokeMaterial()
        {
            if (_matSmokeDark != null) return _matSmokeDark;
            _matSmokeDark = BuildSolidNoWobbleMaterial(
                "TsundereTheater_SmokeDark",
                new Color(0.30f, 0.27f, 0.32f, 1f),
                new Color(0.18f, 0.16f, 0.20f, 1f),
                new Color(0.09f, 0.08f, 0.10f, 1f),
                new Color(0.35f, 0.14f, 0.08f, 1f),
                0.15f,
                0.12f);
            return _matSmokeDark;
        }

        private static Material EnsureWhiteSmokeMaterial()
        {
            if (_matSmokeWhite != null) return _matSmokeWhite;
            _matSmokeWhite = BuildSolidNoWobbleMaterial(
                "TsundereTheater_SmokeWhite",
                new Color(1.00f, 0.99f, 1.00f, 1f),
                new Color(0.90f, 0.92f, 0.96f, 1f),
                new Color(0.72f, 0.76f, 0.84f, 1f),
                new Color(0.85f, 0.88f, 0.95f, 1f),
                0.24f,
                0.18f);
            return _matSmokeWhite;
        }

        private static Material EnsureExplosionFlashMaterial()
        {
            if (_matExplosionFlash != null) return _matExplosionFlash;

            Material m = Mat.Clone("TsundereTheater_ExplosionFlash", "DefaultHDParticleMaterial");
            if (m == null) m = Mat.CloneByShader("TsundereTheater_ExplosionFlash", "HDRP/Unlit");
            if (m != null)
            {
                m.hideFlags = HideFlags.DontUnloadUnusedAsset;
                m.Tx("_UnlitColorMap", EnsureFlashTex());
                m.Col("_UnlitColor", new Color(2.75f, 1.32f, 0.28f, 0.92f));
                m.Flt("_SurfaceType", 1f);
                m.Flt("_BlendMode", 0f);
                m.Kw("_SURFACE_TYPE_TRANSPARENT", true);
                m.Flt("_ZWrite", 0f);
                m.renderQueue = 3015;
                Mat.Track(m);
                PinnedMaterials.Add(m);
                _matExplosionFlash = m;
                return _matExplosionFlash;
            }

            _matExplosionFlash = BuildSolidNoWobbleMaterial(
                "TsundereTheater_ExplosionFlashFallback",
                new Color(1f, 0.96f, 0.55f, 1f),
                new Color(1f, 0.52f, 0.12f, 1f),
                new Color(0.85f, 0.18f, 0.05f, 1f),
                new Color(2.8f, 1.4f, 0.3f, 1f),
                0.85f,
                0.95f);
            return _matExplosionFlash;
        }

        private static Material EnsureUfoBeamMaterial()
        {
            if (_matUfoBeam != null) return _matUfoBeam;

            Material m = Mat.Clone("TsundereTheater_UfoBeam", "DefaultHDParticleMaterial");
            if (m == null) m = Mat.CloneByShader("TsundereTheater_UfoBeam", "HDRP/Unlit");
            if (m == null) return EnsureExplosionFlashMaterial();

            m.hideFlags = HideFlags.DontUnloadUnusedAsset;
            m.Tx("_UnlitColorMap", EnsureBeamGradientTex());
            m.Col("_UnlitColor", new Color(0.32f, 1.92f, 1.50f, 0.44f));
            m.Flt("_SurfaceType", 1f);
            m.Flt("_BlendMode", 0f);
            m.Kw("_SURFACE_TYPE_TRANSPARENT", true);
            m.Flt("_DoubleSidedEnable", 1f);
            m.Kw("_DOUBLESIDED_ON", true);
            m.Flt("_CullMode", 0f);
            m.Flt("_ZWrite", 0f);
            m.renderQueue = 3010;

            Mat.Track(m);
            PinnedMaterials.Add(m);
            _matUfoBeam = m;
            return _matUfoBeam;
        }

        private static Material EnsureGoldStarMaterial()
        {
            if (_matGoldStar != null) return _matGoldStar;
            _matGoldStar = BuildSolidNoWobbleMaterial(
                "TsundereTheater_BonkGoldStar",
                new Color(1.00f, 0.96f, 0.68f, 1f),
                new Color(1.00f, 0.78f, 0.16f, 1f),
                new Color(0.84f, 0.48f, 0.04f, 1f),
                new Color(2.10f, 1.55f, 0.32f, 1f),
                0.92f,
                0.62f);
            return _matGoldStar;
        }

        private static Material EnsureHeartPropMaterial()
        {
            if (_matHeartProp != null) return _matHeartProp;
            _matHeartProp = BuildSolidNoWobbleMaterial(
                "TsundereTheater_Heart",
                new Color(1.00f, 0.72f, 0.86f, 1f),
                new Color(0.98f, 0.28f, 0.58f, 1f),
                new Color(0.68f, 0.08f, 0.34f, 1f),
                new Color(1.75f, 0.42f, 0.88f, 1f),
                0.92f,
                0.48f);
            return _matHeartProp;
        }

        private static Material EnsureNotePropMaterial()
        {
            if (_matNoteProp != null) return _matNoteProp;
            _matNoteProp = BuildSolidNoWobbleMaterial(
                "TsundereTheater_Note",
                new Color(1.00f, 0.92f, 0.58f, 1f),
                new Color(0.98f, 0.68f, 0.18f, 1f),
                new Color(0.72f, 0.36f, 0.06f, 1f),
                new Color(1.85f, 1.32f, 0.30f, 1f),
                0.92f,
                0.50f);
            return _matNoteProp;
        }

        private static Material BuildSolidNoWobbleMaterial(
            string matName,
            Color top,
            Color mid,
            Color bot,
            Color hdrGlow,
            float gloss,
            float glowStrength)
        {
            Material m = Mat.Clone(matName, "slimePhosphorBase", "slimePinkBase", "plortPinkBase");
            if (m == null) m = Mat.CloneByShader(matName, "SR/AMP/Slime/Body_NoWobble");
            if (m == null) m = Mat.CloneByShader(matName, "HDRP/Lit");
            if (m == null) return null;

            m.hideFlags = HideFlags.DontUnloadUnusedAsset;

            Shader sh = m.shader;
            if (sh != null && sh.name == "SR/AMP/Slime/Body")
            {
                Shader nw = FindNoWobbleShader();
                if (nw != null) m.SetShaderKeepQueue(nw);
            }

            m.Kw("_ALPHATEST_ON", false);
            m.Flt("_AlphaCutoffEnable", 0f);
            m.Kw("_BODYCOLORING_MULTI", false);
            m.Kw("_BODYCOLORING_SLOOMBER", false);
            m.Kw("_BODYCOLORING_DEFAULT", true);
            m.Flt("_BodyColoring", 0f);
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
            m.Col("_BaseColor", mid);
            m.Col("_Color", mid);
            m.Flt("_GlossPower", gloss);
            m.Flt("_Smoothness", gloss);

            bool hasGlow = glowStrength > 0.01f;
            m.Kw("_ENABLEPHOSCORE_ON", hasGlow);
            m.Flt("_EnablePhosCore", hasGlow ? 1f : 0f);
            if (hasGlow)
            {
                m.Col("_GlowTop", hdrGlow);
                m.Flt("_GlowStrength", glowStrength);
                m.Flt("_GlowSpeed", 1.2f);
                m.Flt("_GlowMin", 0.6f);
                m.Flt("_GlowMax", 0.96f);
            }

            m.renderQueue = 2000;
            Mat.Track(m);
            PinnedMaterials.Add(m);
            return m;
        }

        private static Shader FindNoWobbleShader()
        {
            if (_cachedNoWobbleShader != null) return _cachedNoWobbleShader;
            if (_searchedNoWobble) return null;
            _searchedNoWobble = true;

            Material rockMat = Mat.Find("slimeRockSpikecrown_NoWobble");
            if (rockMat == null) rockMat = Mat.Find("slimeRockSpikeball");
            if (rockMat != null)
            {
                Shader rsh = rockMat.shader;
                if (rsh != null && rsh.isSupported && rsh.name == "SR/AMP/Slime/Body_NoWobble")
                {
                    _cachedNoWobbleShader = rsh;
                    return _cachedNoWobbleShader;
                }
            }

            Shader[] all = Resources.FindObjectsOfTypeAll<Shader>();
            if (all != null)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    Shader s = all[i];
                    if (s != null && s.isSupported && s.name == "SR/AMP/Slime/Body_NoWobble")
                    {
                        _cachedNoWobbleShader = s;
                        return _cachedNoWobbleShader;
                    }
                }
            }
            return null;
        }

        private static Texture2D EnsureBeamGradientTex()
        {
            if (_beamGradTex != null) return _beamGradTex;
            var t = new Texture2D(32, 128, TextureFormat.RGBA32, false);
            t.name = "TsundereTheater_BeamGrad";
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < 128; y++)
            {
                float v = y / 127f;
                float vertFade = Mathf.Sin(Mathf.Clamp01(v) * Mathf.PI) * 0.75f + (1f - v) * 0.25f;
                float scan = 0.84f + 0.16f * Mathf.Sin(v * Mathf.PI * 22f);
                for (int x = 0; x < 32; x++)
                {
                    float u = x / 31f;
                    float band = 0.80f + 0.20f * Mathf.Sin(u * Mathf.PI * 6f);
                    float alpha = Mathf.Clamp01(vertFade * scan * band);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            t.Apply(false, true);
            t.hideFlags = HideFlags.HideAndDontSave;
            Object.DontDestroyOnLoad(t);
            _beamGradTex = t;
            return _beamGradTex;
        }

        private static Texture2D EnsureFlashTex()
        {
            if (_flashTex != null) return _flashTex;
            var t = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            t.name = "TsundereTheater_Flash8x8";
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    t.SetPixel(x, y, new Color(1f, 0.92f, 0.68f, 0.92f));
                }
            }
            t.Apply(false, true);
            t.hideFlags = HideFlags.HideAndDontSave;
            Object.DontDestroyOnLoad(t);
            _flashTex = t;
            return _flashTex;
        }

        /// <summary>
        /// Watertight sculpted beveled 5-pointed 3D star mesh for GiantBonkHammer dizzy halo (zero CreatePrimitive!).
        /// </summary>
        private static Mesh EnsureBonkStarMesh()
        {
            if (_meshBonkStar3D != null) return _meshBonkStar3D;

            var verts = new Vector3[12];
            var uvs = new Vector2[12];
            verts[0] = new Vector3(0f, 0f, -0.32f);
            verts[1] = new Vector3(0f, 0f, 0.32f);
            uvs[0] = new Vector2(0.5f, 0.5f);
            uvs[1] = new Vector2(0.5f, 0.5f);

            for (int i = 0; i < 10; i++)
            {
                float ang = (i / 10f) * Mathf.PI * 2f + Mathf.PI * 0.5f;
                float r = (i & 1) == 0 ? 1.0f : 0.44f;
                float vx = Mathf.Cos(ang) * r;
                float vy = Mathf.Sin(ang) * r;
                verts[2 + i] = new Vector3(vx, vy, 0f);
                uvs[2 + i] = new Vector2(0.5f + vx * 0.48f, 0.5f + vy * 0.48f);
            }

            var tris = new int[20 * 3];
            int ti = 0;
            for (int i = 0; i < 10; i++)
            {
                int curr = 2 + i;
                int next = 2 + ((i + 1) % 10);

                // Front bevel face (apex 0 at -Z)
                tris[ti++] = 0;
                tris[ti++] = next;
                tris[ti++] = curr;

                // Back bevel face (apex 1 at +Z)
                tris[ti++] = 1;
                tris[ti++] = curr;
                tris[ti++] = next;
            }

            var m = new Mesh();
            m.name = "TsundereTheater_BeveledStar3D";
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            m.hideFlags = HideFlags.HideAndDontSave;
            Object.DontDestroyOnLoad(m);
            _meshBonkStar3D = m;
            return _meshBonkStar3D;
        }

        // ------------------------------------------------------------------ Scene & Geometry Helpers

        private static Transform EnsureTheaterRoot()
        {
            if (_theaterRootGo == null)
            {
                _theaterRootGo = new GameObject("TsundereAbsurdTheaterRoot");
            }
            return _theaterRootGo.transform;
        }

        private static GameObject CreatePropGo(string name, Transform parent, int layer, Mesh mesh, Material mat, bool castShadows)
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
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = castShadows;
            return go;
        }

        private static void ClearOnKey(IntPtr key, bool clearPuffs)
        {
            TheaterSession s;
            if (Sessions.TryGetValue(key, out s))
            {
                Sessions.Remove(key);
                SessionOrder.Remove(key);
                DestroySessionProps(s);
            }
            else
            {
                SessionOrder.Remove(key);
            }

            if (clearPuffs)
            {
                for (int i = ActivePuffs.Count - 1; i >= 0; i--)
                {
                    TransientPuff p = ActivePuffs[i];
                    if (p == null || p.OwnerKey == key)
                        DestroyPuffAt(i);
                }
            }
        }

        private static void DestroySessionProps(TheaterSession s)
        {
            if (s == null) return;

            if (s.SecondaryGo != null)
            {
                Object.Destroy(s.SecondaryGo);
                s.SecondaryGo = null;
                s.SecondaryTr = null;
            }

            if (s.PrimaryGo != null)
            {
                Object.Destroy(s.PrimaryGo);
                s.PrimaryGo = null;
                s.PrimaryTr = null;
            }

            if (s.ExtraGos != null)
            {
                for (int i = 0; i < s.ExtraGos.Length; i++)
                {
                    GameObject ego = s.ExtraGos[i];
                    if (ego != null) Object.Destroy(ego);
                }
                s.ExtraGos = null;
                s.ExtraTrs = null;
            }
        }

        private static float ResolveAirplanePropMountZ(Mesh airplaneBody)
        {
            if (airplaneBody == null) return 0.72f;
            float maxZ = airplaneBody.bounds.max.z;
            if (maxZ >= 0.55f && maxZ <= 0.95f)
                return Mathf.Min(0.72f, maxZ);
            if (maxZ > 0.1f)
                return maxZ * 0.96f;
            return 0.72f;
        }

        private static float GetGroundLift(Mesh mesh, float scale)
        {
            if (mesh == null) return 0f;
            float minY = mesh.bounds.min.y;
            if (minY < -0.001f)
                return -minY * scale;
            return 0f;
        }

        private static float DefaultSilentDuration(TsundereActStyle style)
        {
            switch (style)
            {
                case TsundereActStyle.AirplaneCrash: return 5.2f;
                case TsundereActStyle.ScooterDrift: return 4.6f;
                case TsundereActStyle.TankProbitie: return 4.0f;
                case TsundereActStyle.CaptainHelm: return 4.4f;
                case TsundereActStyle.GiantBonkHammer: return 3.6f;
                case TsundereActStyle.UfoAbduction: return 4.8f;
                case TsundereActStyle.SaxophoneRomance: return 4.8f;
                case TsundereActStyle.JoJoMenacingPose: return 4.5f;
                case TsundereActStyle.AlarmClockKick: return 3.8f;
                case TsundereActStyle.MetalPipeDrop: return 3.4f;
                case TsundereActStyle.ZaWarudoStop: return 4.8f;
                case TsundereActStyle.TitanLightning: return 5.0f;
                case TsundereActStyle.NuclearButton: return 5.2f;
                case TsundereActStyle.EmergencySiren: return 4.4f;
                case TsundereActStyle.YippeeParty: return 3.4f;
                case TsundereActStyle.FairyWingsFly: return 4.6f;
                case TsundereActStyle.BabyPacifier: return 4.2f;
                case TsundereActStyle.BoomboxSquat: return 4.6f;
                case TsundereActStyle.RaincloudStorm: return 5.0f;
                case TsundereActStyle.RoyalCrownOjou: return 4.4f;
                case TsundereActStyle.HelicopterSpin: return 4.6f;
                case TsundereActStyle.AnvilCrush: return 3.8f;
                case TsundereActStyle.RadarHoloScan: return 4.8f;
                default: return 4.0f;
            }
        }

        private static GameObject ResolveTargetSlime(GameObject explicitGo)
        {
            if (explicitGo != null)
                return ResolveActorRoot(explicitGo);

            Camera cam = Camera.main;
            Vector3 refPos = cam != null ? cam.transform.position : World.PlayerPos;

            GameObject best = null;
            float bestSqr = 30f * 30f;
            var all = TsundereSlimeBehaviour.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                TsundereSlimeBehaviour b = all[i];
                if (b == null) continue;
                GameObject go = b.gameObject;
                if (go == null || !go.activeInHierarchy || !b.CanStartChoreography) continue;
                float sqr = (go.transform.position - refPos).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = go;
                }
            }
            return best;
        }

        private static GameObject ResolveActorRoot(GameObject go)
        {
            if (go == null) return null;
            IdentifiableActor ia = go.GetComponentInParent<IdentifiableActor>();
            return ia != null ? ia.gameObject : go;
        }

        private static Vector3 DirTowardViewerOrForward(Vector3 fromPos, Transform fallbackTr)
        {
            Camera cam = Camera.main;
            Vector3 target = cam != null ? cam.transform.position : World.PlayerPos;
            Vector3 d = target - fromPos;
            d.y = 0f;
            if (d.sqrMagnitude > 1e-4f)
                return d.normalized;

            if (fallbackTr != null)
            {
                Vector3 f = fallbackTr.forward;
                f.y = 0f;
                if (f.sqrMagnitude > 1e-4f)
                    return f.normalized;
            }
            return Vector3.forward;
        }

        private static float SampleGroundY(Vector3 pos, float scale)
        {
            float sc = Mathf.Max(0.5f, scale);
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up * (0.6f * sc), Vector3.down, out hit, 6.5f * sc, World.GroundMask, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return pos.y;
        }

        private static float SampleGroundYFallback(Vector3 pos, float scale, float fallbackY)
        {
            float sc = Mathf.Max(0.5f, scale);
            RaycastHit hit;
            if (Physics.Raycast(pos + Vector3.up * (0.6f * sc), Vector3.down, out hit, 6.5f * sc, World.GroundMask, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return fallbackY;
        }

        private static float Smooth01(float x)
        {
            float c = Mathf.Clamp01(x);
            return c * c * (3f - 2f * c);
        }

        private static float NextFloat(float min, float max)
        {
            uint x = _rng;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rng = x != 0u ? x : 0x5A17C3E9u;
            float u = (x & 0x00FFFFFFu) / 16777215f;
            return min + (max - min) * u;
        }

        private static Vector3 RandomInsideSphere(float radius)
        {
            return new Vector3(
                NextFloat(-radius, radius),
                NextFloat(-radius, radius),
                NextFloat(-radius, radius));
        }
    }
}
