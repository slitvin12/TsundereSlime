using System;
using System.Collections.Generic;

namespace TsundereSlime
{
    public static class TsundereElevenVoicePack
    {
        // Sheet RU-1 (Mila Svetlova)
        public const string IdRuStare = "snd_el_ru_stare";
        public const string IdRuBlush = "snd_el_ru_blush";
        public const string IdRuCuberry = "snd_el_ru_cuberry";

        // Sheet RU-2 (Mila Svetlova)
        public const string IdRuDereGift = "snd_el_ru_dere_gift";
        public const string IdRuJealous = "snd_el_ru_jealous";
        public const string IdRuDereCare = "snd_el_ru_dere_care";

        // Sheet RU-3 (Mila Svetlova)
        public const string IdRuVacCapture = "snd_el_ru_vac_capture";
        public const string IdRuVacSelect = "snd_el_ru_vac_select";
        public const string IdRuVacShake = "snd_el_ru_vac_shake";

        // Sheet RU-4 (Mila Svetlova)
        public const string IdRuJetpack = "snd_el_ru_jetpack";
        public const string IdRuWalkaway = "snd_el_ru_walkaway";
        public const string IdRuQuestJealous = "snd_el_ru_quest_jealous";

        // Sheet JP-1 (Irohauta)
        public const string IdJpBaka = "snd_el_jp_baka";
        public const string IdJpStare = "snd_el_jp_stare";
        public const string IdJpCuberry = "snd_el_jp_cuberry";

        // Sheet JP-2 (Sumomo)
        public const string IdJpVac = "snd_el_jp_vac";
        public const string IdJpDere = "snd_el_jp_dere";
        public const string IdJpMatte = "snd_el_jp_matte";

        // Sheet JP-3 (Irohauta)
        public const string IdJpJealous = "snd_el_jp_jealous";
        public const string IdJpOhayo = "snd_el_jp_ohayo";
        public const string IdJpGiggle = "snd_el_jp_giggle";

        // Wave A skit sheet JPN (Irohauta)
        public const string IdJpNewOjou = "snd_el_jp_new_ojou";
        public const string IdJpNewCopter = "snd_el_jp_new_copter";
        public const string IdJpNewMahou = "snd_el_jp_new_mahou";
        public const string IdJpNewTimestop = "snd_el_jp_new_timestop";

        // Wave A skit sheet RUN (Mila Svetlova)
        public const string IdRuNewNuke = "snd_el_ru_new_nuke";
        public const string IdRuNewPolice = "snd_el_ru_new_police";
        public const string IdRuNewRain = "snd_el_ru_new_rain";
        public const string IdRuNewDj = "snd_el_ru_new_dj";

        // Skit act styles 32..45 are added to TsundereActStyle in Wave B; numeric casts compile today
        private const TsundereActStyle ActZaWarudoStop = (TsundereActStyle)33;
        private const TsundereActStyle ActNuclearButton = (TsundereActStyle)35;
        private const TsundereActStyle ActEmergencySiren = (TsundereActStyle)36;
        private const TsundereActStyle ActFairyWingsFly = (TsundereActStyle)38;
        private const TsundereActStyle ActBoomboxSquat = (TsundereActStyle)40;
        private const TsundereActStyle ActRaincloudStorm = (TsundereActStyle)41;
        private const TsundereActStyle ActRoyalCrownOjou = (TsundereActStyle)42;
        private const TsundereActStyle ActHelicopterSpin = (TsundereActStyle)43;

        private static readonly object Sync = new object();
        private static readonly Random Rng = new Random();

        private static readonly List<TsundereSoundEntry> AllEntries = BuildEntries();
        private static readonly string[] AllIds = BuildIds(AllEntries, japaneseOnly: false);
        private static readonly string[] JpIds = BuildIds(AllEntries, japaneseOnly: true);

        private static readonly Dictionary<TsundereTrigger, Queue<string>> TriggerHistory =
            new Dictionary<TsundereTrigger, Queue<string>>();
        private static readonly Dictionary<TsundereInventoryTrigger, Queue<string>> InventoryHistory =
            new Dictionary<TsundereInventoryTrigger, Queue<string>>();
        private static readonly Queue<string> GlobalHistory = new Queue<string>();
        private static readonly Queue<string> RandomAllHistory = new Queue<string>();
        private static readonly Queue<string> RandomJpHistory = new Queue<string>();

