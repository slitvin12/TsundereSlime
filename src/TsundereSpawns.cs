using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using CottonLibrary.Forge;
using HarmonyLib;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppMonomiPark.SlimeRancher.Player;
using Il2CppMonomiPark.SlimeRancher.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TsundereSlime
{
    /// <summary>
    /// v4.1.0 Wild Spawn Locations, Deterministic SpawnHomes Groves &amp; Guaranteed Habitat Greeting:
    /// 1) Re-applies Tsundere SlimeSet.Member weights across Rainbow Fields (zonefields), Starlight Strand (zonestrand),
    ///    Ember Valley (zonegorge), and Powderfall Bluffs (zonebluffs) in DirectedActorSpawner Awake, CanSpawnSomething,
    ///    and Spawn (SR2 1.3.0 rebuilds spawner SlimeSets after Awake; CanSpawn/GetEligibleConstraints are NEVER patched
    ///    because Nullable&lt;float&gt; parameters crash Il2CppInterop trampolines).
    /// 2) Deterministic FNV-1a SpawnHomes (HomeFraction = 0.32f) designating ~32% of wild slime spawners as permanent
    ///    Tsundere Home Groves with 4x boosted share clamped to [0.28..0.72].
    /// 3) Guaranteed Wild Habitat Grove Greeting polling every 2.5s in active wild zones: when Beatrix is within 110m
    ///    of a loaded Home Grove with 0 live Tsundere slimes within 85m (600s per-grove cooldown), spawns 2 wild
    ///    Tsundere slimes via InstantiationHelpers.InstantiateActor onto validated flat ground.
    /// </summary>
    public static class TsundereSpawns
    {
        public const float HomeFraction = 0.32f;

        // Config-synced properties (updated by Wave 2 config/mod sync)
        public static bool UseSpawnHomes = true;
        public static bool GuaranteedGroves = true;
        public static float BaseShare = 0.10f;

        public static readonly string[] TargetZoneTokens =
        {
            "zonefields", // Rainbow Fields
            "zonestrand", // Starlight Strand
            "zonegorge",  // Ember Valley
            "zonebluffs"  // Powderfall Bluffs
        };

        private static readonly string[] ExcludedMemberTokens =
        {
            "gold",
            "lucky",
            "tarr",
            "yolky",
            "feral"
        };

        private sealed class HomeSpawnerRecord
        {
            public IntPtr SpawnerPtr;
            public DirectedActorSpawner Spawner;
            public string SceneName;
            public string SceneLower;
            public string SpawnerName;
            public string SpotKey;
            public Vector3 Position;
            public float HashVal;
        }

        private const float GrovePollIntervalSec = 2.5f;
        private const float GroveApproachRadius = 110.0f;
        private const float GroveEmptyCheckRadius = 85.0f;
        private const float GroveCooldownSec = 600.0f;

        private static readonly HashSet<IntPtr> TouchedSpawners = new HashSet<IntPtr>();
        private static readonly HashSet<IntPtr> HomeSpawnerSet = new HashSet<IntPtr>();
        private static readonly List<HomeSpawnerRecord> LoadedHomes = new List<HomeSpawnerRecord>(64);
        private static readonly Dictionary<string, int> AddedPerScene = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, float> GroveLastGreetingAt = new Dictionary<string, float>(StringComparer.Ordinal);

        private static bool _initialized;
        private static float _nextGrovePollAt;
        private static float _nextRescanAt;
        private static int _fastPostTeleportPolls;
        private static int _awakeLoggedCount;

        public static int TotalAwakeInjections { get; private set; }
        public static int TotalRuntimeReInjections { get; private set; }
        public static int TotalGroveGreetingSpawns { get; private set; }
        public static int LoadedHomeCount
        {
            get
            {
                PruneDeadHomes();
                return LoadedHomes.Count;
            }
        }

        // ------------------------------------------------------------------ Public Lifecycle & Diagnostics API

        public static void Init()
        {
            _initialized = true;
            if (TsundereConfig.SpawnShare != null)
            {
                BaseShare = Mathf.Clamp(TsundereConfig.SpawnShare.Value, 0f, 0.90f);
            }
            ScanLoadedSpawners();
        }

        public static void ClearSession()
        {
            TouchedSpawners.Clear();
            HomeSpawnerSet.Clear();
            LoadedHomes.Clear();
            AddedPerScene.Clear();
            GroveLastGreetingAt.Clear();
            _nextGrovePollAt = 0f;
            _nextRescanAt = 0f;
            _fastPostTeleportPolls = 0;
            _awakeLoggedCount = 0;
        }

        public static void Tick()
        {
            if (!_initialized) _initialized = true;

            float now = Time.unscaledTime;
            if (now < _nextGrovePollAt) return;
            if (_fastPostTeleportPolls > 0)
            {
                _fastPostTeleportPolls--;
                _nextGrovePollAt = now + 0.25f;
            }
            else
            {
                _nextGrovePollAt = now + GrovePollIntervalSec;
            }

            if (!IsActiveGameplayScene()) return;
            if (TsundereShowcase.IsActive) return;

            SlimeDefinition def = TsundereMod.SlimeDef;
            if (def == null || def.WasCollected || def.prefab == null) return;

            PruneDeadHomes();

            // Periodically index any spawners that streamed in before SlimeDef or without hitting Awake patch
            if (now >= _nextRescanAt)
            {
                _nextRescanAt = now + 8.0f;
                ScanLoadedSpawners();
            }

            if (!GuaranteedGroves || BaseShare <= 0.0001f) return;
            if (LoadedHomes.Count == 0) return;

            TryRunGuaranteedGroveGreeting(def, now);
        }

        public static string DescribeStatus()
        {
            PruneDeadHomes();

            int liveTsundere = 0;
            for (int i = TsundereSlimeBehaviour.All.Count - 1; i >= 0; i--)
            {
                TsundereSlimeBehaviour b = TsundereSlimeBehaviour.All[i];
                if (b != null && !b.IsLargo) liveTsundere++;
            }

            float homeShare = ComputeEffectiveHomeShare(BaseShare);
            StringBuilder sb = new StringBuilder(256);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "spawns baseShare={0:0.00} homes={1}(frac={2:0.00},homeShare={3:0.00},loaded={4},touched={5}) groves={6}(spawned={7}) awakeAdd={8} reAdd={9} livePure={10}",
                BaseShare,
                UseSpawnHomes,
                HomeFraction,
                homeShare,
                LoadedHomes.Count,
                TouchedSpawners.Count,
                GuaranteedGroves,
                TotalGroveGreetingSpawns,
                TotalAwakeInjections,
                TotalRuntimeReInjections,
                liveTsundere);

            if (AddedPerScene.Count > 0)
            {
                sb.Append(" scenes=[");
                bool first = true;
                foreach (KeyValuePair<string, int> kv in AddedPerScene)
                {
                    if (!first) sb.Append(", ");
                    first = false;
                    sb.Append(kv.Key).Append(':').Append(kv.Value);
                }
                sb.Append(']');
            }

            return sb.ToString();
        }

        public static string DescribeHomes(int maxCount = 15)
        {
            ScanLoadedSpawners();
            PruneDeadHomes();

            int cap = Mathf.Clamp(maxCount, 1, 100);
            Vector3 refPos = GetViewerReferencePosition();

            List<(float dist, HomeSpawnerRecord rec)> sorted = new List<(float, HomeSpawnerRecord)>(LoadedHomes.Count);
            Dictionary<string, int> perScene = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < LoadedHomes.Count; i++)
            {
                HomeSpawnerRecord h = LoadedHomes[i];
                if (h == null || h.Spawner == null || h.Spawner.WasCollected) continue;
                Transform tr = h.Spawner.transform;
                Vector3 pos = tr != null ? tr.position : h.Position;
                h.Position = pos;

                float dist = Vector3.Distance(refPos, pos);
                sorted.Add((dist, h));

                int prev = 0;
                perScene.TryGetValue(h.SceneName, out prev);
                perScene[h.SceneName] = prev + 1;
            }

            sorted.Sort((a, b) => a.dist.CompareTo(b.dist));

            StringBuilder sb = new StringBuilder(512);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "tsundereHomes useHomes={0} groves={1} loaded={2}",
                UseSpawnHomes,
                GuaranteedGroves,
                sorted.Count);

            if (perScene.Count > 0)
            {
                sb.Append(" [");
                bool first = true;
                foreach (KeyValuePair<string, int> kv in perScene)
                {
                    if (!first) sb.Append(", ");
                    first = false;
                    sb.Append(kv.Key).Append(" x").Append(kv.Value);
                }
                sb.Append(']');
            }

            int shown = Math.Min(cap, sorted.Count);
            float now = Time.unscaledTime;
            for (int i = 0; i < shown; i++)
            {
                var item = sorted[i];
                HomeSpawnerRecord r = item.rec;
                string groveId = r.SceneLower + "|" + r.SpotKey;
                bool cdActive = GroveLastGreetingAt.TryGetValue(groveId, out float lastAt) && (now - lastAt) < GroveCooldownSec;
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    " | #{0} {1:0.0}m {2}/{3} ({4:0.0},{5:0.0},{6:0.0}){7}",
                    i + 1,
                    item.dist,
                    r.SceneName,
                    r.SpawnerName,
                    r.Position.x,
                    r.Position.y,
                    r.Position.z,
                    cdActive ? " [greeted]" : "");
            }

            return sb.ToString();
        }

        public static bool TeleportPlayerToNearestHome(out string message)
        {
            if (!IsActiveGameplayScene())
            {
                message = "spawns tp: not in an active gameplay scene";
                return false;
            }

            ScanLoadedSpawners();
            PruneDeadHomes();

            if (LoadedHomes.Count == 0)
            {
                message = "spawns tp: 0 Tsundere Home Groves currently loaded (step outside into Rainbow Fields / Starlight Strand / Ember Valley / Powderfall Bluffs first)";
                return false;
            }

            Vector3 refPos = GetViewerReferencePosition();
            HomeSpawnerRecord best = null;
            float bestDist = float.MaxValue;
            bool bestWasActive = false;

            for (int i = 0; i < LoadedHomes.Count; i++)
            {
                HomeSpawnerRecord h = LoadedHomes[i];
                if (h == null || h.Spawner == null || h.Spawner.WasCollected) continue;
                GameObject go = h.Spawner.gameObject;
                if (go == null) continue;

                Transform tr = h.Spawner.transform;
                Vector3 p = tr != null ? tr.position : h.Position;
                h.Position = p;
                bool isActive = go.activeInHierarchy;
                float d = Vector3.Distance(refPos, p);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = h;
                    bestWasActive = isActive;
                }
            }

            if (best == null)
            {
                message = "spawns tp: no loaded Tsundere Home Grove found";
                return false;
            }

            Vector3 landing = FindSafeTeleportPointNear(best.Spawner, best.Position, bestWasActive);
            bool ok = World.TeleportPlayer(landing);
            if (!ok)
            {
                message = string.Format(
                    CultureInfo.InvariantCulture,
                    "spawns tp: World.TeleportPlayer failed toward {0}/{1} ({2:0.0},{3:0.0},{4:0.0})",
                    best.SceneName,
                    best.SpawnerName,
                    landing.x,
                    landing.y,
                    landing.z);
                return false;
            }

            // Poll rapidly over the next 1.5s so as soon as SECTR wakes the destination sector, GuaranteedGroves greets Beatrix
            _fastPostTeleportPolls = 6;
            _nextGrovePollAt = 0f;
            message = string.Format(
                CultureInfo.InvariantCulture,
                "teleported to Tsundere Home Grove {0}/{1} at ({2:0.0}, {3:0.0}, {4:0.0}) (was {5:0.0}m away, sectorActiveBefore={6})",
                best.SceneName,
                best.SpawnerName,
                landing.x,
                landing.y,
                landing.z,
                bestDist,
                bestWasActive);
            return true;
        }

        // ------------------------------------------------------------------ Deterministic FNV-1a Hash & Helpers

        public static float Hash01(string s)
        {
            uint h = 2166136261u;
            if (!string.IsNullOrEmpty(s))
            {
                for (int i = 0; i < s.Length; i++)
                {
                    h ^= s[i];
                    h *= 16777619u;
                }
            }
            h ^= h >> 13;
            h *= 0x5bd1e995u;
            h ^= h >> 15;
            return (h & 0xFFFFFFu) / (float)0x1000000;
        }

        public static string PosKey(Vector3 p)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0},{1},{2}",
                Mathf.RoundToInt(p.x),
                Mathf.RoundToInt(p.y),
                Mathf.RoundToInt(p.z));
        }

        public static bool IsTargetWildScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return false;
            for (int i = 0; i < TargetZoneTokens.Length; i++)
            {
                if (sceneName.IndexOf(TargetZoneTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static float ComputeEffectiveHomeShare(float baseShare)
        {
            return Mathf.Clamp(baseShare * 4.0f, 0.28f, 0.72f);
        }

        private static bool IsWildSlimeSpawner(DirectedActorSpawner spawner)
        {
            if (spawner == null || spawner.WasCollected) return false;
            return spawner.TryCast<DirectedSlimeSpawner>() != null &&
                   spawner.TryCast<DirectedAnimalSpawner>() == null;
        }

        private static bool IsEligibleConstraintForHomes(DirectedActorSpawner spawner)
        {
            if (spawner == null) return false;
            var constraints = spawner.Constraints;
            if (constraints == null || constraints.Length == 0) return false;

            for (int cIdx = 0; cIdx < constraints.Length; cIdx++)
            {
                DirectedActorSpawner.SpawnConstraint c = constraints[cIdx];
                if (c == null || c.Feral || c.Slimeset == null) continue;
                var members = c.Slimeset.Members;
                if (members == null || members.Length == 0) continue;

                bool skip = false;
                bool anySlime = false;
                for (int mIdx = 0; mIdx < members.Length; mIdx++)
                {
                    SlimeSet.Member m = members[mIdx];
                    if (m == null || m.IdentType == null) continue;
                    string nm = m.IdentType.name != null ? m.IdentType.name : "";
                    if (ContainsExcludedToken(nm))
                    {
                        skip = true;
                        break;
                    }
                    if (m.IdentType.TryCast<SlimeDefinition>() != null)
                        anySlime = true;
                }
                if (!skip && anySlime) return true;
            }
            return false;
        }

        private static bool ContainsExcludedToken(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            for (int i = 0; i < ExcludedMemberTokens.Length; i++)
            {
                if (name.IndexOf(ExcludedMemberTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ Spawner Hook & SlimeSet Member Injection

        internal static void OnSpawnerAwake(DirectedActorSpawner spawner)
        {
            if (spawner == null || !IsWildSlimeSpawner(spawner)) return;

            GameObject go = spawner.gameObject;
            if (go == null) return;
            string rawScene = go.scene.name;
            if (!IsTargetWildScene(rawScene)) return;

            string sceneName = rawScene != null ? rawScene : "";
            string sceneLower = sceneName.ToLowerInvariant();
            Transform tr = spawner.transform;
            if (tr == null) return;

            Vector3 pos = tr.position;
            string posKey = PosKey(pos);
            float hashVal = Hash01("Tsundere|" + sceneLower + "|" + posKey);
            bool isHome = hashVal < HomeFraction;

            TouchedSpawners.Add(spawner.Pointer);

            if (isHome && IsEligibleConstraintForHomes(spawner) && HomeSpawnerSet.Add(spawner.Pointer))
            {
                LoadedHomes.Add(new HomeSpawnerRecord
                {
                    SpawnerPtr = spawner.Pointer,
                    Spawner = spawner,
                    SceneName = sceneName,
                    SceneLower = sceneLower,
                    SpawnerName = spawner.name != null ? spawner.name : "Spawner",
                    SpotKey = posKey,
                    Position = pos,
                    HashVal = hashVal
                });
            }

            int added = ApplyToSpawner(spawner, sceneLower, isHome);
            if (added <= 0) return;

            TotalAwakeInjections += added;
            int prev = 0;
            AddedPerScene.TryGetValue(sceneLower, out prev);
            AddedPerScene[sceneLower] = prev + added;

            if (_awakeLoggedCount < 4 && TsundereMod.Log != null)
            {
                _awakeLoggedCount++;
                TsundereMod.Log.Msg(string.Format(
                    CultureInfo.InvariantCulture,
                    "[TsundereSpawns] Awake {0}/{1} at ({2:0.0},{3:0.0},{4:0.0}) home={5} +{6} constraint(s)",
                    sceneName,
                    spawner.name != null ? spawner.name : "Spawner",
                    pos.x,
                    pos.y,
                    pos.z,
                    isHome,
                    added));
            }
        }

        internal static void BeforeSpawnCheck(DirectedActorSpawner spawner)
        {
            if (spawner == null || spawner.WasCollected) return;

            IntPtr ptr = spawner.Pointer;
            if (!TouchedSpawners.Contains(ptr))
            {
                // Lazily register if spawner awoke before our mod initialized
                if (!IsWildSlimeSpawner(spawner)) return;
                GameObject go = spawner.gameObject;
                if (go == null || !IsTargetWildScene(go.scene.name)) return;
                OnSpawnerAwake(spawner);
                return;
            }

            GameObject sGo = spawner.gameObject;
            if (sGo == null) return;
            string rawScene = sGo.scene.name;
            if (!IsTargetWildScene(rawScene)) return;

            string sceneLower = rawScene.ToLowerInvariant();
            bool isHome = HomeSpawnerSet.Contains(ptr);
            if (!isHome)
            {
                Transform tr = spawner.transform;
                if (tr != null)
                {
                    isHome = Hash01("Tsundere|" + sceneLower + "|" + PosKey(tr.position)) < HomeFraction;
                }
            }

            int reAdded = ApplyToSpawner(spawner, sceneLower, isHome);
            if (reAdded > 0)
            {
                TotalRuntimeReInjections += reAdded;
            }
        }

        private static int ApplyToSpawner(DirectedActorSpawner spawner, string sceneLower, bool isHome)
        {
            SlimeDefinition def = TsundereMod.SlimeDef;
            if (def == null || def.WasCollected || def.prefab == null) return 0;

            float baseShare = Mathf.Clamp(BaseShare, 0f, 0.90f);
            if (baseShare <= 0.0001f) return 0;

            float targetShare;
            if (UseSpawnHomes)
            {
                if (!isHome) return 0;
                targetShare = ComputeEffectiveHomeShare(baseShare);
            }
            else
            {
                targetShare = Mathf.Clamp(baseShare, 0.005f, 0.85f);
            }

            var constraints = spawner.Constraints;
            if (constraints == null || constraints.Length == 0) return 0;

            IntPtr ourPtr = def.Pointer;
            int addedCount = 0;

            for (int cIdx = 0; cIdx < constraints.Length; cIdx++)
            {
                DirectedActorSpawner.SpawnConstraint c = constraints[cIdx];
                if (c == null || c.Feral || c.Slimeset == null) continue;

                var members = c.Slimeset.Members;
                if (members == null || members.Length == 0) continue;

                float otherWeightSum = 0f;
                bool skipConstraint = false;
                bool anySlime = false;
                bool alreadyPresent = false;

                for (int mIdx = 0; mIdx < members.Length; mIdx++)
                {
                    SlimeSet.Member m = members[mIdx];
                    if (m == null || m.IdentType == null) continue;

                    if (m.IdentType.Pointer == ourPtr)
                    {
                        alreadyPresent = true;
                        break;
                    }

                    string nm = m.IdentType.name != null ? m.IdentType.name : "";
                    if (ContainsExcludedToken(nm))
                    {
                        skipConstraint = true;
                        break;
                    }

                    if (m.IdentType.TryCast<SlimeDefinition>() != null)
                        anySlime = true;

                    if (m.Weight > 0f)
                        otherWeightSum += m.Weight;
                }

                if (alreadyPresent || skipConstraint || !anySlime || otherWeightSum <= 0.0001f)
                    continue;

                float clampedP = Mathf.Clamp(targetShare, 0.005f, 0.85f);
                float weight = otherWeightSum * clampedP / Mathf.Max(0.12f, 1.0f - clampedP);

                Il2CppReferenceArray<SlimeSet.Member> updated =
                    new Il2CppReferenceArray<SlimeSet.Member>(members.Length + 1);
                for (int i = 0; i < members.Length; i++)
                {
                    updated[i] = members[i];
                }

                SlimeSet.Member tsundereMember = new SlimeSet.Member
                {
                    _prefab = def.prefab,
                    IdentType = def,
                    Weight = weight
                };
                updated[members.Length] = tsundereMember;
                c.Slimeset.Members = updated;
                addedCount++;
            }

            return addedCount;
        }

        private static void ScanLoadedSpawners()
        {
            if (!World.InGame) return;

            try
            {
                var allSpawners = Object.FindObjectsOfType<DirectedActorSpawner>(true);
                if (allSpawners == null) return;
                for (int i = 0; i < allSpawners.Length; i++)
                {
                    DirectedActorSpawner sp = allSpawners[i];
                    if (sp == null || sp.WasCollected) continue;
                    if (TouchedSpawners.Contains(sp.Pointer)) continue;
                    GameObject go = sp.gameObject;
                    if (go == null || !go.scene.IsValid() || !go.scene.isLoaded) continue;
                    OnSpawnerAwake(sp);
                }
            }
            catch { }
        }

        private static void PruneDeadHomes()
        {
            for (int i = LoadedHomes.Count - 1; i >= 0; i--)
            {
                HomeSpawnerRecord h = LoadedHomes[i];
                if (h == null || h.Spawner == null || h.Spawner.WasCollected)
                {
                    if (h != null) HomeSpawnerSet.Remove(h.SpawnerPtr);
                    LoadedHomes.RemoveAt(i);
                }
            }
        }

        // ------------------------------------------------------------------ Guaranteed Wild Habitat Grove Greeting

        private static void TryRunGuaranteedGroveGreeting(SlimeDefinition def, float nowUnscaled)
        {
            Vector3 playerPos = World.PlayerPos;
            float maxApproachSqr = GroveApproachRadius * GroveApproachRadius;

            HomeSpawnerRecord candidate = null;
            float bestDistSqr = maxApproachSqr;

            for (int i = 0; i < LoadedHomes.Count; i++)
            {
                HomeSpawnerRecord h = LoadedHomes[i];
                if (h == null || h.Spawner == null || h.Spawner.WasCollected) continue;

                GameObject spGo = h.Spawner.gameObject;
                if (spGo == null || !spGo.activeInHierarchy) continue;
                if (!IsTargetWildScene(spGo.scene.name)) continue;

                Vector3 pos = h.Spawner.transform.position;
                h.Position = pos;

                float dSqr = (pos - playerPos).sqrMagnitude;
                if (dSqr > bestDistSqr) continue;

                string groveId = h.SceneLower + "|" + h.SpotKey;
                if (GroveLastGreetingAt.TryGetValue(groveId, out float lastAt) &&
                    (nowUnscaled - lastAt) < GroveCooldownSec)
                {
                    continue;
                }

                bestDistSqr = dSqr;
                candidate = h;
            }

            if (candidate == null) return;

            // Verify 0 live Tsundere slimes exist within 85m of the home spawner
            if (HasAnyLiveTsundereNear(candidate.Position, def, GroveEmptyCheckRadius))
                return;

            string chosenGroveId = candidate.SceneLower + "|" + candidate.SpotKey;
            GroveLastGreetingAt[chosenGroveId] = nowUnscaled;

            SceneGroup sceneGroup = ResolveCurrentSceneGroup();
            if (sceneGroup == null) return;

            int spawned = 0;
            Vector3 firstSpawnPos = candidate.Position;

            for (int attempt = 0; attempt < 10 && spawned < 2; attempt++)
            {
                if (!TryFindSafeGroveGroundPoint(candidate.Spawner, candidate.Position, attempt, out Vector3 spawnPos))
                    continue;

                Quaternion rot = Quaternion.Euler(0f, World.Rand(0f, 360f), 0f);
                GameObject spawnedGo = InstantiateWildTsundereActor(def, sceneGroup, spawnPos, rot);
                if (spawnedGo != null)
                {
                    if (spawned == 0) firstSpawnPos = spawnPos;
                    spawned++;
                    TotalGroveGreetingSpawns++;
                }
            }

            if (spawned > 0 && TsundereMod.Log != null)
            {
                TsundereMod.Log.Msg(string.Format(
                    CultureInfo.InvariantCulture,
                    "[TsundereSpawns] Grove greeting spawned {0}x wild Tsundere at {1}/{2} ({3:0.0}, {4:0.0}, {5:0.0})",
                    spawned,
                    candidate.SceneName,
                    candidate.SpawnerName,
                    firstSpawnPos.x,
                    firstSpawnPos.y,
                    firstSpawnPos.z));
            }
        }

        private static bool HasAnyLiveTsundereNear(Vector3 center, SlimeDefinition def, float radius)
        {
            float radSqr = radius * radius;

            for (int i = TsundereSlimeBehaviour.All.Count - 1; i >= 0; i--)
            {
                TsundereSlimeBehaviour b = TsundereSlimeBehaviour.All[i];
                if (b == null) continue;
                GameObject go = b.gameObject;
                if (go == null || !go.activeInHierarchy) continue;
                if ((go.transform.position - center).sqrMagnitude <= radSqr)
                    return true;
            }

            try
            {
                IntPtr defPtr = def.Pointer;
                foreach (IdentifiableActor ia in World.ActorsNear(center, radius))
                {
                    if (ia == null || ia.identType == null) continue;
                    if (ia.identType.Pointer == defPtr)
                        return true;
                }
            }
            catch { }

            return false;
        }

        private static bool TryFindSafeGroveGroundPoint(
            DirectedActorSpawner spawner,
            Vector3 homeCenter,
            int attemptIndex,
            out Vector3 spawnPos)
        {
            Vector3 anchor = homeCenter;
            if (spawner != null && spawner.SpawnLocs != null && spawner.SpawnLocs.Length > 0)
            {
                GameObject locGo = spawner.SpawnLocs[attemptIndex % spawner.SpawnLocs.Length];
                if (locGo != null && locGo.transform != null)
                    anchor = locGo.transform.position;
            }

            float angle = (attemptIndex * 2.39996f) + World.Rand(-0.35f, 0.35f);
            float radius = attemptIndex < 2 ? World.Rand(0.8f, 2.2f) : World.Rand(1.4f, 3.8f);
            Vector3 probeOrigin = anchor + new Vector3(Mathf.Cos(angle) * radius, 4.5f, Mathf.Sin(angle) * radius);

            if (Physics.Raycast(probeOrigin, Vector3.down, out RaycastHit hit, 13.0f, World.GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y > 0.72f &&
                    hit.point.y > -40.0f &&
                    Mathf.Abs(hit.point.y - homeCenter.y) <= 8.0f)
                {
                    Vector3 candidate = hit.point + Vector3.up * 0.55f;
                    if (!Physics.CheckSphere(candidate + Vector3.up * 0.25f, 0.35f, World.GroundMask, QueryTriggerInteraction.Ignore))
                    {
                        spawnPos = candidate;
                        return true;
                    }
                }
            }

            spawnPos = homeCenter + Vector3.up * 0.55f;
            return false;
        }

        private static GameObject InstantiateWildTsundereActor(
            SlimeDefinition def,
            SceneGroup sceneGroup,
            Vector3 position,
            Quaternion rotation)
        {
            if (def == null || def.prefab == null || sceneGroup == null)
                return null;

            try
            {
                GameObject spawned = InstantiationHelpers.InstantiateActor(
                    def.prefab,
                    sceneGroup,
                    position,
                    rotation,
                    false,
                    SlimeAppearance.AppearanceSaveSet.NONE,
                    SlimeAppearance.AppearanceSaveSet.NONE,
                    new Il2CppSystem.Nullable<AmmoSlot.AmmoMetadata>(),
                    false,
                    false);

                return spawned;
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.spawns.inst", "TsundereSpawns InstantiateActor: " + e.Message);
                return null;
            }
        }

        private static Vector3 FindSafeTeleportPointNear(DirectedActorSpawner spawner, Vector3 homePos, bool sectorActive)
        {
            if (sectorActive)
            {
                for (int i = 0; i < 12; i++)
                {
                    float ang = i * (Mathf.PI * 2f / 12f);
                    float dist = i < 6 ? 2.8f : 4.2f;
                    Vector3 probe = homePos + new Vector3(Mathf.Cos(ang) * dist, 5.0f, Mathf.Sin(ang) * dist);
                    if (Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 14.0f, World.GroundMask, QueryTriggerInteraction.Ignore))
                    {
                        if (hit.normal.y > 0.72f && hit.point.y > -40.0f && Mathf.Abs(hit.point.y - homePos.y) <= 6.5f)
                        {
                            Vector3 stand = hit.point + Vector3.up * 0.25f;
                            if (!Physics.CheckSphere(stand + Vector3.up * 0.9f, 0.42f, World.GroundMask, QueryTriggerInteraction.Ignore))
                                return stand;
                        }
                    }
                }
            }

            if (spawner != null && spawner.SpawnLocs != null && spawner.SpawnLocs.Length > 0)
            {
                GameObject locGo = spawner.SpawnLocs[0];
                if (locGo != null && locGo.transform != null)
                {
                    return locGo.transform.position + Vector3.up * 1.45f;
                }
            }

            return homePos + Vector3.up * 1.50f;
        }

        private static SceneGroup ResolveCurrentSceneGroup()
        {
            SceneContext sc = SceneContext.Instance;
            if (sc != null && sc.RegionRegistry != null)
            {
                SceneGroup rrGroup = sc.RegionRegistry.CurrentSceneGroup;
                if (rrGroup != null) return rrGroup;
            }

            SystemContext sysc = SystemContext.Instance;
            if (sysc != null && sysc.SceneLoader != null)
            {
                SceneGroup slGroup = sysc.SceneLoader.CurrentSceneGroup;
                if (slGroup != null) return slGroup;
            }

            return null;
        }

        private static bool IsActiveGameplayScene()
        {
            if (!World.InGame) return false;
            SceneContext sc = SceneContext.Instance;
            if (sc == null || sc.RegionRegistry == null) return false;

            try
            {
                int sceneCount = SceneManager.sceneCount;
                for (int i = 0; i < sceneCount; i++)
                {
                    Scene s = SceneManager.GetSceneAt(i);
                    string nm = s.name;
                    if (string.IsNullOrEmpty(nm)) continue;
                    if (nm.IndexOf("MainMenu", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        nm.IndexOf("LoadScene", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return false;
                    }
                }
            }
            catch { }

            return true;
        }

        private static Vector3 GetViewerReferencePosition()
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Transform tr = cam.transform;
                if (tr != null) return tr.position;
            }
            return World.PlayerPos;
        }
    }

    // ------------------------------------------------------------------ Static Harmony Patches (NO Nullable<float> methods!)

    [HarmonyPatch(typeof(DirectedActorSpawner), "Awake")]
    internal static class TsundereSpawnerAwakePatch
    {
        private static void Postfix(DirectedActorSpawner __instance)
        {
            try
            {
                TsundereSpawns.OnSpawnerAwake(__instance);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.spawns.awake", "TsundereSpawnerAwakePatch: " + e.Message);
            }
        }
    }

    [HarmonyPatch(typeof(DirectedActorSpawner), nameof(DirectedActorSpawner.CanSpawnSomething))]
    internal static class TsundereSpawnerCanSpawnSomethingPatch
    {
        private static void Prefix(DirectedActorSpawner __instance)
        {
            try
            {
                TsundereSpawns.BeforeSpawnCheck(__instance);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(DirectedActorSpawner), nameof(DirectedActorSpawner.Spawn))]
    internal static class TsundereSpawnerSpawnPatch
    {
        private static void Prefix(DirectedActorSpawner __instance)
        {
            try
            {
                TsundereSpawns.BeforeSpawnCheck(__instance);
            }
            catch { }
        }
    }
}
