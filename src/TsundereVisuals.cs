using System;
using System.Collections.Generic;
using System.Globalization;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;
using Bone = Il2Cpp.SlimeAppearance.SlimeBone;
using EType = Il2Cpp.SlimeAppearanceElement.ElementType;
using Expr = Il2Cpp.SlimeFace.SlimeExpression;

namespace TsundereSlime
{
    public enum TsundereFaceExpr
    {
        Auto = 0,
        Happy = 1,
        Angry = 2,
        Blush = 3,
        Blink = 4,
        Elated = 5,
        Shock = 6,
        Smug = 7,
        Cry = 8
    }

    public static class TsundereVisuals
    {
        public const string HexTop = "#FF94BE";
        public const string HexMid = "#F04E8C";
        public const string HexBot = "#AD1F59";
        public const string HexAmmo = "#FF5C99";

        public const string SfxHmph = "tsundere_hmph";
        public const string SfxBakaPop = "tsundere_baka_pop";
        public const string SfxBlushSteam = "tsundere_blush_steam";
        public const string SfxDerePurr = "tsundere_dere_purr";
        public const string SfxSpeechPip = "tsundere_speech_pip";

        public const string ElemTwintails = "TsundereTwintails";
        public const string ElemRibbons = "TsundereRibbons";

        private static readonly Bone[] BonesStd =
        {
            Bone.JIGGLE_RIGHT,
            Bone.JIGGLE_FRONT,
            Bone.JIGGLE_BOTTOM,
            Bone.JIGGLE_LEFT,
            Bone.JIGGLE_BACK,
            Bone.JIGGLE_TOP
        };

        public static readonly Bone[] BonesHair =
        {
            Bone.JIGGLE_RIGHT,
            Bone.JIGGLE_FRONT,
            Bone.JIGGLE_BOTTOM,
            Bone.JIGGLE_LEFT,
            Bone.JIGGLE_BACK,
            Bone.JIGGLE_TOP,
            Bone.JIGGLE_RIGHT,
            Bone.JIGGLE_LEFT,
            Bone.JIGGLE_TOP
        };

        private static readonly List<Material> PinnedMaterials = new List<Material>();
        private static readonly Dictionary<TsundereFaceExpr, Material> OverrideEyeMats = new Dictionary<TsundereFaceExpr, Material>();
        private static readonly Dictionary<TsundereFaceExpr, Material> OverrideMouthMats = new Dictionary<TsundereFaceExpr, Material>();
        private static readonly Dictionary<IntPtr, MaterialSwap> FallbackFaceSwaps = new Dictionary<IntPtr, MaterialSwap>();

        private static Material _matProud;
        private static Material _matJealous;
        private static Material _matBlush;
        private static Material _matDere;
        private static Material _matHair;
        private static Material _matRibbon;
        private static Material _matPlort;
        private static SlimeFace _tsundereFace;

        private static bool _faceOffsetsInit;
        private static int _faceElemSize;
        private static int _offExpr;
        private static int _offEyes;
        private static int _offMouth;

        private static ModAssets Assets => ModAssets.Of(typeof(TsundereVisuals).Assembly);

        internal static ModAssets ModAssetsRef => Assets;
        internal static SlimeFace BaseTsundereFace => _tsundereFace;

        public static void ConfigureLargoStyle()
        {
            LargoStyle.Of("Tsundere")
                .Body(LargoPriority.Low)
                .Face(LargoPriority.High)
                .Colors(0.05f)
                .KeepOwnColors("*")
                .OnBuild(OnTsundereLargoBuild);
        }