        private const int MaxGlobalHistory = 6;

        public static IReadOnlyList<TsundereSoundEntry> Entries => AllEntries;

        public static string PickForTrigger(TsundereTrigger trigger, bool allowJapanese = true, bool allowRussian = true)
        {
            if (!allowJapanese && !allowRussian)
                return null;

            string[] ruPool;
            string[] jpPool;
            GetTriggerPools(trigger, out ruPool, out jpPool);

            List<string> candidates = BuildLanguageFilteredPool(
                allowRussian ? ruPool : null,
                allowJapanese ? jpPool : null);

            if (candidates == null || candidates.Count == 0)
                return null;

            lock (Sync)
            {
                if (!TriggerHistory.TryGetValue(trigger, out var localHist))
                {
                    localHist = new Queue<string>();
                    TriggerHistory[trigger] = localHist;
                }

                string chosen = PickAvoidingRecent(candidates, localHist, GlobalHistory);
                int maxLocal = Math.Max(1, candidates.Count - 1);
                PushHistory(localHist, chosen, maxLocal);
                PushHistory(GlobalHistory, chosen, MaxGlobalHistory);
                return chosen;
            }
        }

        public static string PickForInventory(TsundereInventoryTrigger trigger)
        {
            bool allowJp = TsundereConfig.AllowElevenJapanese;
            bool allowRu = TsundereConfig.AllowElevenRussian;
            if (!allowJp && !allowRu)
                return null;

            string[] ruPool;
            string[] jpPool;
            GetInventoryPools(trigger, out ruPool, out jpPool);

            List<string> candidates = BuildLanguageFilteredPool(
                allowRu ? ruPool : null,
                allowJp ? jpPool : null);

            if (candidates == null || candidates.Count == 0)
                return null;

            lock (Sync)
            {
                if (!InventoryHistory.TryGetValue(trigger, out var localHist))
                {
                    localHist = new Queue<string>();
                    InventoryHistory[trigger] = localHist;
                }

                string chosen = PickAvoidingRecent(candidates, localHist, GlobalHistory);
                int maxLocal = Math.Max(1, candidates.Count - 1);
                PushHistory(localHist, chosen, maxLocal);
                PushHistory(GlobalHistory, chosen, MaxGlobalHistory);
                return chosen;
            }
        }

        public static string PickRandomVoiceover(bool japaneseOnly = false)
        {
            string[] pool = japaneseOnly ? JpIds : AllIds;
            if (pool == null || pool.Length == 0)
                return null;

            lock (Sync)
            {
                Queue<string> hist = japaneseOnly ? RandomJpHistory : RandomAllHistory;
                int maxHist = Math.Min(Math.Max(1, pool.Length / 2), 10);

                var fresh = new List<string>(pool.Length);
                var fallback = new List<string>(pool.Length);
                for (int i = 0; i < pool.Length; i++)
                {
                    string id = pool[i];
                    bool inHist = QueueContains(hist, id);
                    bool inGlobal = QueueContains(GlobalHistory, id);
                    if (!inHist && !inGlobal)
                        fresh.Add(id);
                    else if (!inHist)
                        fallback.Add(id);
                }

                string chosen;
                if (fresh.Count > 0)
                    chosen = fresh[Rng.Next(fresh.Count)];
                else if (fallback.Count > 0)
                    chosen = fallback[Rng.Next(fallback.Count)];
                else
                    chosen = pool[Rng.Next(pool.Length)];

                PushHistory(hist, chosen, maxHist);
                PushHistory(GlobalHistory, chosen, MaxGlobalHistory);
                return chosen;
            }
        }

