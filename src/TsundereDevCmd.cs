using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CottonLibrary.Forge;
using Il2Cpp;
using MelonLoader.Utils;
using UnityEngine;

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
                "tsun <showcase|spawn|spawnradiant|spawnlargo|testshrink|pose|unpose|jump|curls|mood|say|gift|boop|feed|trust|sound|elvoice|voice|act|face|emote|eatmc|questcall|inv|beatrix|react|time|vac|pedia|status|clear> - Tsundere Slime v4.0 dev commands",
                a =>
                {
                    if (a.Length < 2)
                    {
                        Out("Usage: tsun <showcase|spawn|spawnradiant|spawnlargo|testshrink|pose|unpose|jump|curls|mood|say|gift|boop|feed|trust|sound|elvoice|voice|act|face|emote|eatmc|questcall|inv|beatrix|react|time|vac|pedia|status|clear>");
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
                case "showcase":
                    ShowcaseCmd(a, Log);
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

            log($"active={live} radiant={radiantLive} curlRigs={TsundereCurlPhysics.ActiveRigCount} bubbles={TsundereSpeechHud.ActiveBubbleCount} sounds={catalogCount} voiceLang={TsundereConfig.CurrentVoiceLanguage} pauseUi={TsunderePauseSettingsUi.IsVisible} showcase={TsundereShowcase.State}({TsundereShowcase.CurrentChapterNumber}/{TsundereShowcase.TotalChapterCount}) pedia=({TsunderePedia.DescribeStatus()}) savedActors={TsunderePersistence.SavedActorCount} inVac={vacCount}(slot={vacSlot}) questCalls={TsundereQuestHooks.CallsIntercepted} lastBeatrix={TsunderePlayerWatcher.LastAction} plortPrice={price} nearest=({nearInfo})");
        }

        static void ClearCmd(Action<string> log)
        {
            TsundereShowcase.Stop();
            ClearFrozen();
            TsundereAudioPlayer.StopAll();
            TsundereChoreography.ClearAll();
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
