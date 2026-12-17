using System;
using System.Collections.Generic;
using System.Text;
using CottonLibrary.Forge;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.UI;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TsundereSlime
{
    public static class TsundereSpeechHud
    {
        public static bool Enabled = true;
        public static event Action<Transform, TsundereTrigger, TsundereMood> OnBubbleShown;

        private const string CanvasName = "TsundereSlime_SpeechHud";
        private const int MaxBubbles = 2;
        private const float MaxDistance = 18f;
        private const float MaxTextWidth = 368f;
        private const float PadX = 24f;
        private const float PadY = 13f;
        private const float BorderThickness = 2.5f;
        private const float PopDuration = 0.18f;
        private const float FadeOutDuration = 0.35f;

        private sealed class BubbleSlot
        {
            public Transform Root;
            public int RootPtr;
            public float Scale;
            public float StartTime;
            public float Duration;
            public float OcclusionAlpha;
            public TsundereMood Mood;
            public GameObject Go;
            public RectTransform Rt;
            public CanvasGroup Group;
            public RectTransform ShadowRt;
            public RectTransform BorderRt;
            public RectTransform FillRt;
            public RectTransform TailOuterRt;
            public RectTransform TailInnerRt;
            public RectTransform BadgeRt;
            public Image BorderImg;
            public Image FillImg;
            public Image TailOuterImg;
            public Image TailInnerImg;
            public Image BadgeImg;
            public RectTransform TextRt;
            public TextMeshProUGUI Text;
            public string RawText;
            public Vector2 CardSize;
            public Vector2 ScreenPos;
            public bool OnScreen;
        }

        private static readonly List<BubbleSlot> Active = new List<BubbleSlot>(MaxBubbles);

        private static GameObject _canvasGo;
        private static RectTransform _canvasRt;
        private static TMP_FontAsset _font;
        private static string _fontLang;
        private static HudUI _hud;
        private static float _hudFindAt;

        private static Sprite _cardSprite;
        private static Texture2D _cardTex;
        private static Sprite _shadowSprite;
        private static Texture2D _shadowTex;
        private static Sprite _tailSprite;
        private static Texture2D _tailTex;

        private static readonly Dictionary<TsundereMood, Sprite> BadgeSprites = new Dictionary<TsundereMood, Sprite>();
        private static readonly List<Texture2D> BadgeTexes = new List<Texture2D>();

        public static int ActiveBubbleCount
        {
            get
            {
                int count = 0;
                float now = Time.unscaledTime;
                for (int i = 0; i < Active.Count; i++)
                {
                    var b = Active[i];
                    if (b.Root != null && (now - b.StartTime) < b.Duration)
                        count++;
                }
                return count;
            }
        }

        public static bool Say(Transform slimeRoot, TsundereTrigger trigger, TsundereMood mood, float slimeScale = 1f, bool force = false, float duration = 3.4f)
        {
            if (!Enabled || slimeRoot == null) return false;
            string line = TsundereLines.Pick(trigger, mood);
            if (!SayText(slimeRoot, line, mood, slimeScale, force, duration))
                return false;

            NotifyBubbleShown(slimeRoot, trigger, mood);
            return true;
        }

        private static void NotifyBubbleShown(Transform slimeRoot, TsundereTrigger trigger, TsundereMood mood)
        {
            var handler = OnBubbleShown;
            if (handler == null) return;
            try { handler(slimeRoot, trigger, mood); }
            catch (Exception e) { ForgeLog.WarnOnce("tsun.hud.event", "[TsundereSpeechHud] OnBubbleShown handler error: " + e.Message); }
        }

        public static bool SayText(Transform slimeRoot, string text, TsundereMood mood, float slimeScale = 1f, bool force = false, float duration = 3.4f)
        {
            if (!Enabled || slimeRoot == null || string.IsNullOrWhiteSpace(text)) return false;
            if (!IsGameplayHudAllowed() || Camera.main == null) return false;

            Camera cam = Camera.main;
            if (cam == null) return false;

            float safeScale = Mathf.Clamp(slimeScale, 0.4f, 4.0f);
            Vector3 worldAnchor = slimeRoot.position + Vector3.up * (1.25f * safeScale);
            float worldDist = Vector3.Distance(cam.transform.position, worldAnchor);
            if (worldDist > MaxDistance) return false;

            bool initialOccluded = false;
            try
            {
                initialOccluded = Physics.Linecast(cam.transform.position, worldAnchor, World.GroundMask, QueryTriggerInteraction.Ignore);
            }
            catch { initialOccluded = false; }

            EnsureBuilt();
            if (_canvasGo == null || _canvasRt == null) return false;
            RefreshFontIfNeeded();

            PruneExpired(Time.unscaledTime);

            BubbleSlot existing = FindSlotForRoot(slimeRoot);
            if (existing != null && !force)
                return false;

            if (existing == null && Active.Count >= MaxBubbles)
            {
                if (!force) return false;
                EvictOldest();
            }

            float safeDuration = Mathf.Max(duration, 0.9f);

            if (existing == null)
            {
                existing = CreateSlot();
                if (existing == null) return false;
                Active.Add(existing);
            }

            existing.Root = slimeRoot;
            existing.RootPtr = slimeRoot.GetInstanceID();
            existing.Scale = safeScale;
            existing.StartTime = Time.unscaledTime;
            existing.Duration = safeDuration;
            existing.Mood = mood;
            existing.RawText = text.Trim();
            existing.OcclusionAlpha = initialOccluded ? 0f : 1f;

            ApplySlotAppearance(existing);
            return true;
        }

        public static void Tick()
        {
            if (_canvasGo == null && Active.Count == 0) return;

            if (!Enabled || !IsGameplayHudAllowed() || Camera.main == null)
            {
                if (_canvasGo != null && _canvasGo.activeSelf)
                    _canvasGo.SetActive(false);
                PruneExpired(Time.unscaledTime);
                return;
            }

            if (_canvasGo != null && !_canvasGo.activeSelf)
                _canvasGo.SetActive(true);

            if (Active.Count == 0) return;

            RefreshFontIfNeeded();

            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;
            Camera cam = Camera.main;
            Vector3 camPos = cam.transform.position;
            int groundMask = World.GroundMask;

            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var b = Active[i];
                float age = now - b.StartTime;
                if (b.Root == null || age >= b.Duration)
                {
                    DestroySlot(b);
                    Active.RemoveAt(i);
                    continue;
                }

                Vector3 worldAnchor = b.Root.position + Vector3.up * (1.25f * b.Scale);
                float dist = Vector3.Distance(camPos, worldAnchor);
                Vector3 sp = cam.WorldToScreenPoint(worldAnchor);

                bool behind = sp.z <= 0.2f;
                bool tooFar = dist > MaxDistance;
                bool occluded = false;

                if (!behind && !tooFar)
                {
                    try
                    {
                        occluded = Physics.Linecast(camPos, worldAnchor, groundMask, QueryTriggerInteraction.Ignore);
                    }
                    catch { occluded = false; }
                }

                if (behind)
                {
                    b.OcclusionAlpha = 0f;
                    b.OnScreen = false;
                }
                else
                {
                    float targetOcc = (tooFar || occluded) ? 0f : 1f;
                    b.OcclusionAlpha = Mathf.MoveTowards(b.OcclusionAlpha, targetOcc, dt * 11f);
                }

                Vector2 localPos = Vector2.zero;
                bool inBounds = false;
                if (!behind && _canvasRt != null)
                {
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRt, new Vector2(sp.x, sp.y), null, out localPos))
                    {
                        inBounds = Mathf.Abs(localPos.x) < 1040f && localPos.y > -580f && localPos.y < 580f;
                    }
                }

                b.OnScreen = !behind && inBounds && b.OcclusionAlpha > 0.01f;
                if (b.OnScreen)
                {
                    float bob = Mathf.Sin(age * 3.2f) * 3.5f;
                    localPos.y += bob + 14f;
                    localPos.x = Mathf.Clamp(localPos.x, -880f, 880f);
                    localPos.y = Mathf.Clamp(localPos.y, -470f, 430f);
                    b.ScreenPos = localPos;
                }

                float popScale = ComputePopScale(age);
                float distScale = Mathf.Clamp(5.5f / Mathf.Max(dist, 2.5f), 0.75f, 1.08f);
                float finalScale = popScale * distScale;

                float remaining = b.Duration - age;
                float lifeAlpha = remaining < FadeOutDuration ? Mathf.Clamp01(remaining / FadeOutDuration) : 1f;
                float totalAlpha = lifeAlpha * b.OcclusionAlpha;

                if (!b.OnScreen || totalAlpha < 0.01f)
                {
                    if (b.Go != null && b.Go.activeSelf) b.Go.SetActive(false);
                    if (b.Group != null) b.Group.alpha = 0f;
                    continue;
                }

                if (b.Go != null && !b.Go.activeSelf) b.Go.SetActive(true);
                if (b.Group != null) b.Group.alpha = totalAlpha;
                if (b.Rt != null) b.Rt.localScale = new Vector3(finalScale, finalScale, 1f);
            }

            ResolveOverlap();

            for (int i = 0; i < Active.Count; i++)
            {
                var b = Active[i];
                if (b.OnScreen && b.Rt != null)
                    b.Rt.anchoredPosition = b.ScreenPos;
            }
        }

        public static void Clear()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
                DestroySlot(Active[i]);
            Active.Clear();
            _hud = null;
            _hudFindAt = 0f;
        }

        private static bool IsGameplayHudAllowed()
        {
            if (!World.InGame) return false;
            if (Time.timeScale <= 0.001f) return false;

            try
            {
                var sc = SceneContext.Instance;
                if (sc != null)
                {
                    var pmd = sc.PauseMenuDirector;
                    if (pmd != null && pmd.IsPaused()) return false;
                }
            }
            catch { }

            if (TsundereShowcase.IsActive) return true;

            try
            {
                if (_hud == null && Time.unscaledTime >= _hudFindAt)
                {
                    _hudFindAt = Time.unscaledTime + 2f;
                    _hud = Object.FindObjectOfType<HudUI>();
                }
                if (_hud != null && !_hud.isActiveAndEnabled) return false;
            }
            catch { }

            return true;
        }

        private static void ResolveOverlap()
        {
            if (Active.Count < 2) return;
            var a = Active[0];
            var b = Active[1];
            if (!a.OnScreen || !b.OnScreen) return;

            float halfW = (a.CardSize.x + b.CardSize.x) * 0.5f + 12f;
            float dx = Mathf.Abs(a.ScreenPos.x - b.ScreenPos.x);
            if (dx >= halfW) return;

            // Pivot is (0.5, 0), so visual centers are at y + cardSize.y * 0.5
            float ca = a.ScreenPos.y + a.CardSize.y * 0.5f;
            float cb = b.ScreenPos.y + b.CardSize.y * 0.5f;
            float minDy = (a.CardSize.y + b.CardSize.y) * 0.5f + 18f;
            float dy = Mathf.Abs(ca - cb);
            if (dy >= minDy) return;

            float push = minDy - dy;
            if (ca >= cb)
                a.ScreenPos.y = Mathf.Min(450f, a.ScreenPos.y + push);
            else
                b.ScreenPos.y = Mathf.Min(450f, b.ScreenPos.y + push);
        }

        private static float ComputePopScale(float age)
        {
            if (age < 0f) return 0f;
            if (age >= PopDuration) return 1f;
            if (age < 0.11f)
            {
                float u = age / 0.11f;
                return Mathf.Sin(u * Mathf.PI * 0.5f) * 1.08f;
            }
            float t = (age - 0.11f) / (PopDuration - 0.11f);
            float smooth = t * t * (3f - 2f * t);
            return Mathf.Lerp(1.08f, 1.0f, smooth);
        }

        private static BubbleSlot FindSlotForRoot(Transform root)
        {
            int id = root.GetInstanceID();
            for (int i = 0; i < Active.Count; i++)
            {
                var b = Active[i];
                if (b.Root != null && (b.Root == root || b.RootPtr == id))
                    return b;
            }
            return null;
        }

        private static void PruneExpired(float now)
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var b = Active[i];
                if (b.Root == null || (now - b.StartTime) >= b.Duration)
                {
                    DestroySlot(b);
                    Active.RemoveAt(i);
                }
            }
        }

        private static void EvictOldest()
        {
            if (Active.Count == 0) return;
            int oldestIdx = 0;
            float oldestTime = Active[0].StartTime;
            for (int i = 1; i < Active.Count; i++)
            {
                if (Active[i].StartTime < oldestTime)
                {
                    oldestTime = Active[i].StartTime;
                    oldestIdx = i;
                }
            }
            DestroySlot(Active[oldestIdx]);
            Active.RemoveAt(oldestIdx);
        }

        private static void DestroySlot(BubbleSlot b)
        {
            if (b != null && b.Go != null)
                Object.Destroy(b.Go);
        }

        private static BubbleSlot CreateSlot()
        {
            if (_canvasGo == null) return null;

            var go = new GameObject("SpeechBubble");
            var rt = go.AddComponent<RectTransform>();
            go.transform.SetParent(_canvasGo.transform, false);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(260f, 64f);

            var cg = go.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            cg.blocksRaycasts = false;
            cg.interactable = false;

            // Soft drop shadow behind card
            var shadowGo = new GameObject("Shadow");
            var shadowRt = shadowGo.AddComponent<RectTransform>();
            shadowGo.transform.SetParent(go.transform, false);
            CenterRect(shadowRt);
            var shadowImg = shadowGo.AddComponent<Image>();
            shadowImg.sprite = GetShadowSprite();
            shadowImg.type = Image.Type.Sliced;
            shadowImg.color = new Color(0.03f, 0.01f, 0.04f, 0.58f);
            shadowImg.raycastTarget = false;

            // Downward speech pointer outer border (behind Border/Fill so Fill covers top seam cleanly)
            var tailOuterGo = new GameObject("TailOuter");
            var tailOuterRt = tailOuterGo.AddComponent<RectTransform>();
            tailOuterGo.transform.SetParent(go.transform, false);
            tailOuterRt.anchorMin = new Vector2(0.5f, 0f);
            tailOuterRt.anchorMax = new Vector2(0.5f, 0f);
            tailOuterRt.pivot = new Vector2(0.5f, 1f);
            tailOuterRt.sizeDelta = new Vector2(24f, 14f);
            var tailOuterImg = tailOuterGo.AddComponent<Image>();
            tailOuterImg.sprite = GetTailSprite();
            tailOuterImg.type = Image.Type.Simple;
            tailOuterImg.raycastTarget = false;

            // Mood-colored outer rounded pill border
            var borderGo = new GameObject("Border");
            var borderRt = borderGo.AddComponent<RectTransform>();
            borderGo.transform.SetParent(go.transform, false);
            CenterRect(borderRt);
            var borderImg = borderGo.AddComponent<Image>();
            borderImg.sprite = GetCardSprite();
            borderImg.type = Image.Type.Sliced;
            borderImg.raycastTarget = false;

            // Dark berry-velvet inner fill
            var fillGo = new GameObject("Fill");
            var fillRt = fillGo.AddComponent<RectTransform>();
            fillGo.transform.SetParent(go.transform, false);
            CenterRect(fillRt);
            var fillImg = fillGo.AddComponent<Image>();
            fillImg.sprite = GetCardSprite();
            fillImg.type = Image.Type.Sliced;
            fillImg.color = new Color(0.11f, 0.04f, 0.09f, 0.92f);
            fillImg.raycastTarget = false;

            // Downward speech pointer inner fill (seamlessly extends Fill into pointer)
            var tailInnerGo = new GameObject("TailInner");
            var tailInnerRt = tailInnerGo.AddComponent<RectTransform>();
            tailInnerGo.transform.SetParent(go.transform, false);
            tailInnerRt.anchorMin = new Vector2(0.5f, 0f);
            tailInnerRt.anchorMax = new Vector2(0.5f, 0f);
            tailInnerRt.pivot = new Vector2(0.5f, 1f);
            tailInnerRt.sizeDelta = new Vector2(18f, 11f);
            var tailInnerImg = tailInnerGo.AddComponent<Image>();
            tailInnerImg.sprite = GetTailSprite();
            tailInnerImg.type = Image.Type.Simple;
            tailInnerImg.color = new Color(0.11f, 0.04f, 0.09f, 0.94f);
            tailInnerImg.raycastTarget = false;

            // TextMeshProUGUI inside card
            var textGo = new GameObject("Text");
            var textRt = textGo.AddComponent<RectTransform>();
            textGo.transform.SetParent(go.transform, false);
            CenterRect(textRt);
            var tmp = textGo.AddComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.fontSize = 21f;
            tmp.lineSpacing = -4f;
            tmp.color = new Color(1f, 0.96f, 0.98f, 1f);
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            try { tmp.textWrappingMode = TextWrappingModes.Normal; } catch { }

            // Procedural mood badge snugly perched on the top-right corner of the card
            var badgeGo = new GameObject("MoodBadge");
            var badgeRt = badgeGo.AddComponent<RectTransform>();
            badgeGo.transform.SetParent(go.transform, false);
            CenterRect(badgeRt);
            badgeRt.sizeDelta = new Vector2(32f, 32f);
            badgeRt.localRotation = Quaternion.Euler(0f, 0f, -8f);
            var badgeImg = badgeGo.AddComponent<Image>();
            badgeImg.type = Image.Type.Simple;
            badgeImg.raycastTarget = false;

            go.SetActive(false);

            return new BubbleSlot
            {
                Go = go,
                Rt = rt,
                Group = cg,
                ShadowRt = shadowRt,
                BorderRt = borderRt,
                FillRt = fillRt,
                TailOuterRt = tailOuterRt,
                TailInnerRt = tailInnerRt,
                BadgeRt = badgeRt,
                BorderImg = borderImg,
                FillImg = fillImg,
                TailOuterImg = tailOuterImg,
                TailInnerImg = tailInnerImg,
                BadgeImg = badgeImg,
                TextRt = textRt,
                Text = tmp,
                OcclusionAlpha = 1f
            };
        }

        private static void ApplySlotAppearance(BubbleSlot slot)
        {
            if (slot == null || slot.Text == null) return;

            if (_font != null) slot.Text.font = _font;
            string safe = SanitizeForFont(_font, slot.RawText);
            slot.Text.text = safe;

            Color borderCol = MoodBorderColor(slot.Mood);
            Color fillCol = MoodFillColor(slot.Mood);

            if (slot.BorderImg != null) slot.BorderImg.color = borderCol;
            if (slot.FillImg != null) slot.FillImg.color = fillCol;
            if (slot.TailOuterImg != null) slot.TailOuterImg.color = borderCol;
            if (slot.TailInnerImg != null) slot.TailInnerImg.color = new Color(fillCol.r, fillCol.g, fillCol.b, 0.96f);

            if (slot.BadgeImg != null)
            {
                slot.BadgeImg.sprite = GetBadgeSprite(slot.Mood);
                slot.BadgeImg.color = Color.white;
            }

            Vector2 pref = Vector2.zero;
            try { pref = slot.Text.GetPreferredValues(safe, MaxTextWidth, 400f); } catch { }
            if (pref.x <= 1f || pref.y <= 1f)
            {
                float estW = Mathf.Min(MaxTextWidth, Mathf.Max(130f, safe.Length * 11.2f));
                int lines = Mathf.Max(1, Mathf.CeilToInt((safe.Length * 11.2f) / estW));
                pref = new Vector2(estW, lines * 26f);
            }

            float textW = Mathf.Clamp(pref.x + 12f, 120f, MaxTextWidth);
            float textH = Mathf.Clamp(pref.y + 4f, 26f, 220f);
            float cardW = Mathf.Min(420f, textW + PadX * 2f);
            float cardH = textH + PadY * 2f;

            slot.CardSize = new Vector2(cardW, cardH);

            if (slot.Rt != null) slot.Rt.sizeDelta = new Vector2(cardW, cardH);
            if (slot.ShadowRt != null)
            {
                slot.ShadowRt.anchoredPosition = new Vector2(0f, cardH * 0.5f - 3f);
                slot.ShadowRt.sizeDelta = new Vector2(cardW + 14f, cardH + 14f);
            }
            if (slot.BorderRt != null)
            {
                slot.BorderRt.anchoredPosition = new Vector2(0f, cardH * 0.5f);
                slot.BorderRt.sizeDelta = new Vector2(cardW, cardH);
            }
            if (slot.FillRt != null)
            {
                slot.FillRt.anchoredPosition = new Vector2(0f, cardH * 0.5f);
                slot.FillRt.sizeDelta = new Vector2(cardW - BorderThickness * 2f, cardH - BorderThickness * 2f);
            }
            if (slot.TextRt != null)
            {
                slot.TextRt.anchoredPosition = new Vector2(0f, cardH * 0.5f);
                slot.TextRt.sizeDelta = new Vector2(textW, textH + 8f);
            }
            if (slot.TailOuterRt != null)
                slot.TailOuterRt.anchoredPosition = new Vector2(0f, 3f);
            if (slot.TailInnerRt != null)
                slot.TailInnerRt.anchoredPosition = new Vector2(0f, 5.5f);
            if (slot.BadgeRt != null)
                slot.BadgeRt.anchoredPosition = new Vector2(cardW * 0.5f - 6f, cardH - 3f);
        }

        private static void CenterRect(RectTransform rt)
        {
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
        }

        private static Color MoodBorderColor(TsundereMood mood)
        {
            switch (mood)
            {
                case TsundereMood.ProudTsun: return new Color(1.00f, 0.42f, 0.66f, 0.98f);
                case TsundereMood.PoutTurnAway: return new Color(0.84f, 0.44f, 1.00f, 0.98f);
                case TsundereMood.JealousTantrum: return new Color(1.00f, 0.22f, 0.34f, 1.00f);
                case TsundereMood.FlusteredBlush: return new Color(1.00f, 0.49f, 0.64f, 0.98f);
                case TsundereMood.SecretDere: return new Color(1.00f, 0.72f, 0.56f, 0.98f);
                default: return new Color(1.00f, 0.42f, 0.66f, 0.98f);
            }
        }

        private static Color MoodFillColor(TsundereMood mood)
        {
            switch (mood)
            {
                case TsundereMood.JealousTantrum: return new Color(0.16f, 0.03f, 0.07f, 0.93f);
                case TsundereMood.FlusteredBlush: return new Color(0.15f, 0.05f, 0.10f, 0.92f);
                case TsundereMood.SecretDere: return new Color(0.14f, 0.06f, 0.11f, 0.91f);
                default: return new Color(0.11f, 0.04f, 0.09f, 0.92f);
            }
        }

        // ------------------------------------------------------------------ Canvas & Font Setup

        private static void EnsureBuilt()
        {
            if (_canvasGo != null) return;
            try
            {
                var stray = GameObject.Find(CanvasName);
                if (stray != null) Object.Destroy(stray);

                _canvasGo = new GameObject(CanvasName);
                Object.DontDestroyOnLoad(_canvasGo);
                _canvasGo.hideFlags = HideFlags.HideAndDontSave;

                var canvas = _canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 48;

                var scaler = _canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;

                _canvasRt = _canvasGo.GetComponent<RectTransform>();
                RefreshFontIfNeeded();
            }
            catch (Exception e)
            {
                ForgeLog.WarnOnce("tsun.hud.build", "[TsundereSpeechHud] Canvas build failed: " + e.Message);
            }
        }

        private static void RefreshFontIfNeeded()
        {
            string lang = TsundereLines.IsRussianLocale() ? "ru" : "en";
            if (_font != null && string.Equals(_fontLang, lang, StringComparison.Ordinal)) return;

            var next = FindFontForLocale(lang);
            _fontLang = lang;
            if (next != null)
            {
                _font = next;
                for (int i = 0; i < Active.Count; i++)
                {
                    var b = Active[i];
                    if (b.Text != null)
                        ApplySlotAppearance(b);
                }
            }
        }

        private static TMP_FontAsset FindFontForLocale(string lang)
        {
            string probe = string.Equals(lang, "ru", StringComparison.Ordinal) ? "ПриветБакЦунде" : "Az";
            TMP_FontAsset best = null;
            int bestScore = int.MinValue;
            var seen = new HashSet<IntPtr>();

            try
            {
                foreach (var tmp in Object.FindObjectsOfType<TextMeshProUGUI>())
                {
                    if (tmp == null) continue;
                    if (_canvasGo != null && tmp.transform.IsChildOf(_canvasGo.transform)) continue;
                    var f = tmp.font;
                    if (f == null || !seen.Add(f.Pointer)) continue;
                    int sc = ScoreFont(f, probe, true);
                    if (sc > bestScore) { bestScore = sc; best = f; }
                }
            }
            catch { }

            try
            {
                foreach (var f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                {
                    if (f == null || !seen.Add(f.Pointer)) continue;
                    int sc = ScoreFont(f, probe, false);
                    if (sc > bestScore) { bestScore = sc; best = f; }
                }
            }
            catch { }

            return best;
        }

        private static int ScoreFont(TMP_FontAsset f, string probe, bool fromLiveHud)
        {
            if (f == null) return int.MinValue;
            string n = f.name ?? "";
            int score = fromLiveHud ? 35 : 0;
            if (FontHasAll(f, probe, true)) score += 120;
            if (FontHasAll(f, probe, false)) score += 30;
            if (FontHasAll(f, "Az09", true)) score += 20;
            bool hasDash = false;
            try { hasDash = f.HasCharacter('\u2014', true, false); } catch { }
            if (hasDash) score += 12;
            if (n.IndexOf("Lexend", StringComparison.OrdinalIgnoreCase) >= 0) score += 28;
            else if (n.IndexOf("Mikado", StringComparison.OrdinalIgnoreCase) >= 0
                  || n.IndexOf("Nunito", StringComparison.OrdinalIgnoreCase) >= 0
                  || n.IndexOf("Noto", StringComparison.OrdinalIgnoreCase) >= 0) score += 18;
            if (n.IndexOf("Icon", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Emoji", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Sprite", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Symbol", StringComparison.OrdinalIgnoreCase) >= 0)
                score -= 90;
            return score;
        }

        private static bool FontHasAll(TMP_FontAsset f, string chars, bool searchFallbacks)
        {
            if (f == null || string.IsNullOrEmpty(chars)) return false;
            for (int i = 0; i < chars.Length; i++)
            {
                bool ok = false;
                try { ok = f.HasCharacter(chars[i], searchFallbacks, false); } catch { }
                if (!ok) return false;
            }
            return true;
        }

        private static string SanitizeForFont(TMP_FontAsset font, string text)
        {
            if (string.IsNullOrEmpty(text) || font == null) return text ?? "";
            StringBuilder sb = null;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch < 128)
                {
                    if (sb != null) sb.Append(ch);
                    continue;
                }
                bool ok = true;
                try { ok = font.HasCharacter(ch, true, false); } catch { ok = true; }
                if (ok)
                {
                    if (sb != null) sb.Append(ch);
                    continue;
                }
                if (sb == null)
                {
                    sb = new StringBuilder(text.Length);
                    sb.Append(text, 0, i);
                }
                switch (ch)
                {
                    case '\u2014':
                    case '\u2013':
                        sb.Append('-');
                        break;
                    case '\u2026':
                        sb.Append("...");
                        break;
                    case '\u2018':
                    case '\u2019':
                        sb.Append('\'');
                        break;
                    case '\u201C':
                    case '\u201D':
                    case '\u00AB':
                    case '\u00BB':
                        sb.Append('"');
                        break;
                    default:
                        sb.Append(ch);
                        break;
                }
            }
            return sb != null ? sb.ToString() : text;
        }

        // ------------------------------------------------------------------ Procedural Sprites

        private static Sprite GetCardSprite()
        {
            if (_cardSprite != null && _cardTex != null) return _cardSprite;
            const int W = 128, H = 64;
            var tex = MakeTex("TsundereHud_Card", W, H);
            var cols = new Color32[W * H];
            float halfW = (W - 2f) * 0.5f;
            float halfH = (H - 2f) * 0.5f;
            float r = 18f;

            for (int y = 0; y < H; y++)
            {
                float py = Mathf.Abs(y + 0.5f - H * 0.5f);
                for (int x = 0; x < W; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - W * 0.5f);
                    float d = SdRoundRect(px, py, halfW, halfH, r);
                    float a = Mathf.Clamp01(0.5f - d);
                    cols[y * W + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels32(cols);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(20f, 20f, 20f, 20f));
            RegisterSprite(sp, "TsundereHud_CardSprite");
            _cardTex = tex;
            _cardSprite = sp;
            return _cardSprite;
        }

        private static Sprite GetShadowSprite()
        {
            if (_shadowSprite != null && _shadowTex != null) return _shadowSprite;
            const int W = 128, H = 64;
            var tex = MakeTex("TsundereHud_Shadow", W, H);
            var cols = new Color32[W * H];
            float halfW = (W - 14f) * 0.5f;
            float halfH = (H - 14f) * 0.5f;
            float r = 20f;

            for (int y = 0; y < H; y++)
            {
                float py = Mathf.Abs(y + 0.5f - H * 0.5f);
                for (int x = 0; x < W; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - W * 0.5f);
                    float d = SdRoundRect(px, py, halfW, halfH, r);
                    float a = d <= 0f ? 1f : Mathf.Clamp01(1f - d / 6.5f);
                    a = a * a;
                    cols[y * W + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels32(cols);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(28f, 28f, 28f, 28f));
            RegisterSprite(sp, "TsundereHud_ShadowSprite");
            _shadowTex = tex;
            _shadowSprite = sp;
            return _shadowSprite;
        }

        private static Sprite GetTailSprite()
        {
            if (_tailSprite != null && _tailTex != null) return _tailSprite;
            const int W = 36, H = 24;
            var tex = MakeTex("TsundereHud_Tail", W, H);
            var cols = new Color32[W * H];

            // Downward triangle: base at top (y = H - 1), tip at bottom center (x = W/2, y = 2)
            Vector2 p0 = new Vector2(2f, H);
            Vector2 p1 = new Vector2(W - 2f, H);
            Vector2 p2 = new Vector2(W * 0.5f, 2.5f);

            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    float d = SdTriangle(new Vector2(x + 0.5f, y + 0.5f), p0, p1, p2) - 1.2f;
                    float a = Mathf.Clamp01(0.5f - d);
                    cols[y * W + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels32(cols);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 1f), 100f);
            RegisterSprite(sp, "TsundereHud_TailSprite");
            _tailTex = tex;
            _tailSprite = sp;
            return _tailSprite;
        }

        private static Sprite GetBadgeSprite(TsundereMood mood)
        {
            if (BadgeSprites.TryGetValue(mood, out var sp) && sp != null) return sp;

            const int S = 64;
            var tex = MakeTex("TsundereHud_Badge_" + mood, S, S);
            var cols = new Color32[S * S];

            for (int y = 0; y < S; y++)
            {
                float ny = (y + 0.5f) / S * 2f - 1f;
                for (int x = 0; x < S; x++)
                {
                    float nx = (x + 0.5f) / S * 2f - 1f;
                    cols[y * S + x] = EvalMoodBadgePixel(mood, nx, ny);
                }
            }

            tex.SetPixels32(cols);
            tex.Apply(false, true);
            sp = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            RegisterSprite(sp, "TsundereHud_BadgeSprite_" + mood);
            BadgeTexes.Add(tex);
            BadgeSprites[mood] = sp;
            return sp;
        }

        private static Color EvalMoodBadgePixel(TsundereMood mood, float nx, float ny)
        {
            switch (mood)
            {
                case TsundereMood.JealousTantrum:
                    return EvalAngerMark(nx, ny, new Color(1f, 0.20f, 0.30f, 1f), new Color(1f, 0.90f, 0.92f, 1f));
                case TsundereMood.PoutTurnAway:
                    return EvalAngerMark(nx * 0.94f - ny * 0.24f, ny * 0.94f + nx * 0.24f,
                        new Color(0.84f, 0.38f, 1f, 1f), new Color(0.98f, 0.88f, 1f, 1f));
                case TsundereMood.FlusteredBlush:
                    return EvalBlushLines(nx, ny);
                case TsundereMood.SecretDere:
                    return EvalTwinHeart(nx, ny);
                case TsundereMood.ProudTsun:
                default:
                    return EvalRibbonSpark(nx, ny);
            }
        }

        private static Color EvalAngerMark(float nx, float ny, Color mainCol, Color coreCol)
        {
            // 4 crisp quarter-circle anime anger veins strictly inside [..0.64] (zero outer-arc bleed)
            float ax = Mathf.Abs(nx);
            float ay = Mathf.Abs(ny);
            Vector2 c = new Vector2(0.64f, 0.64f);
            float arcDist = Mathf.Abs(Vector2.Distance(new Vector2(ax, ay), c) - 0.44f);
            float trim = Mathf.Max(Mathf.Max(ax - 0.64f, ay - 0.64f), 0.12f - Mathf.Max(ax, ay));
            float d = Mathf.Max(arcDist, trim) - 0.068f;

            return StrokeWithOutline(d, mainCol, coreCol, new Color(0.18f, 0.02f, 0.06f, 0.96f));
        }

        private static Color EvalBlushLines(float nx, float ny)
        {
            // Soft rosy pill backing + 3 crisp diagonal anime blush strokes ///
            float bgDist = SdEllipse(nx, ny, 0.86f, 0.64f);
            float bgA = Mathf.Clamp01((-bgDist) * 8f) * 0.84f;
            Color bg = new Color(1f, 0.46f, 0.64f, bgA);

            float d = 10f;
            float[] offsets = { -0.34f, 0.0f, 0.34f };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector2 a = new Vector2(offsets[i] - 0.16f, -0.34f);
                Vector2 b = new Vector2(offsets[i] + 0.16f, 0.34f);
                float seg = SdSegment(new Vector2(nx, ny), a, b) - 0.065f;
                if (seg < d) d = seg;
            }

            Color stroke = StrokeWithOutline(d, new Color(1f, 0.24f, 0.48f, 1f), new Color(1f, 0.84f, 0.90f, 1f), new Color(0.46f, 0.05f, 0.20f, 0.92f));
            return BlendOver(bg, stroke);
        }

        private static Color EvalTwinHeart(float nx, float ny)
        {
            // Vibrant rose-pink twin hearts + crisp golden sparkle above left lobe
            float h1 = SdHeart((nx + 0.14f) * 1.15f, (ny + 0.10f) * 1.15f) / 1.15f;
            float h2 = SdHeart((nx - 0.44f) * 2.10f, (ny - 0.34f) * 2.10f) / 2.10f;
            float sp = SdFourStar(nx + 0.56f, ny - 0.52f, 0.24f);
            float d = Mathf.Min(h1, h2);

            Color hearts = StrokeWithOutline(d, new Color(1f, 0.34f, 0.58f, 1f), new Color(1f, 0.76f, 0.84f, 1f), new Color(0.28f, 0.04f, 0.12f, 0.96f));
            float spA = Mathf.Clamp01(0.5f - sp * 18f);
            Color spark = new Color(1f, 0.94f, 0.72f, spA);
            return BlendOver(hearts, spark);
        }

        private static Color EvalRibbonSpark(float nx, float ny)
        {
            // Cute 4-point anime crown/ribbon spark with warm gold-pink center
            float s1 = SdFourStar(nx, ny, 0.78f);
            Color main = StrokeWithOutline(s1, new Color(1f, 0.48f, 0.76f, 1f), new Color(1f, 0.96f, 0.86f, 1f), new Color(0.24f, 0.04f, 0.14f, 0.95f));
            float s2 = SdFourStar(nx - 0.48f, ny - 0.46f, 0.26f);
            float s2a = Mathf.Clamp01(0.5f - s2 * 16f);
            return BlendOver(main, new Color(1f, 0.90f, 0.65f, s2a));
        }

        private static Color StrokeWithOutline(float d, Color fill, Color core, Color outline)
        {
            float fillA = Mathf.Clamp01(0.5f - d * 20f);
            float outA = Mathf.Clamp01(0.5f - (d - 0.075f) * 20f);
            if (outA <= 0.001f) return new Color(0f, 0f, 0f, 0f);
            float coreMix = Mathf.Clamp01((-d - 0.015f) * 14f);
            Color inner = Color.Lerp(fill, core, coreMix);
            Color res = Color.Lerp(outline, inner, fillA);
            res.a = outA;
            return res;
        }

        private static Color BlendOver(Color dst, Color src)
        {
            float a = src.a + dst.a * (1f - src.a);
            if (a <= 0.001f) return new Color(0f, 0f, 0f, 0f);
            float r = (src.r * src.a + dst.r * dst.a * (1f - src.a)) / a;
            float g = (src.g * src.a + dst.g * dst.a * (1f - src.a)) / a;
            float b = (src.b * src.a + dst.b * dst.a * (1f - src.a)) / a;
            return new Color(r, g, b, a);
        }

        private static float SdRoundRect(float px, float py, float hw, float hh, float r)
        {
            float qx = px - (hw - r);
            float qy = py - (hh - r);
            float ox = Mathf.Max(qx, 0f);
            float oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float SdTriangle(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
        {
            Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
            Vector2 v0 = p - p0, v1 = p - p1, v2 = p - p2;
            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d0 = new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x));
            Vector2 d1 = new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x));
            Vector2 d2 = new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x));
            Vector2 d = Vector2.Min(Vector2.Min(d0, d1), d2);
            return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
        }

        private static float SdEllipse(float x, float y, float rx, float ry)
        {
            float px = x / rx, py = y / ry;
            return (Mathf.Sqrt(px * px + py * py) - 1f) * Mathf.Min(rx, ry);
        }

        private static float SdSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude;
        }

        private static float SdHeart(float x, float y)
        {
            float ax = Mathf.Abs(x);
            float py = y + 0.55f;
            if (py + ax > 1f)
            {
                float dx = ax - 0.25f;
                float dy = py - 0.75f;
                return Mathf.Sqrt(dx * dx + dy * dy) - 0.353553f;
            }
            float d1x = ax, d1y = py - 1f;
            float m = 0.5f * Mathf.Max(ax + py, 0f);
            float d2x = ax - m, d2y = py - m;
            float d1 = d1x * d1x + d1y * d1y;
            float d2 = d2x * d2x + d2y * d2y;
            return Mathf.Sqrt(Mathf.Min(d1, d2)) * Mathf.Sign(ax - py);
        }

        private static float SdFourStar(float x, float y, float r)
        {
            float ax = Mathf.Abs(x);
            float ay = Mathf.Abs(y);
            float w = 0.28f * r;
            float dH = (ax / r + ay / w - 1f) * w;
            float dV = (ay / r + ax / w - 1f) * w;
            return Mathf.Min(dH, dV);
        }

        private static Texture2D MakeTex(string name, int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            Object.DontDestroyOnLoad(tex);
            return tex;
        }

        private static void RegisterSprite(Sprite sp, string name)
        {
            sp.name = name;
            sp.hideFlags = HideFlags.HideAndDontSave;
            Object.DontDestroyOnLoad(sp);
        }
    }
}