        private static void OnTsundereLargoBuild(LargoBuild c)
        {
            if (c == null) return;

            bool firstIsTsun = c.First != null && string.Equals(c.First.name, "Tsundere", StringComparison.OrdinalIgnoreCase);
            bool secondIsTsun = c.Second != null && string.Equals(c.Second.name, "Tsundere", StringComparison.OrdinalIgnoreCase);
            int tsunSide = firstIsTsun ? 0 : (secondIsTsun ? 1 : -1);
            SlimeDefinition partnerDef = tsunSide == 0 ? c.Second : c.First;
            string partnerName = partnerDef != null && partnerDef.name != null ? partnerDef.name : "";
            bool tsunIsRadiantSide = c.IsRadiant && tsunSide >= 0 && c.RadiantSide == tsunSide;

            string largoBaseName = c.Largo != null && !string.IsNullOrEmpty(c.Largo.name)
                ? c.Largo.name
                : ("Tsundere" + partnerName);
            string variantTag = c.IsRadiant
                ? (largoBaseName + "_R" + (c.RadiantSide + 1).ToString(CultureInfo.InvariantCulture))
                : largoBaseName;

            LargoPalette activePal = c.Palette;
            if (c.BodyMaterial != null && (c.BodyMaterial.HasProperty("_MiddleColor") || c.BodyMaterial.HasProperty("_TopColor")))
            {
                activePal = LargoPalette.Of(c.BodyMaterial, c.Palette);
            }

            bool bodyIsTsundere = c.BodyFrom != null && string.Equals(c.BodyFrom.name, "Tsundere", StringComparison.OrdinalIgnoreCase);
            if (c.BodyMaterial != null)
            {
                if (bodyIsTsundere && !tsunIsRadiantSide && IsKeywordOn(c.BodyMaterial, "_BODYCOLORING_MULTI"))
                {
                    // Recolor Tsundere's multi-channel body mask from partner/largo palette so partner colors show cleanly
                    Color crownT = Color.Lerp(activePal.Top, Color.white, 0.34f);
                    Color crownM = Color.Lerp(activePal.Top, activePal.Middle, 0.35f);
                    Color crownB = activePal.Middle;
                    SetChannelColors(c.BodyMaterial, "Green", crownT, crownM, crownB);

                    Color blushT = ColorMix.Mix(ParseHex("#FF6E9F"), activePal.Top, 0.45f);
                    Color blushM = ColorMix.Mix(ParseHex("#F83E7E"), activePal.Middle, 0.45f);
                    Color blushB = ColorMix.Mix(ParseHex("#D61C5D"), activePal.Bottom, 0.45f);
                    SetChannelColors(c.BodyMaterial, "Red", blushT, blushM, blushB);

                    Color hashT = ColorMix.Mix(ParseHex("#E31B5D"), activePal.Bottom, 0.35f);
                    Color hashM = ColorMix.Mix(ParseHex("#C9104E"), activePal.Bottom, 0.40f);
                    Color hashB = ColorMix.Mix(ParseHex("#A6083C"), activePal.Bottom, 0.45f);
                    SetChannelColors(c.BodyMaterial, "Blue", hashT, hashM, hashB);
                }
                else if (!bodyIsTsundere && !c.IsRadiant && string.Equals(partnerName, "Pink", StringComparison.OrdinalIgnoreCase))
                {
                    // Subtle 8% warm sakura crown tint on plain Pink largo only; all other vanilla & ClassicSlimes keep 100% authentic body colors
                    if (c.BodyMaterial.HasProperty("_TopColor"))
                    {
                        Color curTop = c.BodyMaterial.GetColor("_TopColor");
                        c.BodyMaterial.Col("_TopColor", ColorMix.Mix(curTop, ParseHex(HexTop), 0.08f));
                    }
                }

                if (c.IsRadiant && !IsKeywordOn(c.BodyMaterial, "_ENABLERADIANTEFFECT_ON"))
                {
                    TsundereRadiant.EnableRadiantOnBody(c.BodyMaterial, activePal.Top, activePal.Middle, activePal.Bottom, 0.52f);
                }
            }

            if (c.Structures == null) return;
            var assets = Assets;
            Material auraLight = c.IsRadiant ? Mat.Find("RadiantAura_light") : null;
            if (c.IsRadiant && auraLight == null)
            {
                auraLight = Mat.Find("RadiantAura_strong");
            }

            for (int i = 0; i < c.Structures.Count; i++)
            {
                var st = c.Structures[i];
                if (st == null || st.Element == null) continue;
                string elName = st.Element.Name != null ? st.Element.Name : "";

                if (string.Equals(elName, ElemTwintails, StringComparison.OrdinalIgnoreCase))
                {
                    Material hairMat = BuildLargoHairMaterial(variantTag, activePal, tsunIsRadiantSide, c.IsRadiant, assets);
                    if (hairMat != null)
                    {
                        c.Structures[i] = ReplaceSlotZeroPreservingAura(st, hairMat, c.IsRadiant ? auraLight : null);
                    }
                }
                else if (string.Equals(elName, ElemRibbons, StringComparison.OrdinalIgnoreCase))
                {
                    Material srcRib = tsunIsRadiantSide && TsundereRadiant.RibbonMaterial != null
                        ? TsundereRadiant.RibbonMaterial
                        : EnsureRibbonMaterial(assets);
                    if (srcRib != null)
                    {
                        Material ribClone = Mat.Copy(srcRib, (tsunIsRadiantSide ? "TsundereRibbon_RadiantLargo_" : "TsundereRibbon_Largo_") + variantTag);
                        if (ribClone != null)
                        {
                            PinMaterial(ribClone);
                            c.Structures[i] = ReplaceSlotZeroPreservingAura(st, ribClone, c.IsRadiant ? auraLight : null);
                        }
                    }
                }
            }
        }

        private static Material BuildLargoHairMaterial(string variantTag, LargoPalette partnerPal, bool tsunIsRadiantSide, bool anyRadiant, ModAssets assets)
        {
            if (tsunIsRadiantSide && TsundereRadiant.HairMaterial != null)
            {
                Material radClone = Mat.Copy(TsundereRadiant.HairMaterial, "TsundereHair_RadiantLargo_" + variantTag);
                if (radClone == null) return null;
                PinMaterial(radClone);
                return radClone;
            }

            Material baseHair = EnsureHairMaterial(assets);
            if (baseHair == null) return null;

            Material m = Mat.Copy(baseHair, "TsundereHair_Largo_" + variantTag);
            if (m == null) return null;

            // Blend ~52% Tsundere sakura-pink with ~48% partner largo palette (t = 0.48 toward partner)
            const float partnerMix = 0.48f;
            Color top = ColorMix.Mix(ParseHex("#FF8EB8"), partnerPal.Top, partnerMix);
            Color mid = ColorMix.Mix(ParseHex("#EA4484"), partnerPal.Middle, partnerMix);
            Color bot = ColorMix.Mix(ParseHex("#A81854"), partnerPal.Bottom, partnerMix);
            m.Palette(top, mid, bot);

            if (IsKeywordOn(m, "_BODYCOLORING_MULTI"))
            {
                Color pLight = Color.Lerp(partnerPal.Top, Color.white, 0.30f);
                Color pDark = Color.Lerp(partnerPal.Bottom, Color.black, 0.24f);

                SetChannelColors(m, "Red",
                    ColorMix.Mix(ParseHex("#FFD4E6"), pLight, partnerMix),
                    ColorMix.Mix(ParseHex("#FFB8D6"), partnerPal.Top, partnerMix),
                    ColorMix.Mix(ParseHex("#F282B4"), partnerPal.Middle, partnerMix));

                SetChannelColors(m, "Green",
                    ColorMix.Mix(ParseHex("#DE3578"), partnerPal.Top, partnerMix),
                    ColorMix.Mix(ParseHex("#C42162"), partnerPal.Middle, partnerMix),
                    ColorMix.Mix(ParseHex("#8C0E42"), partnerPal.Bottom, partnerMix));

                SetChannelColors(m, "Blue",
                    ColorMix.Mix(ParseHex("#B81868"), partnerPal.Middle, partnerMix),
                    ColorMix.Mix(ParseHex("#960E52"), partnerPal.Bottom, partnerMix),
                    ColorMix.Mix(ParseHex("#6B0638"), pDark, partnerMix));
            }

            if (anyRadiant && !IsKeywordOn(m, "_ENABLERADIANTEFFECT_ON"))
            {
                TsundereRadiant.EnableRadiantOnBody(m, top, mid, bot, 0.44f);
            }

            PinMaterial(m);
            return m;
        }

