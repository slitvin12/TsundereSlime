using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using CottonLibrary;
using CottonLibrary.Forge;
using HarmonyLib;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.Pedia;
using Il2CppMonomiPark.SlimeRancher.Persist;
using Il2CppMonomiPark.SlimeRancher.Slime;
using MelonLoader.Utils;

namespace TsundereSlime
{
    /// <summary>
    /// v4.0.0 Save Reference Translation, Radiant save-load/pull sanitization, and per-game JSON state persistence
    /// (UserData/TsundereSlime/save_state.json keyed by GameName) for unlocked Slimepedia/Radiant entries and
    /// per-actor Tsundere trust &amp; baseline mood across saves and streamed zones.
    /// </summary>
    public static class TsunderePersistence
    {
        public sealed class PersistedActorState
        {
            public float trust { get; set; }
            public string mood { get; set; }
        }

        public sealed class PersistedGameBucket
        {
            public bool unlockedBasePedia { get; set; }
            public bool unlockedRadiantPedia { get; set; }
            public Dictionary<string, PersistedActorState> actors { get; set; } =
                new Dictionary<string, PersistedActorState>(StringComparer.Ordinal);
        }

        public sealed class SaveStateRoot
        {
            public Dictionary<string, PersistedGameBucket> games { get; set; } =
                new Dictionary<string, PersistedGameBucket>(StringComparer.Ordinal);
        }

        private const int MaxStoredActorsPerGame = 4096;

        private static SaveStateRoot _root;
        private static string _activeGameName;
        private static bool _dirty;

        private static bool _cottonMethodsResolved;
        private static MethodInfo _miRefreshSavedIdents;
        private static MethodInfo _miRefreshPediaEntries;

        public static string ActiveGameName => !string.IsNullOrEmpty(_activeGameName) ? _activeGameName : ResolveCurrentGameName();

        public static int SavedActorCount
        {
            get
            {
                PersistedGameBucket bucket = GetCurrentGameBucket(createIfMissing: false);
                return bucket != null && bucket.actors != null ? bucket.actors.Count : 0;
            }
        }

        private static string SaveStatePath
        {
            get
            {
                string dir = Path.Combine(MelonEnvironment.UserDataDirectory, "TsundereSlime");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "save_state.json");
            }
        }

        // ------------------------------------------------------------------ Public Cross-File Contract

