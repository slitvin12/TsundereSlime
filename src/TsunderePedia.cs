using System;
using System.Collections.Generic;
using CottonLibrary.Forge;
using HarmonyLib;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.Analytics.Event;
using Il2CppMonomiPark.SlimeRancher.Pedia;
using Il2CppMonomiPark.SlimeRancher.Player.PlayerItems;
using Il2CppMonomiPark.SlimeRancher.Slime;
using Il2CppMonomiPark.SlimeRancher.UI.Framework.Components;
using Il2CppMonomiPark.SlimeRancher.UI.Pedia;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Localization;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TsundereSlime
{
    /// <summary>
    /// v4.0.0 Slimepedia &amp; Radiant Slimepedia integration for Tsundere Slime:
    /// 1) Base IdentifiablePediaEntry (tsundere_slime) registered in PediaDirector._identDict with pediaSlimeTsundere
    ///    on _primaryIcon and iconPlortTsundere on _secondaryIcon (cleanly restored on entry change).
    /// 2) RadiantSlimePediaEntry (radiant_tsundere_slime) cloned from RadiantPink with iconSlimeTsundereRadiant,
    ///    pediaSlimeTsundereRadiant card art, localized title/intro, IUnlockInfoProvider, and grid expansion
    ///    coexisting 100% cleanly with ClassicSlimes.
    /// 3) Automatic vacpack nozzle &amp; slot detection to unlock Base and Radiant Slimepedia entries with popup.
    /// </summary>
    public static class TsunderePedia
    {
        public static SlimeDefinition SlimeDef { get; private set; }
        public static IdentifiableType PlortType { get; private set; }
        public static IdentifiablePediaEntry BaseEntry { get; private set; }
        public static RadiantSlimePediaEntry RadiantEntry { get; private set; }

        private static Sprite _baseCardSprite;
        private static Sprite _plortIconSprite;
        private static Sprite _radiantIconSprite;
        private static Sprite _radiantCardSprite;

        private static PediaCategory _radCategory;
        private static float _nextVacScanAt;

        // Tracked detail views for Base Slimepedia (_primaryIcon + _secondaryIcon)
        private static readonly Dictionary<IntPtr, PediaEntryIconAndHighlights> ActiveBaseViews =
            new Dictionary<IntPtr, PediaEntryIconAndHighlights>();
        private static readonly List<IntPtr> DropViews = new List<IntPtr>(8);

        // Image restoration maps keyed by Image.Pointer (never step on other mods' sprites!)
        private static readonly Dictionary<IntPtr, Sprite> AppliedSprites = new Dictionary<IntPtr, Sprite>();
        private static readonly Dictionary<IntPtr, Sprite> OriginalSprites = new Dictionary<IntPtr, Sprite>();

        // Radiant Slimepedia screen grid layout state
        private static readonly HashSet<IntPtr> BoundRadiantScreens = new HashSet<IntPtr>();
        private static readonly Dictionary<IntPtr, (Vector2 cell, Vector2 spacing, float scale)> OrigGridLayout =
            new Dictionary<IntPtr, (Vector2, Vector2, float)>();
        private static readonly Dictionary<IntPtr, (Vector2 pos, float stepX, float rawStepY, int cols)> OrigManualGrid =
            new Dictionary<IntPtr, (Vector2, float, float, int)>();
        private const int VanillaRadiantBaseRows = 4;

        private static ModAssets Assets => ModAssets.Of<TsundereMod>();

        // ------------------------------------------------------------------ Initialization & Lifecycle

        public static void Init(SlimeDefinition slimeDef, IdentifiableType plortType)
        {
            if (slimeDef == null) return;
            SlimeDef = slimeDef;
            PlortType = plortType;

            LoadArtSprites();
            EnsureBaseEntry();
            EnsureRadiantEntry();
            EnsureRadiantPediaCategory();
            TsunderePersistence.RegisterAllPersistence();
        }

        public static void OnGameLoaded()
        {
            ActiveBaseViews.Clear();
            AppliedSprites.Clear();
            OriginalSprites.Clear();
            BoundRadiantScreens.Clear();
            OrigGridLayout.Clear();
            OrigManualGrid.Clear();
            _nextVacScanAt = 0f;

            if (SlimeDef == null) return;

            LoadArtSprites();
            EnsureBaseEntry();
            EnsureRadiantEntry();
            BindIntoPediaDirector(GetPediaDirector());
            EnsureRadiantPediaCategory();
            TsunderePersistence.RegisterAllPersistence();
        }

        public static void Tick()
        {
            TickBaseDetailViews();

            if (!World.InGame || SlimeDef == null) return;
            if (Time.unscaledTime < _nextVacScanAt) return;
            _nextVacScanAt = Time.unscaledTime + 0.35f;

            ScanVacpackForUnlocks();
        }

        internal static void OnPediaDirectorInitForLevel(PediaDirector pd)
        {
            if (SlimeDef == null) return;
            EnsureBaseEntry();
            EnsureRadiantEntry();
            BindIntoPediaDirector(pd);
            EnsureRadiantPediaCategory();
        }

        // ------------------------------------------------------------------ Base & Radiant Entry Setup

        private static void LoadArtSprites()
        {
            try
            {
                if (_baseCardSprite == null)
                {
                    _baseCardSprite = Assets.Sprite("pediaSlimeTsundere");
                    if (_baseCardSprite == null && SlimeDef != null)
                        _baseCardSprite = SlimeDef.icon;
                }
            }
            catch { }

            try
            {
                if (_plortIconSprite == null)
                {
                    _plortIconSprite = Assets.Sprite("iconPlortTsundere");
                    if (_plortIconSprite == null && PlortType != null)
                        _plortIconSprite = PlortType.icon;
                }
            }
            catch { }

            try
            {
                if (_radiantIconSprite == null)
                {
                    _radiantIconSprite = Assets.Sprite("iconSlimeTsundereRadiant");
                    if (_radiantIconSprite == null && SlimeDef != null && SlimeDef.RadiantBase != null && SlimeDef.RadiantBase._icon != null)
                        _radiantIconSprite = SlimeDef.RadiantBase._icon;
                    if (_radiantIconSprite == null && SlimeDef != null)
                        _radiantIconSprite = SlimeDef.icon;
                }
            }
            catch { }

            try
            {
                if (_radiantCardSprite == null)
                {
                    _radiantCardSprite = Assets.Sprite("pediaSlimeTsundereRadiant");
                    if (_radiantCardSprite == null)
                        _radiantCardSprite = _radiantIconSprite;
                }
            }
            catch { }
        }

        internal static void EnsureBaseEntry()
        {
            if (SlimeDef == null) return;
            if (TsundereMod.Alive(BaseEntry))
            {
                if (BaseEntry._identifiableType == null)
                    BaseEntry._identifiableType = SlimeDef;
                return;
            }

            try
            {
                PediaDirector pd = GetPediaDirector();
                if (pd != null)
                {
                    PediaEntry found = pd.GetEntry(SlimeDef);
                    if (found != null)
                    {
                        IdentifiablePediaEntry castEntry = found.TryCast<IdentifiablePediaEntry>();
                        if (castEntry != null)
                            BaseEntry = castEntry;
                    }
                }

                if (BaseEntry == null)
                {
                    foreach (IdentifiablePediaEntry ipe in Resources.FindObjectsOfTypeAll<IdentifiablePediaEntry>())
                    {
                        if (!TsundereMod.Alive(ipe)) continue;
                        if ((ipe._identifiableType != null && ipe._identifiableType.Pointer == SlimeDef.Pointer) ||
                            string.Equals(ipe.name, "tsundere_slime", StringComparison.OrdinalIgnoreCase))
                        {
                            BaseEntry = ipe;
                            break;
                        }
                    }
                }

                if (BaseEntry != null)
                {
                    Object.DontDestroyOnLoad(BaseEntry);
                    BaseEntry.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                    BaseEntry._identifiableType = SlimeDef;
                    // Match ClassicSlimes 1:1: NEVER overwrite BaseEntry._persistenceId (stays "Pink", so PersistenceId == "Pink.tsundere_slime")
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.pedia.base", "TsunderePedia.EnsureBaseEntry: " + e.Message);
            }
        }

        internal static void EnsureRadiantEntry()
        {
            if (SlimeDef == null) return;
            if (TsundereMod.Alive(RadiantEntry)) return;
            if (SlimeDef.RadiantBase == null) return;

            try
            {
                // Reuse existing if already instantiated
                foreach (RadiantSlimePediaEntry existing in Resources.FindObjectsOfTypeAll<RadiantSlimePediaEntry>())
                {
                    if (!TsundereMod.Alive(existing)) continue;
                    if (string.Equals(existing.name, "radiant_tsundere_slime", StringComparison.OrdinalIgnoreCase) ||
                        (existing.SlimeDefinition != null && existing.SlimeDefinition.Pointer == SlimeDef.Pointer))
                    {
                        RadiantEntry = existing;
                        break;
                    }
                }

                if (RadiantEntry == null)
                {
                    RadiantSlimePediaEntry pinkRadEntry = null;
                    foreach (RadiantSlimePediaEntry e in Resources.FindObjectsOfTypeAll<RadiantSlimePediaEntry>())
                    {
                        if (!TsundereMod.Alive(e)) continue;
                        if (e.SlimeDefinition != null && string.Equals(e.SlimeDefinition.name, "Pink", StringComparison.Ordinal))
                        {
                            pinkRadEntry = e;
                            break;
                        }
                        if (pinkRadEntry == null) pinkRadEntry = e;
                    }

                    if (pinkRadEntry == null)
                    {
                        ForgeLog.WarnOnce("tsun.pedia.notpl", "TsunderePedia: no template RadiantSlimePediaEntry found");
                        return;
                    }

                    RadiantSlimePediaEntry re = Object.Instantiate(pinkRadEntry);
                    Object.DontDestroyOnLoad(re);
                    re.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                    re.name = "radiant_tsundere_slime";
                    re._slimeDefinition = SlimeDef;
                    re._isUnlockedInitially = false;
                    // Match ClassicSlimes RadiantLooks.cs: keep _persistenceId == "RadiantPink" unless equal to pinkPid -> PersistenceId == "RadiantPink.radiant_tsundere_slime"
                    string pid = null;
                    try { pid = re.PersistenceId; } catch { }
                    string pinkPid = null;
                    try { pinkPid = pinkRadEntry.PersistenceId; } catch { }
                    if (string.IsNullOrEmpty(pid) || pid == pinkPid)
                        re._persistenceId = re.name;

                    re._title = SlimeDef.localizedName;

                    try
                    {
                        if (Loc.Has("m.intro.radiant_tsundere_slime"))
                            re._description = Loc.String("m.intro.radiant_tsundere_slime", "Pedia");
                        else if (Loc.Has("m.intro.tsundere_slime"))
                            re._description = Loc.String("m.intro.tsundere_slime", "Pedia");
                    }
                    catch { }

                    LoadArtSprites();
                    Sprite iconSp = _radiantIconSprite != null ? _radiantIconSprite : SlimeDef.icon;
                    try
                    {
                        re.SetIconAndArt(iconSp, new AssetReferenceT<Sprite>(""));
                    }
                    catch { }

                    RadiantEntry = re;
                }
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.pedia.radbuild", "TsunderePedia.EnsureRadiantEntry: " + e.Message);
            }
        }

        private static void BindIntoPediaDirector(PediaDirector pd)
        {
            if (pd == null || SlimeDef == null) return;

            EnsureBaseEntry();
            if (BaseEntry != null)
            {
                try
                {
                    var dict = pd._identDict;
                    if (dict != null)
                    {
                        dict[SlimeDef] = BaseEntry;
                    }
                }
                catch { }

                try
                {
                    IUnlockInfoProvider provider = pd.TryCast<IUnlockInfoProvider>();
                    if (provider != null)
                        BaseEntry.SetUnlockInfoProvider(provider);
                }
                catch { }
            }

            EnsureRadiantUnlockProvider(pd);
        }

        internal static void EnsureRadiantUnlockProvider(PediaDirector pd = null)
        {
            if (!TsundereMod.Alive(RadiantEntry)) return;
            if (pd == null) pd = GetPediaDirector();
            if (pd == null) return;

            try
            {
                IUnlockInfoProvider provider = pd.TryCast<IUnlockInfoProvider>();
                if (provider != null)
                    RadiantEntry.SetUnlockInfoProvider(provider);
            }
            catch { }
        }

        internal static void EnsureRadiantPediaCategory()
        {
            EnsureRadiantEntry();
            if (!TsundereMod.Alive(RadiantEntry)) return;

            PediaDirector pd = GetPediaDirector();
            EnsureRadiantUnlockProvider(pd);

            if (!TsundereMod.Alive(_radCategory))
            {
                _radCategory = null;
                foreach (RadiantSlimeDirectorConfiguration cfg in Resources.FindObjectsOfTypeAll<RadiantSlimeDirectorConfiguration>())
                {
                    if (cfg != null && cfg.PediaCategory != null)
                    {
                        _radCategory = cfg.PediaCategory;
                        break;
                    }
                }
            }

            if (_radCategory == null)
            {
                foreach (PediaCategory cat in Resources.FindObjectsOfTypeAll<PediaCategory>())
                {
                    if (cat == null || cat._items == null) continue;
                    foreach (PediaEntry it in cat._items)
                    {
                        if (it != null && it.TryCast<RadiantSlimePediaEntry>() != null)
                        {
                            _radCategory = cat;
                            break;
                        }
                    }
                    if (_radCategory != null) break;
                }
            }

            if (_radCategory == null) return;

            List<PediaEntry> arrList = new List<PediaEntry>();
            HashSet<IntPtr> seen = new HashSet<IntPtr>();
            if (_radCategory._items != null)
            {
                foreach (PediaEntry it in _radCategory._items)
                {
                    if (TsundereMod.Alive(it) && seen.Add(it.Pointer))
                        arrList.Add(it);
                }
            }

            if (seen.Add(RadiantEntry.Pointer))
            {
                arrList.Add(RadiantEntry);
                _radCategory._items = Gc.Array(arrList);
            }

            try
            {
                IPediaRuntimeCategory<PediaEntry> rtBase = _radCategory.GetRuntimeCategory();
                PediaRuntimeCategory rt = rtBase != null ? rtBase.TryCast<PediaRuntimeCategory>() : null;
                if (rt != null)
                    EnsureRadiantEntryInRuntimeList(rt._items);
            }
            catch { }

            if (pd != null)
            {
                try
                {
                    IPediaRuntimeCategory<PediaEntry> rtBase = pd.FindRuntimeCategory(_radCategory.Cast<IPediaCategory>());
                    PediaRuntimeCategory rt = rtBase != null ? rtBase.TryCast<PediaRuntimeCategory>() : null;
                    if (rt != null)
                        EnsureRadiantEntryInRuntimeList(rt._items);
                }
                catch { }
            }
        }

        internal static void EnsureRadiantEntryInRuntimeList(Il2CppSystem.Collections.Generic.List<PediaEntry> list)
        {
            if (list == null || !TsundereMod.Alive(RadiantEntry)) return;
            IntPtr target = RadiantEntry.Pointer;
            for (int i = 0; i < list.Count; i++)
            {
                PediaEntry e = list[i];
                if (e != null && e.Pointer == target) return;
            }
            list.Add(RadiantEntry);
        }

        // ------------------------------------------------------------------ Natural Vacpack / Encounter Unlocking

        public static void TryUnlockFromSlime(GameObject go)
        {
            if (go == null || SlimeDef == null || !World.InGame) return;

            SceneContext sc = SceneContext.Instance;
            if (sc == null) return;
            PediaDirector pd = sc.PediaDirector;
            if (pd == null) return;

            try
            {
                Identifiable ident = go.GetComponent<Identifiable>();
                IdentifiableType identType = ident != null ? ident.identType : World.IdentOf(go);
                SlimeDefinition def = identType != null ? identType.TryCast<SlimeDefinition>() : null;
                if (def == null)
                {
                    SlimeEat eat = go.GetComponent<SlimeEat>();
                    if (eat != null) def = eat.SlimeDefinition;
                }
                if (def == null) return;
                if (!SlimeEvents.Matches(def, SlimeDef, largos: true)) return;

                EnsureBaseEntry();
                EnsureRadiantEntry();
                BindIntoPediaDirector(pd);

                // 1) Pure Tsundere unlocks Base Slimepedia entry with popup
                if (!def.IsLargo && def.Pointer == SlimeDef.Pointer)
                {
                    UnlockBaseEntryInternal(pd, showPopup: true);
                }

                // 2) Pure Radiant Tsundere or Radiant Tsundere Largo (where Tsundere is the radiant side)
                bool isTsundereRadiant = false;
                SlimeRadiant sr = go.GetComponent<SlimeRadiant>();
                if (sr != null && sr.IsRadiant)
                {
                    SlimeDefinition radBase = sr.RadiantBaseType;
                    if (radBase != null && radBase.Pointer == SlimeDef.Pointer)
                        isTsundereRadiant = true;
                    else if (!def.IsLargo && def.Pointer == SlimeDef.Pointer)
                        isTsundereRadiant = true;
                }

                if (!isTsundereRadiant && TsundereRadiant.IsRadiantActor(go))
                {
                    if (!def.IsLargo && def.Pointer == SlimeDef.Pointer)
                    {
                        isTsundereRadiant = true;
                    }
                    else
                    {
                        SlimeAppearanceApplicator appComp = go.GetComponent<SlimeAppearanceApplicator>();
                        SlimeAppearance app = appComp != null ? appComp.Appearance : null;
                        string appName = app != null && app.name != null ? app.name : "";
                        if (appName.IndexOf("TsundereRadiant", StringComparison.OrdinalIgnoreCase) >= 0)
                            isTsundereRadiant = true;
                    }
                }

                if (!isTsundereRadiant) return;

                if (sr != null && !sr.IsRadiant)
                {
                    try { sr.SetRadiant(SlimeDef); } catch { }
                }

                RadiantSlimeDirector rsd = sc.RadiantSlimeDirector;
                if (rsd != null)
                {
                    if (ident != null && sr != null && sr.IsRadiant && !sr.IsCollected)
                    {
                        try { rsd.CollectAndRegister(ident); } catch { }
                    }
                    if (sr == null || !sr.IsCollected)
                    {
                        double nowWorld = 0.0;
                        TimeDirector td = sc.TimeDirector;
                        if (td != null)
                        {
                            try { nowWorld = td.WorldTime(); } catch { }
                        }
                        try { rsd.RegisterNewRadiantAsCollected(SlimeDef, nowWorld); } catch { }
                        if (sr != null)
                        {
                            try { sr.IsCollected = true; } catch { }
                        }
                    }
                    try { rsd.UnlockRadiantPediaEntry(SlimeDef); } catch { }
                }

                try
                {
                    GameObject player = World.Player;
                    VacuumItem vacItem = player != null ? player.GetComponentInChildren<VacuumItem>(true) : null;
                    if (vacItem != null && vacItem.RadiantSlimePediaEntry != null && !pd.IsUnlocked(vacItem.RadiantSlimePediaEntry))
                    {
                        pd.Unlock(vacItem.RadiantSlimePediaEntry, true);
                    }
                }
                catch { }

                UnlockRadiantEntryInternal(pd, showPopup: true);
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.pedia.unlock", "TsunderePedia.TryUnlockFromSlime: " + e.Message);
            }
        }

        private static void ScanVacpackForUnlocks()
        {
            PediaDirector pd = GetPediaDirector();
            if (pd == null) return;

            try
            {
                VacuumItem vac = VacPack.Vacuum;
                if (vac != null)
                {
                    GameObject held = vac.HeldObject();
                    if (held != null)
                    {
                        TryUnlockFromSlime(held);
                    }
                }

                int slotCount = VacPack.SlotCount;
                for (int i = 0; i < slotCount; i++)
                {
                    var slot = VacPack.Slot(i);
                    if (slot.count <= 0 || slot.id == null) continue;
                    if (SlimeDef != null && slot.id.Pointer == SlimeDef.Pointer)
                    {
                        UnlockBaseEntryInternal(pd, showPopup: true);
                    }
                    else if (PlortType != null && slot.id.Pointer == PlortType.Pointer)
                    {
                        try
                        {
                            PediaEntry pe = pd.GetEntry(PlortType);
                            if (pe != null && !pd.IsUnlocked(pe))
                                pd.Unlock(pe, true);
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        internal static void UnlockBaseEntryInternal(PediaDirector pd, bool showPopup)
        {
            if (pd == null || SlimeDef == null) return;
            EnsureBaseEntry();
            BindIntoPediaDirector(pd);

            try
            {
                if (!pd.IsUnlocked(SlimeDef))
                    pd.Unlock(SlimeDef, showPopup);
            }
            catch { }

            if (BaseEntry != null)
            {
                try
                {
                    if (!pd.IsUnlocked(BaseEntry))
                        pd.Unlock(BaseEntry, showPopup);
                }
                catch { }
            }
        }

        internal static void UnlockRadiantEntryInternal(PediaDirector pd, bool showPopup)
        {
            if (pd == null || SlimeDef == null) return;
            EnsureRadiantPediaCategory();
            if (RadiantEntry == null) return;

            try
            {
                if (!pd.IsUnlocked(RadiantEntry))
                    pd.Unlock(RadiantEntry, showPopup);
            }
            catch { }
        }

        public static bool IsBaseUnlocked()
        {
            PediaDirector pd = GetPediaDirector();
            if (pd == null) return false;
            EnsureBaseEntry();
            try
            {
                if (BaseEntry != null && pd.IsUnlocked(BaseEntry)) return true;
                if (SlimeDef != null && pd.IsUnlocked(SlimeDef)) return true;
            }
            catch { }
            return false;
        }

        public static bool IsRadiantUnlocked()
        {
            PediaDirector pd = GetPediaDirector();
            if (pd == null || RadiantEntry == null) return false;
            try { return pd.IsUnlocked(RadiantEntry); }
            catch { return false; }
        }

        public static string DescribeStatus()
        {
            string baseName = BaseEntry != null ? BaseEntry.name : "null";
            string radName = RadiantEntry != null ? RadiantEntry.name : "null";
            return $"base={baseName}(unlocked={IsBaseUnlocked()}) radiant={radName}(unlocked={IsRadiantUnlocked()})";
        }

        // ------------------------------------------------------------------ Dev / UI Screen Opening Helpers

        public static bool OpenBasePedia(bool unlockOnly, out string message)
        {
            if (SlimeDef == null)
            {
                message = "pedia: Tsundere slime disabled";
                return false;
            }
            PediaDirector pd = GetPediaDirector();
            if (pd == null)
            {
                message = "pedia: no PediaDirector";
                return false;
            }

            LoadArtSprites();
            EnsureBaseEntry();
            BindIntoPediaDirector(pd);

            if (BaseEntry == null)
            {
                message = "pedia: BaseEntry (tsundere_slime) not found";
                return false;
            }

            UnlockBaseEntryInternal(pd, showPopup: false);
            if (PlortType != null)
            {
                try
                {
                    PediaEntry plortEntry = pd.GetEntry(PlortType);
                    if (plortEntry != null && !pd.IsUnlocked(plortEntry))
                        pd.Unlock(plortEntry, false);
                }
                catch { }
            }

            if (unlockOnly)
            {
                message = $"pedia unlocked: base={BaseEntry.name} ({DescribeStatus()})";
                return true;
            }

            foreach (PediaSlimeAndResourceScreen scr in Resources.FindObjectsOfTypeAll<PediaSlimeAndResourceScreen>())
            {
                if (scr != null && scr.gameObject != null && scr.gameObject.activeInHierarchy)
                {
                    scr.ViewEntry(BaseEntry);
                    message = $"pedia viewed: {BaseEntry.name}";
                    return true;
                }
            }

            pd.ShowPedia(BaseEntry, PediaOpenedAnalyticsEvent.Opener.DEBUG_MENU, null);
            message = $"pedia opened: {BaseEntry.name}";
            return true;
        }

        public static bool OpenRadiantPedia(bool unlockOnly, out string message)
        {
            if (SlimeDef == null)
            {
                message = "pedia radiant: Tsundere slime disabled";
                return false;
            }
            PediaDirector pd = GetPediaDirector();
            if (pd == null)
            {
                message = "pedia radiant: no PediaDirector";
                return false;
            }

            LoadArtSprites();
            EnsureRadiantPediaCategory();
            if (RadiantEntry == null)
            {
                message = "pedia radiant: RadiantEntry (radiant_tsundere_slime) not available";
                return false;
            }

            UnlockRadiantEntryInternal(pd, showPopup: false);
            if (unlockOnly)
            {
                message = $"pedia radiant unlocked: {RadiantEntry.name} (pid={RadiantEntry.PersistenceId}, unlocked={pd.IsUnlocked(RadiantEntry)})";
                return true;
            }

            foreach (PediaRadiantSlimeScreen scr in Resources.FindObjectsOfTypeAll<PediaRadiantSlimeScreen>())
            {
                if (scr != null && scr.gameObject != null && scr.gameObject.activeInHierarchy)
                {
                    scr.ViewEntry(RadiantEntry);
                    message = $"pedia radiant viewed: {RadiantEntry.name}";
                    return true;
                }
            }

            pd.ShowPedia(RadiantEntry, PediaOpenedAnalyticsEvent.Opener.DEBUG_MENU, null);
            message = $"pedia radiant opened: {RadiantEntry.name}";
            return true;
        }

        // ------------------------------------------------------------------ Base Detail View Icon Reinforcement (_primaryIcon + _secondaryIcon)

        internal static void OnBaseViewEntryShown(PediaEntryIconAndHighlights view, PediaEntry entry)
        {
            if (view == null) return;
            RestoreBaseViewImages(view);

            if (!IsOurBaseEntry(entry))
            {
                ActiveBaseViews.Remove(view.Pointer);
                return;
            }

            LoadArtSprites();
            ActiveBaseViews[view.Pointer] = view;
            ApplyBaseViewImages(view);
        }

        private static bool IsOurBaseEntry(PediaEntry entry)
        {
            if (entry == null || SlimeDef == null) return false;
            if (BaseEntry != null && entry.Pointer == BaseEntry.Pointer) return true;
            IdentifiablePediaEntry ie = entry.TryCast<IdentifiablePediaEntry>();
            return ie != null && ie._identifiableType != null && ie._identifiableType.Pointer == SlimeDef.Pointer;
        }

        private static void TickBaseDetailViews()
        {
            if (ActiveBaseViews.Count == 0) return;
            DropViews.Clear();

            foreach (KeyValuePair<IntPtr, PediaEntryIconAndHighlights> kv in ActiveBaseViews)
            {
                PediaEntryIconAndHighlights view = kv.Value;
                if (!TsundereMod.Alive(view))
                {
                    DropViews.Add(kv.Key);
                    continue;
                }

                if (!IsOurBaseEntry(view._currentEntry))
                {
                    RestoreBaseViewImages(view);
                    DropViews.Add(kv.Key);
                    continue;
                }

                if (view.isActiveAndEnabled)
                {
                    ApplyBaseViewImages(view);
                }
            }

            for (int i = 0; i < DropViews.Count; i++)
                ActiveBaseViews.Remove(DropViews[i]);
        }

        private static void ApplyBaseViewImages(PediaEntryIconAndHighlights view)
        {
            if (view == null) return;

            Image sec = view._secondaryIcon;
            if (sec != null && _plortIconSprite != null)
            {
                if (sec.sprite == null || sec.sprite.Pointer != _plortIconSprite.Pointer)
                {
                    RecordOriginalSprite(sec);
                    sec.sprite = _plortIconSprite;
                    AppliedSprites[sec.Pointer] = _plortIconSprite;
                    sec.preserveAspect = true;
                }
                if (sec.overrideSprite != null && sec.overrideSprite.Pointer != _plortIconSprite.Pointer)
                {
                    RecordOriginalSprite(sec);
                    sec.overrideSprite = _plortIconSprite;
                    AppliedSprites[sec.Pointer] = _plortIconSprite;
                }
                if (!sec.enabled) sec.enabled = true;
            }

            Image pri = view._primaryIcon;
            if (pri != null && _baseCardSprite != null)
            {
                Sprite ov = pri.overrideSprite;
                if (pri.sprite == null || pri.sprite.Pointer != _baseCardSprite.Pointer ||
                    ov == null || ov.Pointer != _baseCardSprite.Pointer)
                {
                    RecordOriginalSprite(pri);
                    pri.sprite = _baseCardSprite;
                    pri.overrideSprite = _baseCardSprite;
                    AppliedSprites[pri.Pointer] = _baseCardSprite;
                }
                pri.preserveAspect = true;
                if (!pri.enabled) pri.enabled = true;
                Color c = pri.color;
                if (c.a < 1f) pri.color = new Color(c.r, c.g, c.b, 1f);
            }
        }

        private static void RestoreBaseViewImages(PediaEntryIconAndHighlights view)
        {
            if (view == null) return;
            RestoreOneImage(view._primaryIcon);
            RestoreOneImage(view._secondaryIcon);
        }

        private static void RecordOriginalSprite(Image img)
        {
            if (img == null) return;
            IntPtr key = img.Pointer;
            if (OriginalSprites.ContainsKey(key) || AppliedSprites.ContainsKey(key)) return;
            OriginalSprites[key] = img.sprite;
        }

        private static void RestoreOneImage(Image img)
        {
            if (img == null) return;
            IntPtr key = img.Pointer;
            if (!AppliedSprites.TryGetValue(key, out Sprite ours)) return;
            AppliedSprites.Remove(key);

            try
            {
                Sprite ov = img.overrideSprite;
                if (ov != null && ours != null && ov.Pointer == ours.Pointer)
                {
                    img.overrideSprite = null;
                }

                if (OriginalSprites.TryGetValue(key, out Sprite orig) &&
                    img.sprite != null && ours != null && img.sprite.Pointer == ours.Pointer)
                {
                    if ((object)orig == null || orig != null)
                        img.sprite = orig;
                }
            }
            catch { }
        }

        // ------------------------------------------------------------------ Radiant Screen Grid Expansion & Card Art

        internal static void MarkRadiantBound(PediaRadiantSlimeScreen scr, bool bound)
        {
            if (scr == null) return;
            if (bound) BoundRadiantScreens.Add(scr.Pointer);
            else BoundRadiantScreens.Remove(scr.Pointer);
        }

        internal static void EnsureRadiantScreen(PediaRadiantSlimeScreen scr, IPediaRuntimeCategory<PediaEntry> catOverride, bool bindNewButtons)
        {
            if (scr == null || !TsundereMod.Alive(RadiantEntry)) return;

            EnsureRadiantUnlockProvider();
            IPediaRuntimeCategory<PediaEntry> cat = catOverride != null ? catOverride : scr._category;
            PediaRuntimeCategory rt = cat != null ? cat.TryCast<PediaRuntimeCategory>() : null;
            Il2CppSystem.Collections.Generic.List<PediaEntry> items = rt != null ? rt._items : null;

            EnsureRadiantEntryInRuntimeList(items);
            if (items == null || scr._buttons == null || scr._buttons.Length == 0) return;

            // Coexist cleanly with ClassicSlimes: ONLY clone extra buttons when _buttons.Length < items.Count
            if (scr._buttons.Length < items.Count)
            {
                int origLen = scr._buttons.Length;
                PediaEntryIconButton tpl = scr._buttons[origLen - 1];
                PediaEntryIconButton firstBtn = scr._buttons[0];
                Transform parentTr = firstBtn != null && firstBtn.transform != null ? firstBtn.transform.parent : null;
                RectTransform parent = parentTr != null ? parentTr.TryCast<RectTransform>() : null;

                if (tpl != null && tpl.gameObject != null && parent != null)
                {
                    bool wasBound = BoundRadiantScreens.Contains(scr.Pointer);
                    if (wasBound)
                    {
                        try { scr.DoUnbindInputs(); } catch { }
                    }

                    List<PediaEntryIconButton> list = new List<PediaEntryIconButton>(items.Count);
                    for (int i = 0; i < origLen; i++) list.Add(scr._buttons[i]);

                    for (int i = origLen; i < items.Count; i++)
                    {
                        GameObject cloneGo = Object.Instantiate(tpl.gameObject, parent, false);
                        cloneGo.name = tpl.gameObject.name + "_Tsundere_" + i;
                        cloneGo.SetActive(true);

                        PediaEntryIconButton nb = cloneGo.GetComponent<PediaEntryIconButton>();
                        if (nb != null)
                        {
                            nb.enabled = true;
                            nb.PointerSelected = null;
                            nb.PointerDeselected = null;
                            nb.PointerClicked = null;

                            try
                            {
                                Graphic rootGraphic = cloneGo.GetComponent<Graphic>();
                                if (rootGraphic != null)
                                {
                                    rootGraphic.enabled = true;
                                    rootGraphic.raycastTarget = true;
                                }
                            }
                            catch { }

                            try
                            {
                                if (nb._spring != null)
                                {
                                    nb._spring.SetGoal(0f);
                                    nb._spring.ForceToGoal();
                                }
                            }
                            catch { }
                        }
                        list.Add(nb);
                    }

                    scr._buttons = Gc.Array(list);
                    ApplyRadiantGridLayout(parent, list, items.Count, origLen);

                    if (bindNewButtons)
                    {
                        for (int i = origLen; i < list.Count; i++)
                        {
                            PediaEntryIconButton nb = list[i];
                            if (nb == null) continue;
                            try { scr._SetCategory_b__22_0(nb, items[i]); }
                            catch { try { nb.SetData(items[i]); } catch { } }
                            try { nb.SetState(false, false); } catch { }
                        }
                    }

                    try { LayoutRebuilder.ForceRebuildLayoutImmediate(parent); } catch { }
                    if (wasBound)
                    {
                        try { scr.DoBindInputs(); } catch { }
                    }
                }
            }
            else if (scr._buttons.Length == items.Count && items.Count > VanillaRadiantBaseRows * 6)
            {
                PediaEntryIconButton firstBtn = scr._buttons[0];
                Transform parentTr = firstBtn != null && firstBtn.transform != null ? firstBtn.transform.parent : null;
                RectTransform parent = parentTr != null ? parentTr.TryCast<RectTransform>() : null;
                if (parent != null)
                {
                    RectTransform rt0 = firstBtn.GetComponent<RectTransform>();
                    int rows = (items.Count + 5) / 6;
                    float targetScale = rows > VanillaRadiantBaseRows ? Mathf.Clamp(3.80f / rows, 0.70f, 0.76f) : 1f;
                    if (rt0 != null && rt0.localScale.x > targetScale + 0.02f)
                    {
                        List<PediaEntryIconButton> list = new List<PediaEntryIconButton>(scr._buttons.Length);
                        for (int i = 0; i < scr._buttons.Length; i++) list.Add(scr._buttons[i]);
                        ApplyRadiantGridLayout(parent, list, items.Count, scr._buttons.Length);
                        try { LayoutRebuilder.ForceRebuildLayoutImmediate(parent); } catch { }
                    }
                }
            }

            SyncRadiantGridNav(scr, items.Count);
        }

        private static void ApplyRadiantGridLayout(RectTransform parent, List<PediaEntryIconButton> list, int itemCount, int origLen)
        {
            if (parent == null || list == null || list.Count == 0) return;

            GridLayoutGroup glg = parent.GetComponent<GridLayoutGroup>();
            if (glg != null)
            {
                int cols = glg.constraint == GridLayoutGroup.Constraint.FixedColumnCount && glg.constraintCount > 0
                    ? glg.constraintCount : 6;
                if (!OrigGridLayout.TryGetValue(glg.Pointer, out var orig))
                {
                    // If ClassicSlimes already scaled cellSize down below 80px for 5 rows, store normalized scale=0.82f base
                    float preScale = glg.cellSize.x < 78f ? 0.82f : 1.0f;
                    orig = (glg.cellSize / preScale, glg.spacing / (preScale < 0.99f ? 0.78f : 1f), preScale);
                    OrigGridLayout[glg.Pointer] = orig;
                }
                int rows = (itemCount + cols - 1) / cols;
                if (rows > VanillaRadiantBaseRows)
                {
                    float rowRatio = Mathf.Clamp(3.80f / rows, 0.70f, 0.78f);
                    glg.cellSize = orig.cell * rowRatio;
                    glg.spacing = orig.spacing * rowRatio;
                }
                return;
            }

            if (!OrigManualGrid.TryGetValue(parent.Pointer, out var mg))
            {
                RectTransform rt0 = list[0] != null ? list[0].GetComponent<RectTransform>() : null;
                Vector2 pos0 = rt0 != null ? rt0.anchoredPosition : Vector2.zero;
                float prevScale = rt0 != null && rt0.localScale.y > 0.1f ? rt0.localScale.y : 1.0f;
                float x0 = pos0.x, y0 = pos0.y, stepX = 0f, stepY = 0f;
                int cols = 1;
                for (int i = 1; i < origLen; i++)
                {
                    RectTransform rtB = list[i] != null ? list[i].GetComponent<RectTransform>() : null;
                    if (rtB == null) continue;
                    Vector2 p = rtB.anchoredPosition;
                    if (Mathf.Abs(p.y - y0) < 4f)
                    {
                        cols++;
                        if (stepX == 0f && Mathf.Abs(p.x - x0) > 4f) stepX = p.x - x0;
                    }
                    else if (stepY == 0f)
                    {
                        stepY = p.y - y0;
                    }
                }
                // Recover unscaled vanilla row pitch even if ClassicSlimes ran first at 0.80f scale
                float rawStepY = prevScale < 0.98f ? (stepY / prevScale) : stepY;
                mg = (pos0, stepX, rawStepY, cols);
                OrigManualGrid[parent.Pointer] = mg;
            }

            if (mg.cols > 1 && mg.stepX != 0f && mg.rawStepY != 0f)
            {
                int rows = (itemCount + mg.cols - 1) / mg.cols;
                float scale = rows > VanillaRadiantBaseRows ? Mathf.Clamp(3.80f / rows, 0.70f, 0.76f) : 1f;
                float useStepY = mg.rawStepY * scale;
                float topY = rows > VanillaRadiantBaseRows ? mg.pos.y + 6f : mg.pos.y;
                for (int i = 0; i < list.Count; i++)
                {
                    RectTransform rtB = list[i] != null ? list[i].GetComponent<RectTransform>() : null;
                    if (rtB == null) continue;
                    int r = i / mg.cols, c = i % mg.cols;
                    rtB.anchoredPosition = new Vector2(mg.pos.x + c * mg.stepX, topY + r * useStepY);
                    rtB.localRotation = Quaternion.identity;
                    rtB.localScale = rows > VanillaRadiantBaseRows ? Vector3.one * scale : Vector3.one;
                }
            }
        }

        internal static void SyncRadiantGridNav(PediaRadiantSlimeScreen scr, int itemCount = -1)
        {
            if (scr == null || scr._buttons == null || scr._buttons.Length == 0) return;
            if (itemCount < 0)
            {
                IPediaRuntimeCategory<PediaEntry> cat = scr._category;
                PediaRuntimeCategory rt = cat != null ? cat.TryCast<PediaRuntimeCategory>() : null;
                itemCount = rt != null && rt._items != null ? rt._items.Count : scr._buttons.Length;
            }

            if (scr._gridNavigation != null)
            {
                int navCount = Mathf.Min(itemCount, scr._buttons.Length);
                int cols = Mathf.Max(1, scr._gridNavigation.NumColumns);
                int rows = Mathf.Max(1, (navCount + cols - 1) / cols);
                if (scr._gridNavigation.NumRows < rows || scr._gridNavigation._totalCount != navCount)
                {
                    int sel = scr._gridNavigation.SelectedIndex;
                    scr._gridNavigation.Resize(rows, cols);
                    scr._gridNavigation.SetItemCount(navCount);
                    if (sel >= 0 && sel < navCount)
                        scr._gridNavigation.SetSelectedIndex(sel);
                }
            }

            if (scr._hoverIndex >= scr._buttons.Length) scr._hoverIndex = -1;
            if (scr._previousSelectedIndex >= scr._buttons.Length) scr._previousSelectedIndex = -1;
        }

        internal static void TickRadiantScreen(PediaRadiantSlimeScreen scr)
        {
            if (scr == null || !TsundereMod.Alive(RadiantEntry)) return;
            IPediaRuntimeCategory<PediaEntry> cat = scr._category;
            PediaRuntimeCategory rt = cat != null ? cat.TryCast<PediaRuntimeCategory>() : null;
            Il2CppSystem.Collections.Generic.List<PediaEntry> items = rt != null ? rt._items : null;
            int sel = scr._gridNavigation != null ? scr._gridNavigation.SelectedIndex : -1;
            PediaEntry entry = items != null && sel >= 0 && sel < items.Count ? items[sel] : null;
            ApplyRadiantCard(scr, entry);
        }

        private static void ApplyRadiantCard(PediaRadiantSlimeScreen scr, PediaEntry entry)
        {
            if (scr == null || scr._cardImages == null) return;
            LoadArtSprites();

            bool isOurUnlockedEntry = false;
            if (entry != null && RadiantEntry != null && entry.Pointer == RadiantEntry.Pointer && _radiantCardSprite != null)
            {
                try
                {
                    PediaDirector pd = GetPediaDirector();
                    bool unlocked = pd == null || pd.IsUnlocked(entry);
                    isOurUnlockedEntry = entry.IsAvailable && unlocked;
                }
                catch { }
            }

            if (!isOurUnlockedEntry)
            {
                foreach (Image im in scr._cardImages)
                {
                    RestoreOneImage(im);
                }
                return;
            }

            foreach (Image im in scr._cardImages)
            {
                if (im == null) continue;
                Sprite ov = im.overrideSprite;
                if (im.sprite == null || im.sprite.Pointer != _radiantCardSprite.Pointer ||
                    ov == null || ov.Pointer != _radiantCardSprite.Pointer)
                {
                    RecordOriginalSprite(im);
                    im.sprite = _radiantCardSprite;
                    im.overrideSprite = _radiantCardSprite;
                    AppliedSprites[im.Pointer] = _radiantCardSprite;
                }
                im.preserveAspect = true;
                if (!im.enabled) im.enabled = true;
                Color c = im.color;
                bool isShadow = im.name != null && im.name.IndexOf("Shadow", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isShadow && c.a < 1f)
                    im.color = new Color(c.r, c.g, c.b, 1f);
            }
        }

        private static PediaDirector GetPediaDirector()
        {
            SceneContext sc = SceneContext.Instance;
            return sc != null ? sc.PediaDirector : null;
        }
    }

    // ------------------------------------------------------------------ Startup Harmony Patches

    [HarmonyPatch(typeof(PediaEntryIconAndHighlights), nameof(PediaEntryIconAndHighlights.SetPediaEntry))]
    internal static class TsundereBasePediaArtPatch
    {
        private static void Postfix(PediaEntryIconAndHighlights __instance, PediaEntry entry)
        {
            try { TsunderePedia.OnBaseViewEntryShown(__instance, entry); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.pedia.basepatch", "TsundereBasePediaArtPatch: " + e.Message); }
        }
    }

    [HarmonyPatch(typeof(PediaRadiantSlimeScreen))]
    internal static class TsundereRadiantPediaScreenPatch
    {
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PediaRadiantSlimeScreen.SetCategory))]
        private static void SetCategoryPrefix(PediaRadiantSlimeScreen __instance, IPediaRuntimeCategory<PediaEntry> category)
        {
            try { TsunderePedia.EnsureRadiantScreen(__instance, category, false); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.pedia.setcatpre", "SetCategoryPrefix: " + e.Message); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(PediaRadiantSlimeScreen.SetCategory))]
        private static void SetCategoryPostfix(PediaRadiantSlimeScreen __instance)
        {
            try { TsunderePedia.SyncRadiantGridNav(__instance); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.pedia.setcatpost", "SetCategoryPostfix: " + e.Message); }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PediaRadiantSlimeScreen.BeforeFadeIn))]
        private static void BeforeFadeInPrefix(PediaRadiantSlimeScreen __instance)
        {
            try { TsunderePedia.EnsureRadiantScreen(__instance, null, true); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.pedia.fadein", "BeforeFadeInPrefix: " + e.Message); }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PediaRadiantSlimeScreen.DoBindInputs))]
        private static void DoBindInputsPrefix(PediaRadiantSlimeScreen __instance)
        {
            try { TsunderePedia.EnsureRadiantScreen(__instance, null, true); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.pedia.bindpre", "DoBindInputsPrefix: " + e.Message); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(PediaRadiantSlimeScreen.DoBindInputs))]
        private static void DoBindInputsPostfix(PediaRadiantSlimeScreen __instance)
        {
            try { TsunderePedia.MarkRadiantBound(__instance, true); }
            catch { }
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(PediaRadiantSlimeScreen.DoUnbindInputs))]
        private static void DoUnbindInputsPostfix(PediaRadiantSlimeScreen __instance)
        {
            try { TsunderePedia.MarkRadiantBound(__instance, false); }
            catch { }
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(PediaRadiantSlimeScreen.ViewEntry))]
        private static void ViewEntryPrefix(PediaRadiantSlimeScreen __instance)
        {
            try { TsunderePedia.EnsureRadiantScreen(__instance, null, true); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.pedia.viewpre", "ViewEntryPrefix: " + e.Message); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(PediaRadiantSlimeScreen.ViewEntry))]
        private static void ViewEntryPostfix(PediaRadiantSlimeScreen __instance)
        {
            try { TsunderePedia.TickRadiantScreen(__instance); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.pedia.viewpost", "ViewEntryPostfix: " + e.Message); }
        }

        [HarmonyPrefix]
        [HarmonyPatch("Update")]
        private static void UpdatePrefix(PediaRadiantSlimeScreen __instance)
        {
            try { TsunderePedia.EnsureRadiantScreen(__instance, null, true); }
            catch { }
        }

        [HarmonyPostfix]
        [HarmonyPatch("Update")]
        private static void UpdatePostfix(PediaRadiantSlimeScreen __instance)
        {
            try { TsunderePedia.TickRadiantScreen(__instance); }
            catch { }
        }
    }

    [HarmonyPatch(typeof(UIImageDynamicLoader), nameof(UIImageDynamicLoader.TryAcquireCurrentHandle))]
    internal static class TsundereRadiantLoaderSkipPatch
    {
        private static bool Prefix(UIImageDynamicLoader __instance)
        {
            try
            {
                RadiantSlimePediaEntry rad = TsunderePedia.RadiantEntry;
                if (__instance == null || !TsundereMod.Alive(rad)) return true;
                IFullArtAndIconSource rawSrc = __instance._iconSource;
                PediaEntry srcEntry = rawSrc != null ? rawSrc.TryCast<PediaEntry>() : null;
                if (srcEntry != null && srcEntry.Pointer == rad.Pointer)
                {
                    return false;
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(VacuumItem), nameof(VacuumItem.ConsumeVacuumable))]
    internal static class TsundereVacConsumeUnlockPatch
    {
        private static void Prefix(GameObject gameObj)
        {
            try
            {
                if (gameObj != null)
                    TsunderePedia.TryUnlockFromSlime(gameObj);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(RadiantSlimeDirector), nameof(RadiantSlimeDirector.UnlockRadiantPediaEntry))]
    internal static class TsundereUnlockRadiantPediaPatch
    {
        private static bool Prefix(RadiantSlimeDirector __instance, IdentifiableType radiantBaseType)
        {
            try
            {
                SlimeDefinition ourDef = TsunderePedia.SlimeDef;
                if (!TsundereMod.Alive(radiantBaseType) || !TsundereMod.Alive(ourDef) || radiantBaseType.Pointer != ourDef.Pointer)
                    return true;

                SceneContext sc = SceneContext.Instance;
                PediaDirector pd = TsundereMod.Alive(sc) ? sc.PediaDirector : null;
                if (TsundereMod.Alive(pd))
                {
                    PediaEntry gen = TsundereMod.Alive(__instance) && TsundereMod.Alive(__instance._config)
                        ? __instance._config.GeneralEntry : null;
                    if (TsundereMod.Alive(gen) && !pd.IsUnlocked(gen))
                        pd.Unlock(gen, true);
                    TsunderePedia.UnlockRadiantEntryInternal(pd, showPopup: true);
                }
                return false;
            }
            catch { return true; }
        }
    }
}
