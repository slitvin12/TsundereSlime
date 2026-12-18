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
        private static string _pushingGameName;
        private static bool _dirty;

        private static bool _cottonMethodsResolved;
        private static MethodInfo _miRefreshSavedIdents;
        private static MethodInfo _miRefreshPediaEntries;

        public static string ActiveGameName => !string.IsNullOrEmpty(_pushingGameName)
            ? _pushingGameName
            : (!string.IsNullOrEmpty(_activeGameName) ? _activeGameName : ResolveCurrentGameName());

        internal static void SetPushingGameName(string gameName)
        {
            _pushingGameName = string.IsNullOrWhiteSpace(gameName) ? null : gameName.Trim();
            if (!string.IsNullOrEmpty(_pushingGameName))
            {
                _activeGameName = _pushingGameName;
                TsundereRadiantSidecar.ResetRestoredPtr();
                TsundereDroneCloudSidecar.ResetRestoredPtr();
            }
        }

        internal static void ClearSession()
        {
            _pushingGameName = null;
            _activeGameName = null;
            TsundereRadiantSidecar.ClearSession();
            TsundereDroneCloudSidecar.ClearSession();
        }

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
                    if (TsundereMod.Alive(slimeDef))
                    {
                        RegisterIdentKey(identLookup, "SlimeDefinition.Tsundere", slimeDef);
                        RegisterIdentKey(identLookup, "Tsundere", slimeDef);
                    }

                    IdentifiableType plortType = TsundereMod.PlortType;
                    if (TsundereMod.Alive(plortType))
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
                    if (TsundereMod.Alive(baseEntry))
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
                    if (TsundereMod.Alive(radEntry))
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
            if (string.IsNullOrEmpty(game)) return null;

            if (_root.games.TryGetValue(game, out PersistedGameBucket bucket) && bucket != null)
                return bucket;

            if (!createIfMissing)
                return null;

            bucket = new PersistedGameBucket();
            _root.games[game] = bucket;
            _dirty = true;
            return bucket;
        }

        internal static string ResolveCurrentGameName()
        {
            if (!string.IsNullOrEmpty(_pushingGameName))
                return _pushingGameName;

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
                AutoSaveDirector asd = TsundereMod.Alive(gc) ? gc.AutoSaveDirector : null;
                if (TsundereMod.Alive(asd))
                {
                    string gn = asd.CurrentSaveGameName();
                    if (!string.IsNullOrEmpty(gn))
                        return gn;
                    var meta = asd._currentGameMetadata;
                    if (meta != null && meta.HasValue && !string.IsNullOrWhiteSpace(meta.Value.GameName))
                        return meta.Value.GameName.Trim();
                }
            }
            catch { }

            return "";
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
                if (string.Equals(methods[i].Name, "Load", StringComparison.Ordinal) ||
                    string.Equals(methods[i].Name, "LoadFallbackSave", StringComparison.Ordinal))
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

    [HarmonyPatch(typeof(SaveReferenceTranslation), nameof(SaveReferenceTranslation.CreateLoadReferenceTranslation))]
    internal static class TsundereCreateLoadRefTranslationPatch
    {
        private static void Prefix(SaveReferenceTranslation __instance)
        {
            try { TsunderePersistence.RegisterAllPersistence(__instance); }
            catch { }
        }
    }

    [HarmonyPatch(typeof(SceneContext), nameof(SceneContext.OnSessionEnded))]
    internal static class TsundereSessionEndedPatch
    {
        private static void Postfix()
        {
            try { TsundereMod.OnSessionEnded(); }
            catch { }
        }
    }

    [HarmonyPatch(typeof(GameModelPushHelpers), nameof(GameModelPushHelpers.PushGame))]
    internal static class TsunderePushGamePatch
    {
        private static void Prefix(GameV11 gameState)
        {
            try
            {
                string gn = gameState != null ? gameState.GameName : null;
                TsunderePersistence.SetPushingGameName(gn);
                TsunderePersistence.RegisterAllPersistence();
            }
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

        private static Exception Finalizer(Exception __exception)
        {
            try { TsunderePersistence.SetPushingGameName(null); } catch { }
            return __exception;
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
                if (!TsundereMod.Alive(__instance)) return false;
                Identifiable ident = __instance.GetComponent<Identifiable>();
                IdentifiableType identType = TsundereMod.Alive(ident) ? ident.identType : null;
                SlimeDefinition def = TsundereMod.Alive(identType) ? identType.TryCast<SlimeDefinition>() : null;
                if (!TsundereMod.Alive(def)) return true;
                if (!SlimeEvents.Matches(def, TsundereMod.SlimeDef, largos: true)) return true;

                if (!def.IsLargo)
                {
                    if (TsundereMod.Alive(def.RadiantBase))
                    {
                        if (!TsundereMod.Alive(radiantBaseSlimeDef))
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

                if (TsundereMod.Alive(radiantBaseSlimeDef))
                {
                    SlimeAppearance cur = null;
                    try { cur = def.GetRadiantAppearance(radiantBaseSlimeDef); } catch { }
                    if (TsundereMod.Alive(cur)) return true;
                }

                var bases = def.BaseSlimes;
                if (bases != null)
                {
                    for (int i = 0; i < bases.Length; i++)
                    {
                        SlimeDefinition bs = bases[i];
                        if (!TsundereMod.Alive(bs)) continue;
                        SlimeAppearance alt = null;
                        try { alt = def.GetRadiantAppearance(bs); } catch { }
                        if (TsundereMod.Alive(alt))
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
                if (TsundereMod.Alive(__instance) && __instance._slimeModel != null)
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

    /// <summary>
    /// Stores Tsundere RadiantSlimesModel progress (Collected, RadiantShuffleBags, LostRadiant*Queue) in
    /// UserData/TsundereSlime/radiants_state.json and strips Tsundere keys from RadiantSlimesV03 so removing
    /// TsundereSlime never breaks vanilla SR2 1.3.0 saves.
    /// </summary>
    internal static class TsundereRadiantSidecar
    {
        sealed class SaveRecord
        {
            public readonly Dictionary<string, int> Collected = new(StringComparer.Ordinal);
            public readonly Dictionary<string, (int Cur, int Target, int Size)> Bags = new(StringComparer.Ordinal);
            public readonly List<(string RefId, double Time)> Lost = new();
        }

        static readonly Dictionary<string, SaveRecord> _records = new(StringComparer.Ordinal);
        static bool _loaded, _ioFailed;
        static IntPtr _restoredModelPtr;

        static string FilePath => Path.Combine(MelonEnvironment.UserDataDirectory, "TsundereSlime", "radiants_state.json");

        internal static void ResetRestoredPtr() => _restoredModelPtr = IntPtr.Zero;
        internal static void ClearSession() => _restoredModelPtr = IntPtr.Zero;

        internal static string RefIdOf(IdentifiableType t) =>
            !string.IsNullOrEmpty(t.ReferenceId) ? t.ReferenceId : ("SlimeDefinition." + t.name);

        internal static bool IsTsundereSlime(IdentifiableType t)
        {
            if (!TsundereMod.Alive(t)) return false;
            SlimeDefinition ourDef = TsundereMod.SlimeDef;
            if (!TsundereMod.Alive(ourDef)) return false;
            if (t.Pointer == ourDef.Pointer) return true;
            if (string.Equals(t.ReferenceId, "SlimeDefinition.Tsundere", StringComparison.Ordinal)) return true;
            try
            {
                SlimeDefinition sd = t.TryCast<SlimeDefinition>();
                if (TsundereMod.Alive(sd) && sd.IsLargo && sd.BaseSlimes != null)
                {
                    for (int i = 0; i < sd.BaseSlimes.Length; i++)
                    {
                        SlimeDefinition b = sd.BaseSlimes[i];
                        if (TsundereMod.Alive(b) && b.Pointer == ourDef.Pointer) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        static IdentifiableType FindByRefId(string refId)
        {
            if (string.IsNullOrEmpty(refId)) return null;
            SlimeDefinition ourDef = TsundereMod.SlimeDef;
            if (TsundereMod.Alive(ourDef) && string.Equals(RefIdOf(ourDef), refId, StringComparison.Ordinal))
                return ourDef;
            try
            {
                foreach (var sd in UnityEngine.Resources.FindObjectsOfTypeAll<SlimeDefinition>())
                {
                    if (TsundereMod.Alive(sd) && string.Equals(RefIdOf(sd), refId, StringComparison.Ordinal))
                        return sd;
                }
            }
            catch { }
            return null;
        }

        static void LoadFile(bool force)
        {
            if (_loaded && !force) return;
            _loaded = true;
            _ioFailed = false;
            _records.Clear();
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return;
                string txt = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(txt)) return;
                using var doc = JsonDocument.Parse(txt);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return;
                if (!root.TryGetProperty("saves", out var savesEl) || savesEl.ValueKind != JsonValueKind.Object) return;
                foreach (var sp in savesEl.EnumerateObject())
                {
                    if (sp.Value.ValueKind != JsonValueKind.Object) continue;
                    var rec = new SaveRecord();
                    if (sp.Value.TryGetProperty("collected", out var colEl) && colEl.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var c in colEl.EnumerateObject())
                            if (c.Value.TryGetInt32(out int v) && v > 0) rec.Collected[c.Name] = v;
                    }
                    if (sp.Value.TryGetProperty("bags", out var bagEl) && bagEl.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var b in bagEl.EnumerateObject())
                        {
                            if (b.Value.ValueKind != JsonValueKind.Object) continue;
                            int cur = b.Value.TryGetProperty("cur", out var e1) && e1.TryGetInt32(out int v1) ? v1 : 0;
                            int tgt = b.Value.TryGetProperty("target", out var e2) && e2.TryGetInt32(out int v2) ? v2 : 0;
                            int sz = b.Value.TryGetProperty("size", out var e3) && e3.TryGetInt32(out int v3) ? v3 : 0;
                            if (sz > 0 && cur >= 0 && cur <= sz && tgt >= 0 && tgt < sz)
                                rec.Bags[b.Name] = (cur, tgt, sz);
                        }
                    }
                    if (sp.Value.TryGetProperty("lost", out var lostEl) && lostEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in lostEl.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.Object) continue;
                            string id = item.TryGetProperty("id", out var ie) ? ie.GetString() : null;
                            double tm = item.TryGetProperty("t", out var te) && te.TryGetDouble(out double tv) ? tv : 0.0;
                            if (!string.IsNullOrEmpty(id)) rec.Lost.Add((id, tm));
                        }
                    }
                    if (rec.Collected.Count > 0 || rec.Bags.Count > 0 || rec.Lost.Count > 0)
                        _records[sp.Name] = rec;
                }
            }
            catch (Exception e)
            {
                _ioFailed = true;
                ForgeLog.WarnOnce("tsun.radside.read", "radiants_state.json read failed: " + e.Message);
            }
        }

        static void SaveFile()
        {
            if (_ioFailed) return;
            try
            {
                string path = FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var ic = CultureInfo.InvariantCulture;
                var sb = new StringBuilder(512);
                sb.Append("{\"version\":1,\"saves\":{");
                bool firstSave = true;
                foreach (var kv in _records)
                {
                    var rec = kv.Value;
                    if (rec == null || (rec.Collected.Count == 0 && rec.Bags.Count == 0 && rec.Lost.Count == 0)) continue;
                    if (!firstSave) sb.Append(',');
                    firstSave = false;
                    sb.Append('"').Append(kv.Key.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\":{\"collected\":{");
                    bool fc = true;
                    foreach (var c in rec.Collected)
                    {
                        if (!fc) sb.Append(',');
                        fc = false;
                        sb.Append('"').Append(c.Key.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\":").Append(c.Value);
                    }
                    sb.Append("},\"bags\":{");
                    bool fb = true;
                    foreach (var b in rec.Bags)
                    {
                        if (!fb) sb.Append(',');
                        fb = false;
                        sb.Append('"').Append(b.Key.Replace("\\", "\\\\").Replace("\"", "\\\""))
                          .Append("\":{\"cur\":").Append(b.Value.Cur).Append(",\"target\":").Append(b.Value.Target)
                          .Append(",\"size\":").Append(b.Value.Size).Append('}');
                    }
                    sb.Append("},\"lost\":[");
                    for (int i = 0; i < rec.Lost.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append("{\"id\":\"").Append(rec.Lost[i].RefId.Replace("\\", "\\\\").Replace("\"", "\\\""))
                          .Append("\",\"t\":").Append(rec.Lost[i].Time.ToString("R", ic)).Append('}');
                    }
                    sb.Append("]}");
                }
                sb.Append("}}");
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                File.Copy(tmp, path, overwrite: true);
                File.Delete(tmp);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.radside.write", "radiants_state.json write failed: " + e.Message);
            }
        }

        internal static void SaveState(
            List<(IdentifiableType Key, int Count)> collected,
            List<(IdentifiableType Key, RadiantShuffleBag Bag)> bags,
            List<(IdentifiableType Key, double Time)> lost)
        {
            string key = TsunderePersistence.ActiveGameName;
            if (string.IsNullOrEmpty(key)) return;
            LoadFile(false);
            if (_ioFailed) return;
            var rec = new SaveRecord();
            if (collected != null)
                foreach (var (t, cnt) in collected)
                    if (TsundereMod.Alive(t) && cnt > 0) rec.Collected[RefIdOf(t)] = cnt;
            if (bags != null)
                foreach (var (t, b) in bags)
                    if (TsundereMod.Alive(t) && b != null && !b.WasCollected && b.Size > 0)
                        rec.Bags[RefIdOf(t)] = (b.CurrentIndex, b.RadiantSpawnIndex, b.Size);
            if (lost != null)
                foreach (var (t, tm) in lost)
                    if (TsundereMod.Alive(t)) rec.Lost.Add((RefIdOf(t), tm));

            if (rec.Collected.Count > 0 || rec.Bags.Count > 0 || rec.Lost.Count > 0)
            {
                _records[key] = rec;
                SaveFile();
            }
            else if (_records.Remove(key))
            {
                SaveFile();
            }
        }

        internal static void RestoreIntoModel(RadiantSlimesModel model)
        {
            if (model == null || model.WasCollected) return;
            if (model.Pointer == _restoredModelPtr) return;
            string key = TsunderePersistence.ActiveGameName;
            if (string.IsNullOrEmpty(key)) return;
            LoadFile(true);
            if (_ioFailed) return;
            _restoredModelPtr = model.Pointer;
            if (!_records.TryGetValue(key, out var rec) || rec == null) return;
            try
            {
                if (model.RadiantsCollected != null)
                {
                    foreach (var kv in rec.Collected)
                    {
                        var def = FindByRefId(kv.Key);
                        if (!TsundereMod.Alive(def)) continue;
                        int existing = 0;
                        try { if (model.RadiantsCollected.ContainsKey(def)) existing = model.RadiantsCollected[def]; } catch { }
                        if (kv.Value > existing) model.RadiantsCollected[def] = kv.Value;
                    }
                }
                if (model.RadiantShuffleBags != null && rec.Bags.Count > 0)
                {
                    foreach (var kv in rec.Bags)
                    {
                        var def = FindByRefId(kv.Key);
                        if (!TsundereMod.Alive(def)) continue;
                        var b = kv.Value;
                        if (b.Size > 0 && b.Cur >= 0 && b.Cur <= b.Size && b.Target >= 0 && b.Target < b.Size)
                        {
                            try
                            {
                                RadiantShuffleBag curBag = null;
                                if (model.RadiantShuffleBags.ContainsKey(def)) curBag = model.RadiantShuffleBags[def];
                                if (curBag == null || curBag.WasCollected || curBag.CurrentIndex == 0)
                                    model.RadiantShuffleBags[def] = new RadiantShuffleBag(b.Cur, b.Target, b.Size);
                            }
                            catch { }
                        }
                    }
                }
                if (model.LostRadiantIdQueue != null && model.LostRadiantTimeQueue != null && rec.Lost.Count > 0)
                {
                    var merged = new List<(IdentifiableType Key, double Time, int Order)>();
                    var existingCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                    int n = Math.Min(model.LostRadiantIdQueue.Count, model.LostRadiantTimeQueue.Count);
                    int ord = 0;
                    for (int i = 0; i < n; i++)
                    {
                        var tid = model.LostRadiantIdQueue.Dequeue();
                        double tm = model.LostRadiantTimeQueue.Dequeue();
                        if (!TsundereMod.Alive(tid)) continue;
                        merged.Add((tid, tm, ord++));
                        string mk = RefIdOf(tid) + "@" + tm.ToString("R", CultureInfo.InvariantCulture);
                        existingCounts[mk] = existingCounts.TryGetValue(mk, out int c) ? c + 1 : 1;
                    }
                    while (model.LostRadiantIdQueue.Count > 0) model.LostRadiantIdQueue.Dequeue();
                    while (model.LostRadiantTimeQueue.Count > 0) model.LostRadiantTimeQueue.Dequeue();
                    foreach (var (refId, tm) in rec.Lost)
                    {
                        var def = FindByRefId(refId);
                        if (!TsundereMod.Alive(def)) continue;
                        string mk = RefIdOf(def) + "@" + tm.ToString("R", CultureInfo.InvariantCulture);
                        if (existingCounts.TryGetValue(mk, out int ec) && ec > 0) { existingCounts[mk] = ec - 1; continue; }
                        merged.Add((def, tm, ord++));
                    }
                    merged.Sort((a, b) => { int c = a.Time.CompareTo(b.Time); return c != 0 ? c : a.Order.CompareTo(b.Order); });
                    for (int i = 0; i < merged.Count; i++)
                    {
                        model.LostRadiantIdQueue.Enqueue(merged[i].Key);
                        model.LostRadiantTimeQueue.Enqueue(merged[i].Time);
                    }
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.radside.restore", "TsundereRadiantSidecar.RestoreIntoModel: " + e.Message);
            }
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
                return TsundereMod.Alive(t);
            }
            catch
            {
                return false;
            }
        }

        private static void Prefix(RadiantSlimesV03 persistence, ILoadReferenceTranslation lookups)
        {
            if (persistence == null || persistence.WasCollected || lookups == null) return;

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

        private static void Postfix(RadiantSlimesModel __instance)
        {
            try { TsundereRadiantSidecar.RestoreIntoModel(__instance); }
            catch { }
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
        sealed class Stash
        {
            public readonly List<(IdentifiableType Key, int Count)> Collected = new();
            public readonly List<(IdentifiableType Key, RadiantShuffleBag Bag)> Bags = new();
            public readonly List<(IdentifiableType Key, double Time)> Lost = new();
            public List<(IdentifiableType Key, double Time)> OriginalLost;
            public bool Restored;
        }

        private static bool CanSaveIdent(ISaveReferenceTranslation lookups, IdentifiableType t)
        {
            if (!TsundereMod.Alive(t)) return false;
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

        private static void RestoreStash(RadiantSlimesModel model, Stash stash)
        {
            if (model == null || model.WasCollected || stash == null || stash.Restored) return;
            stash.Restored = true;
            try
            {
                if (model.RadiantsCollected != null)
                    foreach (var (k, v) in stash.Collected)
                        if (TsundereMod.Alive(k)) model.RadiantsCollected[k] = v;
                if (model.RadiantShuffleBags != null)
                    foreach (var (k, v) in stash.Bags)
                        if (TsundereMod.Alive(k) && v != null && !v.WasCollected) model.RadiantShuffleBags[k] = v;
                if (stash.OriginalLost != null && model.LostRadiantIdQueue != null && model.LostRadiantTimeQueue != null)
                {
                    while (model.LostRadiantIdQueue.Count > 0) model.LostRadiantIdQueue.Dequeue();
                    while (model.LostRadiantTimeQueue.Count > 0) model.LostRadiantTimeQueue.Dequeue();
                    foreach (var (k, tm) in stash.OriginalLost)
                    {
                        if (!TsundereMod.Alive(k)) continue;
                        model.LostRadiantIdQueue.Enqueue(k);
                        model.LostRadiantTimeQueue.Enqueue(tm);
                    }
                }
            }
            catch { }
        }

        private static void Prefix(RadiantSlimesModel __instance, ISaveReferenceTranslation lookups, out Stash __state)
        {
            __state = new Stash();
            if (__instance == null || __instance.WasCollected || lookups == null) return;

            try
            {
                var collected = __instance.RadiantsCollected;
                if (collected != null && collected.Count > 0)
                {
                    List<IdentifiableType> rm = new List<IdentifiableType>();
                    foreach (var kv in collected)
                    {
                        if (TsundereRadiantSidecar.IsTsundereSlime(kv.Key))
                        {
                            __state.Collected.Add((kv.Key, kv.Value));
                            rm.Add(kv.Key);
                        }
                        else if (!CanSaveIdent(lookups, kv.Key))
                        {
                            rm.Add(kv.Key);
                        }
                    }
                    for (int i = 0; i < rm.Count; i++)
                        try { collected.Remove(rm[i]); } catch { }
                }
            }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.radpull.col", "TsundereRadiantPullGuard(Collected): " + e.Message); }

            try
            {
                var bags = __instance.RadiantShuffleBags;
                if (bags != null && bags.Count > 0)
                {
                    List<IdentifiableType> rm = new List<IdentifiableType>();
                    foreach (var kv in bags)
                    {
                        if (TsundereRadiantSidecar.IsTsundereSlime(kv.Key))
                        {
                            if (kv.Value != null && !kv.Value.WasCollected && kv.Value.Size > 0)
                                __state.Bags.Add((kv.Key, kv.Value));
                            rm.Add(kv.Key);
                        }
                        else if (!CanSaveIdent(lookups, kv.Key) || kv.Value == null || kv.Value.WasCollected || kv.Value.Size <= 0)
                        {
                            rm.Add(kv.Key);
                        }
                    }
                    for (int i = 0; i < rm.Count; i++)
                        try { bags.Remove(rm[i]); } catch { }
                }
            }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.radpull.bag", "TsundereRadiantPullGuard(Bags): " + e.Message); }

            try
            {
                var idQ = __instance.LostRadiantIdQueue;
                var timeQ = __instance.LostRadiantTimeQueue;
                if (idQ != null && timeQ != null && (idQ.Count > 0 || timeQ.Count > 0))
                {
                    int pairCount = Math.Min(idQ.Count, timeQ.Count);
                    var orig = new List<(IdentifiableType, double)>(pairCount);
                    var keep = new List<(IdentifiableType, double)>(pairCount);
                    for (int i = 0; i < pairCount; i++)
                    {
                        IdentifiableType tid = idQ.Dequeue();
                        double tm = timeQ.Dequeue();
                        if (TsundereRadiantSidecar.IsTsundereSlime(tid))
                        {
                            orig.Add((tid, tm));
                            __state.Lost.Add((tid, tm));
                        }
                        else if (CanSaveIdent(lookups, tid))
                        {
                            orig.Add((tid, tm));
                            keep.Add((tid, tm));
                        }
                    }
                    while (idQ.Count > 0) idQ.Dequeue();
                    while (timeQ.Count > 0) timeQ.Dequeue();
                    foreach (var (tid, tm) in keep) { idQ.Enqueue(tid); timeQ.Enqueue(tm); }
                    if (__state.Lost.Count > 0) __state.OriginalLost = orig;
                }
                else if (idQ != null && timeQ == null && idQ.Count > 0) idQ.Clear();
                else if (idQ == null && timeQ != null && timeQ.Count > 0) timeQ.Clear();
            }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.radpull.lost", "TsundereRadiantPullGuard(Lost): " + e.Message); }

            try
            {
                TsundereRadiantSidecar.SaveState(__state.Collected, __state.Bags, __state.Lost);
            }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.radpull.save", "TsundereRadiantPullGuard(Save): " + e.Message); }
        }

        private static void Postfix(RadiantSlimesModel __instance, Stash __state) => RestoreStash(__instance, __state);

        private static Exception Finalizer(RadiantSlimesModel __instance, Stash __state, Exception __exception)
        {
            RestoreStash(__instance, __state);
            if (__exception != null)
                ForgeLog.WarnOnce("tsun.radpull.fin", "RadiantSlimesModel.Pull recovered: " + __exception.Message);
            return null;
        }
    }

    /// <summary>
    /// Stores Tsundere items inside SR2's Drone Quantum Cloud in UserData/TsundereSlime/drone_cloud_state.json
    /// and strips them from DroneCloudV01 before saving so uninstalling TsundereSlime never crashes vanilla
    /// DroneCloudModel.Push (ArgumentNullException: key mid-PushGame).
    /// Also strips any unresolved IDs from removed third-party mods during Push.
    /// </summary>
    internal static class TsundereDroneCloudSidecar
    {
        static readonly Dictionary<string, Dictionary<string, int>> _records = new(StringComparer.Ordinal);
        static bool _loaded, _ioFailed;
        static IntPtr _restoredModelPtr;

        static string FilePath => Path.Combine(MelonEnvironment.UserDataDirectory, "TsundereSlime", "drone_cloud_state.json");

        internal static void ResetRestoredPtr() => _restoredModelPtr = IntPtr.Zero;
        internal static void ClearSession() => _restoredModelPtr = IntPtr.Zero;

        static string RefIdOf(IdentifiableType t) =>
            !string.IsNullOrEmpty(t.ReferenceId) ? t.ReferenceId : ("IdentifiableType." + t.name);

        internal static bool IsTsundereCloudItem(IdentifiableType t)
        {
            if (!TsundereMod.Alive(t)) return false;
            try
            {
                IntPtr ptr = t.Pointer;
                if (TsundereMod.Alive(TsundereMod.PlortType) && TsundereMod.PlortType.Pointer == ptr) return true;
                if (TsundereMod.Alive(TsundereMod.SlimeDef) && TsundereMod.SlimeDef.Pointer == ptr) return true;
                if (TsundereMod.Alive(TsundereToy.ToyDef) && TsundereToy.ToyDef.Pointer == ptr) return true;
                if (TsundereRadiantSidecar.IsTsundereSlime(t)) return true;
            }
            catch { }
            return false;
        }

        static IdentifiableType FindByRefId(string refId)
        {
            if (string.IsNullOrEmpty(refId)) return null;
            if (TsundereMod.Alive(TsundereMod.PlortType) && string.Equals(RefIdOf(TsundereMod.PlortType), refId, StringComparison.Ordinal))
                return TsundereMod.PlortType;
            if (TsundereMod.Alive(TsundereMod.SlimeDef) && string.Equals(RefIdOf(TsundereMod.SlimeDef), refId, StringComparison.Ordinal))
                return TsundereMod.SlimeDef;
            if (TsundereMod.Alive(TsundereToy.ToyDef) && string.Equals(RefIdOf(TsundereToy.ToyDef), refId, StringComparison.Ordinal))
                return TsundereToy.ToyDef;
            return null;
        }

        static void LoadFile(bool force)
        {
            if (_loaded && !force) return;
            _loaded = true;
            _ioFailed = false;
            _records.Clear();
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return;
                string txt = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(txt)) return;
                using var doc = JsonDocument.Parse(txt);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return;
                if (!root.TryGetProperty("saves", out var savesEl) || savesEl.ValueKind != JsonValueKind.Object) return;
                foreach (var sp in savesEl.EnumerateObject())
                {
                    if (sp.Value.ValueKind != JsonValueKind.Object) continue;
                    var map = new Dictionary<string, int>(StringComparer.Ordinal);
                    foreach (var ip in sp.Value.EnumerateObject())
                        if (ip.Value.TryGetInt32(out int amt) && amt > 0) map[ip.Name] = amt;
                    if (map.Count > 0) _records[sp.Name] = map;
                }
            }
            catch (Exception e)
            {
                _ioFailed = true;
                ForgeLog.WarnOnce("tsun.cloud.read", "drone_cloud_state.json read failed: " + e.Message);
            }
        }

        static void SaveFile()
        {
            if (_ioFailed) return;
            try
            {
                string path = FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var sb = new StringBuilder(512);
                sb.Append("{\"version\":1,\"saves\":{");
                bool firstSave = true;
                foreach (var kv in _records)
                {
                    if (kv.Value == null || kv.Value.Count == 0) continue;
                    if (!firstSave) sb.Append(',');
                    firstSave = false;
                    sb.Append('"').Append(kv.Key.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\":{");
                    bool firstItem = true;
                    foreach (var ikv in kv.Value)
                    {
                        if (ikv.Value <= 0) continue;
                        if (!firstItem) sb.Append(',');
                        firstItem = false;
                        sb.Append('"').Append(ikv.Key.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\":").Append(ikv.Value);
                    }
                    sb.Append('}');
                }
                sb.Append("}}");
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                File.Copy(tmp, path, overwrite: true);
                File.Delete(tmp);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.cloud.write", "drone_cloud_state.json write failed: " + e.Message);
            }
        }

        internal static void StripAndSave(Il2CppMonomiPark.SlimeRancher.Drone.Cloud.DroneCloudModel model, DroneCloudV01 persistence, ISaveReferenceTranslation lookups)
        {
            if (model == null || model.WasCollected || persistence == null || persistence.WasCollected || lookups == null) return;
            try
            {
                var ownAmts = new Dictionary<string, int>(StringComparer.Ordinal);
                var ownPids = new HashSet<int>();
                var map = model._amounts;
                if (map != null)
                {
                    foreach (var kv in map)
                    {
                        var t = kv.Key;
                        if (!IsTsundereCloudItem(t)) continue;
                        if (kv.Value > 0) ownAmts[RefIdOf(t)] = kv.Value;
                        try
                        {
                            int pid = lookups.GetPersistenceId(t);
                            if (pid >= 0) ownPids.Add(pid);
                        }
                        catch { }
                    }
                }

                var ids = persistence.IDs;
                var amts = persistence.Amounts;
                if (ids != null && amts != null && ownPids.Count > 0)
                {
                    while (ids.Count > amts.Count) ids.RemoveAt(ids.Count - 1);
                    while (amts.Count > ids.Count) amts.RemoveAt(amts.Count - 1);
                    for (int i = ids.Count - 1; i >= 0; i--)
                    {
                        if (ownPids.Contains(ids[i]))
                        {
                            ids.RemoveAt(i);
                            amts.RemoveAt(i);
                        }
                    }
                }

                string key = TsunderePersistence.ActiveGameName;
                if (string.IsNullOrEmpty(key)) return;
                LoadFile(false);
                if (_ioFailed) return;
                if (ownAmts.Count > 0)
                {
                    _records[key] = ownAmts;
                    SaveFile();
                }
                else if (_records.Remove(key))
                {
                    SaveFile();
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.cloud.pull", "TsundereDroneCloudSidecar.StripAndSave: " + e.Message);
            }
        }

        internal static void RestoreIntoModel(Il2CppMonomiPark.SlimeRancher.Drone.Cloud.DroneCloudModel model)
        {
            if (model == null || model.WasCollected) return;
            if (model.Pointer == _restoredModelPtr) return;
            string key = TsunderePersistence.ActiveGameName;
            if (string.IsNullOrEmpty(key)) return;
            LoadFile(true);
            if (_ioFailed) return;
            _restoredModelPtr = model.Pointer;
            if (!_records.TryGetValue(key, out var items) || items == null || items.Count == 0) return;
            try
            {
                var map = model._amounts;
                if (map == null) return;
                foreach (var kv in items)
                {
                    var t = FindByRefId(kv.Key);
                    if (!TsundereMod.Alive(t) || kv.Value <= 0) continue;
                    int cur = map.ContainsKey(t) ? map[t] : 0;
                    if (kv.Value > cur) map[t] = kv.Value;
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.cloud.restore", "TsundereDroneCloudSidecar.RestoreIntoModel: " + e.Message);
            }
        }
    }

    [HarmonyPatch(typeof(Il2CppMonomiPark.SlimeRancher.Drone.Cloud.DroneCloudModel), nameof(Il2CppMonomiPark.SlimeRancher.Drone.Cloud.DroneCloudModel.Push))]
    internal static class TsundereDroneCloudPushGuardPatch
    {
        private static void Prefix(DroneCloudV01 persistence, ILoadReferenceTranslation lookups)
        {
            try
            {
                if (persistence == null || persistence.WasCollected || lookups == null) return;
                var ids = persistence.IDs;
                var amts = persistence.Amounts;
                if (ids == null || amts == null) return;
                while (ids.Count > amts.Count) ids.RemoveAt(ids.Count - 1);
                while (amts.Count > ids.Count) amts.RemoveAt(amts.Count - 1);
                int dropped = 0;
                for (int i = ids.Count - 1; i >= 0; i--)
                {
                    IdentifiableType t = null;
                    try { t = lookups.GetIdentifiableType(ids[i]); } catch { }
                    if (!TsundereMod.Alive(t))
                    {
                        ids.RemoveAt(i);
                        amts.RemoveAt(i);
                        dropped++;
                    }
                }
                if (dropped > 0)
                    ForgeLog.WarnOnce("tsun.cloud.drop", $"DroneCloudModel.Push: skipped {dropped} missing/removed modded item(s)");
            }
            catch { }
        }

        private static void Postfix(Il2CppMonomiPark.SlimeRancher.Drone.Cloud.DroneCloudModel __instance)
        {
            try { TsundereDroneCloudSidecar.RestoreIntoModel(__instance); }
            catch { }
        }

        private static Exception Finalizer(Exception __exception)
        {
            if (__exception != null)
                ForgeLog.WarnOnce("tsun.cloud.fin", "DroneCloudModel.Push recovered: " + __exception.Message);
            return null;
        }
    }

    [HarmonyPatch(typeof(Il2CppMonomiPark.SlimeRancher.Drone.Cloud.DroneCloudModel), nameof(Il2CppMonomiPark.SlimeRancher.Drone.Cloud.DroneCloudModel.Pull))]
    internal static class TsundereDroneCloudPullGuardPatch
    {
        private static void Postfix(Il2CppMonomiPark.SlimeRancher.Drone.Cloud.DroneCloudModel __instance, DroneCloudV01 persistence, ISaveReferenceTranslation lookups)
        {
            try { TsundereDroneCloudSidecar.StripAndSave(__instance, persistence, lookups); }
            catch { }
        }
    }
}
