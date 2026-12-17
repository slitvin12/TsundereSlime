using System;
using System.Collections.Generic;
using System.Globalization;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using EType = Il2Cpp.SlimeAppearanceElement.ElementType;

namespace TsundereSlime
{
    /// <summary>
    /// SR2 1.3.0 Radiant Tsundere Slime variant (RADIANT_BASE + automatic CottonForge RADIANT_LARGO_0 / RADIANT_LARGO_1),
    /// Radiant mood body materials, pearlescent platinum-lavender hair, royal sapphire-gold ribbons, starry cyan-gold anime face,
    /// wild Radiant shuffle-bag registration, and live Radiant spawn application.
    /// </summary>
    public static class TsundereRadiant
    {
        public const string HexRadTop = "#FFF5C4";
        public const string HexRadMid = "#FF5ED2";
        public const string HexRadBot = "#2CE6FF";
        public const string HexRadAmmo = "#FF74DF";
        public const string HexRadGlow = "#FF85EA";

        public static bool Available { get; private set; }
        public static SlimeAppearance RadiantAppearance { get; private set; }
        public static Material HairMaterial { get; private set; }
        public static Material RibbonMaterial { get; private set; }

        private static Material _matRadiantProud;
        private static Material _matRadiantJealous;
        private static Material _matRadiantBlush;
        private static Material _matRadiantDere;
        private static SlimeFace _radiantFace;

        private static readonly Dictionary<TsundereFaceExpr, Material> RadiantOverrideEyeMats =
            new Dictionary<TsundereFaceExpr, Material>();
        private static readonly Dictionary<TsundereFaceExpr, Material> RadiantOverrideMouthMats =
            new Dictionary<TsundereFaceExpr, Material>();

