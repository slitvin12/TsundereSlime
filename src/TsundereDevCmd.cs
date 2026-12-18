using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppMonomiPark.KFC.FirstPerson;
using Il2CppMonomiPark.SlimeRancher.Persist;
using Il2CppMonomiPark.SlimeRancher.Player.CharacterController;
using Il2CppMonomiPark.SlimeRancher.UI.MainMenu;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TsundereSlime
{
    public static class TsundereDevCmd
    {
        static readonly List<(Rigidbody rb, float until)> _frozen = new();
        static readonly List<GameObject> _spawned = new();
        static readonly List<Renderer> _hiddenVac = new();

        static float _nextPoll;
        static string _cmdDir;
        static StringBuilder _out;
        static bool _registered;
        static float _fovLock;
        static float _savedFov = -1f;
        static bool _testAllRunning;

        static string CmdDir
        {
            get
            {
                if (_cmdDir == null) _cmdDir = Path.Combine(MelonEnvironment.UserDataDirectory, "TsundereSlime");
                Directory.CreateDirectory(_cmdDir);
                return _cmdDir;
            }
        }

        static int _ruElCursor;

        public static void Register()
        {
            if (_registered) return;
            _registered = true;
            DevConsole.Register("tsun",
                "tsun <testall|showcase|spawns|homes|tp|toy|skit|sounds|photoshot|cam|camlook|goto|fov|loadsave|marketsell|spawn|spawnradiant|spawnlargo|testshrink|pose|unpose|jump|curls|mood|say|gift|boop|feed|trust|sound|elvoice|voice|act|face|emote|eatmc|questcall|inv|beatrix|react|time|vac|pedia|status|clear> - Tsundere Slime v4.2 dev commands",
                a =>
                {
                    if (a.Length < 2)
                    {
                        Out("Usage: tsun <testall|showcase|spawns|homes|tp|toy|skit|sounds|photoshot|cam|camlook|goto|fov|loadsave|marketsell|spawn|spawnradiant|spawnlargo|testshrink|pose|unpose|jump|curls|mood|say|gift|boop|feed|trust|sound|elvoice|voice|act|face|emote|eatmc|questcall|inv|beatrix|react|time|vac|pedia|status|clear>");
                        return;
                    }
                    var sub = new string[a.Length - 1];
                    Array.Copy(a, 1, sub, 0, sub.Length);
                    RunArgs(sub, toDevConsole: true);
                });
        }

        public static void Tick()
        {
            TickFrozenOnly();
            if (_fovLock > 0f)
            {
                var cam = Camera.main;
                if (cam != null && Mathf.Abs(cam.fieldOfView - _fovLock) > 0.05f)
                    cam.fieldOfView = _fovLock;
            }
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + 0.4f;

            string path;
            try { path = Path.Combine(CmdDir, "cmd.txt"); }
            catch { return; }
            if (!File.Exists(path)) return;

            string[] lines;
            try { lines = File.ReadAllLines(path); File.Delete(path); }
            catch { return; }

            _out = new StringBuilder();
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                Out("> " + line);
                try { RunLine(line); }
                catch (Exception e) { Out($"error: {e.Message}"); }
            }
            try { File.WriteAllText(Path.Combine(CmdDir, "out.txt"), _out.ToString()); } catch { }
            _out = null;
        }

        public static void TickFrozenOnly()
        {
            for (int i = _frozen.Count - 1; i >= 0; i--)
            {
                if (Time.time < _frozen[i].until) continue;
                try { if (_frozen[i].rb != null) _frozen[i].rb.isKinematic = false; } catch { }
                _frozen.RemoveAt(i);
            }
        }

        public static void ClearFrozen()
        {
            for (int i = 0; i < _frozen.Count; i++)
            {
                try { if (_frozen[i].rb != null) _frozen[i].rb.isKinematic = false; } catch { }
            }
            _frozen.Clear();
        }

        public static void RestoreVac()
        {
            foreach (var r in _hiddenVac)
                try { if (r != null) r.enabled = true; } catch { }
            _hiddenVac.Clear();
        }

        internal static bool HideVacForShowcase()
        {
            if (_hiddenVac.Count > 0) return false;
            var cam = Camera.main;
            if (cam == null) return false;
            var root = cam.transform.root;
            int hidden = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled) continue;
                if ((r.transform.position - cam.transform.position).sqrMagnitude > 4f) continue;
                r.enabled = false;
                _hiddenVac.Add(r);
                hidden++;
            }
            return hidden > 0;
        }

        static void Out(string s, bool toDevConsole = false)
        {
            TsundereMod.Log?.Msg("[tsun] " + s);
            _out?.AppendLine(s);
            if (toDevConsole) DevConsole.Print(s);
        }

        static float F(string[] a, int i, float def) =>
            a.Length > i && float.TryParse(a[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : def;

        static void RunLine(string line)
        {
            var a = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (a.Length == 0) return;
            if (string.Equals(a[0], "tsun", StringComparison.OrdinalIgnoreCase))
            {
                if (a.Length < 2) return;
                var sub = new string[a.Length - 1];
                Array.Copy(a, 1, sub, 0, sub.Length);
                RunArgs(sub, toDevConsole: false);
                return;
            }
            RunArgs(a, toDevConsole: false);
        }

        static void RunArgs(string[] a, bool toDevConsole)
        {
            if (a.Length == 0) return;
            void Log(string msg) => Out(msg, toDevConsole);

            switch (a[0].ToLowerInvariant())
            {
                case "testall":
                    TestAllCmd(a, Log);
                    break;
                case "showcase":
                    ShowcaseCmd(a, Log);
                    break;
                case "spawns":
                    Log(TsundereSpawns.DescribeStatus());
                    break;
                case "homes":
                    {
                        int maxCount = Mathf.Clamp((int)F(a, 1, 15f), 1, 50);
                        Log(TsundereSpawns.DescribeHomes(maxCount));
                        break;
                    }
                case "tp":
                    TpCmd(a, Log);
                    break;
                case "toy":
                    ToyCmd(a, Log);
                    break;
                case "skit":
                    SkitCmd(a, Log);
                    break;
                case "sounds":
                    SoundsCmd(a, Log);
                    break;
                case "photoshot":
                    PhotoShotCmd(a, Log);
                    break;
                case "cam":
                    CamCmd(a, Log);
                    break;
                case "camlook":
                    CamLookCmd(a, Log);
                    break;
                case "goto":
                    GotoCmd(a, Log);
                    break;
                case "fov":
                    FovCmd(a, Log);
                    break;
                case "loadsave":
                    LoadSaveCmd(a, Log);
                    break;
                case "marketsell":
                    MarketSellCmd(a, Log);
                    break;
                case "spawn":
                    SpawnCmd(a, Log);
                    break;
                case "spawnradiant":
                    SpawnRadiantCmd(a, Log);
                    break;
                case "spawnlargo":
                    SpawnLargoCmd(a, Log);
                    break;
                case "testshrink":
                    TestShrinkCmd(a, Log);
                    break;
                case "pose":
                    PoseCmd(a, Log);
                    break;
                case "unpose":
                    ClearFrozen();
                    Log("unpose: unfrozen all posed slimes");
                    break;
                case "jump":
                    JumpCmd(a, Log);
                    break;
                case "curls":
                    CurlsCmd(a, Log);
                    break;
                case "mood":
                    MoodCmd(a, Log);
                    break;
                case "say":
                    SayCmd(a, Log);
                    break;
                case "gift":
                    {
                        var beh = NearestBehaviour();
                        if (beh == null) { Log("gift: no Tsundere slime nearby"); break; }
                        bool ok = beh.TriggerDereGift(true);
                        Log($"gift: {(ok ? "tossed plort" : "failed")}");
                        break;
                    }
                case "boop":
                    {
                        var beh = NearestBehaviour();
                        if (beh == null) { Log("boop: no Tsundere slime nearby"); break; }
                        beh.TriggerBakaBoop();
                        Log("boop: JealousTantrum triggered");
                        break;
                    }
                case "feed":
                    FeedCmd(a, Log);
                    break;
                case "trust":
                    TrustCmd(a, Log);
                    break;
                case "sound":
                    SoundCmd(a, Log);
                    break;
                case "elvoice":
                    ElVoiceCmd(a, Log);
                    break;
                case "voice":
                    VoiceCmd(a, Log);
                    break;
                case "act":
                    ActCmd(a, Log);
                    break;
                case "face":
                    FaceCmd(a, Log);
                    break;
                case "emote":
                    EmoteCmd(a, Log);
                    break;
                case "eatmc":
                    EatMcCmd(a, Log);
                    break;
                case "questcall":
                    QuestCallCmd(a, Log);
                    break;
                case "inv":
                    InvCmd(a, Log);
                    break;
                case "beatrix":
                    BeatrixCmd(a, Log);
                    break;
                case "react":
                    ReactCmd(a, Log);
                    break;
                case "time":
                    {
                        var td = SceneContext.Instance != null ? SceneContext.Instance.TimeDirector : null;
                        if (td == null) { Log("time: not in game"); break; }
                        float hr = F(a, 1, 12f);
                        td.FastForwardTo(td.GetNextHour(hr));
                        Log($"time -> {hr:0.#}");
                        break;
                    }
                case "vac":
                    VacCmd(a, Log);
                    break;
                case "pedia":
                    PediaCmd(a, Log);
                    break;
                case "status":
                    StatusCmd(Log);
                    break;
                case "clear":
                    ClearCmd(Log);
                    break;
                default:
                    Log($"unknown command '{a[0]}'");
                    break;
            }
        }

        static void SpawnCmd(string[] a, Action<string> log)
        {
            if (!World.InGame || TsundereMod.SlimeDef == null) { log("spawn: not in game or slime disabled"); return; }
            int n = Mathf.Clamp((int)F(a, 1, 1f), 1, 20);
            float dist = F(a, 2, 3.2f);
            var at = World.InFrontOfCamera(dist);
            int ok = 0;
            for (int i = 0; i < n; i++)
            {
                var off = n == 1 ? Vector3.zero : new Vector3(World.Rand(-0.9f, 0.9f), i * 0.25f, World.Rand(-0.9f, 0.9f));
                var go = World.Spawn(TsundereMod.SlimeDef, at + off);
                if (go != null) { _spawned.Add(go); ok++; }
            }
            log($"spawned {ok}x Tsundere");
        }

        static void SpawnRadiantCmd(string[] a, Action<string> log)
        {
            if (!World.InGame || TsundereMod.SlimeDef == null) { log("spawnradiant: not in game or slime disabled"); return; }
            int n = Mathf.Clamp((int)F(a, 1, 1f), 1, 20);
            float dist = F(a, 2, 3.2f);
            var at = World.InFrontOfCamera(dist);
            int ok = 0;
            int radOk = 0;
            for (int i = 0; i < n; i++)
            {
                var off = n == 1 ? Vector3.zero : new Vector3(World.Rand(-0.9f, 0.9f), i * 0.25f, World.Rand(-0.9f, 0.9f));
                var go = World.Spawn(TsundereMod.SlimeDef, at + off);
                if (go != null)
                {
                    _spawned.Add(go);
                    ok++;
                    if (TsundereRadiant.ApplyRadiantToSpawned(go, TsundereMod.SlimeDef))
                        radOk++;
                    var beh = go.GetComponent<TsundereSlimeBehaviour>();
                    if (beh != null)
                        beh.RefreshSquashWobble(clearAndRescan: true);
                }
            }
            log($"spawned {ok}x Radiant Tsundere (radiantApplied={radOk})");
        }

        static void SpawnLargoCmd(string[] a, Action<string> log)
        {
            if (!World.InGame || TsundereMod.SlimeDef == null) { log("spawnlargo: not in game or slime disabled"); return; }
            string partnerName = a.Length > 1 ? a[1] : "Tabby";
            var foundPartner = Idents.Find(partnerName);
            SlimeDefinition partner = foundPartner != null ? foundPartner.TryCast<SlimeDefinition>() : null;
            if (partner == null)
            {
                foreach (var d in Resources.FindObjectsOfTypeAll<SlimeDefinition>())
                {
                    if (d == null || d.IsLargo || string.IsNullOrEmpty(d.name)) continue;
                    if (d.name.IndexOf(partnerName, StringComparison.OrdinalIgnoreCase) >= 0) { partner = d; break; }
                }
            }
            var largo = partner != null ? Largos.Find(TsundereMod.SlimeDef, partner) : null;
            if (largo == null) { log($"spawnlargo: no Tsundere+{partnerName} largo found"); return; }

            // Parse optional numeric [n] [dist] and optional [radiant|radiant0|radiant1] in any trailing position
            int n = 1;
            float dist = 3.8f;
            string radMode = null;
            int numIdx = 0;
            for (int idx = 2; idx < a.Length; idx++)
            {
                string tok = a[idx];
                if (string.IsNullOrWhiteSpace(tok)) continue;
                if (tok.StartsWith("rad", StringComparison.OrdinalIgnoreCase))
                {
                    radMode = tok.Trim().ToLowerInvariant();
                }
                else if (float.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out float numVal))
                {
                    if (numIdx == 0) n = Mathf.Clamp((int)numVal, 1, 12);
                    else if (numIdx == 1) dist = numVal;
                    numIdx++;
                }
            }

            SlimeDefinition radBase = null;
            if (radMode != null)
            {
                var bases = largo.BaseSlimes;
                if (radMode == "radiant0" || radMode == "rad0")
                {
                    radBase = bases != null && bases.Length > 0 ? bases[0] : TsundereMod.SlimeDef;
                }
                else if (radMode == "radiant1" || radMode == "rad1")
                {
                    radBase = bases != null && bases.Length > 1 ? bases[1] : partner;
                }
                else
                {
                    radBase = TsundereMod.SlimeDef;
                }
            }

            var at = World.InFrontOfCamera(dist);
            int ok = 0;
            int radOk = 0;
            for (int i = 0; i < n; i++)
            {
                var off = n == 1 ? Vector3.zero : new Vector3(World.Rand(-1.1f, 1.1f), i * 0.3f, World.Rand(-1.1f, 1.1f));
                var go = World.Spawn(largo, at + off);
                if (go != null)
                {
                    var emo = go.GetComponent<Il2CppMonomiPark.SlimeRancher.Slime.SlimeEmotions>();
                    if (emo != null)
                    {
                        try { emo.Set(Il2CppMonomiPark.SlimeRancher.Slime.SlimeEmotions.Emotion.HUNGER, 0.25f); } catch { }
                    }
                    if (radMode != null)
                    {
                        bool applied = TsundereRadiant.ApplyRadiantToSpawned(go, radBase);
                        if (!applied && radBase != null)
                            applied = TsundereRadiant.ApplyRadiantToSpawned(go, null);
                        if (applied) radOk++;
                    }
                    var beh = go.GetComponent<TsundereSlimeBehaviour>();
                    if (beh != null)
                        beh.RefreshSquashWobble(clearAndRescan: true);
                    _spawned.Add(go);
                    ok++;
                }
            }
            if (radMode != null)
                log($"spawned {ok}x {largo.name} (mode={radMode}, radBase={(radBase != null ? radBase.name : "auto")}, radiantApplied={radOk})");
            else
                log($"spawned {ok}x {largo.name}");
        }

        static void TestShrinkCmd(string[] a, Action<string> log)
        {
            string arg = a.Length > 1 ? a[1].Trim().ToLowerInvariant() : "";
            if (arg == "check" || arg == "status")
            {
                int count = 0;
                for (int i = 0; i < TsundereSlimeBehaviour.All.Count; i++)
                {
                    var b = TsundereSlimeBehaviour.All[i];
                    if (b == null || b.gameObject == null) continue;
                    Vector3 cur = b.transform.localScale;
                    Vector3 canon = b.CanonicalScale;
                    log($"  {b.gameObject.name}: scale=({cur.x:0.00},{cur.y:0.00},{cur.z:0.00}) canonical=({canon.x:0.00},{canon.y:0.00},{canon.z:0.00}) canChoreo={b.CanStartChoreography}");
                    count++;
                }
                log($"testshrink status: {count} active slime(s)");
                return;
            }

            var beh = NearestBehaviour();
            if (beh == null) { log("testshrink: no Tsundere slime found"); return; }

            float targetScale = Mathf.Clamp(F(a, 1, 0.18f), 0.05f, 3.5f);
            TsundereChoreography.Stop(beh.gameObject);
            Vector3 canonical = beh.CanonicalScale;
            beh.transform.localScale = Vector3.one * targetScale;
            log($"testshrink: set {beh.gameObject.name} localScale={targetScale:0.00} (canonical={canonical.x:0.00}, canChoreo={beh.CanStartChoreography}) — self-heal restores canonical scale within <=0.30s");
        }

        static void PoseCmd(string[] a, Action<string> log)
        {
            if (a.Length > 1 && string.Equals(a[1], "off", StringComparison.OrdinalIgnoreCase))
            {
                ClearFrozen();
                log("pose off: unfrozen all posed slimes");
                return;
            }
            var cam = Camera.main;
            if (cam == null) { log("pose: no camera"); return; }
            var beh = NearestBehaviour();
            if (beh == null) { log("pose: no Tsundere slime found"); return; }

            float dist = F(a, 1, 2.3f);
            float seconds = F(a, 2, 30f);
            float yaw = F(a, 3, 180f);
            float dy = F(a, 4, -0.35f);

            var fwd = cam.transform.forward;
            var up = cam.transform.up;
            var flatFwd = new Vector3(fwd.x, 0f, fwd.z);
            if (flatFwd.sqrMagnitude < 1e-4f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            Vector3 pos = cam.transform.position + fwd * dist + up * dy;
            var rb = beh.GetComponent<Rigidbody>();
            if (rb != null)
            {
                if (!rb.isKinematic) rb.linearVelocity = Vector3.zero;
                rb.isKinematic = true;
                for (int i = _frozen.Count - 1; i >= 0; i--)
                    if (_frozen[i].rb == null || _frozen[i].rb.Pointer == rb.Pointer) _frozen.RemoveAt(i);
                _frozen.Add((rb, Time.time + seconds));
            }

            beh.transform.position = pos;
            beh.transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up) * Quaternion.Euler(0f, yaw, 0f);
            log($"pose {beh.gameObject.name} dist={dist:0.##} yaw={yaw:0.#} for {seconds:0.#}s");
        }

        static void JumpCmd(string[] a, Action<string> log)
        {
            var beh = NearestBehaviour();
            if (beh == null) { log("jump: no Tsundere slime found"); return; }
            float force = F(a, 1, 6.8f);
            var go = beh.gameObject;
            var rb = beh.GetComponent<Rigidbody>();
            if (rb != null)
            {
                for (int i = _frozen.Count - 1; i >= 0; i--)
                    if (_frozen[i].rb == null || _frozen[i].rb.Pointer == rb.Pointer) _frozen.RemoveAt(i);
                if (rb.isKinematic) rb.isKinematic = false;
                if (!rb.isKinematic)
                {
                    var v = rb.linearVelocity;
                    rb.linearVelocity = new Vector3(v.x, force, v.z);
                }
            }
            TsundereCurlPhysics.TriggerBounce(go, 1.2f, 0.8f);
            log($"jump force={force:0.0} on {go.name} | {TsundereCurlPhysics.DescribeNearest(go)}");
        }

        static void CurlsCmd(string[] a, Action<string> log)
        {
            string mode = a.Length > 1 ? a[1].ToLowerInvariant() : "status";
            var beh = NearestBehaviour();

            if (mode == "on")
            {
                TsundereConfig.CurlJumpPhysics.Value = true;
                TsundereCurlPhysics.Enabled = true;
                log($"curls: enabled (activeRigs={TsundereCurlPhysics.ActiveRigCount})");
                return;
            }
            if (mode == "off")
            {
                TsundereConfig.CurlJumpPhysics.Value = false;
                TsundereCurlPhysics.Enabled = false;
                TsundereCurlPhysics.ClearAll();
                log("curls: disabled and cleared");
                return;
            }
            if (mode == "bounce")
            {
                if (beh == null) { log("curls bounce: no Tsundere slime found"); return; }
                float up = F(a, 2, 1.2f);
                float flare = F(a, 3, 0.8f);
                TsundereCurlPhysics.TriggerBounce(beh.gameObject, up, flare);
                log($"curls bounce up={up:0.##} flare={flare:0.##} | {TsundereCurlPhysics.DescribeNearest(beh.gameObject)}");
                return;
            }
            if (mode == "ruffle")
            {
                if (beh == null) { log("curls ruffle: no Tsundere slime found"); return; }
                float dur = F(a, 2, 1.35f);
                float intensity = F(a, 3, 1.2f);
                TsundereCurlPhysics.TriggerRuffle(beh.gameObject, dur, intensity);
                log($"curls ruffle dur={dur:0.00}s intensity={intensity:0.00} | {TsundereCurlPhysics.DescribeNearest(beh.gameObject)}");
                return;
            }

            string desc = beh != null ? TsundereCurlPhysics.DescribeNearest(beh.gameObject) : "no slime";
            log($"curls enabled={TsundereCurlPhysics.Enabled} activeRigs={TsundereCurlPhysics.ActiveRigCount} | {desc}");
        }

        static void MoodCmd(string[] a, Action<string> log)
        {
            var beh = NearestBehaviour();
            if (beh == null) { log("mood: no Tsundere slime found"); return; }
            string arg = a.Length > 1 ? a[1] : "blush";
            if (!TryParseMoodWithAlias(arg, out var mood))
            {
                log($"mood: unknown mood '{arg}' (ProudTsun|PoutTurnAway|JealousTantrum|FlusteredBlush|SecretDere)");
                return;
            }
            float dur = F(a, 2, 10f);
            beh.ForceMood(mood, dur);
            log($"mood -> {mood} ({dur:0.#}s)");
        }

        static void SayCmd(string[] a, Action<string> log)
        {
            var beh = NearestBehaviour();
            if (beh == null) { log("say: no Tsundere slime found"); return; }
            if (a.Length < 2)
            {
                TsundereSpeechHud.Say(beh.transform, TsundereTrigger.Idle, beh.CurrentMood, beh.Scale, force: true);
                log($"say Idle ({beh.CurrentMood})");
                return;
            }
            TsundereMood mood = beh.CurrentMood;
            if (a.Length > 2 && TryParseMoodWithAlias(a[2], out var parsedMood)) mood = parsedMood;
            float dur = F(a, 3, 4.0f);

            if (TsundereLines.TryParseTrigger(a[1], out var trig))
            {
                bool ok = TsundereSpeechHud.Say(beh.transform, trig, mood, beh.Scale, force: true, duration: dur);
                log($"say trigger={trig} mood={mood} ok={ok}");
            }
            else
            {
                string text = string.Join(" ", a, 1, a.Length - 1);
                bool ok = TsundereSpeechHud.SayText(beh.transform, text, mood, beh.Scale, force: true, duration: dur);
                log($"say text ok={ok}");
            }
        }

        static void FeedCmd(string[] a, Action<string> log)
        {
            var beh = NearestBehaviour();
            if (beh == null) { log("feed: no Tsundere slime found"); return; }
            string kind = a.Length > 1 ? a[1] : "fav";
            IdentifiableType food;
            if (string.Equals(kind, "fav", StringComparison.OrdinalIgnoreCase))
                food = Idents.FindByHints(new[] { "Cuberry" }, IdentKind.Food);
            else if (string.Equals(kind, "normal", StringComparison.OrdinalIgnoreCase))
                food = Idents.FindByHints(new[] { "Pogo" }, IdentKind.Food);
            else
            {
                food = Idents.Find(kind);
                if (food == null) food = Idents.FindByHints(new[] { kind }, IdentKind.Food);
            }

            if (food == null) { log($"feed: food not found for '{kind}'"); return; }
            bool ok = beh.SimulateEat(food);
            log($"feed {food.name}: ok={ok}, trust={beh.Trust:0.00}, mood={beh.CurrentMood}");
        }

        static void TrustCmd(string[] a, Action<string> log)
        {
            var beh = NearestBehaviour();
            if (beh == null) { log("trust: no Tsundere slime found"); return; }
            if (a.Length < 2) { log($"trust={beh.Trust:0.00} mood={beh.CurrentMood}"); return; }
            float val = F(a, 1, beh.Trust);
            beh.SetTrust(val);
            log($"trust -> {beh.Trust:0.00} mood={beh.CurrentMood}");
        }

        // ------------------------------------------------------------------ v2.0 Commands

        static void SoundCmd(string[] a, Action<string> log)
        {
            string arg = a.Length > 1 ? a[1] : "list";
            if (string.Equals(arg, "audit", StringComparison.OrdinalIgnoreCase))
            {
                SoundsAuditCmd(log);
                return;
            }
            if (string.Equals(arg, "list", StringComparison.OrdinalIgnoreCase))
            {
                string filter = a.Length > 2 ? a[2] : "";
                var all = TsundereSoundCatalog.All;
                int matched = 0;
                for (int i = 0; i < all.Count; i++)
                {
                    var e = all[i];
                    if (e == null || string.IsNullOrEmpty(e.Id)) continue;
                    if (!string.IsNullOrEmpty(filter) &&
                        e.Id.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                        e.Category.ToString().IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    log($"  {e.Id,-32} cat={e.Category,-13} act={e.Act,-18} face={e.Face,-6} dur={e.EstDuration:0.0}s");
                    matched++;
                }
                log($"sound list: {matched}/{all.Count} entries");
                return;
            }
            if (string.Equals(arg, "stop", StringComparison.OrdinalIgnoreCase))
            {
                TsundereAudioPlayer.StopAll();
                TsundereChoreography.ClearAll();
                log("sound stop: stopped all audio and choreography");
                return;
            }
            var beh = NearestBehaviour();
            if (string.Equals(arg, "random", StringComparison.OrdinalIgnoreCase) || string.Equals(arg, "skit", StringComparison.OrdinalIgnoreCase))
            {
                if (beh == null) { log("sound random: no Tsundere slime found"); return; }
                bool preferAnime = a.Length <= 2 || !string.Equals(a[2], "meme", StringComparison.OrdinalIgnoreCase);
                bool ok = beh.PlayRandomSkit(preferAnime, force: true);
                log($"sound random (preferAnime={preferAnime}): ok={ok}");
                return;
            }

            string resolved = TsundereSlimeBehaviour.ResolveSoundId(arg);
            if (resolved == null) resolved = arg;
            var entry = TsundereSoundCatalog.Get(resolved);

            if (beh != null && (entry == null || entry.Category != TsundereSoundCategory.QuestCall))
            {
                bool ok = beh.PlaySoundAndAct(resolved, force: true);
                log($"sound '{resolved}' on {beh.gameObject.name}: ok={ok} act={(entry != null ? entry.Act.ToString() : "TalkBounce")}");
            }
            else
            {
                bool ok = TsundereAudioPlayer.PlayClose2D(resolved, 0.90f, interruptCurrent: true);
                log($"sound 2D '{resolved}': ok={ok}");
            }
        }

        static void ElVoiceCmd(string[] a, Action<string> log)
        {
            string arg = a.Length > 1 ? a[1] : "";
            var entries = TsundereElevenVoicePack.Entries;

            if (string.Equals(arg, "list", StringComparison.OrdinalIgnoreCase))
            {
                int count = entries != null ? entries.Count : 0;
                int wavOk = 0;
                if (entries != null)
                {
                    for (int i = 0; i < entries.Count; i++)
                    {
                        var e = entries[i];
                        if (e == null || string.IsNullOrEmpty(e.Id)) continue;
                        bool hasWav = TsundereMod.HasEmbeddedWav(e.Id);
                        if (hasWav) wavOk++;
                        log($"  {e.Id,-26} wav={(hasWav ? "OK" : "MISS"),-4} act={e.Act,-18} face={e.Face,-6} emote={e.Emote,-14} dur={e.EstDuration:0.0}s");
                    }
                }
                log($"elvoice list: {wavOk}/{count} ElevenLabs WAVs embedded");
                return;
            }

            string chosenId = null;
            if (string.IsNullOrWhiteSpace(arg))
            {
                chosenId = TsundereElevenVoicePack.PickRandomVoiceover(japaneseOnly: false);
            }
            else if (string.Equals(arg, "jp", StringComparison.OrdinalIgnoreCase))
            {
                chosenId = TsundereElevenVoicePack.PickRandomVoiceover(japaneseOnly: true);
            }
            else if (string.Equals(arg, "ru", StringComparison.OrdinalIgnoreCase))
            {
                if (entries != null && entries.Count > 0)
                {
                    var ruList = new List<string>();
                    for (int i = 0; i < entries.Count; i++)
                    {
                        var e = entries[i];
                        if (e != null && !string.IsNullOrEmpty(e.Id) &&
                            e.Id.IndexOf("_ru_", StringComparison.OrdinalIgnoreCase) >= 0)
                            ruList.Add(e.Id);
                    }
                    if (ruList.Count > 0)
                        chosenId = ruList[(_ruElCursor++) % ruList.Count];
                }
                if (string.IsNullOrEmpty(chosenId))
                    chosenId = TsundereElevenVoicePack.PickRandomVoiceover(japaneseOnly: false);
            }
            else
            {
                if (entries != null)
                {
                    for (int i = 0; i < entries.Count; i++)
                    {
                        var e = entries[i];
                        if (e != null && !string.IsNullOrEmpty(e.Id) && string.Equals(e.Id, arg, StringComparison.OrdinalIgnoreCase))
                        {
                            chosenId = e.Id;
                            break;
                        }
                    }
                    if (chosenId == null)
                    {
                        for (int i = 0; i < entries.Count; i++)
                        {
                            var e = entries[i];
                            if (e != null && !string.IsNullOrEmpty(e.Id) &&
                                e.Id.IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                chosenId = e.Id;
                                break;
                            }
                        }
                    }
                }
                if (chosenId == null)
                    chosenId = TsundereSlimeBehaviour.ResolveSoundId(arg) ?? arg;
            }

            if (string.IsNullOrEmpty(chosenId))
            {
                log("elvoice: no voiceover entry matched");
                return;
            }

            var beh = NearestBehaviour();
            if (beh != null)
            {
                TsundereMod.NoteDirectVoicePlayed(beh.gameObject, 3.0f);
                bool ok = beh.PlaySoundAndAct(chosenId, force: true);
                var entry = TsundereSoundCatalog.Get(chosenId);
                log($"elvoice '{chosenId}' on {beh.gameObject.name}: ok={ok} act={(entry != null ? entry.Act.ToString() : "TalkBounce")} face={(entry != null ? entry.Face.ToString() : "Auto")}");
            }
            else
            {
                bool ok = TsundereAudioPlayer.PlayClose2D(chosenId, 0.90f, interruptCurrent: true);
                log($"elvoice 2D '{chosenId}': ok={ok}");
            }
        }

        static void VoiceCmd(string[] a, Action<string> log)
        {
            string mode = a.Length > 1 ? a[1].Trim().ToLowerInvariant() : "status";
            switch (mode)
            {
                case "jp":
                case "japanese":
                    TsundereConfig.SetVoiceLanguage(TsundereVoiceLanguage.Japanese);
                    break;
                case "ru":
                case "russian":
                    TsundereConfig.SetVoiceLanguage(TsundereVoiceLanguage.Russian);
                    break;
                case "both":
                case "jpru":
                case "japaneseandrussian":
                    TsundereConfig.SetVoiceLanguage(TsundereVoiceLanguage.JapaneseAndRussian);
                    break;
                case "blips":
                case "jpblips":
                case "jpblipsonly":
                    TsundereConfig.SetVoiceLanguage(TsundereVoiceLanguage.JpBlipsOnly);
                    break;
                case "off":
                case "mute":
                case "none":
                    TsundereConfig.SetVoiceLanguage(TsundereVoiceLanguage.Off);
                    break;
                case "cycle":
                case "next":
                    TsundereConfig.CycleVoiceLanguage();
                    break;
                case "status":
                    break;
                default:
                    log($"voice: unknown mode '{mode}' (jp|ru|both|blips|off|cycle|status)");
                    return;
            }
            log($"voiceLang={TsundereConfig.CurrentVoiceLanguage} allowElJp={TsundereConfig.AllowElevenJapanese} allowElRu={TsundereConfig.AllowElevenRussian} allowBlips={TsundereConfig.AllowJpTalkBlips} muted={TsundereConfig.IsPhraseVoiceMuted}");
        }

        static void ActCmd(string[] a, Action<string> log)
        {
            var beh = NearestBehaviour();
            if (beh == null) { log("act: no Tsundere slime found"); return; }
            string arg = a.Length > 1 ? a[1] : "IdolTsunDance";
            if (string.Equals(arg, "stop", StringComparison.OrdinalIgnoreCase) || string.Equals(arg, "off", StringComparison.OrdinalIgnoreCase))
            {
                TsundereChoreography.Stop(beh.gameObject);
                log("act: stopped");
                return;
            }
            if (!TryParseActStyle(arg, out var style))
            {
                log($"act: unknown style '{arg}'");
                return;
            }
            float dur = F(a, 2, 4.0f);
            TsundereFaceExpr face = TsundereFaceExpr.Auto;
            if (a.Length > 3) TryParseFaceExpr(a[3], out face);
            TsundereEmoteKind emote = TsundereEmoteKind.None;
            if (a.Length > 4) TryParseEmoteKind(a[4], out emote);

            TsundereChoreography.Perform(beh.gameObject, style, dur, face, emote, isBackupDancer: false);
            log($"act -> {style} ({dur:0.0}s, face={face}, emote={emote})");
        }

        static void FaceCmd(string[] a, Action<string> log)
        {
            var beh = NearestBehaviour();
            if (beh == null) { log("face: no Tsundere slime found"); return; }
            string arg = a.Length > 1 ? a[1] : "Smug";
            if (!TryParseFaceExpr(arg, out var expr))
            {
                log($"face: unknown expression '{arg}' (Auto|Happy|Angry|Blush|Blink|Elated|Shock|Smug|Cry)");
                return;
            }
            float dur = F(a, 2, 15.0f);
            beh.SetFaceOverride(expr, dur);
            log($"face -> {expr} ({(expr == TsundereFaceExpr.Auto ? "restored" : dur.ToString("0.#", CultureInfo.InvariantCulture) + "s")})");
        }

        static void EmoteCmd(string[] a, Action<string> log)
        {
            var beh = NearestBehaviour();
            if (beh == null) { log("emote: no Tsundere slime found"); return; }
            string arg = a.Length > 1 ? a[1] : "FloatingHearts";
            if (!TryParseEmoteKind(arg, out var kind))
            {
                log($"emote: unknown kind '{arg}' (None|AngerVein|FloatingHearts|MusicNotes|SweatDrop|FoodCrumbs)");
                return;
            }
            if (kind == TsundereEmoteKind.None)
            {
                TsundereEmoteProps.ClearOn(beh.transform);
                log("emote: cleared");
                return;
            }
            if (kind == TsundereEmoteKind.FoodCrumbs)
            {
                TsundereEmoteProps.BurstCrumbs(beh.transform, new Color(1f, 0.45f, 0.65f), beh.Scale);
                log("emote: burst FoodCrumbs");
                return;
            }
            float dur = F(a, 2, 3.5f);
            TsundereEmoteProps.Show(beh.transform, kind, dur, beh.Scale);
            log($"emote -> {kind} ({dur:0.0}s)");
        }

        static void EatMcCmd(string[] a, Action<string> log)
        {
            var beh = NearestBehaviour();
            if (beh == null) { log("eatmc: no Tsundere slime found"); return; }
            float dur = F(a, 1, 1.65f);
            TsundereChoreography.StartMinecraftEat(beh.gameObject, dur);
            log($"eatmc: started ({dur:0.00}s) on {beh.gameObject.name}");
        }

        static void QuestCallCmd(string[] a, Action<string> log)
        {
            string hint = a.Length > 1 ? a[1] : "dev";
            TsundereQuestHooks.TriggerQuestCallReaction(hint, force: true);
            log($"questcall triggered (total intercepted={TsundereQuestHooks.CallsIntercepted})");
        }

        static void InvCmd(string[] a, Action<string> log)
        {
            string arg = a.Length > 1 ? a[1] : "PocketIdle";
            if (string.Equals(arg, "add", StringComparison.OrdinalIgnoreCase))
            {
                if (TsundereMod.SlimeDef == null) { log("inv add: Tsundere disabled"); return; }
                int cnt = Mathf.Clamp((int)F(a, 2, 1f), 1, 50);
                int added = VacPack.Add(TsundereMod.SlimeDef, cnt);
                TsundereInventoryChat.Trigger(TsundereInventoryTrigger.Captured, force: true);
                log($"inv add: added {added}/{cnt} Tsundere into vacpack");
                return;
            }
            if (string.Equals(arg, "clear", StringComparison.OrdinalIgnoreCase) || string.Equals(arg, "hide", StringComparison.OrdinalIgnoreCase))
            {
                TsundereInventoryChat.Clear();
                log("inv: cleared pocket HUD");
                return;
            }
            if (!TryParseInvTrigger(arg, out var trig))
            {
                log($"inv: unknown trigger '{arg}' (add|clear|Captured|SlotSelected|ScrolledPast|Overcrowded|RivalNeighbor|ShakenSprintJetpack|FiredOut|PocketIdle|QuestCallJealous)");
                return;
            }
            bool ok = TsundereInventoryChat.Trigger(trig, force: true);
            TsundereInventoryChat.HasTsundereInVacpack(out int total, out int slot);
            log($"inv trigger={trig} ok={ok} (inVac={total}, slot={slot})");
        }

        static void BeatrixCmd(string[] a, Action<string> log)
        {
            string arg = a.Length > 1 ? a[1] : "SprintingBy";
            if (!TryParsePlayerAction(arg, out var act))
            {
                log($"beatrix: unknown action '{arg}' (SprintingBy|BunnyJumping|JetpackHover|SneakCreep|SpinOrbit|PulseOrShoot|IdleAfk|WokeFromSleep|TookDamage|FreshArrival|FlashlightShined|PhotoFraming|NightVisit)");
                return;
            }
            float beforeTime = Time.time;
            var near = NearestBehaviour();
            float prevReact = near != null ? near.LastBeatrixActionTime : -100f;

            TsunderePlayerWatcher.SimulateAction(act);

            // If nearest Tsundere was posed (kinematic / !Free) and watcher skipped her, invoke directly for QA!
            if (near != null && near.LastBeatrixActionTime <= prevReact && beforeTime - prevReact > 0.01f)
            {
                near.OnBeatrixAction(act);
            }
            log($" beatrix -> {act}".TrimStart());
        }

        static void ShowcaseCmd(string[] a, Action<string> log)
        {
            string mode = a.Length > 1 ? a[1].Trim().ToLowerInvariant() : "start";
            switch (mode)
            {
                case "start":
                case "run":
                case "play":
                case "on":
                    TsundereShowcase.Start(out string msg);
                    log(msg);
                    break;
                case "stop":
                case "off":
                case "cancel":
                    TsundereShowcase.Stop();
                    log(TsundereShowcase.DescribeStatus());
                    break;
                case "status":
                case "info":
                    log(TsundereShowcase.DescribeStatus());
                    break;
                default:
                    log($"showcase: unknown arg '{mode}' (start|stop|status)");
                    break;
            }
        }

        static void TpCmd(string[] a, Action<string> log)
        {
            string dest = a.Length > 1 ? a[1].Trim().ToLowerInvariant() : "home";
            if (dest == "home" || dest == "grove" || dest == "spawn")
            {
                TsundereSpawns.TeleportPlayerToNearestHome(out string msg);
                log(msg);
                return;
            }
            log($"tp: unknown target '{dest}' (usage: tsun tp home)");
        }

        static void ToyCmd(string[] a, Action<string> log)
        {
            string mode = a.Length > 1 ? a[1].Trim().ToLowerInvariant() : "status";
            switch (mode)
            {
                case "spawn":
                case "here":
                    TsundereToy.SpawnInFrontOfPlayer(out string spawnMsg);
                    log(spawnMsg);
                    break;
                case "market":
                case "plortmarket":
                    TsundereToy.SpawnAtPlortMarket(true, out string marketMsg);
                    log(marketMsg);
                    break;
                case "status":
                case "info":
                    log(TsundereToy.DescribeStatus());
                    break;
                default:
                    log($"toy: unknown arg '{mode}' (status|spawn|market)");
                    break;
            }
        }

        static void SkitCmd(string[] a, Action<string> log)
        {
            string key = a.Length > 1 ? a[1].Trim().ToLowerInvariant() : "list";
            if (key == "list" || key == "help")
            {
                TsundereAbsurdTheater.TriggerSkit(null, "list", false, out string listMsg);
                log(listMsg);
                return;
            }
            if (key == "stop" || key == "clear" || key == "off")
            {
                TsundereAbsurdTheater.TriggerSkit(null, "stop", false, out string stopMsg);
                log(stopMsg);
                return;
            }
            if (key == "status" || key == "info")
            {
                log(TsundereAbsurdTheater.DescribeStatus());
                return;
            }

            var beh = NearestBehaviour();
            if (beh == null || beh.gameObject == null)
            {
                log($"skit '{key}': no Tsundere slime found nearby (23 skits: airplane, scooter, tank, helm, bonk, ufo, sax, jojo, alarm, metalpipe, zawarudo, titan, nuke, siren, yippee, wings, pacifier, boombox, raincloud, crown, helicopter, anvil, radar | list | stop)");
                return;
            }
            TsundereAbsurdTheater.TriggerSkit(beh.gameObject, key, true, out string msg);
            log(msg);
        }

        static void TestAllCmd(string[] a, Action<string> log)
        {
            if (_testAllRunning)
            {
                log("testall: already running");
                return;
            }
            string mode = a.Length > 1 ? a[1].Trim().ToLowerInvariant() : "full";
            if (mode != "sounds" && mode != "skits" && mode != "full")
            {
                log($"testall: unknown mode '{mode}' (usage: tsun testall [sounds|skits|full])");
                return;
            }
            if (!World.InGame || TsundereMod.SlimeDef == null)
            {
                log("testall: not in active gameplay or TsundereSlime disabled");
                return;
            }
            MelonCoroutines.Start(TestAllCo(mode));
            log($"testall: started '{mode}' verification suite (report -> UserData\\TsundereSlime\\testall_report.txt)");
        }

        static IEnumerator TestAllCo(string mode)
        {
            _testAllRunning = true;
            bool runSounds = mode == "sounds" || mode == "full";
            bool runSkits = mode == "skits" || mode == "full";
            bool runWorld = mode == "full";

            var report = new StringBuilder();
            report.AppendLine($"# Tsundere Slime v4.2.0 TestAll Report (mode={mode})");

            int soundPass = 0, soundTotal = 0;
            int skitPass = 0, skitTotal = 0;
            int totalFails = 0;
            bool spawnsOk = true;
            bool toyOk = true;

            bool prevTheaterEnabled = TsundereAbsurdTheater.Enabled;
            GameObject tempSlime = null;

            void LogLine(string m)
            {
                if (TsundereMod.Log != null) TsundereMod.Log.Msg("[tsun] " + m);
            }

            try
            {
                // Ensure a nearby live Tsundere slime within hearing distance
                GameObject slimeGo = null;
                TsundereSlimeBehaviour beh = NearestBehaviour();
                var cam = Camera.main;
                Vector3 viewerPos = cam != null ? cam.transform.position : World.PlayerPos;
                if (beh != null && beh.gameObject != null && Vector3.Distance(viewerPos, beh.transform.position) <= 6.5f)
                {
                    slimeGo = beh.gameObject;
                }
                else
                {
                    Vector3 spawnPos = World.InFrontOfCamera(2.8f);
                    tempSlime = World.Spawn(TsundereMod.SlimeDef, spawnPos);
                    if (tempSlime != null)
                    {
                        slimeGo = tempSlime;
                        yield return null;
                        yield return null;
                        beh = slimeGo.GetComponent<TsundereSlimeBehaviour>();
                    }
                }

                if (slimeGo == null)
                {
                    totalFails++;
                    report.AppendLine("[FAIL] setup: could not obtain or spawn a live Tsundere slime");
                    LogLine("[TESTALL_DONE] sounds=0/0 skits=0/0 spawns=FAIL toy=FAIL fails=1");
                    WriteTestAllReport(report.ToString());
                    yield break;
                }

                // 1. Sounds verification (all catalog entries + 5 v1.0 base WAVs = 151 total)
                if (runSounds)
                {
                    report.AppendLine();
                    report.AppendLine("## Sounds Verification");
                    var ids = new List<string>();
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    var catalog = TsundereSoundCatalog.All;
                    if (catalog != null)
                    {
                        for (int i = 0; i < catalog.Count; i++)
                        {
                            var e = catalog[i];
                            if (e == null || string.IsNullOrEmpty(e.Id)) continue;
                            if (seen.Add(e.Id)) ids.Add(e.Id);
                        }
                    }

                    string[] baseV1 =
                    {
                        "tsundere_baka_pop",
                        "tsundere_blush_steam",
                        "tsundere_dere_purr",
                        "tsundere_hmph",
                        "tsundere_speech_pip"
                    };
                    for (int i = 0; i < baseV1.Length; i++)
                    {
                        if (seen.Add(baseV1[i])) ids.Add(baseV1[i]);
                    }

                    soundTotal = ids.Count;
                    for (int i = 0; i < ids.Count; i++)
                    {
                        if (slimeGo == null)
                        {
                            totalFails++;
                            report.AppendLine($"[FAIL] sound {ids[i]}: slime destroyed mid-test");
                            continue;
                        }

                        // Keep test slime within hearing distance if it hopped away
                        var cNow = Camera.main;
                        Vector3 vNow = cNow != null ? cNow.transform.position : World.PlayerPos;
                        if (Vector3.Distance(vNow, slimeGo.transform.position) > 6.5f)
                        {
                            slimeGo.transform.position = World.InFrontOfCamera(2.8f);
                        }

                        string id = ids[i];
                        bool hasWav = false;
                        AudioClip clip = null;
                        bool played = false;
                        string err = null;

                        try
                        {
                            hasWav = TsundereMod.HasEmbeddedWav(id);
                            clip = TsundereAudioPlayer.GetClip(id);
                            if (hasWav && clip != null && clip.samples > 0 && clip.length > 0.04f)
                            {
                                played = TsundereAudioPlayer.PlayOnSlime(slimeGo, id, interruptCurrent: true);
                            }
                        }
                        catch (Exception ex)
                        {
                            err = ex.Message;
                        }

                        bool ok = err == null && hasWav && clip != null && clip.samples > 0 && clip.length > 0.04f && played;
                        if (ok)
                        {
                            soundPass++;
                            report.AppendLine($"[PASS] sound {id} samples={clip.samples} len={clip.length:0.00}s");
                        }
                        else
                        {
                            totalFails++;
                            int smpl = clip != null ? clip.samples : 0;
                            float len = clip != null ? clip.length : 0f;
                            report.AppendLine($"[FAIL] sound {id} hasWav={hasWav} clip={(clip != null)} samples={smpl} len={len:0.00}s played={played} err={err ?? "none"}");
                        }

                        if ((i & 7) == 7) yield return null;
                    }

                    TsundereAudioPlayer.StopOnSlime(slimeGo);
                    TsundereAudioPlayer.StopAll();
                    yield return null;
                }

                // 2. Skits verification (all 23 TsundereAbsurdTheater.SkitKeys)
                if (runSkits)
                {
                    report.AppendLine();
                    report.AppendLine("## Skits Verification");
                    TsundereAbsurdTheater.Enabled = true;

                    var skitKeys = TsundereAbsurdTheater.SkitKeys;
                    skitTotal = skitKeys != null ? skitKeys.Count : 0;
                    Vector3 canonical = beh != null ? beh.CanonicalScale : Vector3.one;

                    if (skitKeys != null)
                    {
                        for (int i = 0; i < skitKeys.Count; i++)
                        {
                            string key = skitKeys[i];
                            if (slimeGo == null)
                            {
                                totalFails++;
                                report.AppendLine($"[FAIL] skit {key}: slime destroyed mid-test");
                                continue;
                            }

                            bool started = false;
                            string startMsg = "";
                            string err = null;
                            try
                            {
                                started = TsundereAbsurdTheater.TriggerSkit(slimeGo, key, playAudio: false, out startMsg);
                            }
                            catch (Exception ex)
                            {
                                err = ex.Message;
                            }

                            yield return null;
                            yield return null;

                            bool inspected = false;
                            string activeKey = "";
                            int meshes = 0, verts = 0, mats = 0;
                            try
                            {
                                inspected = TsundereAbsurdTheater.InspectActiveSkit(slimeGo, out activeKey, out meshes, out verts, out mats);
                            }
                            catch (Exception ex)
                            {
                                err = ex.Message;
                            }

                            try
                            {
                                TsundereAbsurdTheater.TriggerSkit(slimeGo, "stop", false, out _);
                            }
                            catch (Exception ex)
                            {
                                if (err == null) err = ex.Message;
                            }

                            yield return null;

                            float scaleDiff = slimeGo != null ? Vector3.Distance(slimeGo.transform.localScale, canonical) : 99f;
                            bool ok = err == null && started && inspected && meshes > 0 && verts > 0 && mats > 0 && scaleDiff <= 0.02f;
                            if (ok)
                            {
                                skitPass++;
                                report.AppendLine($"[PASS] skit {key} active={activeKey} meshes={meshes} verts={verts} mats={mats} scaleDiff={scaleDiff:0.000}");
                            }
                            else
                            {
                                totalFails++;
                                report.AppendLine($"[FAIL] skit {key} started={started} insp={inspected} active={activeKey} meshes={meshes} verts={verts} mats={mats} scaleDiff={scaleDiff:0.000} msg='{startMsg}' err={err ?? "none"}");
                            }
                        }
                    }

                    TsundereAbsurdTheater.ClearAll();
                    TsundereChoreography.ClearAll();
                }

                // 3. Spawns & Toy verification
                if (runWorld)
                {
                    report.AppendLine();
                    report.AppendLine("## Spawns & Toy Verification");

                    string spawnDesc = "";
                    try { spawnDesc = TsundereSpawns.DescribeStatus(); }
                    catch (Exception ex) { spawnsOk = false; spawnDesc = "error: " + ex.Message; }
                    if (string.IsNullOrEmpty(spawnDesc) || TsundereSpawns.TargetZoneTokens == null || TsundereSpawns.TargetZoneTokens.Length < 4)
                        spawnsOk = false;

                    if (spawnsOk)
                        report.AppendLine($"[PASS] spawns loadedHomes={TsundereSpawns.LoadedHomeCount} status=({spawnDesc})");
                    else
                    {
                        totalFails++;
                        report.AppendLine($"[FAIL] spawns status=({spawnDesc})");
                    }

                    string toyDesc = "";
                    int liveToys = -1;
                    try
                    {
                        liveToys = TsundereToy.CountLiveToys();
                        toyDesc = TsundereToy.DescribeStatus();
                        toyOk = TsundereToy.ToyDef != null && liveToys >= 0;
                    }
                    catch (Exception ex)
                    {
                        toyOk = false;
                        toyDesc = "error: " + ex.Message;
                    }

                    if (toyOk)
                        report.AppendLine($"[PASS] toy def={TsundereToy.ToyDef.name} live={liveToys} status=({toyDesc})");
                    else
                    {
                        totalFails++;
                        report.AppendLine($"[FAIL] toy def={(TsundereToy.ToyDef != null)} live={liveToys} status=({toyDesc})");
                    }
                }

                string spawnsStr = runWorld ? (spawnsOk ? "OK" : "FAIL") : "SKIP";
                string toyStr = runWorld ? (toyOk ? "OK" : "FAIL") : "SKIP";
                string summary = $"[TESTALL_DONE] sounds={soundPass}/{soundTotal} skits={skitPass}/{skitTotal} spawns={spawnsStr} toy={toyStr} fails={totalFails}";
                report.AppendLine();
                report.AppendLine(summary);
                WriteTestAllReport(report.ToString());
                LogLine(summary);
            }
            finally
            {
                TsundereAbsurdTheater.Enabled = prevTheaterEnabled;
                if (tempSlime != null)
                {
                    try { World.Despawn(tempSlime, "TsundereSlime.TestAll"); } catch { }
                }
                _testAllRunning = false;
            }
        }

        static void WriteTestAllReport(string content)
        {
            try
            {
                string path = Path.Combine(CmdDir, "testall_report.txt");
                File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
            catch { }
        }

        static void SoundsCmd(string[] a, Action<string> log)
        {
            string mode = a.Length > 1 ? a[1].Trim().ToLowerInvariant() : "audit";
            if (mode == "audit" || mode == "check" || mode == "verify")
            {
                SoundsAuditCmd(log);
                return;
            }
            SoundCmd(a, log);
        }

        static void SoundsAuditCmd(Action<string> log)
        {
            var all = TsundereSoundCatalog.All;
            int total = all != null ? all.Count : 0;
            int present = 0;
            int missing = 0;
            if (all != null)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    var e = all[i];
                    if (e == null || string.IsNullOrEmpty(e.Id)) continue;
                    if (TsundereMod.HasEmbeddedWav(e.Id))
                    {
                        present++;
                    }
                    else
                    {
                        missing++;
                        log($"  MISSING WAV: {e.Id} (cat={e.Category}, act={e.Act})");
                    }
                }
            }
            log($"audit: {present}/{total} WAV assets present, {missing} missing");
        }

        // ------------------------------------------------------------------ v4.1.0 Photography, Camera, Save Load & Market QA Helpers

        static void PhotoShotCmd(string[] a, Action<string> log)
        {
            var cam = Camera.main;
            if (cam == null) { log("photoshot: no Camera.main"); return; }

            string rawName = a.Length > 1 ? a[1] : "shot";
            var sb = new StringBuilder(rawName.Length);
            for (int i = 0; i < rawName.Length; i++)
            {
                char ch = rawName[i];
                if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '_' || ch == '-')
                    sb.Append(ch);
            }
            string safeName = sb.Length > 0 ? sb.ToString() : "shot";
            float targetFov = Mathf.Clamp(F(a, 2, 50f), 20f, 110f);

            const int width = 1920;
            const int height = 1080;
            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture prevActive = RenderTexture.active;
            float prevFov = cam.fieldOfView;
            RenderTexture rt = null;
            Texture2D tex = null;

            try
            {
                rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                cam.fieldOfView = targetFov;
                cam.targetTexture = rt;
                cam.Render();

                RenderTexture.active = rt;
                tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
                tex.Apply();

                byte[] png = Il2CppImageConversionManager.EncodeToPNG(tex);
                if (png == null || png.Length == 0)
                {
                    log("photoshot: EncodeToPNG returned empty buffer");
                    return;
                }

                string shotsDir = Path.Combine(MelonEnvironment.UserDataDirectory, "TsundereSlime", "shots");
                Directory.CreateDirectory(shotsDir);
                string outPath = Path.Combine(shotsDir, safeName + ".png");
                File.WriteAllBytes(outPath, png);
                log($"photoshot: saved {outPath} ({width}x{height}, fov={targetFov:0.#}, bytes={png.Length})");
            }
            catch (Exception e)
            {
                log($"photoshot: failed ({e.Message})");
            }
            finally
            {
                if (cam != null)
                {
                    cam.targetTexture = prevTarget;
                    cam.fieldOfView = _fovLock > 0f ? _fovLock : prevFov;
                }
                RenderTexture.active = prevActive;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (tex != null) Object.Destroy(tex);
            }
        }

        static void ApplyLookAngles(float yaw, float pitch, out int controllers)
        {
            controllers = 0;
            foreach (var cc in Object.FindObjectsOfType<SRCharacterController>())
            {
                if (cc == null) continue;
                cc.Rotation = Quaternion.Euler(0f, yaw, 0f);
                controllers++;
            }
            foreach (var fc in Object.FindObjectsOfType<FirstPersonCameraController>())
            {
                if (fc == null) continue;
                fc.SetRotation(Quaternion.Euler(pitch, yaw, 0f));
                controllers++;
            }
        }

        static void CamCmd(string[] a, Action<string> log)
        {
            if (a.Length < 4)
            {
                var curCam = Camera.main;
                if (curCam == null) { log("cam: no Camera.main"); return; }
                Vector3 p = curCam.transform.position;
                Vector3 e = curCam.transform.eulerAngles;
                float pitch = e.x > 180f ? e.x - 360f : e.x;
                log($"cam pos=({p.x:0.00}, {p.y:0.00}, {p.z:0.00}) yaw={e.y:0.0} pitch={pitch:0.0} fov={curCam.fieldOfView:0.#}");
                return;
            }
            float x = F(a, 1, 0f);
            float y = F(a, 2, 0f);
            float z = F(a, 3, 0f);
            float yaw = F(a, 4, 0f);
            float pitchArg = F(a, 5, 0f);

            bool ok = World.TeleportPlayer(new Vector3(x, y, z));
            ApplyLookAngles(yaw, pitchArg, out int ctrls);
            log($"cam teleport={ok} pos=({x:0.00}, {y:0.00}, {z:0.00}) yaw={yaw:0.0} pitch={pitchArg:0.0} ({ctrls} controllers)");
        }

        static void CamLookCmd(string[] a, Action<string> log)
        {
            if (a.Length < 2) { log("camlook: usage camlook <yaw> [pitch] OR camlook <tx> <ty> <tz>"); return; }
            var cam = Camera.main;
            float yaw = F(a, 1, 0f);
            float pitch = F(a, 2, 0f);
            if (a.Length >= 4 && cam != null)
            {
                Vector3 target = new Vector3(F(a, 1, 0f), F(a, 2, 0f), F(a, 3, 0f));
                Vector3 d = target - cam.transform.position;
                yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            }
            ApplyLookAngles(yaw, pitch, out int ctrls);
            log($"camlook yaw={yaw:0.0} pitch={pitch:0.0} ({ctrls} controllers)");
        }

        static void GotoCmd(string[] a, Action<string> log)
        {
            if (a.Length < 4) { log("goto: usage goto <x> <y> <z> [yaw]"); return; }
            float x = F(a, 1, 0f);
            float y = F(a, 2, 0f);
            float z = F(a, 3, 0f);
            bool ok = World.TeleportPlayer(new Vector3(x, y, z));
            if (a.Length >= 5)
            {
                float yaw = F(a, 4, 0f);
                ApplyLookAngles(yaw, 0f, out int ctrls);
                log($"goto teleport={ok} pos=({x:0.00}, {y:0.00}, {z:0.00}) yaw={yaw:0.0} ({ctrls} controllers)");
                return;
            }
            log($"goto teleport={ok} pos=({x:0.00}, {y:0.00}, {z:0.00})");
        }

        static void FovCmd(string[] a, Action<string> log)
        {
            var cam = Camera.main;
            if (a.Length < 2 || string.Equals(a[1], "status", StringComparison.OrdinalIgnoreCase))
            {
                float cur = cam != null ? cam.fieldOfView : -1f;
                log($"fov current={cur:0.#} lock={(_fovLock > 0f ? _fovLock.ToString("0.#", CultureInfo.InvariantCulture) : "off")}");
                return;
            }
            if (string.Equals(a[1], "off", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a[1], "reset", StringComparison.OrdinalIgnoreCase))
            {
                _fovLock = 0f;
                if (cam != null && _savedFov > 0f) cam.fieldOfView = _savedFov;
                _savedFov = -1f;
                log("fov: lock cleared");
                return;
            }
            float deg = Mathf.Clamp(F(a, 1, 50f), 20f, 110f);
            if (cam != null && _savedFov <= 0f) _savedFov = cam.fieldOfView;
            _fovLock = deg;
            if (cam != null) cam.fieldOfView = deg;
            log($"fov -> locked {deg:0.#}");
        }

        static void LoadSaveCmd(string[] a, Action<string> log)
        {
            string saveName = a.Length > 1 ? a[1].Trim() : "20261211115556_6";
            MelonCoroutines.Start(LoadSaveCo(saveName));
            log($"loadsave: queued hands-free load for '{saveName}' (autosave will be disabled)");
        }

        static IEnumerator LoadSaveCo(string saveName)
        {
            void LogCo(string m)
            {
                if (TsundereMod.Log != null) TsundereMod.Log.Msg("[tsun] " + m);
            }

            try
            {
                var prompt = Object.FindObjectOfType<StandaloneEngagementPrompt>();
                if (prompt != null && prompt.isActiveAndEnabled)
                {
                    LogCo("loadsave: dismissing StandaloneEngagementPrompt");
                    try { prompt.OnSuccessfullyEstablishedUser(); } catch { }
                }
            }
            catch { }

            float deadline = Time.unscaledTime + 10.0f;
            Il2CppMonomiPark.SlimeRancher.AutoSaveDirector asd = null;
            while (Time.unscaledTime < deadline)
            {
                var gc = GameContext.Instance;
                if (gc != null && gc.AutoSaveDirector != null)
                {
                    asd = gc.AutoSaveDirector;
                    break;
                }
                yield return new WaitForSecondsRealtime(0.25f);
            }

            if (asd == null)
            {
                LogCo("loadsave: AutoSaveDirector not ready after 10s");
                yield break;
            }

            // Always disable autosave before loading a test save so user saves are never overwritten
            try { asd.SetAutosaveDisabled(true); } catch { }

            yield return new WaitForSecondsRealtime(0.35f);

            Summary best = null;
            try
            {
                bool useLatest = string.IsNullOrEmpty(saveName) ||
                                 string.Equals(saveName, "continue", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(saveName, "latest", StringComparison.OrdinalIgnoreCase);

                if (!useLatest)
                {
                    var saves = asd.GetSavesByGameName(saveName);
                    if (saves != null)
                    {
                        for (int i = 0; i < saves.Count; i++)
                        {
                            var s = saves[i];
                            if (s != null && !s.IsInvalid && (best == null || s.SaveNumber > best.SaveNumber))
                                best = s;
                        }
                    }
                }

                if (best == null && useLatest)
                {
                    best = asd.GetSaveToContinue();
                }

                if (best == null)
                {
                    var allMap = asd.AvailableGamesByGameName();
                    if (allMap != null)
                    {
                        foreach (var kv in allMap)
                        {
                            if (kv.Key == null || kv.Value == null) continue;
                            if (!useLatest && kv.Key.IndexOf(saveName, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            for (int i = 0; i < kv.Value.Count; i++)
                            {
                                var s = kv.Value[i];
                                if (s != null && !s.IsInvalid && (best == null || s.SaveNumber > best.SaveNumber))
                                    best = s;
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                LogCo($"loadsave: lookup failed ({e.Message})");
                yield break;
            }

            if (best == null)
            {
                LogCo($"loadsave: save '{saveName}' not found");
                yield break;
            }

            try
            {
                var ms = new Il2CppSystem.IO.MemoryStream();
                asd._storageProvider.GetGameData(best.SaveName, ms);
                ms.Seek(0L, Il2CppSystem.IO.SeekOrigin.Begin);
                asd.SetAutosaveDisabled(true);
                LogCo($"loadsave: BeginLoad name='{best.Name}' save='{best.SaveName}' (#{best.SaveNumber}) autosaveDisabled=true");
                asd.BeginLoad(best.SaveIdentifier, ms.Cast<Il2CppSystem.IO.Stream>());
            }
            catch (Exception e)
            {
                LogCo($"loadsave: BeginLoad failed ({e.Message})");
            }
        }

        static void MarketSellCmd(string[] a, Action<string> log)
        {
            if (!World.InGame || TsundereMod.PlortType == null)
            {
                log("marketsell: not in game or TsunderePlort unavailable");
                return;
            }
            int count = Mathf.Clamp((int)F(a, 1, 1f), 1, 25);
            var cam = Camera.main;
            Vector3 from = cam != null ? cam.transform.position : World.PlayerPos;

            ScorePlort best = null;
            float bestDistSqr = float.MaxValue;
            foreach (var sp in Object.FindObjectsOfType<ScorePlort>())
            {
                if (sp == null) continue;
                float d2 = (sp.transform.position - from).sqrMagnitude;
                if (d2 < bestDistSqr)
                {
                    bestDistSqr = d2;
                    best = sp;
                }
            }

            if (best == null)
            {
                log("marketsell: no ScorePlort intake loaded");
                return;
            }

            var col = best.GetComponent<Collider>();
            Vector3 intakePos = col != null ? col.bounds.center : best.transform.position;
            int spawned = 0;
            for (int i = 0; i < count; i++)
            {
                var go = World.Spawn(TsundereMod.PlortType, intakePos + Vector3.up * (0.12f * i));
                if (go != null) spawned++;
            }

            log($"marketsell: dropped {spawned}/{count}x TsunderePlort into {best.gameObject.name} at ({intakePos.x:0.00}, {intakePos.y:0.00}, {intakePos.z:0.00}) ({Mathf.Sqrt(bestDistSqr):0.0}m)");
        }

        static void ReactCmd(string[] a, Action<string> log)
        {
            var beh = NearestBehaviour();
            if (beh == null) { log("react: no Tsundere slime found"); return; }
            string kind = a.Length > 1 ? a[1].Trim().ToLowerInvariant() : "wrongfood";
            switch (kind)
            {
                case "wrongfood":
                case "carrot":
                case "snub":
                    {
                        var carrot = Idents.FindByHints(new[] { "Carrot" }, IdentKind.Food);
                        GameObject foodGo = carrot != null
                            ? World.Spawn(carrot, beh.transform.position + beh.transform.forward * 0.55f + Vector3.up * 0.25f)
                            : null;
                        if (foodGo != null) _spawned.Add(foodGo);
                        Rigidbody foodRb = foodGo != null ? foodGo.GetComponent<Rigidbody>() : null;
                        beh.TriggerWrongFoodSnub(foodGo, foodRb);
                        log("react -> WrongFoodSnub (PickyFoodKick)");
                        break;
                    }
                case "hit":
                case "hitbyobject":
                    beh.TriggerHitByObject();
                    log("react -> HitByObject (MorningAlarmTantrum)");
                    break;
                case "tarr":
                case "tarrpanic":
                    beh.TriggerTarrPanic(beh.transform.position + beh.transform.forward * 3.0f);
                    log("react -> TarrPanic (PanicZhenshchina)");
                    break;
                case "rival":
                case "rivalry":
                    {
                        TsundereSlimeBehaviour peer = null;
                        float best = float.MaxValue;
                        for (int i = 0; i < TsundereSlimeBehaviour.All.Count; i++)
                        {
                            var b = TsundereSlimeBehaviour.All[i];
                            if (b == null || b.Pointer == beh.Pointer) continue;
                            float d = (b.transform.position - beh.transform.position).sqrMagnitude;
                            if (d < best) { best = d; peer = b; }
                        }
                        beh.TriggerTwinRivalry(peer);
                        log($"react -> TsundereRivalChat (peer={(peer != null ? peer.gameObject.name : "none")})");
                        break;
                    }
                case "largo":
                case "largoshock":
                    beh.TriggerLargoGrowShock();
                    log("react -> LargoGrowShock (YameteShiver)");
                    break;
                default:
                    log($"react: unknown kind '{kind}' (wrongfood|hit|tarr|rival|largoshock)");
                    break;
            }
        }

        static void VacCmd(string[] a, Action<string> log)
        {
            bool show = a.Length > 1 && string.Equals(a[1], "on", StringComparison.OrdinalIgnoreCase);
            if (show)
            {
                int cnt = _hiddenVac.Count;
                RestoreVac();
                log($"vac shown ({cnt} renderers)");
                return;
            }
            var cam = Camera.main;
            if (cam == null) { log("vac: no camera"); return; }
            var root = cam.transform.root;
            int hidden = 0;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled) continue;
                if ((r.transform.position - cam.transform.position).sqrMagnitude > 4f) continue;
                r.enabled = false;
                _hiddenVac.Add(r);
                hidden++;
            }
            log($"vac hidden ({hidden} renderers)");
        }

        static void PediaCmd(string[] a, Action<string> log)
        {
            string mode = a.Length > 1 ? a[1].Trim().ToLowerInvariant() : "open";
            switch (mode)
            {
                case "open":
                case "base":
                    TsunderePedia.OpenBasePedia(unlockOnly: false, out string openMsg);
                    log(openMsg);
                    break;

                case "radiant":
                case "rad":
                    {
                        bool unlockOnly = a.Length > 2 && string.Equals(a[2], "unlock", StringComparison.OrdinalIgnoreCase);
                        TsunderePedia.OpenRadiantPedia(unlockOnly, out string radMsg);
                        log(radMsg);
                        break;
                    }

                case "unlock":
                    {
                        string target = a.Length > 2 ? a[2].Trim().ToLowerInvariant() : "all";
                        if (target == "radiant" || target == "rad")
                        {
                            TsunderePedia.OpenRadiantPedia(unlockOnly: true, out string m1);
                            log(m1);
                        }
                        else if (target == "base")
                        {
                            TsunderePedia.OpenBasePedia(unlockOnly: true, out string m2);
                            log(m2);
                        }
                        else
                        {
                            TsunderePedia.OpenBasePedia(unlockOnly: true, out string mBase);
                            TsunderePedia.OpenRadiantPedia(unlockOnly: true, out string mRad);
                            log($"{mBase} | {mRad}");
                        }
                        break;
                    }

                case "status":
                case "info":
                    {
                        string basePid = TsunderePedia.BaseEntry != null ? (TsunderePedia.BaseEntry.PersistenceId ?? "null") : "null";
                        string radPid = TsunderePedia.RadiantEntry != null ? (TsunderePedia.RadiantEntry.PersistenceId ?? "null") : "null";
                        log($"pedia: {TsunderePedia.DescribeStatus()} basePid={basePid} radPid={radPid} savedGame={TsunderePersistence.ActiveGameName} savedActors={TsunderePersistence.SavedActorCount}");
                        break;
                    }

                default:
                    log($"pedia: unknown arg '{mode}' (open|radiant|unlock|status)");
                    break;
            }
        }

        static void StatusCmd(Action<string> log)
        {
            int live = 0;
            int radiantLive = 0;
            for (int i = TsundereSlimeBehaviour.All.Count - 1; i >= 0; i--)
            {
                var b = TsundereSlimeBehaviour.All[i];
                if (b == null) continue;
                live++;
                if (b.gameObject != null && TsundereRadiant.IsRadiantActor(b.gameObject))
                    radiantLive++;
            }

            int price = -1;
            var econ = SceneContext.Instance != null ? SceneContext.Instance.PlortEconomyDirector : null;
            if (econ != null && TsundereMod.PlortType != null)
            {
                try
                {
                    if (econ.TryGetMarketValues(TsundereMod.PlortType, out int cur, out _))
                        price = cur;
                    else if (econ._currValueMap != null && econ._currValueMap.ContainsKey(TsundereMod.PlortType))
                    {
                        var ce = econ._currValueMap[TsundereMod.PlortType];
                        if (ce != null) price = Mathf.RoundToInt(ce.CurrValue);
                    }
                }
                catch { }
            }
            int catalogCount = 0;
            try { catalogCount = TsundereSoundCatalog.All.Count; } catch { }
            TsundereInventoryChat.HasTsundereInVacpack(out int vacCount, out int vacSlot);

            var near = NearestBehaviour();
            string nearInfo = "none";
            if (near != null && near.gameObject != null)
            {
                TsundereChoreography.IsPerforming(near.gameObject, out var actStyle);
                bool playing = TsundereAudioPlayer.IsPlayingOn(near.gameObject);
                bool isRad = TsundereRadiant.IsRadiantActor(near.gameObject);
                float curScale = near.transform.localScale.x;
                float canonScale = near.CanonicalScale.x;
                long actorId = near.TryGetActorId();
                nearInfo = $"{near.gameObject.name} id={actorId} scale={curScale:0.00}/{canonScale:0.00} radiant={isRad} mood={near.CurrentMood} trust={near.Trust:0.00} act={actStyle} canChoreo={near.CanStartChoreography} audio={playing} largo={near.IsLargo}";
            }

            log($"active={live} radiant={radiantLive} curlRigs={TsundereCurlPhysics.ActiveRigCount} bubbles={TsundereSpeechHud.ActiveBubbleCount} sounds={catalogCount} voiceLang={TsundereConfig.CurrentVoiceLanguage} pauseUi={TsunderePauseSettingsUi.IsVisible} homes={TsundereSpawns.LoadedHomeCount} toys={TsundereToy.CountLiveToys()} theater={TsundereAbsurdTheater.ActiveCount} showcase={TsundereShowcase.State}({TsundereShowcase.CurrentChapterNumber}/{TsundereShowcase.TotalChapterCount}) pedia=({TsunderePedia.DescribeStatus()}) savedActors={TsunderePersistence.SavedActorCount} inVac={vacCount}(slot={vacSlot}) questCalls={TsundereQuestHooks.CallsIntercepted} lastBeatrix={TsunderePlayerWatcher.LastAction} plortPrice={price} nearest=({nearInfo})");
        }

        static void ClearCmd(Action<string> log)
        {
            TsundereShowcase.Stop();
            _fovLock = 0f;
            if (_savedFov > 0f && Camera.main != null) Camera.main.fieldOfView = _savedFov;
            _savedFov = -1f;
            ClearFrozen();
            TsundereAudioPlayer.StopAll();
            TsundereChoreography.ClearAll();
            TsundereAbsurdTheater.ClearAll();
            TsundereCurlPhysics.ClearAll();
            TsundereEmoteProps.ClearAll();
            TsundereInventoryChat.Clear();
            TsundereSpeechHud.Clear();

            int removed = 0;
            var seen = new HashSet<IntPtr>();

            for (int i = 0; i < _spawned.Count; i++)
            {
                var go = _spawned[i];
                if (go == null) continue;
                seen.Add(go.Pointer);
                World.Despawn(go, "TsundereSlime.DevCmd");
                removed++;
            }
            _spawned.Clear();

            var cam = Camera.main;
            if (cam != null)
            {
                Vector3 cp = cam.transform.position;
                for (int i = TsundereSlimeBehaviour.All.Count - 1; i >= 0; i--)
                {
                    var beh = TsundereSlimeBehaviour.All[i];
                    if (beh == null) continue;
                    var go = beh.gameObject;
                    if (go == null || seen.Contains(go.Pointer)) continue;
                    if ((go.transform.position - cp).sqrMagnitude <= 25f * 25f)
                    {
                        World.Despawn(go, "TsundereSlime.DevCmd");
                        removed++;
                    }
                }

                if (TsundereMod.PlortType != null)
                {
                    foreach (var ia in World.ActorsNear(cp, 25f))
                    {
                        if (ia == null || ia.identType == null) continue;
                        if (ia.identType.Pointer == TsundereMod.PlortType.Pointer)
                        {
                            var pGo = ia.gameObject;
                            if (pGo != null && seen.Add(pGo.Pointer))
                                World.Despawn(pGo, "TsundereSlime.DevCmd");
                        }
                    }
                }
            }
            log($"cleared {removed} slime(s), unfrozen, stopped audio/choreo/emotes, HUDs cleared");
        }

        static TsundereSlimeBehaviour NearestBehaviour()
        {
            var cam = Camera.main;
            Vector3 p = cam != null ? cam.transform.position : World.PlayerPos;
            TsundereSlimeBehaviour best = null;
            float bestSqr = float.MaxValue;
            for (int i = TsundereSlimeBehaviour.All.Count - 1; i >= 0; i--)
            {
                var b = TsundereSlimeBehaviour.All[i];
                if (b == null) { TsundereSlimeBehaviour.All.RemoveAt(i); continue; }
                float sqr = (b.transform.position - p).sqrMagnitude;
                if (sqr < bestSqr) { bestSqr = sqr; best = b; }
            }
            return best;
        }

        // ------------------------------------------------------------------ Parsers

        static bool TryParseMoodWithAlias(string raw, out TsundereMood mood)
        {
            if (TsundereLines.TryParseMood(raw, out mood)) return true;
            switch ((raw ?? "").Trim().ToLowerInvariant())
            {
                case "tsun":
                case "proud":
                    mood = TsundereMood.ProudTsun; return true;
                case "pout":
                case "turn":
                case "hmph":
                    mood = TsundereMood.PoutTurnAway; return true;
                case "jealous":
                case "angry":
                case "tantrum":
                    mood = TsundereMood.JealousTantrum; return true;
                case "blush":
                case "flustered":
                case "shy":
                    mood = TsundereMood.FlusteredBlush; return true;
                case "dere":
                case "secret":
                    mood = TsundereMood.SecretDere; return true;
                default:
                    return false;
            }
        }

        static bool TryParseActStyle(string raw, out TsundereActStyle style)
        {
            style = TsundereActStyle.None;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (Enum.TryParse(s, true, out style) && Enum.IsDefined(typeof(TsundereActStyle), style)) return true;

            switch (s.ToLowerInvariant())
            {
                case "talk": case "bounce": style = TsundereActStyle.TalkBounce; return true;
                case "mc": case "chomp": case "eat": style = TsundereActStyle.MinecraftChomp; return true;
                case "idol": case "dance": case "tsun": style = TsundereActStyle.IdolTsunDance; return true;
                case "phonk": case "drift": case "spin": style = TsundereActStyle.PhonkDriftSpin; return true;
                case "chekushka": case "folk": style = TsundereActStyle.ChekushkaFolkHop; return true;
                case "elmo": case "god": case "ascend": style = TsundereActStyle.ElmoGodAscension; return true;
                case "jojo": case "menacing": style = TsundereActStyle.JoJoMenacingPose; return true;
                case "eagle": case "orla": style = TsundereActStyle.EagleDiveScream; return true;
                case "panic": case "zhenshchina": style = TsundereActStyle.PanicZhenshchina; return true;
                case "bobuliatsiia": case "chaos": style = TsundereActStyle.BobuliatsiiaChaos; return true;
                case "stealth": case "ninja": case "squat": style = TsundereActStyle.StealthNinjaSquat; return true;
                case "alarm": case "morning": case "wakeup": style = TsundereActStyle.MorningAlarmTantrum; return true;
                case "sad": case "violin": case "puddle": style = TsundereActStyle.SadViolinPuddle; return true;
                case "yamete": case "shiver": style = TsundereActStyle.YameteShiver; return true;
                case "batia": case "swagger": style = TsundereActStyle.BatiaSwagger; return true;
                case "sax": case "romance": style = TsundereActStyle.SaxophoneRomance; return true;
                case "lobotomy": case "twitch": style = TsundereActStyle.LobotomyTwitch; return true;
                case "march": case "parade": style = TsundereActStyle.MarchParade; return true;
                case "laugh": case "giggle": style = TsundereActStyle.LaughGiggle; return true;
                case "ruffle": case "hair": case "hairruffle": case "hairfix": style = TsundereActStyle.HairRuffleFix; return true;
                case "picky": case "kick": case "foodkick": case "snub": style = TsundereActStyle.PickyFoodKick; return true;
                case "dazzled": case "shield": case "blind": case "flashlight": style = TsundereActStyle.DazzledShield; return true;
                case "sleepy": case "nod": case "drowsy": style = TsundereActStyle.SleepyHeadNod; return true;
                case "camera": case "photo": case "idolpose": case "camerapose": style = TsundereActStyle.CameraIdolPose; return true;
                case "airplane": case "plane": case "crash": case "turbina": style = TsundereActStyle.AirplaneCrash; return true;
                case "scooter": case "samokat": style = TsundereActStyle.ScooterDrift; return true;
                case "tank": case "probitie": style = TsundereActStyle.TankProbitie; return true;
                case "helm": case "shturval": case "captain": style = TsundereActStyle.CaptainHelm; return true;
                case "bonk": case "hammer": case "mallet": style = TsundereActStyle.GiantBonkHammer; return true;
                case "ufo": case "saucer": case "abduction": style = TsundereActStyle.UfoAbduction; return true;
                case "alarmkick": case "clock": case "budilnik": style = TsundereActStyle.AlarmClockKick; return true;
                case "metalpipe": case "pipe": style = TsundereActStyle.MetalPipeDrop; return true;
                case "zawarudo": case "timestop": case "dio": style = TsundereActStyle.ZaWarudoStop; return true;
                case "titan": case "lightning": case "aot": style = TsundereActStyle.TitanLightning; return true;
                case "nuke": case "nuclear": case "button": style = TsundereActStyle.NuclearButton; return true;
                case "siren": case "police": case "emergency": style = TsundereActStyle.EmergencySiren; return true;
                case "yippee": case "party": case "confetti": style = TsundereActStyle.YippeeParty; return true;
                case "wings": case "fairy": case "mahou": style = TsundereActStyle.FairyWingsFly; return true;
                case "pacifier": case "baby": case "gugugaga": style = TsundereActStyle.BabyPacifier; return true;
                case "boombox": case "dj": case "hardbass": style = TsundereActStyle.BoomboxSquat; return true;
                case "raincloud": case "storm": case "cloud": style = TsundereActStyle.RaincloudStorm; return true;
                case "crown": case "ojou": case "royal": style = TsundereActStyle.RoyalCrownOjou; return true;
                case "helicopter": case "copter": case "heli": style = TsundereActStyle.HelicopterSpin; return true;
                case "anvil": case "crush": case "100t": style = TsundereActStyle.AnvilCrush; return true;
                case "radar": case "holo": case "scan": style = TsundereActStyle.RadarHoloScan; return true;
            }
            foreach (TsundereActStyle val in Enum.GetValues(typeof(TsundereActStyle)))
            {
                if (val.ToString().IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) { style = val; return true; }
            }
            return false;
        }

        static bool TryParseFaceExpr(string raw, out TsundereFaceExpr expr)
        {
            expr = TsundereFaceExpr.Auto;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (string.Equals(s, "off", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "reset", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "clear", StringComparison.OrdinalIgnoreCase))
            {
                expr = TsundereFaceExpr.Auto;
                return true;
            }
            return Enum.TryParse(s, true, out expr) && Enum.IsDefined(typeof(TsundereFaceExpr), expr);
        }

        static bool TryParseEmoteKind(string raw, out TsundereEmoteKind kind)
        {
            kind = TsundereEmoteKind.None;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (Enum.TryParse(s, true, out kind) && Enum.IsDefined(typeof(TsundereEmoteKind), kind)) return true;

            switch (s.ToLowerInvariant())
            {
                case "off": case "clear": kind = TsundereEmoteKind.None; return true;
                case "anger": case "vein": kind = TsundereEmoteKind.AngerVein; return true;
                case "heart": case "hearts": kind = TsundereEmoteKind.FloatingHearts; return true;
                case "note": case "notes": case "music": kind = TsundereEmoteKind.MusicNotes; return true;
                case "sweat": case "drop": kind = TsundereEmoteKind.SweatDrop; return true;
                case "crumb": case "crumbs": case "food": kind = TsundereEmoteKind.FoodCrumbs; return true;
                default: return false;
            }
        }

        static bool TryParseInvTrigger(string raw, out TsundereInventoryTrigger trig)
        {
            trig = TsundereInventoryTrigger.PocketIdle;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (Enum.TryParse(s, true, out trig) && Enum.IsDefined(typeof(TsundereInventoryTrigger), trig)) return true;

            switch (s.ToLowerInvariant())
            {
                case "cap": case "capture": trig = TsundereInventoryTrigger.Captured; return true;
                case "sel": case "select": case "selected": trig = TsundereInventoryTrigger.SlotSelected; return true;
                case "scroll": case "scrolled": case "past": trig = TsundereInventoryTrigger.ScrolledPast; return true;
                case "crowd": case "crowded": trig = TsundereInventoryTrigger.Overcrowded; return true;
                case "rival": case "neighbor": trig = TsundereInventoryTrigger.RivalNeighbor; return true;
                case "shake": case "shaken": case "sprint": trig = TsundereInventoryTrigger.ShakenSprintJetpack; return true;
                case "fire": case "fired": case "shoot": trig = TsundereInventoryTrigger.FiredOut; return true;
                case "idle": case "pocket": trig = TsundereInventoryTrigger.PocketIdle; return true;
                case "quest": case "call": case "jealous": trig = TsundereInventoryTrigger.QuestCallJealous; return true;
                default: return false;
            }
        }

        static bool TryParsePlayerAction(string raw, out TsunderePlayerAction act)
        {
            act = TsunderePlayerAction.None;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (Enum.TryParse(s, true, out act) && Enum.IsDefined(typeof(TsunderePlayerAction), act) && act != TsunderePlayerAction.None) return true;

            switch (s.ToLowerInvariant())
            {
                case "sprint": case "run": act = TsunderePlayerAction.SprintingBy; return true;
                case "jump": case "bunny": act = TsunderePlayerAction.BunnyJumping; return true;
                case "jetpack": case "hover": case "fly": act = TsunderePlayerAction.JetpackHover; return true;
                case "sneak": case "creep": act = TsunderePlayerAction.SneakCreep; return true;
                case "spin": case "orbit": act = TsunderePlayerAction.SpinOrbit; return true;
                case "pulse": case "pulsewave": case "ruffle": act = TsunderePlayerAction.PulseOrShoot; return true;
                case "afk": case "idle": act = TsunderePlayerAction.IdleAfk; return true;
                case "wake": case "wakeup": case "sleep": act = TsunderePlayerAction.WokeFromSleep; return true;
                case "hurt": case "damage": case "dmg": act = TsunderePlayerAction.TookDamage; return true;
                case "arrive": case "arrival": case "hello": act = TsunderePlayerAction.FreshArrival; return true;
                case "flashlight": case "light": case "shine": case "blind": act = TsunderePlayerAction.FlashlightShined; return true;
                case "photo": case "camera": case "frame": case "pose": act = TsunderePlayerAction.PhotoFraming; return true;
                case "night": case "drowsy": case "late": case "nightvisit": act = TsunderePlayerAction.NightVisit; return true;
                default: return false;
            }
        }
    }
}