        private static void GetTriggerPools(TsundereTrigger trigger, out string[] ruPool, out string[] jpPool)
        {
            switch (trigger)
            {
                case TsundereTrigger.StareClose:
                    ruPool = new[] { IdRuStare, IdRuBlush };
                    jpPool = new[] { IdJpStare, IdJpBaka };
                    return;

                case TsundereTrigger.StareEatRefuse:
                    ruPool = new[] { IdRuBlush, IdRuStare };
                    jpPool = new[] { IdJpStare, IdJpBaka };
                    return;

                case TsundereTrigger.WalkAway:
                    ruPool = new[] { IdRuWalkaway, IdRuNewRain };
                    jpPool = new[] { IdJpMatte };
                    return;

                case TsundereTrigger.FedNormal:
                    ruPool = new[] { IdRuDereGift, IdRuBlush };
                    jpPool = new[] { IdJpGiggle, IdJpBaka };
                    return;

                case TsundereTrigger.FedFavorite:
                    ruPool = new[] { IdRuCuberry };
                    jpPool = new[] { IdJpCuberry };
                    return;

                case TsundereTrigger.Hungry:
                    ruPool = new[] { IdRuNewNuke, IdRuJealous, IdRuStare };
                    jpPool = new[] { IdJpBaka, IdJpJealous };
                    return;

                case TsundereTrigger.VacTug:
                    ruPool = new[] { IdRuVacCapture };
                    jpPool = new[] { IdJpVac };
                    return;

                case TsundereTrigger.WaterSpray:
                    ruPool = new[] { IdRuBlush };
                    jpPool = new[] { IdJpStare };
                    return;

                case TsundereTrigger.JealousNearby:
                    ruPool = new[] { IdRuJealous };
                    jpPool = new[] { IdJpJealous };
                    return;

                case TsundereTrigger.ToyGift:
                    ruPool = new[] { IdRuDereGift, IdRuBlush };
                    jpPool = new[] { IdJpGiggle, IdJpBaka, IdJpNewMahou };
                    return;

                case TsundereTrigger.DereGift:
                    ruPool = new[] { IdRuDereGift };
                    jpPool = new[] { IdJpDere, IdJpGiggle };
                    return;

                case TsundereTrigger.HighTrustDere:
                    ruPool = new[] { IdRuDereCare };
                    jpPool = new[] { IdJpDere, IdJpGiggle, IdJpNewMahou };
                    return;

                case TsundereTrigger.BeatrixSprint:
                    ruPool = new[] { IdRuWalkaway };
                    jpPool = new[] { IdJpMatte };
                    return;

                case TsundereTrigger.BeatrixJump:
                    ruPool = new[] { IdRuStare, IdRuBlush, IdRuNewDj };
                    jpPool = new[] { IdJpBaka, IdJpGiggle };
                    return;

                case TsundereTrigger.BeatrixJetpack:
                    ruPool = new[] { IdRuJetpack };
                    jpPool = new[] { IdJpBaka, IdJpNewCopter };
                    return;

                case TsundereTrigger.BeatrixSneak:
                    ruPool = new[] { IdRuStare };
                    jpPool = new[] { IdJpStare, IdJpNewTimestop };
                    return;

                case TsundereTrigger.BeatrixSpin:
                    ruPool = new[] { IdRuBlush };
                    jpPool = new[] { IdJpStare };
                    return;

                case TsundereTrigger.BeatrixPulse:
                    ruPool = new[] { IdRuVacCapture, IdRuStare };
                    jpPool = new[] { IdJpVac, IdJpBaka };
                    return;

                case TsundereTrigger.BeatrixAfk:
                    ruPool = new[] { IdRuStare, IdRuNewPolice };
                    jpPool = new[] { IdJpGiggle, IdJpNewTimestop };
                    return;

                case TsundereTrigger.BeatrixWakeUp:
                    ruPool = new[] { IdRuWalkaway, IdRuStare };
                    jpPool = new[] { IdJpOhayo };
                    return;

                case TsundereTrigger.BeatrixHurt:
                    ruPool = new[] { IdRuDereCare };
                    jpPool = new[] { IdJpDere };
                    return;

                case TsundereTrigger.BeatrixArrive:
                    ruPool = new[] { IdRuStare };
                    jpPool = new[] { IdJpGiggle, IdJpOhayo, IdJpNewOjou };
                    return;

                case TsundereTrigger.Idle:
                    ruPool = new[] { IdRuStare, IdRuBlush, IdRuNewDj };
                    jpPool = new[] { IdJpBaka, IdJpGiggle, IdJpNewOjou };
                    return;

                case TsundereTrigger.InvCaptured:
                    ruPool = new[] { IdRuVacCapture };
                    jpPool = new[] { IdJpVac };
                    return;

                case TsundereTrigger.InvSelected:
                    ruPool = new[] { IdRuVacSelect };
                    jpPool = new[] { IdJpGiggle, IdJpBaka };
                    return;

                case TsundereTrigger.InvScrolledPast:
                    ruPool = new[] { IdRuWalkaway, IdRuNewPolice };
                    jpPool = new[] { IdJpMatte };
                    return;

                case TsundereTrigger.InvCrowded:
                    ruPool = new[] { IdRuVacCapture, IdRuBlush };
                    jpPool = new[] { IdJpVac, IdJpStare };
                    return;

                case TsundereTrigger.InvRivalNeighbor:
                    ruPool = new[] { IdRuJealous };
                    jpPool = new[] { IdJpJealous };
                    return;

                case TsundereTrigger.InvShaken:
                    ruPool = new[] { IdRuVacShake };
                    jpPool = new[] { IdJpVac, IdJpNewCopter };
                    return;

                case TsundereTrigger.InvFiredOut:
                    ruPool = new[] { IdRuVacSelect };
                    jpPool = new[] { IdJpBaka };
                    return;

                case TsundereTrigger.InvPocketIdle:
                    ruPool = new[] { IdRuDereCare };
                    jpPool = new[] { IdJpDere, IdJpGiggle };
                    return;

                case TsundereTrigger.QuestCallInterrupt:
                    ruPool = new[] { IdRuQuestJealous };
                    jpPool = new[] { IdJpJealous };
                    return;

                default:
                    ruPool = null;
                    jpPool = null;
                    return;
            }
        }