        public static void Build(SlimeDefinition def)
        {
            if (def == null || def.AppearancesDefault == null || def.AppearancesDefault.Length == 0)
            {
                return;
            }

            SlimeAppearance pinkRad = null;
            try
            {
                SlimeDefinition pinkDef = CottonLibrary.Library.GetSlime("Pink");
                if (pinkDef != null)
                {
                    pinkRad = pinkDef.RadiantBase;
                }
            }
            catch { }

            if (pinkRad == null)
            {
                Available = false;
                ForgeLog.Warn("TsundereRadiant: Pink.RadiantBase not found on this SR2 build; skipping Radiant Tsundere.");
                return;
            }

            SlimeAppearance defaultApp = def.AppearancesDefault[0];
            if (defaultApp == null)
            {
                Available = false;
                return;
            }

            Available = true;
            ModAssets assets = TsundereVisuals.ModAssetsRef;

            Color top = TsundereVisuals.ParseHexColor(HexRadTop);
            Color mid = TsundereVisuals.ParseHexColor(HexRadMid);
            Color bot = TsundereVisuals.ParseHexColor(HexRadBot);
            Color ammo = TsundereVisuals.ParseHexColor(HexRadAmmo);
            Color radCol = TsundereVisuals.ParseHexColor(HexRadGlow);

            Material bodyMat = GetMoodBodyMaterial(TsundereMood.ProudTsun);
            GetMoodBodyMaterial(TsundereMood.JealousTantrum);
            GetMoodBodyMaterial(TsundereMood.FlusteredBlush);
            GetMoodBodyMaterial(TsundereMood.SecretDere);

            Material hairMat = EnsureRadiantHairMaterial(assets);
            Material ribMat = EnsureRadiantRibbonMaterial(assets);

            SlimeFace srcFace = defaultApp._face;
            if (srcFace == null)
            {
                srcFace = TsundereVisuals.BaseTsundereFace;
            }
            SlimeFace radFace = EnsureRadiantFace(srcFace, assets);

            SlimeAppearance radApp = UnityEngine.Object.Instantiate(defaultApp);
            UnityEngine.Object.DontDestroyOnLoad(radApp);
            radApp.name = "TsundereRadiant";
            radApp.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            radApp._appearType = pinkRad._appearType;
            radApp.SaveSet = pinkRad.SaveSet;
            radApp._dependentAppearances = new Il2CppReferenceArray<SlimeAppearance>(0);

            var pal = radApp._colorPalette;
            pal.Top = top;
            pal.Middle = mid;
            pal.Bottom = bot;
            pal.Ammo = ammo;
            radApp._colorPalette = pal;
            try { radApp.ColorPaletteNew = pal; } catch { }
            radApp._splatColor = mid;
            try { radApp.SetSplatColor(); } catch { }
            radApp._radiantColor = radCol;
            try { radApp.SetRadiantColor(); } catch { }

            Sprite radIcon = null;
            if (assets != null && assets.Has("iconSlimeTsundereRadiant.png"))
            {
                radIcon = assets.Sprite("iconSlimeTsundereRadiant");
            }
            if (radIcon == null)
            {
                radIcon = def.icon != null ? def.icon : defaultApp._icon;
            }
            if (radIcon != null)
            {
                radApp._icon = radIcon;
            }

            if (radFace != null)
            {
                radApp._face = radFace;
            }

            Material auraStrong = Mat.Find("RadiantAura_strong");
            Material auraLight = Mat.Find("RadiantAura_light");
            if (auraLight == null)
            {
                auraLight = auraStrong;
            }

            var list = new List<SlimeAppearanceStructure>();
            var defStructures = defaultApp._structures;
            if (defStructures != null)
            {
                for (int i = 0; i < defStructures.Length; i++)
                {
                    var st = defStructures[i];
                    if (st == null || st.Element == null)
                    {
                        if (st != null) list.Add(st);
                        continue;
                    }

                    var copy = new SlimeAppearanceStructure(st);
                    EType t = st.Element.Type;
                    string elName = st.Element.Name != null ? st.Element.Name : "";

                    if (t == EType.BODY && bodyMat != null)
                    {
                        copy.DefaultMaterials = Gc.Array(
                            auraStrong != null ? new Material[] { bodyMat, auraStrong } : new Material[] { bodyMat });
                    }
                    else if (string.Equals(elName, TsundereVisuals.ElemTwintails, StringComparison.OrdinalIgnoreCase) && hairMat != null)
                    {
                        copy.DefaultMaterials = Gc.Array(
                            auraLight != null ? new Material[] { hairMat, auraLight } : new Material[] { hairMat });
                    }
                    else if (string.Equals(elName, TsundereVisuals.ElemRibbons, StringComparison.OrdinalIgnoreCase) && ribMat != null)
                    {
                        copy.DefaultMaterials = Gc.Array(
                            auraLight != null ? new Material[] { ribMat, auraLight } : new Material[] { ribMat });
                    }
                    else if (st.DefaultMaterials != null)
                    {
                        copy.DefaultMaterials = Gc.Array(st.DefaultMaterials);
                    }

                    list.Add(copy);
                }
            }

            var pinkStructures = pinkRad._structures;
            if (pinkStructures != null)
            {
                for (int i = 0; i < pinkStructures.Length; i++)
                {
                    var pst = pinkStructures[i];
                    if (pst == null || pst.Element == null) continue;

                    string en = pst.Element.Name != null ? pst.Element.Name : "";
                    if (pst.Element.Type != EType.AURA && en != "RadiantAuraVFX" && en != "RadiantSphereLight")
                    {
                        continue;
                    }

                    var copy = new SlimeAppearanceStructure(pst);
                    var dm = pst.DefaultMaterials;
                    if (dm != null && dm.Length > 0 && dm[0] != null)
                    {
                        var mats = new Material[dm.Length];
                        for (int k = 0; k < dm.Length; k++)
                        {
                            mats[k] = dm[k];
                        }

                        bool isSphereLight = en == "RadiantSphereLight";
                        if (!isSphereLight)
                        {
                            Shader sh = dm[0].shader;
                            if (sh != null && !string.IsNullOrEmpty(sh.name) && sh.name.IndexOf("SphereLight", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                isSphereLight = true;
                            }
                        }

                        if (isSphereLight)
                        {
                            var sm = new Material(dm[0]);
                            sm.name = "Tsundere_AuraSphere";
                            sm.hideFlags = HideFlags.DontUnloadUnusedAsset;
                            sm.Col("_Color", Color.Lerp(mid, top, 0.5f));
                            sm.Tint("AuraSphere_Ts", bot, mid, top);
                            TsundereVisuals.PinMat(sm);
                            mats[0] = sm;
                        }

                        copy.DefaultMaterials = Gc.Array(mats);
                    }

                    list.Add(copy);
                }
            }

            radApp._structures = Gc.Array(list);
            RadiantAppearance = radApp;

            def.RadiantBase = radApp;
            def.AppearancesDefault = Gc.Array(new SlimeAppearance[] { defaultApp, radApp });

            // Register radApp FIRST and defaultApp LAST so defaultApp remains the active default appearance!
            SlimeAppearanceDirector dir = CottonLibrary.Library.mainAppearanceDirector;
            if (dir == null)
            {
                SceneContext sc = SceneContext.Instance;
                if (sc != null)
                {
                    dir = sc.SlimeAppearanceDirector;
                }
            }

            if (dir != null)
            {
                try
                {
                    dir.RegisterDependentAppearances(def, radApp);
                    dir.UpdateChosenSlimeAppearance(def, radApp);
                    dir.RegisterDependentAppearances(def, defaultApp);
                    dir.UpdateChosenSlimeAppearance(def, defaultApp);
                }
                catch { }
            }
        }

        public static void RegisterWildSpawns(SlimeDefinition def)
        {
            if (!Available || def == null || def.RadiantBase == null)
            {
                return;
            }

            bool wantWild = TsundereConfig.RadiantEnabled == null || TsundereConfig.RadiantEnabled.Value;
            int touchedConfigs = 0;

            var configs = Resources.FindObjectsOfTypeAll<Il2CppMonomiPark.SlimeRancher.Slime.RadiantSlimeConfig>();
            if (configs != null)
            {
                for (int cIdx = 0; cIdx < configs.Length; cIdx++)
                {
                    var cfg = configs[cIdx];
                    if (cfg == null) continue;

                    var existing = cfg._radiantShuffleBagSizes;
                    int bagSize = 150;
                    var list = new List<Il2CppMonomiPark.SlimeRancher.Slime.RadiantSlimeConfig.RadiantShuffleBagConfigEntry>();
                    bool alreadyPresent = false;
                    bool removed = false;

                    if (existing != null)
                    {
                        for (int i = 0; i < existing.Length; i++)
                        {
                            var e = existing[i];
                            if (e == null) continue;

                            SlimeDefinition es = e.Slime;
                            if (es != null)
                            {
                                if (e.BagSize > 0 && (es.name == "Crystal" || es.name == "Pink"))
                                {
                                    bagSize = e.BagSize;
                                }

                                if (es.Pointer == def.Pointer)
                                {
                                    if (!wantWild)
                                    {
                                        removed = true;
                                        continue;
                                    }
                                    alreadyPresent = true;
                                }
                            }

                            list.Add(e);
                        }
                    }

                    if (wantWild && !alreadyPresent)
                    {
                        var entry = new Il2CppMonomiPark.SlimeRancher.Slime.RadiantSlimeConfig.RadiantShuffleBagConfigEntry();
                        entry.Slime = def;
                        entry.BagSize = bagSize;
                        list.Add(entry);
                        cfg._radiantShuffleBagSizes = Gc.Array(list);
                        touchedConfigs++;
                    }
                    else if (!wantWild && removed)
                    {
                        cfg._radiantShuffleBagSizes = Gc.Array(list);
                        touchedConfigs++;
                    }
                }
            }

            if (touchedConfigs > 0 || wantWild)
            {
                var directors = Resources.FindObjectsOfTypeAll<Il2CppMonomiPark.SlimeRancher.Slime.RadiantSlimeDirector>();
                if (directors != null)
                {
                    for (int i = 0; i < directors.Length; i++)
                    {
                        var rsd = directors[i];
                        if (rsd == null) continue;
                        try { rsd.ResizeBagsIfNeeded(); } catch { }
                    }
                }
            }
        }

        public static bool ApplyRadiantToSpawned(GameObject go, SlimeDefinition radiantBase = null)
        {
            if (go == null)
            {
                return false;
            }

            SlimeAppearanceApplicator applicator = go.GetComponent<SlimeAppearanceApplicator>();
            if (applicator == null)
            {
                applicator = go.GetComponentInChildren<SlimeAppearanceApplicator>(true);
            }

            SlimeDefinition sd = null;
            IdentifiableType ident = World.IdentOf(go);
            if (ident != null)
            {
                sd = ident.TryCast<SlimeDefinition>();
            }
            if (sd == null && applicator != null)
            {
                sd = applicator.SlimeDefinition;
            }
            if (sd == null)
            {
                return false;
            }

            SlimeDefinition chosenBase = radiantBase;
            SlimeAppearance targetApp = null;

            if (!sd.IsLargo)
            {
                chosenBase = sd;
                targetApp = sd.RadiantBase;
            }
            else
            {
                var bases = sd.BaseSlimes;
                if (chosenBase == null && bases != null && bases.Length >= 2)
                {
                    for (int k = 0; k < bases.Length; k++)
                    {
                        var b = bases[k];
                        if (b != null && string.Equals(b.name, "Tsundere", StringComparison.OrdinalIgnoreCase) && b.RadiantBase != null)
                        {
                            chosenBase = b;
                            break;
                        }
                    }

                    if (chosenBase == null)
                    {
                        for (int k = 0; k < bases.Length; k++)
                        {
                            var b = bases[k];
                            if (b != null && b.RadiantBase != null)
                            {
                                chosenBase = b;
                                break;
                            }
                        }
                    }
                }

                if (chosenBase != null)
                {
                    try { targetApp = sd.GetRadiantAppearance(chosenBase); } catch { }

                    if (targetApp == null && chosenBase.RadiantBase != null)
                    {
                        targetApp = MatchRadiantLargoVariant(sd.RadiantLargo0, chosenBase.RadiantBase);
                        if (targetApp == null)
                        {
                            targetApp = MatchRadiantLargoVariant(sd.RadiantLargo1, chosenBase.RadiantBase);
                        }
                    }
                }

                if (targetApp == null)
                {
                    targetApp = sd.RadiantLargo0 != null ? sd.RadiantLargo0 : sd.RadiantLargo1;
                }
            }

            if (targetApp == null)
            {
                return false;
            }

            try
            {
                var sr = go.GetComponent<Il2CppMonomiPark.SlimeRancher.Slime.SlimeRadiant>();
                if (sr != null)
                {
                    if (chosenBase != null) sr.SetRadiant(chosenBase);
                    else sr.SetRadiant();
                }
            }
            catch { }

            if (applicator != null)
            {
                try
                {
                    if (applicator.Appearance == null || applicator.Appearance.Pointer != targetApp.Pointer)
                    {
                        applicator.Appearance = targetApp;
                        applicator.ApplyAppearance();
                    }
                }
                catch { }
            }

            return IsRadiantActor(go);
        }

        public static void EnsureRadiantModelSynced(GameObject go)
        {
            if (go == null) return;
            try
            {
                SlimeAppearanceApplicator appComp = go.GetComponent<SlimeAppearanceApplicator>();
                if (appComp == null) appComp = go.GetComponentInChildren<SlimeAppearanceApplicator>(true);
                SlimeAppearance app = appComp != null ? appComp.Appearance : null;
                if (app == null || !IsRadiantAppearance(app)) return;

                var sr = go.GetComponent<Il2CppMonomiPark.SlimeRancher.Slime.SlimeRadiant>();
                if (sr == null || sr.IsRadiant) return;

                Identifiable ident = go.GetComponent<Identifiable>();
                IdentifiableType identType = ident != null ? ident.identType : null;
                SlimeDefinition sd = identType != null ? identType.TryCast<SlimeDefinition>() : null;
                if (sd == null && appComp != null) sd = appComp.SlimeDefinition;
                if (sd == null) return;

                SlimeDefinition chosenBase = null;
                if (!sd.IsLargo)
                {
                    if (sd.RadiantBase != null) chosenBase = sd;
                }
                else
                {
                    var bases = sd.BaseSlimes;
                    if (bases != null)
                    {
                        for (int i = 0; i < bases.Length; i++)
                        {
                            SlimeDefinition b = bases[i];
                            if (b == null || b.RadiantBase == null) continue;
                            SlimeAppearance matched = null;
                            try { matched = sd.GetRadiantAppearance(b); } catch { }
                            if (matched != null && matched.Pointer == app.Pointer)
                            {
                                chosenBase = b;
                                break;
                            }
                        }
                        if (chosenBase == null)
                        {
                            for (int i = 0; i < bases.Length; i++)
                            {
                                SlimeDefinition b = bases[i];
                                if (b != null && b.RadiantBase != null)
                                {
                                    chosenBase = b;
                                    break;
                                }
                            }
                        }
                    }
                }

                if (chosenBase != null) sr.SetRadiant(chosenBase);
                else sr.SetRadiant();
            }
            catch { }
        }

        private static SlimeAppearance MatchRadiantLargoVariant(SlimeAppearance candidate, SlimeAppearance parentRadiantBase)
        {
            if (candidate == null || parentRadiantBase == null) return null;
            var deps = candidate._dependentAppearances;
            if (deps != null)
            {
                for (int i = 0; i < deps.Length; i++)
                {
                    var d = deps[i];
                    if (d != null && d.Pointer == parentRadiantBase.Pointer)
                    {
                        return candidate;
                    }
                }
            }
            return null;
        }

        public static bool IsRadiantActor(GameObject go)
        {
            if (go == null)
            {
                return false;
            }

            try
            {
                var sr = go.GetComponent<Il2CppMonomiPark.SlimeRancher.Slime.SlimeRadiant>();
                if (sr != null && sr.IsRadiant)
                {
                    return true;
                }
            }
            catch { }

            SlimeAppearanceApplicator applicator = go.GetComponent<SlimeAppearanceApplicator>();
            if (applicator == null)
            {
                applicator = go.GetComponentInChildren<SlimeAppearanceApplicator>(true);
            }
            if (applicator != null && IsRadiantAppearance(applicator.Appearance))
            {
                return true;
            }

            return false;
        }

        public static bool IsRadiantAppearance(SlimeAppearance app)
        {
            if (app == null)
            {
                return false;
            }
            if (RadiantAppearance != null && app.Pointer == RadiantAppearance.Pointer)
            {
                return true;
            }
            if (app._appearType != SlimeAppearance.AppearanceType.DEFAULT)
            {
                return true;
            }
            string n = app.name;
            return !string.IsNullOrEmpty(n) && n.IndexOf("Radiant", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static Material GetMoodBodyMaterial(TsundereMood mood)
        {
            ModAssets assets = TsundereVisuals.ModAssetsRef;
            switch (mood)
            {
                case TsundereMood.JealousTantrum:
                    if (_matRadiantJealous == null) _matRadiantJealous = BuildRadiantJealousMaterial(assets);
                    return _matRadiantJealous != null ? _matRadiantJealous : EnsureRadiantProudMaterial(assets);

                case TsundereMood.FlusteredBlush:
                    if (_matRadiantBlush == null) _matRadiantBlush = BuildRadiantBlushMaterial(assets);
                    return _matRadiantBlush != null ? _matRadiantBlush : EnsureRadiantProudMaterial(assets);

                case TsundereMood.SecretDere:
                    if (_matRadiantDere == null) _matRadiantDere = BuildRadiantDereMaterial(assets);
                    return _matRadiantDere != null ? _matRadiantDere : EnsureRadiantProudMaterial(assets);

                case TsundereMood.ProudTsun:
                case TsundereMood.PoutTurnAway:
                default:
                    return EnsureRadiantProudMaterial(assets);
            }
        }

        public static void EnableRadiantOnBody(Material dst, Color top, Color mid, Color bot, float rainbowMix = 0.52f)
        {
            if (dst == null || !dst.HasProperty("_EnableRadiantEffect"))
            {
                return;
            }

            Material src = Mat.Find("slimePinkBaseRadiant");
            if (src != null)
            {
                string[] texProps = { "_RadiantNoisePattern", "_RadiantParallaxPattern", "_RadiantFresnelGradient" };
                for (int i = 0; i < texProps.Length; i++)
                {
                    string tp = texProps[i];
                    if (src.HasProperty(tp))
                    {
                        Texture tex = src.GetTexture(tp);
                        if (tex != null)
                        {
                            dst.Tx(tp, tex);
                        }
                    }
                }

                string[] fltProps = { "_ParallaxRadiant", "_NoiseIntensityRadiant", "_RadiantEmissionAmount" };
                for (int i = 0; i < fltProps.Length; i++)
                {
                    string fp = fltProps[i];
                    if (src.HasProperty(fp))
                    {
                        dst.Flt(fp, src.GetFloat(fp));
                    }
                }

                if (rainbowMix >= 0.99f && src.HasProperty("_ColorShiftGradient"))
                {
                    Texture shift = src.GetTexture("_ColorShiftGradient");
                    if (shift != null)
                    {
                        dst.Tx("_ColorShiftGradient", shift);
                    }
                }
            }

            if (rainbowMix < 0.99f)
            {
                string matKey = dst.name != null ? dst.name : "TsunRad";
                Texture2D ramp = BuildRadiantRamp(matKey, top, mid, bot, rainbowMix);
                if (ramp != null)
                {
                    dst.Tx("_ColorShiftGradient", ramp);
                }
            }

            dst.Kw("_ENABLERADIANTEFFECT_ON", true);
            dst.Flt("_EnableRadiantEffect", 1f);
            dst.Kw("_TOGGLERADIANTEFFECT_ON", true);
            dst.Flt("_ToggleRadiantEffect", 1f);
            dst.Flt("_ForceRadiantEffect", 0f);
        }

        internal static bool UsesRadiantTsundereFace(GameObject slimeGo, Material currentEyeOrMouth)
        {
            if (currentEyeOrMouth != null)
            {
                string mn = currentEyeOrMouth.name;
                if (!string.IsNullOrEmpty(mn) && mn.IndexOf("TsundereRadiant", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            if (slimeGo != null)
            {
                SlimeAppearanceApplicator app = slimeGo.GetComponent<SlimeAppearanceApplicator>();
                if (app == null) app = slimeGo.GetComponentInChildren<SlimeAppearanceApplicator>(true);
                if (app != null && app.Appearance != null && app.Appearance._face != null)
                {
                    string fn = app.Appearance._face.name;
                    if (!string.IsNullOrEmpty(fn) && fn.IndexOf("Radiant", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        internal static Material GetOrCreateRadiantOverrideEye(TsundereFaceExpr expr, string atlasName, Material fallbackTemplate, ModAssets assets)
        {
            if (RadiantOverrideEyeMats.TryGetValue(expr, out var cached) && cached != null)
            {
                return cached;
            }
            Material tpl = Mat.Find("eyeHappy");
            if (tpl == null) tpl = fallbackTemplate;
            Material created = CustomizeRadiantEyeMaterial(tpl, atlasName, assets);
            if (created != null)
            {
                RadiantOverrideEyeMats[expr] = created;
            }
            return created;
        }

        internal static Material GetOrCreateRadiantOverrideMouth(TsundereFaceExpr expr, string atlasName, Material fallbackTemplate, ModAssets assets)
        {
            if (RadiantOverrideMouthMats.TryGetValue(expr, out var cached) && cached != null)
            {
                return cached;
            }
            Material tpl = Mat.Find("mouthHappy");
            if (tpl == null) tpl = fallbackTemplate;
            Material created = CustomizeRadiantMouthMaterial(tpl, atlasName, assets);
            if (created != null)
            {
                RadiantOverrideMouthMats[expr] = created;
            }
            return created;
        }

        // ------------------------------------------------------------------ Radiant Materials & Face Builders

        private static Material EnsureRadiantProudMaterial(ModAssets assets)
        {
            if (_matRadiantProud != null) return _matRadiantProud;
            Material m = Mat.Clone("TsundereBody_RadiantProud", "slimePinkBaseRadiant", "slimePinkBase");
            if (m == null) return null;

            Color top = TsundereVisuals.ParseHexColor(HexRadTop);
            Color mid = TsundereVisuals.ParseHexColor(HexRadMid);
            Color bot = TsundereVisuals.ParseHexColor(HexRadBot);

            m.Palette(top, mid, bot);
            m.Flt("_GlossPower", 0.88f);
            TsundereVisuals.ClearSpecialBodyFx(m);

            TsundereVisuals.ApplyCheekMask(m, assets,
                blushTop: TsundereVisuals.ParseHexColor("#FF80E2"),
                blushMid: TsundereVisuals.ParseHexColor("#FF42C4"),
                blushBot: TsundereVisuals.ParseHexColor("#C920A8"),
                crownTop: TsundereVisuals.ParseHexColor("#FFFCE3"),
                crownMid: TsundereVisuals.ParseHexColor("#FFEBA8"),
                crownBot: TsundereVisuals.ParseHexColor("#FFA6E8"),
                hashTop: TsundereVisuals.ParseHexColor("#E61E9E"),
                hashMid: TsundereVisuals.ParseHexColor("#BA1088"),
                hashBot: TsundereVisuals.ParseHexColor("#8A086B"));

            EnableRadiantOnBody(m, top, mid, bot, 0.52f);
            TsundereVisuals.PinMat(m);
            _matRadiantProud = m;
            return _matRadiantProud;
        }

        private static Material BuildRadiantJealousMaterial(ModAssets assets)
        {
            Material m = Mat.Clone(
                "TsundereBody_RadiantJealous",
                "slimeHyperBaseRadiant",
                "HyperDefaultRingtailDefault_Body",
                "slimeHyperBase",
                "slimePinkBaseRadiant",
                "slimePinkBase");
            if (m == null) return null;

            Color top = TsundereVisuals.ParseHexColor("#FFE07D");
            Color mid = TsundereVisuals.ParseHexColor("#FF248E");
            Color bot = TsundereVisuals.ParseHexColor("#5C14F0");

            m.Palette(top, mid, bot);
            m.Flt("_GlossPower", 0.86f);
            TsundereVisuals.ClearSpecialBodyFx(m);

            TsundereVisuals.ApplyCheekMask(m, assets,
                blushTop: TsundereVisuals.ParseHexColor("#FF3878"),
                blushMid: TsundereVisuals.ParseHexColor("#EB105C"),
                blushBot: TsundereVisuals.ParseHexColor("#A80644"),
                crownTop: TsundereVisuals.ParseHexColor("#FFF0A6"),
                crownMid: TsundereVisuals.ParseHexColor("#FF78B8"),
                crownBot: TsundereVisuals.ParseHexColor("#C82888"),
                hashTop: TsundereVisuals.ParseHexColor("#A60040"),
                hashMid: TsundereVisuals.ParseHexColor("#820030"),
                hashBot: TsundereVisuals.ParseHexColor("#5E0022"));

            Material hyperTpl = Mat.Find("HyperDefaultRingtailDefault_Body");
            if (hyperTpl == null) hyperTpl = Mat.Find("slimeHyperBase");

            Texture fresNoise = hyperTpl != null && hyperTpl.HasProperty("_HyperFresnelNoise") ? hyperTpl.GetTexture("_HyperFresnelNoise") : null;
            if (fresNoise == null) fresNoise = Gfx.GameTex("HyperSlimeFX_03");

            Texture sparksNoise = hyperTpl != null && hyperTpl.HasProperty("_HyperSparksNoise") ? hyperTpl.GetTexture("_HyperSparksNoise") : null;
            if (sparksNoise == null) sparksNoise = Gfx.GameTex("HyperSlimeFX_02");

            if (fresNoise != null && sparksNoise != null)
            {
                m.Tx("_HyperFresnelNoise", fresNoise);
                m.Tx("_HyperSparksNoise", sparksNoise);
                if (hyperTpl != null && hyperTpl.HasProperty("_HyperDashGradient"))
                {
                    Texture dashGrad = hyperTpl.GetTexture("_HyperDashGradient");
                    if (dashGrad != null) m.Tx("_HyperDashGradient", dashGrad);
                }
                m.Kw("_ENABLEHYPEREFFECT_ON", true);
                m.Flt("_EnableHyperEffect", 1f);
                m.Col("_HyperFresnelColor", new Color(0.26f, 0.95f, 1.00f, 0f));
                m.Flt("_HyperFresnelIntensity", 1.50f);
                m.Flt("_HyperBodyColorAlbedoIntensity", 0.92f);
            }

            EnableRadiantOnBody(m, top, mid, bot, 0.48f);
            TsundereVisuals.PinMat(m);
            return m;
        }

        private static Material BuildRadiantBlushMaterial(ModAssets assets)
        {
            Material m = Mat.Clone(
                "TsundereBody_RadiantBlush",
                "slimePhosphorBaseRadiant",
                "slimePhosphorBase",
                "slimePinkBaseRadiant",
                "slimePinkBase");
            if (m == null) return null;

            Color top = TsundereVisuals.ParseHexColor("#FFE8DC");
            Color mid = TsundereVisuals.ParseHexColor("#FF3AB8");
            Color bot = TsundereVisuals.ParseHexColor("#22BAFF");

            m.Palette(top, mid, bot);
            m.Flt("_GlossPower", 0.90f);
            TsundereVisuals.ClearSpecialBodyFx(m);

            TsundereVisuals.ApplyCheekMask(m, assets,
                blushTop: TsundereVisuals.ParseHexColor("#FF2E92"),
                blushMid: TsundereVisuals.ParseHexColor("#EB127A"),
                blushBot: TsundereVisuals.ParseHexColor("#BA0860"),
                crownTop: TsundereVisuals.ParseHexColor("#FFF6D8"),
                crownMid: TsundereVisuals.ParseHexColor("#FFA8DF"),
                crownBot: TsundereVisuals.ParseHexColor("#EE58B8"),
                hashTop: TsundereVisuals.ParseHexColor("#B80462"),
                hashMid: TsundereVisuals.ParseHexColor("#96024E"),
                hashBot: TsundereVisuals.ParseHexColor("#700038"));

            m.Kw("_ENABLEPHOSCORE_ON", true);
            m.Flt("_EnablePhosCore", 1f);
            m.Col("_GlowTop", new Color(1.60f, 0.45f, 1.12f, 1f));
            m.Flt("_GlowStrength", 0.52f);
            m.Flt("_GlowSpeed", 1.55f);
            m.Flt("_GlowMin", 0.36f);
            m.Flt("_GlowMax", 0.90f);

            EnableRadiantOnBody(m, top, mid, bot, 0.50f);
            TsundereVisuals.PinMat(m);
            return m;
        }

        private static Material BuildRadiantDereMaterial(ModAssets assets)
        {
            Material m = Mat.Clone(
                "TsundereBody_RadiantDere",
                "slimePhosphorBaseRadiant",
                "slimePhosphorBase",
                "slimePinkBaseRadiant",
                "slimePinkBase");
            if (m == null) return null;

            Color top = TsundereVisuals.ParseHexColor("#FFF9D6");
            Color mid = TsundereVisuals.ParseHexColor("#FF85DB");
            Color bot = TsundereVisuals.ParseHexColor("#5CEEFF");

            m.Palette(top, mid, bot);
            m.Flt("_GlossPower", 0.88f);
            TsundereVisuals.ClearSpecialBodyFx(m);

            TsundereVisuals.ApplyCheekMask(m, assets,
                blushTop: TsundereVisuals.ParseHexColor("#FF88D0"),
                blushMid: TsundereVisuals.ParseHexColor("#F558B8"),
                blushBot: TsundereVisuals.ParseHexColor("#CE3498"),
                crownTop: TsundereVisuals.ParseHexColor("#FFFDF0"),
                crownMid: TsundereVisuals.ParseHexColor("#FFF0C2"),
                crownBot: TsundereVisuals.ParseHexColor("#FFB8EB"),
                hashTop: TsundereVisuals.ParseHexColor("#DE38A2"),
                hashMid: TsundereVisuals.ParseHexColor("#BD2488"),
                hashBot: TsundereVisuals.ParseHexColor("#96146A"));

            m.Kw("_ENABLEPHOSCORE_ON", true);
            m.Flt("_EnablePhosCore", 1f);
            m.Col("_GlowTop", new Color(1.42f, 1.15f, 0.84f, 1f));
            m.Flt("_GlowStrength", 0.42f);
            m.Flt("_GlowSpeed", 0.85f);
            m.Flt("_GlowMin", 0.30f);
            m.Flt("_GlowMax", 0.78f);

            EnableRadiantOnBody(m, top, mid, bot, 0.56f);
            TsundereVisuals.PinMat(m);
            return m;
        }

        private static Material EnsureRadiantHairMaterial(ModAssets assets)
        {
            if (HairMaterial != null) return HairMaterial;
            Material m = Mat.Clone("TsundereHair_Radiant", "slimePinkBaseRadiant", "slimePinkBase");
            if (m == null) return null;

            Color top = TsundereVisuals.ParseHexColor("#FFFBF0");
            Color mid = TsundereVisuals.ParseHexColor("#E4C8FF");
            Color bot = TsundereVisuals.ParseHexColor("#7CE8FF");

            m.Palette(top, mid, bot);
            m.Flt("_GlossPower", 0.88f);
            TsundereVisuals.ClearSpecialBodyFx(m);

            Texture2D hairMask = assets != null ? assets.Texture("tex_tsundere_hair_mask", true, true) : null;
            if (hairMask != null)
            {
                m.Kw("_BODYCOLORING_DEFAULT", false);
                m.Kw("_BODYCOLORING_MULTI", true);
                m.Flt("_BodyColoring", 1f);
                m.Tx("_ColorMask", hairMask);
                m.Flt("_ColorMaskUV1", 0f);
                if (m.HasProperty("_ColorMask"))
                {
                    m.SetTextureScale("_ColorMask", Vector2.one);
                    m.SetTextureOffset("_ColorMask", Vector2.zero);
                }
                TsundereVisuals.SetMultiChannel(m, "Red",
                    TsundereVisuals.ParseHexColor("#FFFFFF"),
                    TsundereVisuals.ParseHexColor("#FFF4D4"),
                    TsundereVisuals.ParseHexColor("#F2DCFF"));
                TsundereVisuals.SetMultiChannel(m, "Green",
                    TsundereVisuals.ParseHexColor("#EAD0FF"),
                    TsundereVisuals.ParseHexColor("#CCA6FF"),
                    TsundereVisuals.ParseHexColor("#8ED2FF"));
                TsundereVisuals.SetMultiChannel(m, "Blue",
                    TsundereVisuals.ParseHexColor("#FF88E4"),
                    TsundereVisuals.ParseHexColor("#B67CFF"),
                    TsundereVisuals.ParseHexColor("#3EE2FF"));
                m.Flt("_SmoothR", 0f);
                m.Flt("_SmoothG", 0f);
                m.Flt("_SmoothB", 0f);
            }

            Texture2D hairNrm = assets != null ? assets.Texture("nrm_tsundere_hair", true, true) : null;
            if (hairNrm != null)
            {
                m.Kw("_ENABLENORMALS_ON", true);
                m.Flt("_EnableNormals", 1f);
                m.Tx("_Normal", hairNrm);
                m.Flt("_NormalUV1", 0f);
                m.Flt("_NormalSmoothTop", 0f);
            }

            EnableRadiantOnBody(m, top, mid, bot, 0.55f);
            TsundereVisuals.PinMat(m);
            HairMaterial = m;
            return HairMaterial;
        }

        private static Material EnsureRadiantRibbonMaterial(ModAssets assets)
        {
            if (RibbonMaterial != null) return RibbonMaterial;
            Material m = Mat.Clone("TsundereRibbon_Radiant", "slimePinkBaseRadiant", "slimePinkBase");
            if (m == null) return null;

            Color top = TsundereVisuals.ParseHexColor("#2E8EFF");
            Color mid = TsundereVisuals.ParseHexColor("#1E62FF");
            Color bot = TsundereVisuals.ParseHexColor("#0E2BA8");

            m.Palette(top, mid, bot);
            m.Flt("_GlossPower", 0.78f);
            TsundereVisuals.ClearSpecialBodyFx(m);

            Texture2D ribMask = assets != null ? assets.Texture("tex_tsundere_ribbon_mask", true, true) : null;
            if (ribMask != null)
            {
                m.Kw("_BODYCOLORING_DEFAULT", false);
                m.Kw("_BODYCOLORING_MULTI", true);
                m.Flt("_BodyColoring", 1f);
                m.Tx("_ColorMask", ribMask);
                m.Flt("_ColorMaskUV1", 0f);
                if (m.HasProperty("_ColorMask"))
                {
                    m.SetTextureScale("_ColorMask", Vector2.one);
                    m.SetTextureOffset("_ColorMask", Vector2.zero);
                }
                // R: shimmering diamond-gold satin trim; G: gleaming celestial gold hairpins & heart bell; B: sapphire-cyan fold sheen
                TsundereVisuals.SetMultiChannel(m, "Red",
                    TsundereVisuals.ParseHexColor("#FFFDF2"),
                    TsundereVisuals.ParseHexColor("#FFEFA8"),
                    TsundereVisuals.ParseHexColor("#E8C468"));
                TsundereVisuals.SetMultiChannel(m, "Green",
                    TsundereVisuals.ParseHexColor("#FFF59E"),
                    TsundereVisuals.ParseHexColor("#FFD23F"),
                    TsundereVisuals.ParseHexColor("#DF920E"));
                TsundereVisuals.SetMultiChannel(m, "Blue",
                    TsundereVisuals.ParseHexColor("#4AC0FF"),
                    TsundereVisuals.ParseHexColor("#247CFF"),
                    TsundereVisuals.ParseHexColor("#123DC2"));
                m.Flt("_SmoothR", 0f);
                m.Flt("_SmoothG", 0f);
                m.Flt("_SmoothB", 0f);
            }

            Texture2D ribNrm = assets != null ? assets.Texture("nrm_tsundere_ribbon", true, true) : null;
            if (ribNrm != null)
            {
                m.Kw("_ENABLENORMALS_ON", true);
                m.Flt("_EnableNormals", 1f);
                m.Tx("_Normal", ribNrm);
                m.Flt("_NormalUV1", 0f);
                m.Flt("_NormalSmoothTop", 0f);
            }

            EnableRadiantOnBody(m, top, mid, bot, 0.36f);
            TsundereVisuals.PinMat(m);
            RibbonMaterial = m;
            return RibbonMaterial;
        }

        private static SlimeFace EnsureRadiantFace(SlimeFace srcFace, ModAssets assets)
        {
            if (_radiantFace != null) return _radiantFace;
            if (srcFace == null) return null;

            SlimeFace cloned = Faces.Clone(
                srcFace,
                "faceSlimeTsundereRadiant",
                eyeSrc => CustomizeRadiantEyeMaterial(eyeSrc, TsundereVisuals.ResolveAtlasForMaterial(eyeSrc), assets),
                mouthSrc => CustomizeRadiantMouthMaterial(mouthSrc, TsundereVisuals.ResolveAtlasForMaterial(mouthSrc), assets));

            if (cloned != null)
            {
                TsundereVisuals.ApplyPerExpressionAtlasesCustom(
                    cloned,
                    assets,
                    (curEye, atlas) => CustomizeRadiantEyeMaterial(curEye, atlas, assets),
                    (curMouth, atlas) => CustomizeRadiantMouthMaterial(curMouth, atlas, assets));
                _radiantFace = cloned;
            }
            return _radiantFace;
        }

        private static Material CustomizeRadiantEyeMaterial(Material src, string atlasName, ModAssets assets)
        {
            if (src == null) return null;
            int origQueue = src.renderQueue;
            string srcName = src.name != null ? src.name : "Eye";
            Material m = Mat.Copy(src, "TsundereRadiantEye_" + srcName + "_" + atlasName);
            if (m == null) return null;

            Texture2D atlas = TsundereVisuals.ResolveAtlasTex(assets, atlasName);
            if (atlas != null)
            {
                m.Tx("_FaceAtlas", atlas);
            }

            // Deep sapphire-indigo winged lashes & brows, luminous cyan-turquoise anime iris, champagne-gold star catchlights
            m.Col("_EyeRed", new Color(0.07f, 0.16f, 0.42f, 1f));
            m.Col("_EyeGreen", new Color(0.22f, 0.94f, 1.00f, 1f));
            m.Col("_EyeBlue", new Color(1.00f, 0.97f, 0.72f, 1f));
            if (m.HasProperty("_GlowColor"))
            {
                m.Col("_GlowColor", Color.black);
            }
            m.renderQueue = origQueue >= 2400 ? origQueue : 2450;

            TsundereVisuals.PinFaceMat(m);
            return m;
        }

        private static Material CustomizeRadiantMouthMaterial(Material src, string atlasName, ModAssets assets)
        {
            if (src == null) return null;
            int origQueue = src.renderQueue;
            string srcName = src.name != null ? src.name : "Mouth";
            Material m = Mat.Copy(src, "TsundereRadiantMouth_" + srcName + "_" + atlasName);
            if (m == null) return null;

            Texture2D atlas = TsundereVisuals.ResolveAtlasTex(assets, atlasName);
            if (atlas != null)
            {
                m.Tx("_FaceAtlas", atlas);
            }

            m.Col("_MouthTop", new Color(0.14f, 0.08f, 0.36f, 1f));
            m.Col("_MouthMid", new Color(0.86f, 0.24f, 0.68f, 1f));
            m.Col("_MouthBot", new Color(1.00f, 0.80f, 0.48f, 1f));
            if (m.HasProperty("_GlowColor"))
            {
                m.Col("_GlowColor", Color.black);
            }
            m.renderQueue = origQueue >= 2400 ? origQueue : 2450;

            TsundereVisuals.PinFaceMat(m);
            return m;
        }

        private static Texture2D BuildRadiantRamp(string key, Color top, Color mid, Color bot, float rainbowMix)
        {
            int tr = (int)(Mathf.Clamp01(top.r) * 255f + 0.5f);
            int mg = (int)(Mathf.Clamp01(mid.g) * 255f + 0.5f);
            int bb = (int)(Mathf.Clamp01(bot.b) * 255f + 0.5f);
            string mixStr = rainbowMix.ToString("0.00", CultureInfo.InvariantCulture);
            string id = "tsunRadRamp_" + tr.ToString("X2") + mg.ToString("X2") + bb.ToString("X2") + "_" + mixStr + "_" + key.GetHashCode().ToString("X");

            Color[] cols = new Color[] { top, mid, bot, top };
            float mix = Mathf.Clamp01(rainbowMix);

            return Gfx.Generated(id, 128, 1, (x, y) =>
            {
                float t = (x / 127f) * 3f;
                int idx = Mathf.Min((int)t, 2);
                Color own = Color.Lerp(cols[idx], cols[idx + 1], t - idx);
                Color hue = Color.HSVToRGB((x / 64f) % 1f, 0.90f, 1.00f);
                Color c = Color.Lerp(own, hue, mix);
                c.a = 1f;
                return c;
            }, false);
        }
    }
}