        private static SlimeAppearanceStructure ReplaceSlotZeroPreservingAura(SlimeAppearanceStructure st, Material slotZeroMat, Material fallbackAura)
        {
            var copy = new SlimeAppearanceStructure(st);
            var existing = st.DefaultMaterials;
            var outMats = new List<Material>();
            outMats.Add(slotZeroMat);

            bool hasAura = false;
            if (existing != null)
            {
                for (int k = 1; k < existing.Length; k++)
                {
                    Material em = existing[k];
                    if (em != null)
                    {
                        outMats.Add(em);
                        Shader sh = em.shader;
                        if (sh != null && !string.IsNullOrEmpty(sh.name) && sh.name.IndexOf("RadiantAura", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            hasAura = true;
                        }
                    }
                }
            }

            if (!hasAura && fallbackAura != null)
            {
                outMats.Add(fallbackAura);
            }

            copy.DefaultMaterials = Gc.Array(outMats);
            return copy;
        }

        private static bool IsKeywordOn(Material m, string keyword)
        {
            if (m == null || string.IsNullOrEmpty(keyword)) return false;
            try
            {
                return m.IsKeywordEnabled(keyword);
            }
            catch
            {
                try
                {
                    var kws = m.shaderKeywords;
                    if (kws != null)
                    {
                        for (int i = 0; i < kws.Length; i++)
                        {
                            if (kws[i] == keyword) return true;
                        }
                    }
                }
                catch { }
                return false;
            }
        }

        public static void CustomizeSlime(SlimeBuilder builder)
        {
            if (builder == null) return;
            var app = builder.Appearance;
            if (app == null) return;

            var assets = builder.Assets != null ? builder.Assets : Assets;

            var proudMat = GetMoodBodyMaterial(TsundereMood.ProudTsun);
            if (proudMat != null)
            {
                Looks.SetBodyMaterial(app, proudMat);
            }

            // Pre-warm all mood body materials while stock templates are guaranteed loaded
            GetMoodBodyMaterial(TsundereMood.JealousTantrum);
            GetMoodBodyMaterial(TsundereMood.FlusteredBlush);
            GetMoodBodyMaterial(TsundereMood.SecretDere);

            try
            {
                AttachHairAndRibbons(app, assets);
            }
            catch (Exception e)
            {
                ForgeLog.Warn("TsundereVisuals.AttachHairAndRibbons: " + e.Message);
            }

            try
            {
                var srcFace = app._face;
                if (srcFace != null)
                {
                    var customFace = BuildTsundereFace(srcFace, assets);
                    if (customFace != null)
                    {
                        app._face = customFace;
                    }
                }
            }
            catch (Exception e)
            {
                ForgeLog.Warn("TsundereVisuals.BuildTsundereFace: " + e.Message);
            }
        }

        public static void CustomizePlort(SlimeBuilder builder)
        {
            if (builder == null) return;
            var plortType = builder.PlortType;
            if (plortType == null) return;
            var prefab = plortType.prefab;
            if (prefab == null) return;

            var assets = builder.Assets != null ? builder.Assets : Assets;
            var plortMesh = assets.Mesh("tsundere_plort");
            if (plortMesh != null)
            {
                var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
                if (filters != null)
                {
                    for (int i = 0; i < filters.Length; i++)
                    {
                        var mf = filters[i];
                        if (mf != null)
                        {
                            mf.sharedMesh = plortMesh;
                        }
                    }
                }
            }

            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            if (renderers != null)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    var mr = renderers[i];
                    if (mr == null) continue;
                    var srcMat = mr.sharedMaterial;
                    if (_matPlort == null && srcMat != null)
                    {
                        var m = Mat.Copy(srcMat, "TsunderePlortCrystal");
                        if (m != null)
                        {
                            m.Palette(ParseHex("#FFB8D6"), ParseHex("#F24488"), ParseHex("#9E104A"));
                            m.Flt("_GlossPower", 0.96f);
                            m.Flt("_Smoothness", 0.95f);
                            PinMaterial(m);
                            _matPlort = m;
                        }
                    }
                    if (_matPlort != null)
                    {
                        mr.sharedMaterial = _matPlort;
                    }
                }
            }
        }

        public static Material GetMoodBodyMaterial(TsundereMood mood)
        {
            var assets = Assets;
            switch (mood)
            {
                case TsundereMood.JealousTantrum:
                    if (_matJealous == null) _matJealous = BuildJealousBodyMaterial(assets);
                    return _matJealous != null ? _matJealous : EnsureProudMaterial(assets);

                case TsundereMood.FlusteredBlush:
                    if (_matBlush == null) _matBlush = BuildBlushBodyMaterial(assets);
                    return _matBlush != null ? _matBlush : EnsureProudMaterial(assets);

                case TsundereMood.SecretDere:
                    if (_matDere == null) _matDere = BuildDereBodyMaterial(assets);
                    return _matDere != null ? _matDere : EnsureProudMaterial(assets);

                case TsundereMood.ProudTsun:
                case TsundereMood.PoutTurnAway:
                default:
                    return EnsureProudMaterial(assets);
            }
        }

        public static void ApplyMoodVisual(GameObject slimeGo, MaterialSwap swap, TsundereMood mood, bool isLargo)
        {
            if (slimeGo == null || swap == null) return;

            if (isLargo)
            {
                RestoreBodyOnly(slimeGo, swap);
                return;
            }

            if (mood == TsundereMood.ProudTsun || mood == TsundereMood.PoutTurnAway)
            {
                RestoreBodyOnly(slimeGo, swap);
                return;
            }

            if (TsundereRadiant.IsRadiantActor(slimeGo))
            {
                Material radMoodMat = TsundereRadiant.GetMoodBodyMaterial(mood);
                if (radMoodMat != null)
                {
                    SwapRadiantBodySlotZero(slimeGo, swap, radMoodMat);
                }
                return;
            }

            var targetMat = GetMoodBodyMaterial(mood);
            if (targetMat != null)
            {
                swap.SetBody(slimeGo, targetMat);
            }
        }

        private static void SwapRadiantBodySlotZero(GameObject slimeGo, MaterialSwap swap, Material radBodyMat)
        {
            if (slimeGo == null || swap == null || radBodyMat == null) return;

            Renderer primaryBody = MeshKit.BodyRenderer(slimeGo);
            if (primaryBody != null)
            {
                swap.Set(primaryBody, 0, radBodyMat);
            }

            var renderers = slimeGo.GetComponentsInChildren<Renderer>(true);
            if (renderers == null) return;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                if (primaryBody != null && r.Pointer == primaryBody.Pointer) continue;

                var mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0) continue;

                Material m0 = mats[0];
                if (m0 == null) continue;