        private static void GetInventoryPools(TsundereInventoryTrigger trigger, out string[] ruPool, out string[] jpPool)
        {
            switch (trigger)
            {
                case TsundereInventoryTrigger.Captured:
                    ruPool = new[] { IdRuVacCapture };
                    jpPool = new[] { IdJpVac };
                    return;

                case TsundereInventoryTrigger.SlotSelected:
                    ruPool = new[] { IdRuVacSelect };
                    jpPool = new[] { IdJpGiggle, IdJpBaka };
                    return;

                case TsundereInventoryTrigger.ScrolledPast:
                    ruPool = new[] { IdRuWalkaway, IdRuNewPolice };
                    jpPool = new[] { IdJpMatte, IdJpBaka };
                    return;

                case TsundereInventoryTrigger.Overcrowded:
                    ruPool = new[] { IdRuVacCapture, IdRuBlush };
                    jpPool = new[] { IdJpVac, IdJpStare };
                    return;

                case TsundereInventoryTrigger.RivalNeighbor:
                    ruPool = new[] { IdRuJealous };
                    jpPool = new[] { IdJpJealous };
                    return;

                case TsundereInventoryTrigger.ShakenSprintJetpack:
                    ruPool = new[] { IdRuVacShake, IdRuJetpack };
                    jpPool = new[] { IdJpVac, IdJpNewCopter };
                    return;

                case TsundereInventoryTrigger.FiredOut:
                    ruPool = new[] { IdRuVacSelect };
                    jpPool = new[] { IdJpBaka };
                    return;

                case TsundereInventoryTrigger.PocketIdle:
                    ruPool = new[] { IdRuDereCare };
                    jpPool = new[] { IdJpDere, IdJpGiggle };
                    return;

                case TsundereInventoryTrigger.QuestCallJealous:
                    ruPool = new[] { IdRuQuestJealous };
                    jpPool = new[] { IdJpJealous };
                    return;

                default:
                    ruPool = null;
                    jpPool = null;
                    return;
            }
        }

        private static List<string> BuildLanguageFilteredPool(string[] ruPool, string[] jpPool)
        {
            int cap = (ruPool != null ? ruPool.Length : 0) + (jpPool != null ? jpPool.Length : 0);
            if (cap == 0)
                return null;

            var list = new List<string>(cap);
            if (ruPool != null)
            {
                for (int i = 0; i < ruPool.Length; i++)
                {
                    if (!string.IsNullOrEmpty(ruPool[i]))
                        list.Add(ruPool[i]);
                }
            }
            if (jpPool != null)
            {
                for (int i = 0; i < jpPool.Length; i++)
                {
                    if (!string.IsNullOrEmpty(jpPool[i]))
                        list.Add(jpPool[i]);
                }
            }
            return list;
        }

