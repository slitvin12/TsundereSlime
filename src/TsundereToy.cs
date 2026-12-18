using System;
using System.Collections.Generic;
using System.Globalization;
using CottonLibrary;
using CottonLibrary.Forge;
using HarmonyLib;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.DataModel;
using Il2CppMonomiPark.SlimeRancher.Persist;
using Il2CppMonomiPark.SlimeRancher.Player;
using Il2CppMonomiPark.SlimeRancher.SceneManagement;
using Il2CppMonomiPark.SlimeRancher.UI;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TsundereSlime
{
    /// <summary>
    /// Custom 3D Tsundere Plushie Toy (TsunderePlushToy):
    /// registers a save-persistent ToyDefinition, replaces template visuals with tsundere_toy_plush.csm
    /// (tex_tsundere_toy.png + nrm_tsundere_toy.png + iconToyTsundere.png), prepends itself onto
    /// FavoriteToyIdents of Tsundere + all Tsundere Largos, auto-showcases at the Conservatory Plort Market,
    /// dispenses bonus reward plushies on Tsundere Plort sales, and triggers cuddle/squeak reactions nearby.
    /// </summary>
    public static class TsundereToy
    {
        public const string ToyName = "TsunderePlushToy";
        public const string ToyReferenceId = "ToyDefinition.TsunderePlushToy";
        public const string SfxToySqueak = "snd_toy_squeak";

        private const string MeshAssetName = "tsundere_toy_plush";
        private const string TexAlbedoName = "tex_tsundere_toy";
        private const string IconAssetName = "iconToyTsundere";
        private const string LocKeyToyName = "l.tsundere_plush_toy";

        private const float MarketPollInterval = 2.0f;
        private const float MarketAutoCooldownSeconds = 480.0f;
        private const float MarketNearbyToyRadius = 65.0f;
        private const float CuddlePollInterval = 0.60f;
        private const float CuddleRadius = 3.2f;
        private const float CuddleCooldownSeconds = 14.0f;
        private const float ColliderRadius = 0.35f;

        public static ToyDefinition ToyDef { get; private set; }
        public static bool EnableMarketSpawn = true;
        public static int PlortsSoldCount { get; private set; }

        private static GameObject _prefabHolder;
        private static GameObject _toyPrefab;
        private static Material _toyMaterial;
        private static bool _hasCustomMesh;
        private static bool _largoFavoritesSynced;

        private static float _nextMarketPollAt;
        private static float _nextCuddlePollAt;
        private static int _nextBonusThreshold = 1;
        private static int _marketAutoSpawnCount;
        private static int _bonusDispenseCount;

        private static readonly Dictionary<IntPtr, float> MarketLastSpawnAt = new Dictionary<IntPtr, float>();
        private static readonly Dictionary<IntPtr, float> SlimeCuddleNextAt = new Dictionary<IntPtr, float>();
        private static readonly List<GameObject> LiveToyScratch = new List<GameObject>(16);
        private static readonly HashSet<IntPtr> SeenToyPtrs = new HashSet<IntPtr>();

        private static ModAssets Assets => ModAssets.Of(typeof(TsundereToy).Assembly);

        // ------------------------------------------------------------------ Public Lifecycle & Persistence

        public static string GetPersistenceId()
        {
            return ToyReferenceId;
        }

        public static void Init()
        {
            try
            {
                if (ToyDef != null && !ToyDef.WasCollected)
                {
                    RegisterInLookupAndGroups(null);
                    ApplyFavoriteToTsundereDefinitions();
                    RegisterPersistence(null);
                    return;
                }

                ToyDefinition templateToy = FindTemplateToy();
                if (templateToy == null || templateToy.prefab == null)
                {
                    ForgeLog.Warn("[TsundereToy] No vanilla template ToyDefinition with prefab found; skipping toy init.");
                    return;
                }

                ToyDefinition def = ScriptableObject.CreateInstance<ToyDefinition>();
                def.name = ToyName;
                def.hideFlags = HideFlags.DontUnloadUnusedAsset;
                Object.DontDestroyOnLoad(def);

                def.BaseAgitationReductionFactor = 0.18f;
                def.FavoriteAgitationReductionFactor = 0.36f;
                def.color = new Color32(255, 102, 158, 255);
                def.referenceId = ToyReferenceId;
                def._pediaPersistenceSuffix = "tsundere_plush_toy";
                def.localizedName = ResolveLocalizedToyName();

                Sprite icon = ResolveToyIcon(templateToy);
                if (icon != null)
                    def.icon = icon;

                try
                {
                    def._fullArt = new AssetReferenceT<Sprite>("");
                }
                catch { }

                GameObject prefab = BuildToyPrefab(def, templateToy);
                if (prefab == null)
                {
                    ForgeLog.Warn("[TsundereToy] Failed to build toy prefab from template " + templateToy.name);
                    return;
                }

                def.prefab = prefab;
                try { def.SetObjectPrefab(prefab); } catch { }
                try { prefab.SetObjectIdent(def); } catch { }

                ToyDef = def;
                _toyPrefab = prefab;

                RegisterInLookupAndGroups(templateToy);
                ApplyFavoriteToTsundereDefinitions();
                RegisterPersistence(null);
                try { Idents.Reindex(); } catch { }

                ForgeLog.Msg("[TsundereToy] Initialized " + ToyName +
                    " (template=" + templateToy.name + ", customMesh=" + _hasCustomMesh + ")");
            }
            catch (Exception e)
            {
                ForgeLog.Warn("[TsundereToy] Init failed: " + e.Message);
            }
        }

        public static void RegisterPersistence(SaveReferenceTranslation srt = null)
        {
            if (ToyDef == null || ToyDef.WasCollected) return;

            try
            {
                if (srt == null)
                {
                    GameContext gc = GameContext.Instance;
                    AutoSaveDirector asd = gc != null ? gc.AutoSaveDirector : null;
                    if (asd != null)
                        srt = asd._saveReferenceTranslation;
                }

                if (srt != null)
                {
                    var lookup = srt._identifiableTypeLookup;
                    if (lookup != null)
                    {
                        RegisterIdentKey(lookup, ToyReferenceId, ToyDef);
                        RegisterIdentKey(lookup, "IdentifiableType." + ToyName, ToyDef);
                        RegisterIdentKey(lookup, ToyName, ToyDef);
                    }
                }

                LookupDirector ld = ResolveLookupDirector();
                if (ld != null && ld._identifiableTypeByRefId != null)
                {
                    if (!ld._identifiableTypeByRefId.ContainsKey(ToyReferenceId))
                        ld._identifiableTypeByRefId[ToyReferenceId] = ToyDef;
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.toy.persist", "[TsundereToy] RegisterPersistence: " + e.Message);
            }
        }

        public static void Tick()
        {
            if (ToyDef == null || ToyDef.WasCollected) return;
            if (!IsActiveGameplayScene()) return;

            float now = Time.unscaledTime;

            if (!_largoFavoritesSynced)
            {
                _largoFavoritesSynced = true;
                ApplyFavoriteToTsundereDefinitions();
            }

            if (now >= _nextMarketPollAt)
            {
                _nextMarketPollAt = now + MarketPollInterval;
                if (EnableMarketSpawn)
                {
                    try { PollMarketShowcaseSpawn(now); }
                    catch (Exception e) { ForgeLog.WarnOnce("tsun.toy.market", "[TsundereToy] Market poll: " + e.Message); }
                }
            }

            if (now >= _nextCuddlePollAt)
            {
                _nextCuddlePollAt = now + CuddlePollInterval;
                try { PollCuddleReactions(now); }
                catch (Exception e) { ForgeLog.WarnOnce("tsun.toy.cuddle", "[TsundereToy] Cuddle poll: " + e.Message); }
            }
        }

        public static void ClearSession()
        {
            MarketLastSpawnAt.Clear();
            SlimeCuddleNextAt.Clear();
            LiveToyScratch.Clear();
            SeenToyPtrs.Clear();
            _nextMarketPollAt = 0f;
            _nextCuddlePollAt = 0f;
            _largoFavoritesSynced = false;
            PlortsSoldCount = 0;
            _nextBonusThreshold = 1;
        }

        // ------------------------------------------------------------------ Public Spawn & Diagnostics Helpers

        public static bool IsTsundereToy(IdentifiableType id)
        {
            if (id == null || ToyDef == null || ToyDef.WasCollected) return false;
            if (id.Pointer == ToyDef.Pointer) return true;
            string n = id.name;
            return !string.IsNullOrEmpty(n) && string.Equals(n, ToyName, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsTsundereToy(GameObject go)
        {
            if (go == null) return false;
            Identifiable ident = go.GetComponent<Identifiable>();
            if (ident != null && IsTsundereToy(ident.identType)) return true;
            IdentifiableActor actor = go.GetComponentInParent<IdentifiableActor>();
            return actor != null && IsTsundereToy(actor.identType);
        }

        public static GameObject SpawnInFrontOfPlayer(out string msg)
        {
            if (ToyDef == null || ToyDef.WasCollected)
            {
                msg = "toy: ToyDef not initialized";
                return null;
            }
            if (!IsActiveGameplayScene())
            {
                msg = "toy: not in gameplay";
                return null;
            }

            Vector3 pos = World.InFrontOfCamera(2.6f, 0.45f);
            Camera cam = Camera.main;
            Vector3 look = cam != null ? -cam.transform.forward : Vector3.forward;
            look.y = 0f;
            if (look.sqrMagnitude < 1e-4f) look = Vector3.forward;
            Quaternion rot = Quaternion.LookRotation(look.normalized, Vector3.up);

            GameObject go = SpawnToyActor(pos, rot);
            if (go == null)
            {
                msg = "toy: SpawnToyActor returned null";
                return null;
            }

            PlaySpawnCelebration(go, pos);
            msg = string.Format(CultureInfo.InvariantCulture,
                "toy: spawned {0} at ({1:0.0}, {2:0.0}, {3:0.0}), live={4}",
                ToyName, pos.x, pos.y, pos.z, CountLiveToys());
            return go;
        }

        public static GameObject SpawnAtPlortMarket(bool force, out string msg)
        {
            if (ToyDef == null || ToyDef.WasCollected)
            {
                msg = "toy market: ToyDef not initialized";
                return null;
            }
            if (!IsActiveGameplayScene())
            {
                msg = "toy market: not in gameplay";
                return null;
            }

            MarketUI marketUi = FindBestMarketUi();
            ScorePlort scorePlort = FindNearestScorePlort(
                marketUi != null ? marketUi.transform.position : World.PlayerPos);

            if (marketUi == null && scorePlort == null)
            {
                msg = "toy market: no Plort Market loaded in current scene";
                return null;
            }

            Vector3 anchor = marketUi != null ? marketUi.transform.position : scorePlort.transform.position;
            if (!force)
            {
                int nearby = CountLiveToysNear(anchor, MarketNearbyToyRadius);
                if (nearby > 0)
                {
                    msg = "toy market: already " + nearby + " plushie(s) within " + MarketNearbyToyRadius + "m";
                    return null;
                }
            }

            Vector3 spawnPos;
            Quaternion spawnRot;
            if (!FindMarketCourtyardSpot(marketUi, scorePlort, out spawnPos, out spawnRot))
            {
                msg = "toy market: no flat courtyard ground found near Plort Market";
                return null;
            }

            GameObject go = SpawnToyActor(spawnPos, spawnRot);
            if (go == null)
            {
                msg = "toy market: SpawnToyActor returned null";
                return null;
            }

            IntPtr key = marketUi != null ? marketUi.Pointer : scorePlort.Pointer;
            MarketLastSpawnAt[key] = Time.unscaledTime;
            _marketAutoSpawnCount++;

            PlaySpawnCelebration(go, spawnPos);
            msg = string.Format(CultureInfo.InvariantCulture,
                "toy market: spawned {0} at ({1:0.0}, {2:0.0}, {3:0.0}), live={4}",
                ToyName, spawnPos.x, spawnPos.y, spawnPos.z, CountLiveToys());
            return go;
        }

        public static int CountLiveToys()
        {
            CollectLiveToys(LiveToyScratch);
            return LiveToyScratch.Count;
        }

        public static string DescribeStatus()
        {
            int live = CountLiveToys();
            bool defOk = ToyDef != null && !ToyDef.WasCollected;
            return string.Format(CultureInfo.InvariantCulture,
                "toyDef={0} customMesh={1} marketSpawn={2} live={3} plortsSold={4} nextBonus={5} marketSpawns={6} bonusSpawns={7}",
                defOk ? ToyDef.name : "null",
                _hasCustomMesh,
                EnableMarketSpawn,
                live,
                PlortsSoldCount,
                _nextBonusThreshold,
                _marketAutoSpawnCount,
                _bonusDispenseCount);
        }

        // ------------------------------------------------------------------ Plort Sale Reward Hook

        internal static void OnPlortScored(ScorePlort sp, IdentifiableType id, int deposits, bool byDrone)
        {
            if (!EnableMarketSpawn || sp == null || id == null || deposits <= 0) return;
            if (ToyDef == null || ToyDef.WasCollected) return;
            if (!IsTsunderePlort(id)) return;

            PlortsSoldCount += deposits;

            if (PlortsSoldCount < _nextBonusThreshold) return;

            Vector3 spPos = sp.transform.position;
            int nearby = CountLiveToysNear(spPos, 32f);
            bool isFirstBonus = _nextBonusThreshold == 1;
            int maxAllowed = isFirstBonus ? 1 : 4;

            // Advance threshold even if capped nearby so we never stall or burst-spam
            int nextStep = ((PlortsSoldCount / 12) + 1) * 12;
            _nextBonusThreshold = nextStep;

            if (nearby > maxAllowed) return;

            GameObject toy = DispenseBonusToyFromMarket(sp);
            if (toy != null)
            {
                _bonusDispenseCount++;
            }
        }

        private static bool IsTsunderePlort(IdentifiableType id)
        {
            if (id == null) return false;
            IdentifiableType pt = TsundereMod.PlortType;
            if (pt != null && !pt.WasCollected && id.Pointer == pt.Pointer) return true;
            string n = id.name;
            if (string.IsNullOrEmpty(n)) return false;
            return n.IndexOf("Tsundere", StringComparison.OrdinalIgnoreCase) >= 0
                && n.IndexOf("Plort", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static GameObject DispenseBonusToyFromMarket(ScorePlort sp)
        {
            if (sp == null) return null;

            Vector3 spPos = sp.transform.position;
            MarketUI marketUi = FindNearestMarketUi(spPos, 14f);

            Vector3 outward = ComputeMarketOutwardDirection(sp, marketUi);
            Vector3 spawnPos = spPos + outward * 1.15f + Vector3.up * 0.90f;

            // Ensure dispense start point is clear of solid market walls
            if (Physics.CheckSphere(spawnPos, 0.34f, World.GroundMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 fallbackPos;
                Quaternion fallbackRot;
                if (FindMarketCourtyardSpot(marketUi, sp, out fallbackPos, out fallbackRot))
                {
                    spawnPos = fallbackPos + Vector3.up * 0.45f;
                }
                else
                {
                    spawnPos = spPos + outward * 1.65f + Vector3.up * 1.25f;
                }
            }

            Quaternion rot = Quaternion.LookRotation(outward, Vector3.up);
            GameObject go = SpawnToyActor(spawnPos, rot);
            if (go == null) return null;

            Rigidbody rb = go.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                Vector3 side = Vector3.Cross(Vector3.up, outward);
                float lateral = World.Rand(-0.6f, 0.6f);
                rb.linearVelocity = outward * 3.8f + Vector3.up * 4.4f + side * lateral;
                rb.angularVelocity = new Vector3(World.Rand(-2.5f, 2.5f), World.Rand(-4f, 4f), World.Rand(-2.5f, 2.5f));
            }

            PlaySpawnCelebration(go, spawnPos);
            return go;
        }

        private static Vector3 ComputeMarketOutwardDirection(ScorePlort sp, MarketUI marketUi)
        {
            Vector3 spPos = sp.transform.position;
            GameObject player = World.Player;
            if (player != null)
            {
                Vector3 toPlayer = player.transform.position - spPos;
                toPlayer.y = 0f;
                if (toPlayer.sqrMagnitude > 0.25f && toPlayer.sqrMagnitude < 22f * 22f)
                {
                    return toPlayer.normalized;
                }
            }

            if (marketUi != null)
            {
                Vector3 f = -marketUi.transform.forward;
                f.y = 0f;
                if (f.sqrMagnitude > 1e-4f)
                {
                    f.Normalize();
                    if (!Physics.Raycast(spPos + Vector3.up * 0.8f, f, 2.4f, World.GroundMask, QueryTriggerInteraction.Ignore))
                        return f;
                    if (!Physics.Raycast(spPos + Vector3.up * 0.8f, -f, 2.4f, World.GroundMask, QueryTriggerInteraction.Ignore))
                        return -f;
                }
            }

            Vector3 spFwd = sp.transform.forward;
            spFwd.y = 0f;
            return spFwd.sqrMagnitude > 1e-4f ? spFwd.normalized : Vector3.forward;
        }

        // ------------------------------------------------------------------ Market Showcase & Cuddle Polling

        private static void PollMarketShowcaseSpawn(float now)
        {
            MarketUI marketUi = FindBestMarketUi();
            if (marketUi == null) return;

            IntPtr key = marketUi.Pointer;
            if (MarketLastSpawnAt.TryGetValue(key, out float lastAt) && (now - lastAt) < MarketAutoCooldownSeconds)
                return;

            Vector3 marketPos = marketUi.transform.position;
            // Only trigger when Beatrix is reasonably near the Conservatory Plort Market
            if (World.DistToPlayer(marketPos) > 75f) return;

            if (CountLiveToysNear(marketPos, MarketNearbyToyRadius) > 0)
                return;

            ScorePlort nearestSp = FindNearestScorePlort(marketPos);
            Vector3 spawnPos;
            Quaternion spawnRot;
            if (!FindMarketCourtyardSpot(marketUi, nearestSp, out spawnPos, out spawnRot))
                return;

            GameObject go = SpawnToyActor(spawnPos, spawnRot);
            if (go == null) return;

            MarketLastSpawnAt[key] = now;
            _marketAutoSpawnCount++;
            PlaySpawnCelebration(go, spawnPos);
        }

        private static void PollCuddleReactions(float now)
        {
            var slimes = TsundereSlimeBehaviour.All;
            if (slimes == null || slimes.Count == 0) return;

            CollectLiveToys(LiveToyScratch);
            if (LiveToyScratch.Count == 0) return;

            float radiusSq = CuddleRadius * CuddleRadius;

            for (int t = 0; t < LiveToyScratch.Count; t++)
            {
                GameObject toyGo = LiveToyScratch[t];
                if (toyGo == null || !toyGo.activeInHierarchy) continue;

                Vacuumable vac = toyGo.GetComponent<Vacuumable>();
                if (vac != null && (vac.IsHeld() || vac.IsCaptive())) continue;

                Vector3 toyPos = toyGo.transform.position;

                for (int s = slimes.Count - 1; s >= 0; s--)
                {
                    TsundereSlimeBehaviour beh = slimes[s];
                    if (beh == null) continue;
                    GameObject slimeGo = beh.gameObject;
                    if (slimeGo == null || !slimeGo.activeInHierarchy || !beh.IsFree) continue;

                    Vector3 delta = slimeGo.transform.position - toyPos;
                    if (delta.sqrMagnitude > radiusSq) continue;

                    IntPtr slimePtr = slimeGo.Pointer;
                    if (SlimeCuddleNextAt.TryGetValue(slimePtr, out float nextAt) && now < nextAt)
                        continue;

                    SlimeCuddleNextAt[slimePtr] = now + CuddleCooldownSeconds;
                    TriggerCuddleReaction(beh, slimeGo, toyGo);
                }
            }
        }

        private static void TriggerCuddleReaction(TsundereSlimeBehaviour beh, GameObject slimeGo, GameObject toyGo)
        {
            if (beh == null || slimeGo == null) return;

            bool dere = World.Chance(0.55f);
            TsundereMood mood = dere ? TsundereMood.SecretDere : TsundereMood.FlusteredBlush;

            if (!TsundereChoreography.IsPerforming(slimeGo, out _))
            {
                try { beh.ForceMood(mood, 6.5f); } catch { }
            }

            try
            {
                TsundereEmoteProps.Show(slimeGo.transform, TsundereEmoteKind.FloatingHearts, 3.0f, beh.Scale);
            }
            catch { }

            try
            {
                string sfx = HasWav(SfxToySqueak) ? SfxToySqueak : TsundereVisuals.SfxDerePurr;
                TsundereAudioPlayer.PlayOnSlime(slimeGo, sfx, interruptCurrent: false, pitchJitter: 0.06f);
            }
            catch { }

            try
            {
                TsundereSpeechHud.Say(slimeGo.transform, TsundereTrigger.ToyGift, mood, beh.Scale, force: false, duration: 3.6f);
            }
            catch { }

            try
            {
                TsundereCurlPhysics.TriggerBounce(slimeGo, 0.72f, 0.45f);
            }
            catch { }

            if (toyGo != null)
            {
                Rigidbody toyRb = toyGo.GetComponent<Rigidbody>();
                if (toyRb != null && !toyRb.isKinematic)
                {
                    toyRb.linearVelocity += Vector3.up * 1.35f;
                }
            }
        }

        // ------------------------------------------------------------------ Toy Definition, Prefab & Material Setup

        private static ToyDefinition FindTemplateToy()
        {
            ToyDefinition stuffed = null;
            ToyDefinition beach = null;
            ToyDefinition fallback = null;

            try
            {
                foreach (ToyDefinition t in Resources.FindObjectsOfTypeAll<ToyDefinition>())
                {
                    if (t == null || t.WasCollected || t.prefab == null) continue;
                    if (string.Equals(t.name, ToyName, StringComparison.OrdinalIgnoreCase)) continue;

                    string n = t.name != null ? t.name : "";
                    if (n.IndexOf("Stuffed", StringComparison.OrdinalIgnoreCase) >= 0)
                        stuffed = t;
                    else if (n.IndexOf("BeachBall", StringComparison.OrdinalIgnoreCase) >= 0)
                        beach = t;
                    else if (fallback == null)
                        fallback = t;
                }
            }
            catch { }

            if (stuffed != null) return stuffed;
            if (beach != null) return beach;
            return fallback;
        }

        private static LocalizedString ResolveLocalizedToyName()
        {
            try
            {
                var asm = typeof(TsundereToy).Assembly;
                if (Loc.Has(asm, LocKeyToyName) || Loc.Has(LocKeyToyName))
                    return Loc.String(LocKeyToyName);
            }
            catch { }

            try
            {
                string fallback = TsundereLines.IsRussianLocale() ? "Плюшевая Цундере" : "Tsundere Plushie";
                return Loc.Static(fallback, LocKeyToyName);
            }
            catch { }

            return null;
        }

        private static Sprite ResolveToyIcon(ToyDefinition templateToy)
        {
            try
            {
                if (Assets.Has(IconAssetName + ".png"))
                {
                    Sprite sp = Assets.Sprite(IconAssetName);
                    if (sp != null) return sp;
                }
            }
            catch { }

            try
            {
                if (Assets.Has("iconSlimeTsundere.png"))
                {
                    Sprite sp = Assets.Sprite("iconSlimeTsundere");
                    if (sp != null) return sp;
                }
            }
            catch { }

            return templateToy != null ? templateToy.icon : null;
        }

        private static GameObject BuildToyPrefab(ToyDefinition def, ToyDefinition templateToy)
        {
            if (_prefabHolder == null)
            {
                _prefabHolder = new GameObject("TsundereToyPrefabHolder");
                _prefabHolder.SetActive(false);
                _prefabHolder.hideFlags = HideFlags.HideAndDontSave;
                Object.DontDestroyOnLoad(_prefabHolder);
            }

            GameObject prefab = Object.Instantiate(templateToy.prefab, _prefabHolder.transform);
            if (prefab == null) return null;

            prefab.name = "toyTsunderePlush";
            prefab.hideFlags = HideFlags.HideAndDontSave;
            prefab.SetActive(true);

            // Wire Identifiable / IdentifiableActor / ToyProximityTrigger references to ToyDef
            foreach (Identifiable idComp in prefab.GetComponentsInChildren<Identifiable>(true))
            {
                if (idComp != null) idComp.identType = def;
            }
            IdentifiableActor rootActor = prefab.GetComponent<IdentifiableActor>();
            if (rootActor != null) rootActor.identType = def;

            foreach (ToyProximityTrigger prox in prefab.GetComponentsInChildren<ToyProximityTrigger>(true))
            {
                if (prox != null) prox._identType = def;
            }

            Mesh customMesh = LoadCustomToyMesh();
            _hasCustomMesh = customMesh != null;

            Material toyMat = BuildToyMaterial();

            if (customMesh != null)
            {
                StripTemplateVisualRenderers(prefab);

                GameObject visGo = new GameObject("TsunderePlushVisual");
                visGo.layer = prefab.layer;
                visGo.transform.SetParent(prefab.transform, false);
                visGo.transform.localPosition = Vector3.zero;
                visGo.transform.localRotation = Quaternion.identity;
                visGo.transform.localScale = Vector3.one;

                MeshFilter mf = visGo.AddComponent<MeshFilter>();
                mf.sharedMesh = customMesh;

                MeshRenderer mr = visGo.AddComponent<MeshRenderer>();
                if (toyMat != null)
                    mr.sharedMaterial = toyMat;
            }
            else if (toyMat != null)
            {
                // Graceful fallback if tsundere_toy_plush.csm isn't bundled yet: tint template visual pink
                foreach (MeshRenderer mr in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr != null) mr.sharedMaterial = toyMat;
                }
            }

            ConfigureToyColliders(prefab, customMesh);
            return prefab;
        }

        private static Mesh LoadCustomToyMesh()
        {
            try
            {
                if (Assets.Has(MeshAssetName + ".csm"))
                    return Assets.Mesh(MeshAssetName);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.toy.mesh", "[TsundereToy] Load mesh failed: " + e.Message);
            }
            return null;
        }

        private static Material BuildToyMaterial()
        {
            if (_toyMaterial != null) return _toyMaterial;

            // Clone genuine HDRP/Lit material (NEVER StuffChicken's custom tri-mask shader!)
            Material mat = Mat.Clone("TsunderePlushToyMat", "DefaultHDMaterial", "Newbuck", "WaterShipInBottle_Opaque");
            if (mat == null)
                mat = Mat.CloneByShader("TsunderePlushToyMat", "HDRP/Lit");
            if (mat == null)
                mat = Mat.Clone("TsunderePlushToyMat", "slimePinkBase");
            if (mat == null) return null;

            mat.name = "TsunderePlushToyMat";
            mat.hideFlags = HideFlags.DontUnloadUnusedAsset;
            Object.DontDestroyOnLoad(mat);

            mat.Flt("_SurfaceType", 0f);
            mat.Kw("_SURFACE_TYPE_TRANSPARENT", false);
            mat.Flt("_AlphaCutoffEnable", 0f);
            mat.Kw("_ALPHATEST_ON", false);
            mat.Kw("_MASKMAP", false);
            if (mat.HasProperty("_MaskMap")) mat.SetTexture("_MaskMap", null);
            mat.Kw("_NORMALMAP", false);
            mat.Kw("_NORMALMAP_TANGENT_SPACE", false);
            if (mat.HasProperty("_NormalMap")) mat.SetTexture("_NormalMap", null);
            if (mat.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", null);
            mat.Kw("_DETAIL_MAP", false);
            if (mat.HasProperty("_DetailMap")) mat.SetTexture("_DetailMap", null);
            mat.Kw("_EMISSIVE_COLOR_MAP", false);
            if (mat.HasProperty("_EmissiveColorMap")) mat.SetTexture("_EmissiveColorMap", null);

            Texture2D albedo = null;
            try
            {
                if (Assets.Has(TexAlbedoName + ".png"))
                    albedo = Assets.Texture(TexAlbedoName, linear: false, repeat: false);
            }
            catch { }

            if (albedo != null)
            {
                mat.Tx("_BaseColorMap", albedo);
                mat.Tx("_MainTex", albedo);
                if (mat.HasProperty("_BaseColorMap"))
                {
                    mat.SetTextureScale("_BaseColorMap", Vector2.one);
                    mat.SetTextureOffset("_BaseColorMap", Vector2.zero);
                }
                mat.Col("_BaseColor", Color.white);
                mat.Col("_Color", Color.white);
            }
            else
            {
                Color pink = new Color(1.00f, 0.56f, 0.76f, 1f);
                mat.Col("_BaseColor", pink);
                mat.Col("_Color", pink);
            }

            mat.Flt("_Metallic", 0.04f);
            mat.Flt("_MetallicRemapMin", 0.04f);
            mat.Flt("_MetallicRemapMax", 0.04f);
            mat.Flt("_Smoothness", 0.30f);
            mat.Flt("_SmoothnessRemapMin", 0.30f);
            mat.Flt("_SmoothnessRemapMax", 0.30f);
            mat.Col("_EmissiveColor", Color.black);
            mat.Col("_EmissiveColorLDR", Color.black);
            mat.Flt("_UseEmissiveIntensity", 0f);
            mat.Flt("_ZWrite", 1f);
            mat.renderQueue = 2225;

            try { Mat.Track(mat); } catch { }
            _toyMaterial = mat;
            return _toyMaterial;
        }

        private static void StripTemplateVisualRenderers(GameObject prefab)
        {
            if (prefab == null) return;

            foreach (MeshRenderer mr in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                GameObject owner = mr.gameObject;
                Object.DestroyImmediate(mr);
                if (owner != null)
                {
                    MeshFilter mf = owner.GetComponent<MeshFilter>();
                    if (mf != null) Object.DestroyImmediate(mf);
                }
            }

            foreach (SkinnedMeshRenderer smr in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr != null) Object.DestroyImmediate(smr);
            }
        }

        private static void ConfigureToyColliders(GameObject prefab, Mesh customMesh)
        {
            if (prefab == null) return;

            // Keep trigger colliders (e.g. ToyProximityTrigger sphere) and replace solid physics colliders cleanly
            foreach (Collider col in prefab.GetComponentsInChildren<Collider>(true))
            {
                if (col == null || col.isTrigger) continue;
                Object.DestroyImmediate(col);
            }

            SphereCollider sphere = prefab.AddComponent<SphereCollider>();
            sphere.isTrigger = false;
            sphere.radius = ColliderRadius;

            float centerY = 0.03f;
            if (customMesh != null)
            {
                Bounds b = customMesh.bounds;
                if (b.size.y > 0.05f)
                    centerY = Mathf.Clamp(b.min.y + ColliderRadius, -0.14f, 0.22f);
            }
            sphere.center = new Vector3(0f, centerY, 0f);
        }

        private static void RegisterInLookupAndGroups(ToyDefinition templateToy)
        {
            if (ToyDef == null || ToyDef.WasCollected) return;

            LookupDirector ld = ResolveLookupDirector();

            if (ld != null)
            {
                try
                {
                    if (ld._toyDefinitions != null)
                    {
                        Idents.AddToGroup(ld._toyDefinitions, ToyDef);
                        try { ld.AddIdentifiableTypeToGroup(ToyDef, ld._toyDefinitions); } catch { }
                    }
                }
                catch { }

                try
                {
                    if (ld._identifiableTypeByRefId != null && !ld._identifiableTypeByRefId.ContainsKey(ToyReferenceId))
                        ld._identifiableTypeByRefId[ToyReferenceId] = ToyDef;
                }
                catch { }
            }

            // Mirror every IdentifiableTypeGroup that directly contains the template toy (ToyGroup, VaccableNonLiquids, etc.)
            if (templateToy != null)
            {
                try
                {
                    foreach (IdentifiableTypeGroup g in Resources.FindObjectsOfTypeAll<IdentifiableTypeGroup>())
                    {
                        if (g == null || g._memberTypes == null) continue;
                        bool hasTemplate = false;
                        try { hasTemplate = g._memberTypes.Contains(templateToy); } catch { }
                        if (!hasTemplate) continue;

                        Idents.AddToGroup(g, ToyDef);
                        if (ld != null)
                        {
                            try { ld.AddIdentifiableTypeToGroup(ToyDef, g); } catch { }
                        }
                    }
                }
                catch { }
            }

            try { Idents.AddToGroup("ToyGroup", ToyDef); } catch { }
            try { Idents.AddToGroup("VaccableNonLiquids", ToyDef); } catch { }
            try { Idents.RegisterForSave(ToyDef, ToyReferenceId); } catch { }
        }

        private static void ApplyFavoriteToTsundereDefinitions()
        {
            if (ToyDef == null || ToyDef.WasCollected) return;

            SlimeDefinition baseDef = TsundereMod.SlimeDef;
            if (baseDef != null && !baseDef.WasCollected)
                PrependFavoriteToy(baseDef, ToyDef);

            try
            {
                foreach (SlimeDefinition sd in Resources.FindObjectsOfTypeAll<SlimeDefinition>())
                {
                    if (sd == null || sd.WasCollected) continue;
                    bool isTsun = baseDef != null
                        ? SlimeEvents.Matches(sd, baseDef, largos: true)
                        : (sd.name != null && sd.name.IndexOf("Tsundere", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (isTsun)
                        PrependFavoriteToy(sd, ToyDef);
                }
            }
            catch { }
        }

        private static void PrependFavoriteToy(SlimeDefinition def, ToyDefinition toy)
        {
            if (def == null || toy == null) return;
            try
            {
                var existing = def.FavoriteToyIdents;
                if (existing != null && existing.Length > 0 && existing[0] != null && existing[0].Pointer == toy.Pointer)
                    return;

                var list = new List<ToyDefinition> { toy };
                if (existing != null)
                {
                    for (int i = 0; i < existing.Length; i++)
                    {
                        ToyDefinition cur = existing[i];
                        if (cur != null && cur.Pointer != toy.Pointer)
                            list.Add(cur);
                    }
                }
                def.FavoriteToyIdents = Gc.Array(list);
            }
            catch { }
        }

        // ------------------------------------------------------------------ Actor Spawning & Geometry Probes

        private static GameObject SpawnToyActor(Vector3 pos, Quaternion rot)
        {
            if (ToyDef == null || ToyDef.WasCollected || ToyDef.prefab == null) return null;

            try
            {
                SceneContext sc = SceneContext.Instance;
                if (sc == null || sc.RegionRegistry == null) return null;

                SceneGroup sg = sc.RegionRegistry.CurrentSceneGroup;
                if (sc.GameModel != null)
                {
                    ActorModel model = null;
                    try { model = sc.GameModel.InstantiateActorModel(ToyDef, sg, pos, rot, false); }
                    catch { model = null; }

                    if (model != null)
                        return InstantiationHelpers.InstantiateActorFromModel(model);
                }

                return InstantiationHelpers.InstantiateActor(
                    ToyDef.prefab,
                    sg,
                    pos,
                    rot,
                    false,
                    SlimeAppearance.AppearanceSaveSet.NONE,
                    SlimeAppearance.AppearanceSaveSet.NONE,
                    new Il2CppSystem.Nullable<AmmoSlot.AmmoMetadata>(),
                    false,
                    false);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.toy.spawn", "[TsundereToy] SpawnToyActor failed: " + e.Message);
                return null;
            }
        }

        private static void PlaySpawnCelebration(GameObject toyGo, Vector3 pos)
        {
            if (toyGo == null) return;
            try
            {
                TsundereEmoteProps.BurstCrumbs(toyGo.transform, new Color(1.00f, 0.44f, 0.68f, 1f), 0.85f);
            }
            catch { }

            try
            {
                string sfx = HasWav(SfxToySqueak) ? SfxToySqueak : TsundereVisuals.SfxDerePurr;
                if (World.DistToPlayer(pos) <= TsundereAudioPlayer.MaxHearDistance)
                    TsundereAudioPlayer.PlayOnSlime(toyGo, sfx, interruptCurrent: false, pitchJitter: 0.04f);
            }
            catch { }
        }

        private static MarketUI FindBestMarketUi()
        {
            Vector3 pPos = World.PlayerPos;
            MarketUI best = null;
            float bestDistSq = float.MaxValue;

            try
            {
                foreach (MarketUI ui in Object.FindObjectsOfType<MarketUI>())
                {
                    if (ui == null || !ui.isActiveAndEnabled) continue;
                    float dSq = (ui.transform.position - pPos).sqrMagnitude;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        best = ui;
                    }
                }
            }
            catch { }

            return best;
        }

        private static MarketUI FindNearestMarketUi(Vector3 around, float maxRadius)
        {
            float maxSq = maxRadius * maxRadius;
            MarketUI best = null;
            float bestSq = maxSq;
            try
            {
                foreach (MarketUI ui in Object.FindObjectsOfType<MarketUI>())
                {
                    if (ui == null || !ui.isActiveAndEnabled) continue;
                    float dSq = (ui.transform.position - around).sqrMagnitude;
                    if (dSq < bestSq)
                    {
                        bestSq = dSq;
                        best = ui;
                    }
                }
            }
            catch { }
            return best;
        }

        private static ScorePlort FindNearestScorePlort(Vector3 around)
        {
            ScorePlort best = null;
            float bestSq = float.MaxValue;
            try
            {
                foreach (ScorePlort sp in Object.FindObjectsOfType<ScorePlort>())
                {
                    if (sp == null || !sp.isActiveAndEnabled) continue;
                    float dSq = (sp.transform.position - around).sqrMagnitude;
                    if (dSq < bestSq)
                    {
                        bestSq = dSq;
                        best = sp;
                    }
                }
            }
            catch { }
            return best;
        }

        private static bool FindMarketCourtyardSpot(
            MarketUI marketUi,
            ScorePlort scorePlort,
            out Vector3 spawnPos,
            out Quaternion spawnRot)
        {
            spawnPos = Vector3.zero;
            spawnRot = Quaternion.identity;

            Transform anchorTr = marketUi != null ? marketUi.transform : (scorePlort != null ? scorePlort.transform : null);
            if (anchorTr == null) return false;

            Vector3 anchor = anchorTr.position;
            float refY = scorePlort != null ? scorePlort.transform.position.y : anchor.y;
            float probeStartY = Mathf.Max(anchor.y, refY) + 3.5f;

            Vector3 fwd = anchorTr.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            // Collect nearby ScorePlort intake centers so we NEVER drop the plushie into the deposit funnel
            var intakePositions = new List<Vector3>(4);
            try
            {
                foreach (ScorePlort sp in Object.FindObjectsOfType<ScorePlort>())
                {
                    if (sp == null) continue;
                    if ((sp.transform.position - anchor).sqrMagnitude > 25f * 25f) continue;
                    Collider col = sp.GetComponent<Collider>();
                    intakePositions.Add(col != null ? col.bounds.center : sp.transform.position);
                }
            }
            catch { }

            // Unity WorldSpace UI Canvas typically faces -forward; try courtyard-facing side first
            bool playerOnNegFwd = true;
            GameObject player = World.Player;
            if (player != null)
            {
                Vector3 toP = player.transform.position - anchor;
                toP.y = 0f;
                if (toP.sqrMagnitude > 0.25f)
                    playerOnNegFwd = Vector3.Dot(toP, -fwd) >= 0f;
            }

            Vector3 primaryFwd = playerOnNegFwd ? -fwd : fwd;
            Vector3 secondaryFwd = -primaryFwd;
            Vector3 baseXZ = scorePlort != null ? scorePlort.transform.position : anchor;

            Vector3[] candidates =
            {
                baseXZ + primaryFwd * 3.2f + right * 1.75f,
                baseXZ + primaryFwd * 3.2f - right * 1.75f,
                baseXZ + primaryFwd * 3.8f + right * 2.20f,
                baseXZ + primaryFwd * 3.8f - right * 2.20f,
                anchor + primaryFwd * 3.4f + right * 1.85f,
                anchor + primaryFwd * 3.4f - right * 1.85f,
                anchor + primaryFwd * 4.2f + right * 1.60f,
                anchor + primaryFwd * 4.2f - right * 1.60f,
                baseXZ + primaryFwd * 2.6f + right * 1.60f,
                baseXZ + primaryFwd * 2.6f - right * 1.60f,
                anchor + secondaryFwd * 3.4f + right * 1.85f,
                anchor + secondaryFwd * 3.4f - right * 1.85f,
                baseXZ + right * 2.8f + primaryFwd * 1.4f,
                baseXZ - right * 2.8f + primaryFwd * 1.4f
            };

            int groundMask = World.GroundMask;
            for (int i = 0; i < candidates.Length; i++)
            {
                Vector3 candidate = candidates[i];

                // Reject if too close to any ScorePlort deposit funnel
                bool tooCloseToIntake = false;
                for (int k = 0; k < intakePositions.Count; k++)
                {
                    Vector3 d = candidate - intakePositions[k];
                    d.y = 0f;
                    if (d.sqrMagnitude < 1.50f * 1.50f)
                    {
                        tooCloseToIntake = true;
                        break;
                    }
                }
                if (tooCloseToIntake) continue;

                Vector3 probeTop = new Vector3(candidate.x, probeStartY, candidate.z);
                if (!Physics.Raycast(probeTop, Vector3.down, out RaycastHit hit, 13.5f, groundMask, QueryTriggerInteraction.Ignore))
                    continue;
                if (hit.normal.y < 0.78f) continue;
                if (Mathf.Abs(hit.point.y - refY) > 4.5f) continue;
                if ((anchor.y - hit.point.y) > 8.5f) continue;

                Vector3 seated = hit.point + Vector3.up * (ColliderRadius + 0.03f);
                if (Physics.CheckSphere(seated + Vector3.up * 0.12f, 0.34f, groundMask, QueryTriggerInteraction.Ignore))
                    continue;

                Vector3 faceDir = seated - baseXZ;
                faceDir.y = 0f;
                if (faceDir.sqrMagnitude < 1e-4f) faceDir = primaryFwd;

                spawnPos = seated;
                spawnRot = Quaternion.LookRotation(faceDir.normalized, Vector3.up);
                return true;
            }

            return false;
        }

        private static int CountLiveToysNear(Vector3 center, float radius)
        {
            CollectLiveToys(LiveToyScratch);
            float rSq = radius * radius;
            int count = 0;
            for (int i = 0; i < LiveToyScratch.Count; i++)
            {
                GameObject go = LiveToyScratch[i];
                if (go == null) continue;
                if ((go.transform.position - center).sqrMagnitude <= rSq)
                    count++;
            }
            return count;
        }

        private static void CollectLiveToys(List<GameObject> output)
        {
            output.Clear();
            SeenToyPtrs.Clear();
            if (ToyDef == null || ToyDef.WasCollected) return;

            try
            {
                foreach (ToyProximityTrigger prox in Object.FindObjectsOfType<ToyProximityTrigger>())
                {
                    if (prox == null || !prox.isActiveAndEnabled) continue;
                    if (prox._identType == null || prox._identType.Pointer != ToyDef.Pointer) continue;

                    IdentifiableActor actor = prox.GetComponentInParent<IdentifiableActor>();
                    GameObject root = actor != null ? actor.gameObject : prox.gameObject;
                    if (root == null || !root.activeInHierarchy) continue;
                    if (SeenToyPtrs.Add(root.Pointer))
                        output.Add(root);
                }
            }
            catch { }
        }

        // ------------------------------------------------------------------ Utilities

        private static bool IsActiveGameplayScene()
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

        private static LookupDirector ResolveLookupDirector()
        {
            try
            {
                GameContext gc = GameContext.Instance;
                if (gc != null && gc.LookupDirector != null)
                    return gc.LookupDirector;
            }
            catch { }
            try { return LookupDirector.GetIfReady(); }
            catch { return null; }
        }

        private static void RegisterIdentKey(
            Il2CppSystem.Collections.Generic.Dictionary<string, IdentifiableType> lookup,
            string key,
            IdentifiableType ident)
        {
            if (lookup == null || string.IsNullOrEmpty(key) || ident == null) return;
            try
            {
                if (!lookup.ContainsKey(key))
                    lookup[key] = ident;
            }
            catch { }
        }

        private static bool HasWav(string id)
        {
            return !string.IsNullOrEmpty(id) && Assets.Has(id + ".wav");
        }
    }

    // ------------------------------------------------------------------ Static Startup Harmony Patch (Zero Nullable Params)

    [HarmonyPatch(typeof(ScorePlort), nameof(ScorePlort.Deposit))]
    internal static class TsundereScorePlortDepositPatch
    {
        private static void Postfix(
            ScorePlort __instance,
            IdentifiableType id,
            bool wasDepositedByDrone,
            ScorePlort.DepositResponse __result)
        {
            try
            {
                if (__result == null || __result.Deposits <= 0) return;
                TsundereToy.OnPlortScored(__instance, id, __result.Deposits, wasDepositedByDrone);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.toy.scorepatch", "[TsundereToy] ScorePlort.Deposit postfix: " + e.Message);
            }
        }
    }
}