        public static void RegisterAllPersistence(SaveReferenceTranslation srt = null)
        {
            try
            {
                if (srt == null)
                {
                    GameContext gc = GameContext.Instance;
                    AutoSaveDirector asd = gc != null ? gc.AutoSaveDirector : null;
                    if (asd != null)
                        srt = asd._saveReferenceTranslation;
                }

                InvokeCottonInternalRefreshes(srt);

                if (srt == null) return;

                TsunderePedia.EnsureBaseEntry();
                TsunderePedia.EnsureRadiantEntry();

                var identLookup = srt._identifiableTypeLookup;
                if (identLookup != null)
                {
                    SlimeDefinition slimeDef = TsundereMod.SlimeDef;
                    if (slimeDef != null && !slimeDef.WasCollected)
                    {
                        RegisterIdentKey(identLookup, "SlimeDefinition.Tsundere", slimeDef);
                        RegisterIdentKey(identLookup, "Tsundere", slimeDef);
                    }

                    IdentifiableType plortType = TsundereMod.PlortType;
                    if (plortType != null && !plortType.WasCollected)
                    {
                        RegisterIdentKey(identLookup, "IdentifiableType.TsunderePlort", plortType);
                        RegisterIdentKey(identLookup, "TsunderePlort", plortType);
                    }
                }

                try { TsundereToy.RegisterPersistence(srt); }
                catch (Exception e) { ForgeLog.WarnOnce("tsun.persist.toy", "TsundereToy.RegisterPersistence: " + e.Message); }

                var pediaLookup = srt._pediaEntryLookup;
                if (pediaLookup != null)
                {
                    IdentifiablePediaEntry baseEntry = TsunderePedia.BaseEntry;
                    if (baseEntry != null && !baseEntry.WasCollected)
                    {
                        try
                        {
                            string pid = baseEntry.PersistenceId;
                            if (!string.IsNullOrEmpty(pid))
                                RegisterPediaKey(pediaLookup, pid, baseEntry);
                        }
                        catch { }
                        RegisterPediaKey(pediaLookup, "Pink.tsundere_slime", baseEntry);
                        RegisterPediaKey(pediaLookup, "tsundere_slime", baseEntry);
                        RegisterPediaKey(pediaLookup, "tsundere_slime.tsundere_slime", baseEntry);
                    }

                    RadiantSlimePediaEntry radEntry = TsunderePedia.RadiantEntry;
                    if (radEntry != null && !radEntry.WasCollected)
                    {
                        try
                        {
                            string pid = radEntry.PersistenceId;
                            if (!string.IsNullOrEmpty(pid))
                                RegisterPediaKey(pediaLookup, pid, radEntry);
                        }
                        catch { }
                        RegisterPediaKey(pediaLookup, "RadiantPink.radiant_tsundere_slime", radEntry);
                        RegisterPediaKey(pediaLookup, "radiant_tsundere_slime", radEntry);
                        RegisterPediaKey(pediaLookup, "Pink.radiant_tsundere_slime", radEntry);
                        RegisterPediaKey(pediaLookup, "radiant_tsundere_slime.radiant_tsundere_slime", radEntry);
                    }
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.persist.reg", "TsunderePersistence.RegisterAllPersistence: " + e.Message);
            }
        }

        public static void OnSavedGameLoaded()
        {
            try
            {
                EnsureDiskLoaded();
                string resolved = ResolveCurrentGameName();
                if (!string.IsNullOrEmpty(resolved))
                    _activeGameName = resolved;

                RegisterAllPersistence();

                var all = TsundereSlimeBehaviour.All;
                for (int i = all.Count - 1; i >= 0; i--)
                {
                    TsundereSlimeBehaviour beh = all[i];
                    if (beh == null) continue;
                    TryRestoreActor(beh);
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.persist.load", "TsunderePersistence.OnSavedGameLoaded: " + e.Message);
            }
        }

        public static void TryRestoreActor(TsundereSlimeBehaviour beh)
        {
            if (beh == null) return;

            try
            {
                long actorId = beh.TryGetActorId();
                if (actorId <= 0L) return;

                PersistedGameBucket bucket = GetCurrentGameBucket(createIfMissing: false);
                if (bucket == null || bucket.actors == null || bucket.actors.Count == 0) return;

                string key = actorId.ToString(CultureInfo.InvariantCulture);
                if (!bucket.actors.TryGetValue(key, out PersistedActorState rec) || rec == null)
                    return;

                TsundereMood mood = rec.trust >= 0.60f ? TsundereMood.SecretDere : TsundereMood.ProudTsun;
                if (!string.IsNullOrEmpty(rec.mood) && TsundereLines.TryParseMood(rec.mood, out TsundereMood parsed))
                {
                    mood = parsed;
                }

                beh.RestorePersistedTrust(rec.trust, mood);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.persist.restoreactor", "TsunderePersistence.TryRestoreActor: " + e.Message);
            }
        }

        public static void OnPreGameSaving()
        {
            try
            {
                RegisterAllPersistence();
                CaptureLiveStateIntoMemory();
                FlushToDisk();
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.persist.presave", "TsunderePersistence.OnPreGameSaving: " + e.Message);
            }
        }

        // ------------------------------------------------------------------ Internal Hooks & State Sync

        internal static void OnPushGamePostfix(string gameName)
        {
            EnsureDiskLoaded();
            if (!string.IsNullOrEmpty(gameName))
            {
                _activeGameName = gameName;
            }
            else if (string.IsNullOrEmpty(_activeGameName))
            {
                _activeGameName = ResolveCurrentGameName();
            }
        }

        internal static void MarkBasePediaUnlocked(bool unlocked = true)
        {
            if (!unlocked) return;
            PersistedGameBucket bucket = GetCurrentGameBucket(createIfMissing: true);
            if (bucket != null && !bucket.unlockedBasePedia)
            {
                bucket.unlockedBasePedia = true;
                _dirty = true;
            }
        }

        internal static void MarkRadiantPediaUnlocked(bool unlocked = true)
        {
            if (!unlocked) return;
            PersistedGameBucket bucket = GetCurrentGameBucket(createIfMissing: true);
            if (bucket != null && !bucket.unlockedRadiantPedia)
            {
                bucket.unlockedRadiantPedia = true;
                _dirty = true;
            }
        }

        internal static void RestorePersistedPediaUnlocks()
        {
            PersistedGameBucket bucket = GetCurrentGameBucket(createIfMissing: false);
            if (bucket == null) return;

            SceneContext sc = SceneContext.Instance;
            PediaDirector pd = sc != null ? sc.PediaDirector : null;
            if (pd == null) return;

            if (bucket.unlockedBasePedia)
            {
                TsunderePedia.UnlockBaseEntryInternal(pd, showPopup: false);
            }
            if (bucket.unlockedRadiantPedia)
            {
                TsunderePedia.UnlockRadiantEntryInternal(pd, showPopup: false);
            }
        }

        internal static void CaptureLiveStateIntoMemory()
        {
            if (!World.InGame) return;

            PersistedGameBucket bucket = GetCurrentGameBucket(createIfMissing: true);
            if (bucket == null) return;
            if (bucket.actors == null)
                bucket.actors = new Dictionary<string, PersistedActorState>(StringComparer.Ordinal);

            if (TsunderePedia.IsBaseUnlocked())
                bucket.unlockedBasePedia = true;
            if (TsunderePedia.IsRadiantUnlocked())
                bucket.unlockedRadiantPedia = true;

            var all = TsundereSlimeBehaviour.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                TsundereSlimeBehaviour beh = all[i];
                if (beh == null) continue;
                long actorId = 0L;
                try { actorId = beh.TryGetActorId(); } catch { }
                if (actorId <= 0L) continue;

                string key = actorId.ToString(CultureInfo.InvariantCulture);
                bucket.actors[key] = new PersistedActorState
                {
                    trust = beh.Trust,
                    mood = beh.CurrentMood.ToString()
                };
                _dirty = true;
            }

            if (bucket.actors.Count > MaxStoredActorsPerGame)
            {
                int excess = bucket.actors.Count - MaxStoredActorsPerGame;
                List<string> trimKeys = new List<string>(excess);
                foreach (string k in bucket.actors.Keys)
                {
                    trimKeys.Add(k);
                    if (trimKeys.Count >= excess) break;
                }
                for (int i = 0; i < trimKeys.Count; i++)
                    bucket.actors.Remove(trimKeys[i]);
            }
        }

        internal static void FlushToDisk()
        {
            if (_root == null) return;
            if (!_dirty && File.Exists(SaveStatePath)) return;

            try
            {
                string path = SaveStatePath;
                string tmp = path + ".tmp";
                JsonSerializerOptions opts = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(_root, opts);
                File.WriteAllText(tmp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                File.Copy(tmp, path, overwrite: true);
                File.Delete(tmp);
                _dirty = false;
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.persist.flush", "TsunderePersistence.FlushToDisk: " + e.Message);
            }
        }

        private static void EnsureDiskLoaded()
        {
            if (_root != null) return;
            _root = new SaveStateRoot();

            try
            {
                string path = SaveStatePath;
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        SaveStateRoot parsed = JsonSerializer.Deserialize<SaveStateRoot>(json);
                        if (parsed != null)
                        {
                            if (parsed.games == null)
                                parsed.games = new Dictionary<string, PersistedGameBucket>(StringComparer.Ordinal);
                            _root = parsed;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.persist.read", "TsunderePersistence read save_state.json: " + e.Message);
            }
        }

        private static PersistedGameBucket GetCurrentGameBucket(bool createIfMissing)
        {
            EnsureDiskLoaded();
            string game = ActiveGameName;
            if (string.IsNullOrEmpty(game)) game = "default";

            if (_root.games.TryGetValue(game, out PersistedGameBucket bucket) && bucket != null)
                return bucket;

            if (!createIfMissing)
                return null;

            bucket = new PersistedGameBucket();
            _root.games[game] = bucket;
            _dirty = true;
            return bucket;
        }

        private static string ResolveCurrentGameName()
        {
            try
            {
                string forgeGame = ForgeSave.Game;
                if (!string.IsNullOrEmpty(forgeGame))
                    return forgeGame;
            }
            catch { }

            try
            {
                GameContext gc = GameContext.Instance;
                AutoSaveDirector asd = gc != null ? gc.AutoSaveDirector : null;
                if (asd != null)
                {
                    string gn = asd.CurrentSaveGameName();
                    if (!string.IsNullOrEmpty(gn))
                        return gn;
                }
            }
            catch { }

            return "default";
        }

        // ------------------------------------------------------------------ Cotton & SaveReferenceTranslation Reflection Helpers

        private static void InvokeCottonInternalRefreshes(SaveReferenceTranslation srt)
        {
            if (!_cottonMethodsResolved)
            {
                _cottonMethodsResolved = true;
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                try { _miRefreshSavedIdents = typeof(Library).GetMethod("INTERNAL_RefreshAllSavedIdents", flags); }
                catch { }
                try { _miRefreshPediaEntries = typeof(Library).GetMethod("INTERNAL_RefreshAllPediaEntries", flags); }
                catch { }
            }

            if (_miRefreshSavedIdents != null)
            {
                try
                {
                    ParameterInfo[] ps = _miRefreshSavedIdents.GetParameters();
                    _miRefreshSavedIdents.Invoke(null, ps.Length == 0 ? null : new object[ps.Length]);
                }
                catch { }
            }

            if (_miRefreshPediaEntries != null)
            {
                try
                {
                    ParameterInfo[] ps = _miRefreshPediaEntries.GetParameters();
                    if (ps.Length == 0)
                        _miRefreshPediaEntries.Invoke(null, null);
                    else if (ps.Length == 1)
                        _miRefreshPediaEntries.Invoke(null, new object[] { srt });
                }
                catch { }
            }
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

        private static void RegisterPediaKey(
            Il2CppSystem.Collections.Generic.Dictionary<string, PediaEntry> lookup,
            string key,
            PediaEntry entry)
        {
            if (lookup == null || string.IsNullOrEmpty(key) || entry == null) return;
            try
            {
                if (!lookup.ContainsKey(key))
                    lookup[key] = entry;
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ Startup Harmony Patches

    [HarmonyPatch]
    internal static class TsundereAutoSaveLoadPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo[] methods = typeof(AutoSaveDirector).GetMethods(flags);
            for (int i = 0; i < methods.Length; i++)
            {
                if (string.Equals(methods[i].Name, "Load", StringComparison.Ordinal))
                    yield return methods[i];
            }
        }

        private static void Prefix(AutoSaveDirector __instance)
        {
            try
            {
                SaveReferenceTranslation srt = __instance != null ? __instance._saveReferenceTranslation : null;
                TsunderePersistence.RegisterAllPersistence(srt);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(SaveReferenceTranslation), nameof(SaveReferenceTranslation.OnPediaEntryListChanged))]
    internal static class TsunderePediaEntryListChangedPatch
    {
        private static void Postfix(SaveReferenceTranslation __instance)
        {
            try { TsunderePersistence.RegisterAllPersistence(__instance); }
            catch { }
        }
    }

    [HarmonyPatch(typeof(GameModelPushHelpers), nameof(GameModelPushHelpers.PushPedia))]
    internal static class TsunderePushPediaPatch
    {
        private static void Prefix()
        {
            try { TsunderePersistence.RegisterAllPersistence(); }
            catch { }
        }
    }

    [HarmonyPatch(typeof(GameModelPushHelpers), nameof(GameModelPushHelpers.PushGame))]
    internal static class TsunderePushGamePatch
    {
        private static void Prefix()
        {
            try { TsunderePersistence.RegisterAllPersistence(); }
            catch { }
        }

        private static void Postfix(GameV11 gameState)
        {
            try
            {
                string gn = gameState != null ? gameState.GameName : null;
                TsunderePersistence.OnPushGamePostfix(gn);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(GameModelPullHelpers), nameof(GameModelPullHelpers.PullGame))]
    internal static class TsunderePullGamePatch
    {
        private static void Prefix()
        {
            try
            {
                TsunderePersistence.RegisterAllPersistence();
                TsunderePersistence.CaptureLiveStateIntoMemory();
            }
            catch { }
        }

        private static void Postfix()
        {
            try { TsunderePersistence.FlushToDisk(); }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PediaDirector), nameof(PediaDirector.InitForLevel))]
    internal static class TsunderePediaDirectorInitPatch
    {
        private static void Postfix(PediaDirector __instance)
        {
            try
            {
                TsunderePedia.OnPediaDirectorInitForLevel(__instance);
                TsunderePersistence.RegisterAllPersistence();
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(SlimeRadiant), nameof(SlimeRadiant.SetRadiantAppearance))]
    internal static class TsundereSlimeRadiantAppearanceSaveGuard
    {
        private static bool Prefix(SlimeRadiant __instance, ref SlimeDefinition radiantBaseSlimeDef)
        {
            try
            {
                if (__instance == null || __instance.WasCollected) return false;
                Identifiable ident = __instance.GetComponent<Identifiable>();
                IdentifiableType identType = ident != null ? ident.identType : null;
                SlimeDefinition def = identType != null ? identType.TryCast<SlimeDefinition>() : null;
                if (def == null || def.WasCollected) return true;
                if (!SlimeEvents.Matches(def, TsundereMod.SlimeDef, largos: true)) return true;

                if (!def.IsLargo)
                {
                    if (def.RadiantBase != null && !def.RadiantBase.WasCollected)
                    {
                        if (radiantBaseSlimeDef == null || radiantBaseSlimeDef.WasCollected)
                        {
                            radiantBaseSlimeDef = def;
                            if (__instance._slimeModel != null)
                                __instance._slimeModel.RadiantBaseType = def;
                        }
                        return true;
                    }
                    if (__instance._slimeModel != null)
                        __instance._slimeModel.RadiantBaseType = null;
                    return false;
                }

                if (radiantBaseSlimeDef != null && !radiantBaseSlimeDef.WasCollected)
                {
                    SlimeAppearance cur = null;
                    try { cur = def.GetRadiantAppearance(radiantBaseSlimeDef); } catch { }
                    if (cur != null && !cur.WasCollected) return true;
                }

                var bases = def.BaseSlimes;
                if (bases != null)
                {
                    for (int i = 0; i < bases.Length; i++)
                    {
                        SlimeDefinition bs = bases[i];
                        if (bs == null || bs.WasCollected) continue;
                        SlimeAppearance alt = null;
                        try { alt = def.GetRadiantAppearance(bs); } catch { }
                        if (alt != null && !alt.WasCollected)
                        {
                            radiantBaseSlimeDef = bs;
                            if (__instance._slimeModel != null)
                                __instance._slimeModel.RadiantBaseType = bs;
                            return true;
                        }
                    }
                }

                if (__instance._slimeModel != null)
                    __instance._slimeModel.RadiantBaseType = null;
                return false;
            }
            catch
            {
                return true;
            }
        }

        private static Exception Finalizer(SlimeRadiant __instance, Exception __exception)
        {
            if (__exception == null) return null;
            try
            {
                if (__instance != null && !__instance.WasCollected && __instance._slimeModel != null)
                    __instance._slimeModel.RadiantBaseType = null;
            }
            catch { }
            return null;
        }
    }

    [HarmonyPatch(typeof(GameModelPullHelpers), nameof(GameModelPullHelpers.PullActors))]
    internal static class TsunderePullActorsRevertPatch
    {
        private static void Prefix()
        {
            try { TsundereSlimeBehaviour.RestoreAllForSave(); }
            catch { }
        }
    }

    [HarmonyPatch(typeof(RadiantSlimesModel), nameof(RadiantSlimesModel.Push))]
    internal static class TsundereRadiantPushGuardPatch
    {
        private static bool IsKnownIdent(ILoadReferenceTranslation lookups, int id)
        {
            try
            {
                IdentifiableType t = lookups.GetIdentifiableType(id);
                return t != null && !t.WasCollected;
            }
            catch
            {
                return false;
            }
        }

        private static void Prefix(RadiantSlimesV03 persistence, ILoadReferenceTranslation lookups)
        {
            if (persistence == null || lookups == null) return;

            try
            {
                if (persistence.RadiantsCollected != null)
                {
                    List<int> badCollected = new List<int>();
                    foreach (var kv in persistence.RadiantsCollected)
                    {
                        if (!IsKnownIdent(lookups, kv.Key))
                            badCollected.Add(kv.Key);
                    }
                    for (int i = 0; i < badCollected.Count; i++)
                        persistence.RadiantsCollected.Remove(badCollected[i]);
                }

                if (persistence.RadiantShuffleBags != null)
                {
                    List<int> badBags = new List<int>();
                    foreach (var kv in persistence.RadiantShuffleBags)
                    {
                        if (!IsKnownIdent(lookups, kv.Key) || kv.Value == null || kv.Value.Size <= 0)
                            badBags.Add(kv.Key);
                    }
                    for (int i = 0; i < badBags.Count; i++)
                        persistence.RadiantShuffleBags.Remove(badBags[i]);
                }

                var lostIds = persistence.LostRadiantIdQueue;
                var lostTimes = persistence.LostRadiantTimeQueue;
                if (lostIds != null)
                {
                    if (lostTimes == null)
                    {
                        if (lostIds.Count > 0) lostIds.Clear();
                    }
                    else
                    {
                        for (int i = lostIds.Count - 1; i >= 0; i--)
                        {
                            if (IsKnownIdent(lookups, lostIds[i])) continue;
                            lostIds.RemoveAt(i);
                            if (i < lostTimes.Count) lostTimes.RemoveAt(i);
                        }
                        while (lostIds.Count > lostTimes.Count)
                            lostIds.RemoveAt(lostIds.Count - 1);
                        while (lostTimes.Count > lostIds.Count)
                            lostTimes.RemoveAt(lostTimes.Count - 1);
                    }
                }
                else if (lostTimes != null && lostTimes.Count > 0)
                {
                    lostTimes.Clear();
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.radpush.guard", "TsundereRadiantPushGuardPatch: " + e.Message);
            }
        }

        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
                ForgeLog.WarnOnce("tsun.radpush.fin", "RadiantSlimesModel.Push recovered: " + __exception.Message);
            return null;
        }
    }

    [HarmonyPatch(typeof(RadiantSlimesModel), nameof(RadiantSlimesModel.Pull))]
    internal static class TsundereRadiantPullGuardPatch
    {
        private static bool CanSaveIdent(ISaveReferenceTranslation lookups, IdentifiableType t)
        {
            if (t == null || t.WasCollected) return false;
            try
            {
                lookups.GetPersistenceId(t);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void Prefix(RadiantSlimesModel __instance, ISaveReferenceTranslation lookups)
        {
            if (__instance == null || lookups == null) return;

            try
            {
                var collected = __instance.RadiantsCollected;
                if (collected != null && collected.Count > 0)
                {
                    List<IdentifiableType> bad = new List<IdentifiableType>();
                    foreach (var kv in collected)
                    {
                        if (!CanSaveIdent(lookups, kv.Key))
                            bad.Add(kv.Key);
                    }
                    for (int i = 0; i < bad.Count; i++)
                    {
                        try { collected.Remove(bad[i]); } catch { }
                    }
                }

                var bags = __instance.RadiantShuffleBags;
                if (bags != null && bags.Count > 0)
                {
                    List<IdentifiableType> bad = new List<IdentifiableType>();
                    foreach (var kv in bags)
                    {
                        if (!CanSaveIdent(lookups, kv.Key) || kv.Value == null || kv.Value.Size <= 0)
                            bad.Add(kv.Key);
                    }
                    for (int i = 0; i < bad.Count; i++)
                    {
                        try { bags.Remove(bad[i]); } catch { }
                    }
                }

                var idQ = __instance.LostRadiantIdQueue;
                var timeQ = __instance.LostRadiantTimeQueue;
                if (idQ != null && timeQ != null && (idQ.Count > 0 || timeQ.Count > 0))
                {
                    int nId = idQ.Count;
                    int nTime = timeQ.Count;
                    int pairCount = Math.Min(nId, nTime);
                    List<IdentifiableType> keepIds = new List<IdentifiableType>(pairCount);
                    List<double> keepTimes = new List<double>(pairCount);

                    for (int i = 0; i < pairCount; i++)
                    {
                        IdentifiableType tid = idQ.Dequeue();
                        double tm = timeQ.Dequeue();
                        if (CanSaveIdent(lookups, tid))
                        {
                            keepIds.Add(tid);
                            keepTimes.Add(tm);
                        }
                    }
                    while (idQ.Count > 0) idQ.Dequeue();
                    while (timeQ.Count > 0) timeQ.Dequeue();

                    for (int i = 0; i < keepIds.Count; i++)
                    {
                        idQ.Enqueue(keepIds[i]);
                        timeQ.Enqueue(keepTimes[i]);
                    }
                }
                else if (idQ != null && timeQ == null && idQ.Count > 0)
                {
                    idQ.Clear();
                }
                else if (idQ == null && timeQ != null && timeQ.Count > 0)
                {
                    timeQ.Clear();
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.radpull.guard", "TsundereRadiantPullGuardPatch: " + e.Message);
            }
        }

        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
                ForgeLog.WarnOnce("tsun.radpull.fin", "RadiantSlimesModel.Pull recovered: " + __exception.Message);
            return null;
        }
    }
}