        private static string PickAvoidingRecent(List<string> candidates, Queue<string> localHist, Queue<string> globalHist)
        {
            if (candidates.Count == 1)
                return candidates[0];

            var freshBoth = new List<string>(candidates.Count);
            var freshLocal = new List<string>(candidates.Count);

            for (int i = 0; i < candidates.Count; i++)
            {
                string id = candidates[i];
                bool inLocal = QueueContains(localHist, id);
                bool inGlobal = QueueContains(globalHist, id);
                if (!inLocal && !inGlobal)
                    freshBoth.Add(id);
                else if (!inLocal)
                    freshLocal.Add(id);
            }

            if (freshBoth.Count > 0)
                return freshBoth[Rng.Next(freshBoth.Count)];
            if (freshLocal.Count > 0)
                return freshLocal[Rng.Next(freshLocal.Count)];
            return candidates[Rng.Next(candidates.Count)];
        }

        private static bool QueueContains(Queue<string> queue, string id)
        {
            if (queue == null || string.IsNullOrEmpty(id))
                return false;
            foreach (string item in queue)
            {
                if (string.Equals(item, id, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void PushHistory(Queue<string> queue, string id, int maxCount)
        {
            if (queue == null || maxCount <= 0 || string.IsNullOrEmpty(id))
                return;

            if (QueueContains(queue, id))
            {
                int n = queue.Count;
                for (int i = 0; i < n; i++)
                {
                    string cur = queue.Dequeue();
                    if (!string.Equals(cur, id, StringComparison.OrdinalIgnoreCase))
                        queue.Enqueue(cur);
                }
            }

            queue.Enqueue(id);
            while (queue.Count > maxCount)
                queue.Dequeue();
        }

        private static string[] BuildIds(List<TsundereSoundEntry> entries, bool japaneseOnly)
        {
            var list = new List<string>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e == null || string.IsNullOrEmpty(e.Id))
                    continue;
                if (japaneseOnly && e.Id.IndexOf("_jp_", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                list.Add(e.Id);
            }
            return list.ToArray();
        }

        private static TsundereSoundEntry Make(
            string id,
            TsundereActStyle act,
            TsundereFaceExpr face,
            TsundereEmoteKind emote,
            float volume,
            float estDuration,
            string captionRu,
            string captionEn)
        {
            return new TsundereSoundEntry
            {
                Id = id,
                Category = TsundereSoundCategory.AnimeReaction,
                Act = act,
                Face = face,
                Emote = emote,
                Volume = volume,
                EstDuration = estDuration,
                CaptionRu = captionRu,
                CaptionEn = captionEn
            };
        }

        private static List<TsundereSoundEntry> BuildEntries()
        {
            return new List<TsundereSoundEntry>(29)
            {
                // --- Russian Anime Tsundere Voiceovers (12 clips, Mila Svetlova / eleven_v4) ---
                Make(IdRuStare, TsundereActStyle.TalkBounce, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein,
                    0.92f, 5.71f,
                    "Ч-чего уставилась, Беатрикс?! Вовсе я не для тебя бантики поправляла, бака!",
                    "Wh-what are you staring at, Beatrix?! I didn't fix my ribbons for you, baka!"),

                Make(IdRuBlush, TsundereActStyle.YameteShiver, TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop,
                    0.92f, 5.13f,
                    "Хватит пялиться! Я НЕ краснею - это просто закат на Радужных Полях!",
                    "Stop staring! I am NOT blushing - that is just the sunset on Rainbow Fields!"),

                Make(IdRuCuberry, TsundereActStyle.IdolTsunDance, TsundereFaceExpr.Elated, TsundereEmoteKind.FloatingHearts,
                    0.92f, 5.79f,
                    "Кубничка?! Кхм... Ну ладно уж, съем, ТОЛЬКО чтобы не пропала!",
                    "A Cuberry?! Ahem... Fine, I will eat it ONLY so it does not go to waste!"),

                Make(IdRuDereGift, TsundereActStyle.TalkBounce, TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts,
                    0.92f, 5.28f,
                    "Э-эй, держи плорт! Он просто лишний валялся, не вздумай радоваться!",
                    "H-hey, take this plort! It was just lying around, don't get excited!"),

                Make(IdRuJealous, TsundereActStyle.MorningAlarmTantrum, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein,
                    0.92f, 5.40f,
                    "Ах вот как?! Значит, ЭТОМУ розовому обжоре ты носишь фрукты первому?! Хмпф!",
                    "Oh, really?! So THAT pink glutton gets fruit before me?! Hmph!"),

                Make(IdRuDereCare, TsundereActStyle.SaxophoneRomance, TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts,
                    0.92f, 6.07f,
                    "Слушай, Беатрикс... осторожнее там у тарров, ладно? Кто мне иначе кубничку носить будет?!",
                    "Listen, Beatrix... be careful around Tarrs, okay? Who else will bring me Cuberries?!"),

                Make(IdRuVacCapture, TsundereActStyle.PanicZhenshchina, TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop,
                    0.90f, 6.63f,
                    "Э-ЭЙ! Немедленно выпусти меня из своего вакпака! Тут темно и хвостики мнутся!",
                    "H-HEY! Let me out of your vacpack right now! It is dark and my twintails are squished!"),

                Make(IdRuVacSelect, TsundereActStyle.BatiaSwagger, TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein,
                    0.90f, 5.64f,
                    "Ого, выбрала мой слот? Только попробуй выстрелить мной в стену - укушу!",
                    "Ooh, picked my slot? Dare shoot me into a wall and I will bite you!"),

                Make(IdRuVacShake, TsundereActStyle.YameteShiver, TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop,
                    0.90f, 4.73f,
                    "А-а-а, Беатрикс, хватит трясти бак на бегу! Меня сейчас укачает!",
                    "A-a-ah, Beatrix, stop shaking the tank while running! I am getting dizzy!"),

                Make(IdRuJetpack, TsundereActStyle.MorningAlarmTantrum, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein,
                    0.92f, 5.59f,
                    "Эй, на джетпаке! А ну спускайся с небес - сверху на мои бантики смотреть запрещено!",
                    "Hey, on that jetpack! Get down from the sky - looking at my ribbons from above is forbidden!"),

                Make(IdRuWalkaway, TsundereActStyle.TalkBounce, TsundereFaceExpr.Cry, TsundereEmoteKind.SweatDrop,
                    0.92f, 5.06f,
                    "П-постой! Я еще не разрешала тебе уходить! ...Вернись, бака.",
                    "W-wait! I did not give you permission to leave yet! ...Come back, baka."),

                Make(IdRuQuestJealous, TsundereActStyle.MorningAlarmTantrum, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein,
                    0.92f, 4.82f,
                    "Опять тебе кто-то трезвонит по видеосвязи?! Скажи им, что ты ЗАНЯТА со мной!",
                    "Someone calling your holo-phone again?! Tell them you are BUSY with me!"),

                // --- Japanese Anime Tsundere Voiceovers (9 clips, Irohauta & Sumomo / eleven_v4) ---
                Make(IdJpBaka, TsundereActStyle.TalkBounce, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein,
                    0.92f, 4.88f,
                    "В-вовсе это не ради тебя! Даже не вздумай ошибиться на этот счет, бака!",
                    "I-it is not like I did it for you! Don't get the wrong idea, baka!"),

                Make(IdJpStare, TsundereActStyle.YameteShiver, TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop,
                    0.92f, 4.89f,
                    "Эй, хватит так пристально пялиться! Щеки красные только из-за заката!",
                    "Hey, stop staring so much! My face is only red because of the sunset!"),

                Make(IdJpCuberry, TsundereActStyle.IdolTsunDance, TsundereFaceExpr.Elated, TsundereEmoteKind.FloatingHearts,
                    0.92f, 6.76f,
                    "Ух ты, кубничка! Кхм... Н-нет же, я просто немного проголодалась!",
                    "Whoa, a Cuberry! Ahem... N-no way, I just happened to be hungry!"),

                Make(IdJpVac, TsundereActStyle.YameteShiver, TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop,
                    0.90f, 6.15f,
                    "Кья-я! Эй, Беатрикс, выпусти меня оттуда! Бантики совсем помнутся!",
                    "Kyaa! Hey Beatrix, let me out of there! My ribbons will get all crumpled!"),

                Make(IdJpDere, TsundereActStyle.SaxophoneRomance, TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts,
                    0.92f, 5.27f,
                    "Слушай, Беатрикс... смотри не поранись, ладно? Н-ничего! Забудь!",
                    "Hey, Beatrix... please don't get hurt, okay? N-never mind! Forget it!"),

                Make(IdJpMatte, TsundereActStyle.TalkBounce, TsundereFaceExpr.Angry, TsundereEmoteKind.SweatDrop,
                    0.92f, 4.09f,
                    "А ну постой! Я ведь еще не разрешала тебе уходить! Хмпф!",
                    "H-hey, wait up! I never said you were allowed to leave yet! Hmph!"),

                Make(IdJpJealous, TsundereActStyle.MorningAlarmTantrum, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein,
                    0.92f, 6.11f,
                    "Хм-м, значит с другими слаймами возишься? В-вовсе я не завидую!",
                    "Hmm, pampering other slimes again? I-it is not like I am jealous!"),

                Make(IdJpOhayo, TsundereActStyle.TalkBounce, TsundereFaceExpr.Happy, TsundereEmoteKind.MusicNotes,
                    0.92f, 5.53f,
                    "Охайо, Беатрикс! Ну сколько можно дрыхнуть, соня?!",
                    "Ohayou, Beatrix! Seriously, how long were you planning to sleep, sleepyhead?!"),

                Make(IdJpGiggle, TsundereActStyle.LaughGiggle, TsundereFaceExpr.Smug, TsundereEmoteKind.FloatingHearts,
                    0.92f, 6.36f,
                    "Фу-фу, ну до чего же ты безнадежный ранчер! Так и быть, составлю компанию!",
                    "Fufu, you really are a hopeless rancher! Fine, I will keep you company!"),

                // --- Wave A Skit Voiceovers: Japanese (4 clips, Irohauta / eleven_v4) ---
                Make(IdJpNewOjou, ActRoyalCrownOjou, TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes,
                    0.92f, 7.52f,
                    "О-хо-хо-хо! Ты хоть понимаешь, с кем говоришь? Т-ты что, дурочка?! Знай свое место!",
                    "O-ho-ho-ho! Do you know who you are talking to? A-are you stupid?! Know your place!"),

                Make(IdJpNewCopter, ActHelicopterSpin, TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes,
                    0.92f, 5.97f,
                    "Хвостики-вертолет, на взлет!! В-вовсе это не круто, ясно тебе?!",
                    "Twintail Helicopter, lift off!! I-it is not like it is cool or anything!"),

                Make(IdJpNewMahou, ActFairyWingsFly, TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts,
                    0.92f, 5.88f,
                    "Цун-цун Волшебные Крылья!! Э-это вовсе не магия! Это просто крылышки!",
                    "Tsun-Tsun Magical Wings!! I-it is not magic! They are just wings, okay?!"),

                Make(IdJpNewTimestop, ActZaWarudoStop, TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein,
                    0.92f, 4.99f,
                    "Время, остановись! Хмф, теперь не сдвинешься, бака-ранчер!",
                    "Time, stop! Hmph, now you cannot move, baka-rancher!"),

                // --- Wave A Skit Voiceovers: Russian (4 clips, Mila Svetlova / eleven_v4) ---
                Make(IdRuNewNuke, ActNuclearButton, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein,
                    0.92f, 7.34f,
                    "Не дашь кубничку через три секунды - жму красную кнопку, бака! Три... два... ОДИН!",
                    "No Cuberry in three seconds and I press the red button, baka! Three... two... ONE!"),

                Make(IdRuNewPolice, ActEmergencySiren, TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein,
                    0.92f, 6.18f,
                    "Полиция стиля Оранжереи! Вы арестованы за нехватку внимания ко мне! Руки вверх, Беатрикс!",
                    "Conservatory Style Police! You are under arrest for not paying attention to me! Hands up, Beatrix!"),

                Make(IdRuNewRain, ActRaincloudStorm, TsundereFaceExpr.Cry, TsundereEmoteKind.SweatDrop,
                    0.92f, 7.45f,
                    "Ну и пусть надо мной грозовая туча... совсем забыла свою принцессу... Н-не плачу я! Это просто дождь!",
                    "Fine, let the storm cloud hang over me... you forgot your princess... I-I am not crying! It is just rain!"),

                Make(IdRuNewDj, ActBoomboxSquat, TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes,
                    0.92f, 6.53f,
                    "Диджей Цундере за пультом! Плорты вверх, врубаю турбо-бас! Танцуют все!",
                    "DJ Tsundere on the decks! Plorts up, dropping the turbo bass! Everybody dance!")
            };
        }
    }
}