                string mn = m0.name;
                if (!string.IsNullOrEmpty(mn) && mn.StartsWith("TsundereBody_Radiant", StringComparison.Ordinal))
                {
                    // Swap ONLY slot 0 so RadiantAura_strong (slot 1) stays untouched!
                    swap.Set(r, 0, radBodyMat);
                }
            }
        }

        public static void ApplyFaceOverride(GameObject slimeGo, MaterialSwap swap, TsundereFaceExpr expr)
        {
            if (slimeGo == null) return;

            MaterialSwap activeSwap = swap;
            if (activeSwap == null)
            {
                IntPtr ptr = slimeGo.Pointer;
                if (!FallbackFaceSwaps.TryGetValue(ptr, out activeSwap) || activeSwap == null)
                {
                    if (expr == TsundereFaceExpr.Auto) return;
                    activeSwap = new MaterialSwap();
                    FallbackFaceSwaps[ptr] = activeSwap;
                }
            }

            var applicator = slimeGo.GetComponent<SlimeAppearanceApplicator>();
            if (applicator == null)
            {
                applicator = slimeGo.GetComponentInChildren<SlimeAppearanceApplicator>(true);
            }

            var renderers = slimeGo.GetComponentsInChildren<Renderer>(true);
            if (expr == TsundereFaceExpr.Auto)
            {
                if (renderers != null)
                {
                    for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
                    {
                        var r = renderers[rIdx];
                        if (r == null) continue;
                        var mats = r.sharedMaterials;
                        if (mats == null) continue;
                        for (int slot = 0; slot < mats.Length; slot++)
                        {
                            var mat = mats[slot];
                            if (IsEyeMaterial(mat) || IsMouthMaterial(mat))
                            {
                                activeSwap.Restore(r, slot);
                            }
                        }
                    }
                }
                if (swap == null)
                {
                    FallbackFaceSwaps.Remove(slimeGo.Pointer);
                }
                if (applicator != null)
                {
                    try { applicator.SetExpression(applicator.SlimeExpression); } catch { }
                }
                return;
            }

            if (applicator != null)
            {
                try { applicator.SetExpression(NativeExpressionFor(expr)); } catch { }
            }

            if (renderers == null) return;

            string atlasName = AtlasNameForFaceExpr(expr);
            var assets = Assets;

            for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
            {
                var r = renderers[rIdx];
                if (r == null) continue;
                var mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0) continue;

                for (int slot = 0; slot < mats.Length; slot++)
                {
                    var curMat = mats[slot];
                    if (curMat == null) continue;

                    if (IsEyeMaterial(curMat))
                    {
                        bool radFace = TsundereRadiant.UsesRadiantTsundereFace(slimeGo, curMat);
                        var ovEye = radFace
                            ? TsundereRadiant.GetOrCreateRadiantOverrideEye(expr, atlasName, curMat, assets)
                            : GetOrCreateOverrideEye(expr, atlasName, curMat, assets);
                        if (ovEye != null)
                        {
                            activeSwap.Set(r, slot, ovEye);
                        }
                    }
                    else if (IsMouthMaterial(curMat))
                    {
                        bool radFace = TsundereRadiant.UsesRadiantTsundereFace(slimeGo, curMat);
                        var ovMouth = radFace
                            ? TsundereRadiant.GetOrCreateRadiantOverrideMouth(expr, atlasName, curMat, assets)
                            : GetOrCreateOverrideMouth(expr, atlasName, curMat, assets);
                        if (ovMouth != null)
                        {
                            activeSwap.Set(r, slot, ovMouth);
                        }
                    }
                }
            }
        }

        private static void RestoreBodyOnly(GameObject slimeGo, MaterialSwap swap)
        {
            if (slimeGo == null || swap == null || !swap.Active) return;
            var renderers = slimeGo.GetComponentsInChildren<Renderer>(true);
            if (renderers == null) return;
            for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
            {
                var r = renderers[rIdx];
                if (r == null) continue;
                var mats = r.sharedMaterials;
                if (mats == null) continue;
                for (int slot = 0; slot < mats.Length; slot++)
                {
                    var mat = mats[slot];
                    if (!IsEyeMaterial(mat) && !IsMouthMaterial(mat))
                    {
                        swap.Restore(r, slot);
                    }
                }
            }
        }

        private static Material GetOrCreateOverrideEye(TsundereFaceExpr expr, string atlasName, Material fallbackTemplate, ModAssets assets)
        {
            if (OverrideEyeMats.TryGetValue(expr, out var cached) && cached != null)
            {
                return cached;
            }
            var tpl = Mat.Find("eyeHappy");
            if (tpl == null) tpl = fallbackTemplate;
            var created = CustomizeEyeMaterial(tpl, atlasName, assets);
            if (created != null)
            {
                OverrideEyeMats[expr] = created;
            }
            return created;
        }

        private static Material GetOrCreateOverrideMouth(TsundereFaceExpr expr, string atlasName, Material fallbackTemplate, ModAssets assets)
        {
            if (OverrideMouthMats.TryGetValue(expr, out var cached) && cached != null)
            {
                return cached;
            }
            var tpl = Mat.Find("mouthHappy");
            if (tpl == null) tpl = fallbackTemplate;
            var created = CustomizeMouthMaterial(tpl, atlasName, assets);
            if (created != null)
            {
                OverrideMouthMats[expr] = created;
            }
            return created;
        }

        private static bool IsEyeMaterial(Material m)
        {
            if (m == null) return false;
            var sh = m.shader;
            if (sh != null)
            {
                string sn = sh.name;
                if (!string.IsNullOrEmpty(sn) && sn.IndexOf("Face/Eyes", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return m.HasProperty("_EyeRed");
        }

        private static bool IsMouthMaterial(Material m)
        {
            if (m == null) return false;
            var sh = m.shader;
            if (sh != null)
            {
                string sn = sh.name;
                if (!string.IsNullOrEmpty(sn) && sn.IndexOf("Face/Mouth", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return m.HasProperty("_MouthTop");
        }

        // ------------------------------------------------------------------ Structures & Materials

        private static void AttachHairAndRibbons(SlimeAppearance app, ModAssets assets)
        {
            var structures = app.Structures;
            if (structures == null || structures.Length == 0) return;
            var bodyStruct = structures[0];
            if (bodyStruct == null) return;

            var bodyTpl = Looks.BodyTemplate("Pink");
            if (bodyTpl == null) return;

            if (!Looks.HasElement(app, ElemTwintails))
            {
                var hairMesh = assets.Mesh("tsundere_twintails");
                var hairMat = EnsureHairMaterial(assets);
                if (hairMesh != null && hairMat != null)
                {
                    var hairObj = Looks.SkinnedObject(bodyTpl, "tsundere_twintails_LOD0", hairMesh, Bone.JIGGLE_TOP, BonesHair, true);
                    var hairSt = Looks.NewStructure(bodyStruct, ElemTwintails, EType.FACE_ATTACH, hairMat, false, hairObj);
                    Looks.InsertStructure(app, hairSt);
                }
            }

            if (!Looks.HasElement(app, ElemRibbons))
            {
                var ribMesh = assets.Mesh("tsundere_ribbons");
                var ribMat = EnsureRibbonMaterial(assets);
                if (ribMesh != null && ribMat != null)
                {
                    var ribObj = Looks.SkinnedObject(bodyTpl, "tsundere_ribbons_LOD0", ribMesh, Bone.JIGGLE_TOP, BonesStd, true);
                    var ribSt = Looks.NewStructure(bodyStruct, ElemRibbons, EType.FACE_ATTACH, ribMat, false, ribObj);
                    Looks.InsertStructure(app, ribSt);
                }
            }
        }

        private static Material EnsureProudMaterial(ModAssets assets)
        {
            if (_matProud != null) return _matProud;
            var m = Mat.Clone("TsundereBody_Proud", "slimePinkBase");
            if (m == null) return null;

            m.Palette(ParseHex(HexTop), ParseHex(HexMid), ParseHex(HexBot));
            m.Flt("_GlossPower", 0.72f);
            DisableSpecialBodyFx(m);

            ApplyBodyCheekMask(m, assets,
                blushTop: ParseHex("#FF6E9F"), blushMid: ParseHex("#F83E7E"), blushBot: ParseHex("#D61C5D"),
                crownTop: ParseHex("#FFC6E0"), crownMid: ParseHex("#FFA4CE"), crownBot: ParseHex("#F06EA8"),
                hashTop: ParseHex("#E31B5D"), hashMid: ParseHex("#C9104E"), hashBot: ParseHex("#A6083C"));

            PinMaterial(m);
            _matProud = m;
            return _matProud;
        }

        private static Material BuildJealousBodyMaterial(ModAssets assets)
        {
            var m = Mat.Clone("TsundereBody_Jealous", "HyperDefaultRingtailDefault_Body", "slimeHyperBase", "slimePinkBase");
            if (m == null) return null;

            m.Palette(ParseHex("#FF5478"), ParseHex("#D91648"), ParseHex("#7D0524"));
            m.Flt("_GlossPower", 0.76f);
            DisableSpecialBodyFx(m);

            ApplyBodyCheekMask(m, assets,
                blushTop: ParseHex("#FF2E58"), blushMid: ParseHex("#E6103C"), blushBot: ParseHex("#9E0424"),
                crownTop: ParseHex("#FF82A0"), crownMid: ParseHex("#F2446E"), crownBot: ParseHex("#C41844"),
                hashTop: ParseHex("#8F0024"), hashMid: ParseHex("#70001A"), hashBot: ParseHex("#540012"));

            var hyperTpl = Mat.Find("HyperDefaultRingtailDefault_Body");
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
                    var dashGrad = hyperTpl.GetTexture("_HyperDashGradient");
                    if (dashGrad != null) m.Tx("_HyperDashGradient", dashGrad);
                }
                m.Kw("_ENABLEHYPEREFFECT_ON", true);
                m.Flt("_EnableHyperEffect", 1f);
                m.Col("_HyperFresnelColor", new Color(1.0f, 0.20f, 0.34f, 0f));
                m.Flt("_HyperFresnelIntensity", 1.45f);
                m.Flt("_HyperBodyColorAlbedoIntensity", 0.88f);
            }

            PinMaterial(m);
            return m;
        }

        private static Material BuildBlushBodyMaterial(ModAssets assets)
        {
            var m = Mat.Clone("TsundereBody_Blush", "slimePhosphorBase", "slimePinkBase");
            if (m == null) return null;

            m.Palette(ParseHex("#FF78AB"), ParseHex("#F22E74"), ParseHex("#B5124D"));
            m.Flt("_GlossPower", 0.82f);
            DisableSpecialBodyFx(m);

            ApplyBodyCheekMask(m, assets,
                blushTop: ParseHex("#FF2968"), blushMid: ParseHex("#EB1454"), blushBot: ParseHex("#C20840"),
                crownTop: ParseHex("#FFA4C8"), crownMid: ParseHex("#FF6E9E"), crownBot: ParseHex("#E03E76"),
                hashTop: ParseHex("#AD043D"), hashMid: ParseHex("#8F0230"), hashBot: ParseHex("#6E0022"));

            m.Kw("_ENABLEPHOSCORE_ON", true);
            m.Flt("_EnablePhosCore", 1f);
            m.Col("_GlowTop", new Color(1.65f, 0.35f, 0.72f, 1f));
            m.Flt("_GlowStrength", 0.58f);
            m.Flt("_GlowSpeed", 1.55f);
            m.Flt("_GlowMin", 0.38f);
            m.Flt("_GlowMax", 0.92f);

            PinMaterial(m);
            return m;
        }

        private static Material BuildDereBodyMaterial(ModAssets assets)
        {
            var m = Mat.Clone("TsundereBody_Dere", "slimePhosphorBase", "slimePinkBase");
            if (m == null) return null;

            m.Palette(ParseHex("#FFB5CE"), ParseHex("#F7689E"), ParseHex("#BA2B67"));
            m.Flt("_GlossPower", 0.78f);
            DisableSpecialBodyFx(m);

            ApplyBodyCheekMask(m, assets,
                blushTop: ParseHex("#FF759E"), blushMid: ParseHex("#F44C82"), blushBot: ParseHex("#D12A62"),
                crownTop: ParseHex("#FFD8E6"), crownMid: ParseHex("#FFB8D2"), crownBot: ParseHex("#F288B2"),
                hashTop: ParseHex("#E03872"), hashMid: ParseHex("#C4245C"), hashBot: ParseHex("#9E1446"));

            m.Kw("_ENABLEPHOSCORE_ON", true);
            m.Flt("_EnablePhosCore", 1f);
            m.Col("_GlowTop", new Color(1.42f, 0.74f, 0.88f, 1f));
            m.Flt("_GlowStrength", 0.44f);
            m.Flt("_GlowSpeed", 0.85f);
            m.Flt("_GlowMin", 0.32f);
            m.Flt("_GlowMax", 0.80f);

            PinMaterial(m);
            return m;
        }

        private static Material EnsureHairMaterial(ModAssets assets)
        {
            if (_matHair != null) return _matHair;
            var m = Mat.Clone("TsundereHair", "slimePinkBase");
            if (m == null) return null;

            m.Palette(ParseHex("#FF8EB8"), ParseHex("#EA4484"), ParseHex("#A81854"));
            m.Flt("_GlossPower", 0.74f);
            DisableSpecialBodyFx(m);

            var hairMask = assets.Texture("tex_tsundere_hair_mask", true, true);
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
                SetChannelColors(m, "Red", ParseHex("#FFD4E6"), ParseHex("#FFB8D6"), ParseHex("#F282B4"));
                SetChannelColors(m, "Green", ParseHex("#DE3578"), ParseHex("#C42162"), ParseHex("#8C0E42"));
                SetChannelColors(m, "Blue", ParseHex("#B81868"), ParseHex("#960E52"), ParseHex("#6B0638"));
                m.Flt("_SmoothR", 0f);
                m.Flt("_SmoothG", 0f);
                m.Flt("_SmoothB", 0f);
            }

            var hairNrm = assets.Texture("nrm_tsundere_hair", true, true);
            if (hairNrm != null)
            {
                m.Kw("_ENABLENORMALS_ON", true);
                m.Flt("_EnableNormals", 1f);
                m.Tx("_Normal", hairNrm);
                m.Flt("_NormalUV1", 0f);
                m.Flt("_NormalSmoothTop", 0f);
            }

            PinMaterial(m);
            _matHair = m;
            return _matHair;
        }

        private static Material EnsureRibbonMaterial(ModAssets assets)
        {
            if (_matRibbon != null) return _matRibbon;
            var m = Mat.Clone("TsundereRibbon", "slimePinkBase");
            if (m == null) return null;

            m.Palette(ParseHex("#CF153E"), ParseHex("#A80B2E"), ParseHex("#6E041C"));
            m.Flt("_GlossPower", 0.58f);
            DisableSpecialBodyFx(m);

            var ribMask = assets.Texture("tex_tsundere_ribbon_mask", true, true);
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
                // R: pearl-white satin trim; G: warm gold hairpins & Sailor choker heart bell; B: ruby velvet fold sheen
                SetChannelColors(m, "Red", ParseHex("#FFF7FA"), ParseHex("#F5E2EA"), ParseHex("#DBC0CC"));
                SetChannelColors(m, "Green", ParseHex("#FFE680"), ParseHex("#FFC02E"), ParseHex("#CC7D0A"));
                SetChannelColors(m, "Blue", ParseHex("#F53362"), ParseHex("#D91C4B"), ParseHex("#9C0C30"));
                m.Flt("_SmoothR", 0f);
                m.Flt("_SmoothG", 0f);
                m.Flt("_SmoothB", 0f);
            }

            var ribNrm = assets.Texture("nrm_tsundere_ribbon", true, true);
            if (ribNrm != null)
            {
                m.Kw("_ENABLENORMALS_ON", true);
                m.Flt("_EnableNormals", 1f);
                m.Tx("_Normal", ribNrm);
                m.Flt("_NormalUV1", 0f);
                m.Flt("_NormalSmoothTop", 0f);
            }

            PinMaterial(m);
            _matRibbon = m;
            return _matRibbon;
        }

        internal static void ApplyCheekMask(Material m, ModAssets assets,
            Color blushTop, Color blushMid, Color blushBot,
            Color crownTop, Color crownMid, Color crownBot,
            Color hashTop, Color hashMid, Color hashBot)
        {
            ApplyBodyCheekMask(m, assets, blushTop, blushMid, blushBot, crownTop, crownMid, crownBot, hashTop, hashMid, hashBot);
        }

        internal static void SetMultiChannel(Material m, string channelPrefix, Color top, Color mid, Color bot)
        {
            SetChannelColors(m, channelPrefix, top, mid, bot);
        }

        internal static void ClearSpecialBodyFx(Material m)
        {
            DisableSpecialBodyFx(m);
        }

        internal static string ResolveAtlasForMaterial(Material mat)
        {
            return AtlasNameForMaterialName(mat != null && mat.name != null ? mat.name : "");
        }

        internal static Texture2D ResolveAtlasTex(ModAssets assets, string atlasName)
        {
            return ResolveAtlasTexture(assets, atlasName);
        }

        private static void ApplyBodyCheekMask(Material m, ModAssets assets,
            Color blushTop, Color blushMid, Color blushBot,
            Color crownTop, Color crownMid, Color crownBot,
            Color hashTop, Color hashMid, Color hashBot)
        {
            if (m == null || assets == null) return;
            var mask = assets.Texture("tex_tsundere_body_mask", true, false);
            if (mask == null) return;

            m.Kw("_BODYCOLORING_DEFAULT", false);
            m.Kw("_BODYCOLORING_MULTI", true);
            m.Flt("_BodyColoring", 1f);
            m.Tx("_ColorMask", mask);
            m.Flt("_ColorMaskUV1", 0f);
            if (m.HasProperty("_ColorMask"))
            {
                m.SetTextureScale("_ColorMask", Vector2.one);
                m.SetTextureOffset("_ColorMask", Vector2.zero);
            }

            SetChannelColors(m, "Red", blushTop, blushMid, blushBot);
            SetChannelColors(m, "Green", crownTop, crownMid, crownBot);
            SetChannelColors(m, "Blue", hashTop, hashMid, hashBot);
            m.Flt("_SmoothR", 0f);
            m.Flt("_SmoothG", 0f);
            m.Flt("_SmoothB", 0f);
        }

        private static void SetChannelColors(Material m, string channelPrefix, Color top, Color mid, Color bot)
        {
            m.Col("_" + channelPrefix + "TopColor", top);
            m.Col("_" + channelPrefix + "MiddleColor", mid);
            m.Col("_" + channelPrefix + "BottomColor", bot);
        }

        private static void DisableSpecialBodyFx(Material m)
        {
            m.Kw("_ENABLEHYPEREFFECT_ON", false);
            m.Flt("_EnableHyperEffect", 0f);
            m.Kw("_ENABLEPHOSCORE_ON", false);
            m.Flt("_EnablePhosCore", 0f);
            m.Kw("_ENABLETWINEFFECT_ON", false);
            m.Flt("_EnableTwinEffect", 0f);
            m.Kw("_ENABLEVORTEX_ON", false);
            m.Flt("_EnableVortex", 0f);
        }

        // ------------------------------------------------------------------ Faces & All 8 Custom Atlases

        private static SlimeFace BuildTsundereFace(SlimeFace srcFace, ModAssets assets)
        {
            if (_tsundereFace != null) return _tsundereFace;
            if (srcFace == null) return null;

            var cloned = Faces.Clone(
                srcFace,
                "faceSlimeTsundere",
                eyeSrc => CustomizeEyeMaterial(eyeSrc, AtlasNameForMaterialName(eyeSrc != null ? eyeSrc.name : ""), assets),
                mouthSrc => CustomizeMouthMaterial(mouthSrc, AtlasNameForMaterialName(mouthSrc != null ? mouthSrc.name : ""), assets));

            if (cloned != null)
            {
                ApplyPerExpressionAtlases(cloned, assets);
                _tsundereFace = cloned;
            }
            return _tsundereFace;
        }

        private static Texture2D ResolveAtlasTexture(ModAssets assets, string atlasName)
        {
            if (assets == null) return null;
            if (!string.IsNullOrEmpty(atlasName) && assets.Has(atlasName + ".png"))
            {
                return assets.Texture(atlasName, true, false);
            }
            return assets.Texture("face_tsundere_happy", true, false);
        }

        private static Material CustomizeEyeMaterial(Material src, string atlasName, ModAssets assets)
        {
            if (src == null) return null;
            int origQueue = src.renderQueue;
            var m = Mat.Copy(src, "TsundereEye_" + src.name + "_" + atlasName);
            if (m == null) return null;

            var atlas = ResolveAtlasTexture(assets, atlasName);
            if (atlas != null)
            {
                m.Tx("_FaceAtlas", atlas);
            }

            m.Col("_EyeRed", new Color(0.16f, 0.02f, 0.09f, 1f));
            m.Col("_EyeGreen", new Color(0.88f, 0.15f, 0.50f, 1f));
            m.Col("_EyeBlue", new Color(1.00f, 0.98f, 1.00f, 1f));
            if (m.HasProperty("_GlowColor"))
            {
                m.Col("_GlowColor", Color.black);
            }
            m.renderQueue = origQueue >= 2400 ? origQueue : 2450;

            PinFaceMaterial(m);
            return m;
        }

        private static Material CustomizeMouthMaterial(Material src, string atlasName, ModAssets assets)
        {
            if (src == null) return null;
            int origQueue = src.renderQueue;
            var m = Mat.Copy(src, "TsundereMouth_" + src.name + "_" + atlasName);
            if (m == null) return null;

            var atlas = ResolveAtlasTexture(assets, atlasName);
            if (atlas != null)
            {
                m.Tx("_FaceAtlas", atlas);
            }

            m.Col("_MouthTop", new Color(0.28f, 0.02f, 0.14f, 1f));
            m.Col("_MouthMid", new Color(0.58f, 0.06f, 0.25f, 1f));
            m.Col("_MouthBot", new Color(0.88f, 0.26f, 0.46f, 1f));
            if (m.HasProperty("_GlowColor"))
            {
                m.Col("_GlowColor", Color.black);
            }
            m.renderQueue = origQueue >= 2400 ? origQueue : 2450;

            PinFaceMaterial(m);
            return m;
        }

        private static string AtlasNameForFaceExpr(TsundereFaceExpr expr)
        {
            switch (expr)
            {
                case TsundereFaceExpr.Angry: return "face_tsundere_angry";
                case TsundereFaceExpr.Blush: return "face_tsundere_blush";
                case TsundereFaceExpr.Blink: return "face_tsundere_blink";
                case TsundereFaceExpr.Elated: return "face_tsundere_elated";
                case TsundereFaceExpr.Shock: return "face_tsundere_shock";
                case TsundereFaceExpr.Smug: return "face_tsundere_smug";
                case TsundereFaceExpr.Cry: return "face_tsundere_cry";
                case TsundereFaceExpr.Happy:
                default:
                    return "face_tsundere_happy";
            }
        }

        private static Expr NativeExpressionFor(TsundereFaceExpr expr)
        {
            switch (expr)
            {
                case TsundereFaceExpr.Angry: return Expr.ANGRY;
                case TsundereFaceExpr.Blush: return Expr.BLUSH;
                case TsundereFaceExpr.Blink: return Expr.BLINK;
                case TsundereFaceExpr.Elated: return Expr.ELATED;
                case TsundereFaceExpr.Shock: return Expr.ALARM;
                case TsundereFaceExpr.Smug: return Expr.MISCHIEVOUS;
                case TsundereFaceExpr.Cry: return Expr.WINCE;
                case TsundereFaceExpr.Happy:
                default:
                    return Expr.HAPPY;
            }
        }

        private static string AtlasNameForMaterialName(string matName)
        {
            if (string.IsNullOrEmpty(matName)) return "face_tsundere_happy";
            string n = matName.ToUpperInvariant();
            if (n.Contains("BLINK") || n.Contains("SLEEP") || n.Contains("ASLEEP") || n.Contains("TIRED") || n.Contains("CLOSE"))
                return "face_tsundere_blink";
            if (n.Contains("BLUSH") || n.Contains("SHY"))
                return "face_tsundere_blush";
            if (n.Contains("MISCHIEV") || n.Contains("SMUG") || n.Contains("INVOKE"))
                return "face_tsundere_smug";
            if (n.Contains("ALARM") || n.Contains("SCARED") || n.Contains("FRIED") || n.Contains("DAZED") || n.Contains("GLITCH"))
                return "face_tsundere_shock";
            if (n.Contains("WINCE") || n.Contains("STARV") || n.Contains("CRY"))
                return "face_tsundere_cry";
            if (n.Contains("ANGRY") || n.Contains("GRIMACE") || n.Contains("FERAL") || n.Contains("FEROCIOUS") ||
                n.Contains("ATTACK") || n.Contains("ROAR") || n.Contains("CHARG") || n.Contains("HUNGRY"))
                return "face_tsundere_angry";
            if (n.Contains("ELATED") || n.Contains("AWE") || n.Contains("CHOMP_OPEN") || n.Contains("YAWN") || n.Contains("LOVE"))
                return "face_tsundere_elated";
            return "face_tsundere_happy";
        }

        private static string AtlasNameForExpression(Expr expr)
        {
            switch (expr)
            {
                case Expr.BLINK:
                case Expr.BLUSH_BLINK:
                case Expr.TIRED:
                case Expr.ASLEEP:
                    return "face_tsundere_blink";

                case Expr.BLUSH:
                    return "face_tsundere_blush";

                case Expr.MISCHIEVOUS:
                case Expr.INVOKE:
                    return "face_tsundere_smug";

                case Expr.ALARM:
                case Expr.SCARED:
                case Expr.FRIED:
                case Expr.DAZED:
                case Expr.GLITCH:
                    return "face_tsundere_shock";

                case Expr.WINCE:
                case Expr.STARVING:
                    return "face_tsundere_cry";

                case Expr.ANGRY:
                case Expr.GRIMACE:
                case Expr.ATTACK_TELEGRAPH:
                case Expr.FERAL:
                case Expr.ROARING:
                case Expr.CHARGING:
                case Expr.HUNGRY:
                    return "face_tsundere_angry";

                case Expr.ELATED:
                case Expr.AWE:
                case Expr.CHOMP_OPEN:
                case Expr.YAWN:
                    return "face_tsundere_elated";

                case Expr.HAPPY:
                case Expr.CHOMP_CLOSED:
                case Expr.NONE:
                default:
                    return "face_tsundere_happy";
            }
        }

        private static unsafe void InitFaceOffsets()
        {
            if (_faceOffsetsInit) return;
            IntPtr cls = Il2CppClassPointerStore<SlimeExpressionFace>.NativeClassPtr;
            uint align = 0;
            _faceElemSize = (int)IL2CPP.il2cpp_class_value_size(cls, ref align);
            int hdr = 2 * IntPtr.Size;
            _offExpr = (int)IL2CPP.il2cpp_field_get_offset(IL2CPP.GetIl2CppField(cls, "SlimeExpression")) - hdr;
            _offEyes = (int)IL2CPP.il2cpp_field_get_offset(IL2CPP.GetIl2CppField(cls, "Eyes")) - hdr;
            _offMouth = (int)IL2CPP.il2cpp_field_get_offset(IL2CPP.GetIl2CppField(cls, "Mouth")) - hdr;
            _faceOffsetsInit = true;
        }

        private static unsafe void ApplyPerExpressionAtlases(SlimeFace face, ModAssets assets)
        {
            ApplyPerExpressionAtlasesCustom(
                face,
                assets,
                (curEye, targetAtlas) => CustomizeEyeMaterial(curEye, targetAtlas, assets),
                (curMouth, targetAtlas) => CustomizeMouthMaterial(curMouth, targetAtlas, assets));
        }

        internal static unsafe void ApplyPerExpressionAtlasesCustom(
            SlimeFace face,
            ModAssets assets,
            Func<Material, string, Material> buildEye,
            Func<Material, string, Material> buildMouth)
        {
            if (face == null || assets == null || buildEye == null || buildMouth == null) return;
            InitFaceOffsets();

            var exprArr = face.ExpressionFaces;
            if (exprArr == null) return;
            IntPtr arrPtr = exprArr.Pointer;
            if (arrPtr == IntPtr.Zero) return;

            int count = (int)*(long*)(arrPtr + 3 * IntPtr.Size);
            var eyeByAtlas = new Dictionary<(IntPtr, string), Material>();
            var mouthByAtlas = new Dictionary<(IntPtr, string), Material>();
            bool changed = false;

            for (int i = 0; i < count; i++)
            {
                IntPtr elem = arrPtr + 4 * IntPtr.Size + i * _faceElemSize;
                var expr = (Expr)(*(int*)(elem + _offExpr));
                string targetAtlas = AtlasNameForExpression(expr);

                IntPtr eyePtr = *(IntPtr*)(elem + _offEyes);
                if (eyePtr != IntPtr.Zero)
                {
                    if (!eyeByAtlas.TryGetValue((eyePtr, targetAtlas), out var mappedEye))
                    {
                        var curEye = new Material(eyePtr);
                        mappedEye = buildEye(curEye, targetAtlas);
                        eyeByAtlas[(eyePtr, targetAtlas)] = mappedEye;
                    }
                    if (mappedEye != null && mappedEye.Pointer != eyePtr)
                    {
                        IL2CPP.il2cpp_gc_wbarrier_set_field(arrPtr, elem + _offEyes, mappedEye.Pointer);
                        changed = true;
                    }
                }

                // NEVER fill originally-null mouth slots!
                IntPtr mouthPtr = *(IntPtr*)(elem + _offMouth);
                if (mouthPtr != IntPtr.Zero)
                {
                    if (!mouthByAtlas.TryGetValue((mouthPtr, targetAtlas), out var mappedMouth))
                    {
                        var curMouth = new Material(mouthPtr);
                        mappedMouth = buildMouth(curMouth, targetAtlas);
                        mouthByAtlas[(mouthPtr, targetAtlas)] = mappedMouth;
                    }
                    if (mappedMouth != null && mappedMouth.Pointer != mouthPtr)
                    {
                        IL2CPP.il2cpp_gc_wbarrier_set_field(arrPtr, elem + _offMouth, mappedMouth.Pointer);
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                face.UpdateCache();
            }
        }

        // ------------------------------------------------------------------ Helpers

        internal static void PinMat(Material m)
        {
            PinMaterial(m);
        }

        internal static void PinFaceMat(Material m)
        {
            PinFaceMaterial(m);
        }

        internal static Color ParseHexColor(string hex)
        {
            return ParseHex(hex);
        }

        private static void PinMaterial(Material m)
        {
            if (m == null) return;
            m.hideFlags = HideFlags.DontUnloadUnusedAsset;
            Mat.Track(m);
            PinnedMaterials.Add(m);
        }

        private static void PinFaceMaterial(Material m)
        {
            if (m == null) return;
            PinMaterial(m);
            Faces.Protect(m);
        }

        /// <summary>Pure C# hex colour parser (IL2CPP-safe, zero stripped engine helpers).</summary>
        private static Color ParseHex(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return new Color(1f, 0.36f, 0.60f, 1f);
            string s = hex[0] == '#' ? hex.Substring(1) : hex;
            if (s.Length >= 6 &&
                byte.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
                byte.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
                byte.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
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
