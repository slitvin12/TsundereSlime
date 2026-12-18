using System;
using System.Collections.Generic;

namespace TsundereSlime
{
    public enum TsundereSoundCategory
    {
        JpTalkBlip = 0,
        MinecraftEat = 1,
        QuestCall = 2,
        AnimeReaction = 3,
        AnimeSong = 4,
        MemeReaction = 5,
        MemeSong = 6
    }

    public enum TsundereActStyle
    {
        None = 0,
        TalkBounce = 1,
        MinecraftChomp = 2,
        IdolTsunDance = 3,
        PhonkDriftSpin = 4,
        ChekushkaFolkHop = 5,
        ElmoGodAscension = 6,
        JoJoMenacingPose = 7,
        EagleDiveScream = 8,
        PanicZhenshchina = 9,
        BobuliatsiiaChaos = 10,
        StealthNinjaSquat = 11,
        MorningAlarmTantrum = 12,
        SadViolinPuddle = 13,
        YameteShiver = 14,
        BatiaSwagger = 15,
        SaxophoneRomance = 16,
        LobotomyTwitch = 17,
        MarchParade = 18,
        LaughGiggle = 19,
        HairRuffleFix = 20,
        PickyFoodKick = 21,
        DazzledShield = 22,
        SleepyHeadNod = 23,
        CameraIdolPose = 24,
        AirplaneCrash = 25,
        ScooterDrift = 26,
        TankProbitie = 27,
        CaptainHelm = 28,
        GiantBonkHammer = 29,
        UfoAbduction = 30,
        AlarmClockKick = 31,
        MetalPipeDrop = 32,
        ZaWarudoStop = 33,
        TitanLightning = 34,
        NuclearButton = 35,
        EmergencySiren = 36,
        YippeeParty = 37,
        FairyWingsFly = 38,
        BabyPacifier = 39,
        BoomboxSquat = 40,
        RaincloudStorm = 41,
        RoyalCrownOjou = 42,
        HelicopterSpin = 43,
        AnvilCrush = 44,
        RadarHoloScan = 45
    }

    public sealed class TsundereSoundEntry
    {
        public string Id;
        public TsundereSoundCategory Category;
        public TsundereActStyle Act;
        public TsundereFaceExpr Face;
        public TsundereEmoteKind Emote;
        public float Volume;
        public float EstDuration;
        public string CaptionRu;
        public string CaptionEn;
    }

    public static class TsundereSoundCatalog
    {
        public const string IdMinecraftBurp = "snd_mc_burp";
        public const string IdNomNom = "snd_nom_nom";
        public const string IdQuestCallKill = "snd_quest_call_kill";
        public const string IdQuestCallHotline = "snd_quest_call_hotline";
        public const string IdTsunSong = "snd_tsun_song";
        public const string IdWakeup = "snd_anime_wakeup";
        public const string IdYahoo = "snd_anime_yahoo";
        public const string IdTuturu = "snd_anime_tuturu";
        public const string IdOhayo = "snd_anime_ohayo";
        public const string IdNyaa = "snd_anime_nyaa";
        public const string IdGirlVoice = "snd_anime_girl_voice";
        public const string IdYamete = "snd_anime_yamete";
        public const string IdAnimeAh = "snd_anime_ah";
        public const string IdSempai = "snd_anime_sempai";
        public const string IdJoJo = "snd_anime_jojo";
        public const string IdRomance = "snd_anime_romance";
        public const string IdAnimeAhExt = "snd_anime_ah_ext";
        public const string IdShturval = "snd_meme_shturval";
        public const string IdToySqueak = "snd_toy_squeak";

        private static readonly string[] MinecraftChompIds =
        {
            "snd_mc_eat_1",
            "snd_mc_eat_2",
            "snd_mc_eat_3"
        };

        private static readonly List<TsundereSoundEntry> Entries = BuildEntries();
        private static readonly Dictionary<string, TsundereSoundEntry> ById = BuildById(Entries);
        private static readonly Dictionary<TsundereSoundCategory, List<TsundereSoundEntry>> ByCategory = BuildByCategory(Entries);
        private static readonly List<TsundereSoundEntry> ElevenEntries = BuildElevenEntries(Entries);
        private static readonly Dictionary<TsundereSoundCategory, Queue<string>> RecentByCategory = new Dictionary<TsundereSoundCategory, Queue<string>>();
        private static readonly Queue<string> RecentWeighted = new Queue<string>();
        private static readonly Random Rng = new Random();

        private const int MaxWeightedHistory = 36;

        private static readonly HashSet<string> HarshOrAngryIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "snd_meme_da_zavali",
            "snd_meme_triada",
            "snd_dl_bliaiaiat",
            "snd_dl_ty_sho",
            "snd_meme_zhenshchina",
            "snd_meme_sania",
            "snd_meme_sosat_amerika",
            "snd_meme_goida",
            "snd_meme_punch",
            "snd_dl_pult_iaderki",
            "snd_dl_skachai_maks",
            "snd_meme_wrong_buzzer",
            "snd_meme_budilnik",
            "snd_meme_bomba_vzryv",
            "snd_el_ru_jealous",
            "snd_el_jp_jealous",
            "snd_el_ru_quest_jealous",
            "snd_el_ru_jetpack",
            "snd_el_ru_stare",
            "snd_el_jp_stare",
            "snd_el_jp_baka",
            "snd_el_ru_new_nuke",
            "snd_el_ru_new_police",
            "snd_el_jp_new_titan",
            "snd_el_jp_new_nuke",
            "snd_el_jp_new_police"
        };

        public static bool IsHarshOrAngry(TsundereSoundEntry item)
        {
            if (item == null)
                return false;
            if (item.Face == TsundereFaceExpr.Angry || item.Emote == TsundereEmoteKind.AngerVein)
                return true;
            return !string.IsNullOrEmpty(item.Id) && HarshOrAngryIds.Contains(item.Id);
        }

        public static IReadOnlyList<TsundereSoundEntry> All => Entries;

        public static TsundereSoundEntry Get(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            return ById.TryGetValue(id, out var entry) ? entry : null;
        }

        public static string PickMinecraftChompId(int stepIndex)
        {
            int idx = ((stepIndex % MinecraftChompIds.Length) + MinecraftChompIds.Length) % MinecraftChompIds.Length;
            return MinecraftChompIds[idx];
        }

        public static TsundereSoundEntry PickRandom(TsundereSoundCategory category, bool excludeAngry = false)
        {
            if (!ByCategory.TryGetValue(category, out var rawPool) || rawPool.Count == 0)
                return null;

            List<TsundereSoundEntry> pool = FilterByVoiceConfig(rawPool, excludeAngry);
            if (pool.Count == 0)
            {
                if (excludeAngry && category != TsundereSoundCategory.AnimeReaction &&
                    ByCategory.TryGetValue(TsundereSoundCategory.AnimeReaction, out var calmFallback))
                {
                    pool = FilterByVoiceConfig(calmFallback, excludeAngry: true);
                }
                if (pool.Count == 0 && !excludeAngry)
                    pool = rawPool;
                if (pool.Count == 0)
                    return null;
            }
            if (pool.Count == 1)
                return pool[0];

            if (!RecentByCategory.TryGetValue(category, out var recent))
            {
                recent = new Queue<string>();
                RecentByCategory[category] = recent;
            }

            int maxHist = GetCategoryHistoryLimit(category, pool.Count);
            var candidates = new List<TsundereSoundEntry>(pool.Count);
            for (int i = 0; i < pool.Count; i++)
            {
                if (!QueueContains(recent, pool[i].Id))
                    candidates.Add(pool[i]);
            }

            TsundereSoundEntry chosen = candidates.Count > 0
                ? candidates[Rng.Next(candidates.Count)]
                : pool[Rng.Next(pool.Count)];

            PushHistory(recent, chosen.Id, maxHist);
            return chosen;
        }

        public static TsundereSoundEntry PickRandomWeighted(bool preferAnime = true, bool excludeAngry = false)
        {
            // When preferAnime == true: 65% Anime (34% filtered ElevenLabs if non-empty else AnimeReaction,
            // 25% AnimeReaction, 6% AnimeSong), 35% Meme (30% MemeReaction, 5% MemeSong).
            // When preferAnime == false: 80% Meme (58% MemeReaction, 22% MemeSong),
            // 20% Anime (8% filtered ElevenLabs if non-empty else AnimeReaction, 7% AnimeReaction, 5% AnimeSong).
            List<TsundereSoundEntry> filteredEleven = GetFilteredElevenEntries(excludeAngry);
            double roll = Rng.NextDouble();
            bool preferEleven = false;
            TsundereSoundCategory target;
            if (preferAnime)
            {
                if (roll < 0.34 && filteredEleven.Count > 0)
                {
                    preferEleven = true;
                    target = TsundereSoundCategory.AnimeReaction;
                }
                else if (roll < 0.59) target = TsundereSoundCategory.AnimeReaction;
                else if (roll < 0.65) target = TsundereSoundCategory.AnimeSong;
                else if (roll < 0.95) target = TsundereSoundCategory.MemeReaction;
                else target = TsundereSoundCategory.MemeSong;
            }
            else
            {
                if (roll < 0.58) target = TsundereSoundCategory.MemeReaction;
                else if (roll < 0.80) target = TsundereSoundCategory.MemeSong;
                else if (roll < 0.88 && filteredEleven.Count > 0)
                {
                    preferEleven = true;
                    target = TsundereSoundCategory.AnimeReaction;
                }
                else if (roll < 0.95) target = TsundereSoundCategory.AnimeReaction;
                else target = TsundereSoundCategory.AnimeSong;
            }

            TsundereSoundEntry chosen = preferEleven
                ? PickFromPoolAvoiding(filteredEleven, TsundereSoundCategory.AnimeReaction, RecentWeighted)
                : PickFromCategoryAvoiding(target, RecentWeighted, excludeAngry);
            if (chosen == null)
                chosen = PickRandom(target, excludeAngry);
            if (chosen != null)
            {
                PushHistory(RecentWeighted, chosen.Id, MaxWeightedHistory);
                if (!RecentByCategory.TryGetValue(chosen.Category, out var catHist))
                {
                    catHist = new Queue<string>();
                    RecentByCategory[chosen.Category] = catHist;
                }
                int catMax = ByCategory.TryGetValue(chosen.Category, out var p)
                    ? GetCategoryHistoryLimit(chosen.Category, p.Count)
                    : 4;
                PushHistory(catHist, chosen.Id, catMax);
            }
            return chosen;
        }

        private static int GetCategoryHistoryLimit(TsundereSoundCategory category, int poolCount)
        {
            if (poolCount <= 1)
                return 0;
            if (category == TsundereSoundCategory.MemeSong)
                return Math.Min(poolCount - 1, Math.Max(10, poolCount - 2));
            return Math.Min(Math.Max(1, poolCount / 2), 8);
        }

        private static bool IsAllowedByVoiceConfig(TsundereSoundEntry item)
        {
            if (item == null || string.IsNullOrEmpty(item.Id))
                return false;
            if (string.Equals(item.Id, IdToySqueak, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!item.Id.StartsWith("snd_el_", StringComparison.OrdinalIgnoreCase))
                return true;
            if (item.Id.StartsWith("snd_el_jp_", StringComparison.OrdinalIgnoreCase))
                return TsundereConfig.AllowElevenJapanese;
            if (item.Id.StartsWith("snd_el_ru_", StringComparison.OrdinalIgnoreCase))
                return TsundereConfig.AllowElevenRussian;
            return TsundereConfig.AllowElevenJapanese || TsundereConfig.AllowElevenRussian;
        }

        private static List<TsundereSoundEntry> GetFilteredElevenEntries(bool excludeAngry = false)
        {
            var filtered = new List<TsundereSoundEntry>(ElevenEntries.Count);
            for (int i = 0; i < ElevenEntries.Count; i++)
            {
                var item = ElevenEntries[i];
                if (IsAllowedByVoiceConfig(item) && (!excludeAngry || !IsHarshOrAngry(item)))
                    filtered.Add(item);
            }
            return filtered;
        }

        private static List<TsundereSoundEntry> FilterByVoiceConfig(List<TsundereSoundEntry> pool, bool excludeAngry = false)
        {
            var filtered = new List<TsundereSoundEntry>(pool.Count);
            for (int i = 0; i < pool.Count; i++)
            {
                var item = pool[i];
                if (IsAllowedByVoiceConfig(item) && (!excludeAngry || !IsHarshOrAngry(item)))
                    filtered.Add(item);
            }
            return filtered;
        }

        private static TsundereSoundEntry PickFromCategoryAvoiding(TsundereSoundCategory category, Queue<string> globalRecent, bool excludeAngry = false)
        {
            if (!ByCategory.TryGetValue(category, out var rawPool) || rawPool.Count == 0)
                return null;
            List<TsundereSoundEntry> pool = FilterByVoiceConfig(rawPool, excludeAngry);
            if (pool.Count == 0)
            {
                if (excludeAngry && category != TsundereSoundCategory.AnimeReaction &&
                    ByCategory.TryGetValue(TsundereSoundCategory.AnimeReaction, out var calmFallback))
                {
                    pool = FilterByVoiceConfig(calmFallback, excludeAngry: true);
                }
                if (pool.Count == 0 && !excludeAngry)
                    pool = rawPool;
            }
            return PickFromPoolAvoiding(pool, category, globalRecent);
        }

        private static TsundereSoundEntry PickFromPoolAvoiding(List<TsundereSoundEntry> pool, TsundereSoundCategory historyCategory, Queue<string> globalRecent)
        {
            if (pool == null || pool.Count == 0)
                return null;

            RecentByCategory.TryGetValue(historyCategory, out var catRecent);
            var fresh = new List<TsundereSoundEntry>(pool.Count);
            var fallback = new List<TsundereSoundEntry>(pool.Count);

            for (int i = 0; i < pool.Count; i++)
            {
                var item = pool[i];
                bool inGlobal = QueueContains(globalRecent, item.Id);
                bool inCat = catRecent != null && QueueContains(catRecent, item.Id);
                if (!inGlobal && !inCat)
                    fresh.Add(item);
                else if (!inGlobal)
                    fallback.Add(item);
            }

            if (fresh.Count > 0)
                return fresh[Rng.Next(fresh.Count)];
            if (fallback.Count > 0)
                return fallback[Rng.Next(fallback.Count)];
            return pool[Rng.Next(pool.Count)];
        }

        private static bool QueueContains(Queue<string> queue, string id)
        {
            foreach (string s in queue)
            {
                if (string.Equals(s, id, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void PushHistory(Queue<string> queue, string id, int maxCount)
        {
            if (maxCount <= 0 || string.IsNullOrEmpty(id))
                return;
            queue.Enqueue(id);
            while (queue.Count > maxCount)
                queue.Dequeue();
        }

        private static TsundereSoundEntry Make(
            string id,
            TsundereSoundCategory cat,
            TsundereActStyle act,
            TsundereFaceExpr face,
            TsundereEmoteKind emote,
            float vol,
            float dur,
            string ru,
            string en)
        {
            return new TsundereSoundEntry
            {
                Id = id,
                Category = cat,
                Act = act,
                Face = face,
                Emote = emote,
                Volume = vol,
                EstDuration = dur,
                CaptionRu = ru,
                CaptionEn = en
            };
        }

        private static Dictionary<string, TsundereSoundEntry> BuildById(List<TsundereSoundEntry> list)
        {
            var dict = new Dictionary<string, TsundereSoundEntry>(list.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < list.Count; i++)
                dict[list[i].Id] = list[i];
            return dict;
        }

        private static Dictionary<TsundereSoundCategory, List<TsundereSoundEntry>> BuildByCategory(List<TsundereSoundEntry> list)
        {
            var dict = new Dictionary<TsundereSoundCategory, List<TsundereSoundEntry>>();
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                if (!dict.TryGetValue(item.Category, out var bucket))
                {
                    bucket = new List<TsundereSoundEntry>();
                    dict[item.Category] = bucket;
                }
                bucket.Add(item);
            }
            return dict;
        }

        private static List<TsundereSoundEntry> BuildElevenEntries(List<TsundereSoundEntry> list)
        {
            var result = new List<TsundereSoundEntry>();
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                if (item != null && !string.IsNullOrEmpty(item.Id) &&
                    item.Id.StartsWith("snd_el_", StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(item);
                }
            }
            return result;
        }

        private static List<TsundereSoundEntry> BuildEntries()
        {
            var list = new List<TsundereSoundEntry>(148)
            {
                // --- 1. Japanese Talk Voicelets (8) ---
                Make("snd_jp_talk_01", TsundereSoundCategory.JpTalkBlip, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Auto, TsundereEmoteKind.None, 0.72f, 0.74f, null, null),
                Make("snd_jp_talk_02", TsundereSoundCategory.JpTalkBlip, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Auto, TsundereEmoteKind.None, 0.72f, 1.08f, null, null),
                Make("snd_jp_talk_03", TsundereSoundCategory.JpTalkBlip, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Auto, TsundereEmoteKind.None, 0.72f, 1.04f, null, null),
                Make("snd_jp_talk_04", TsundereSoundCategory.JpTalkBlip, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Auto, TsundereEmoteKind.None, 0.72f, 1.08f, null, null),
                Make("snd_jp_talk_05", TsundereSoundCategory.JpTalkBlip, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Auto, TsundereEmoteKind.None, 0.72f, 0.48f, null, null),
                Make("snd_jp_talk_06", TsundereSoundCategory.JpTalkBlip, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Auto, TsundereEmoteKind.None, 0.72f, 1.25f, null, null),
                Make("snd_jp_talk_07", TsundereSoundCategory.JpTalkBlip, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Auto, TsundereEmoteKind.None, 0.72f, 1.20f, null, null),
                Make("snd_jp_talk_08", TsundereSoundCategory.JpTalkBlip, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Auto, TsundereEmoteKind.None, 0.72f, 1.20f, null, null),

                // --- 2. Minecraft Eating & Burp (4) ---
                Make("snd_mc_eat_1", TsundereSoundCategory.MinecraftEat, TsundereActStyle.MinecraftChomp,
                    TsundereFaceExpr.Happy, TsundereEmoteKind.FoodCrumbs, 0.90f, 0.22f, null, null),
                Make("snd_mc_eat_2", TsundereSoundCategory.MinecraftEat, TsundereActStyle.MinecraftChomp,
                    TsundereFaceExpr.Happy, TsundereEmoteKind.FoodCrumbs, 0.90f, 0.22f, null, null),
                Make("snd_mc_eat_3", TsundereSoundCategory.MinecraftEat, TsundereActStyle.MinecraftChomp,
                    TsundereFaceExpr.Happy, TsundereEmoteKind.FoodCrumbs, 0.90f, 0.22f, null, null),
                Make(IdMinecraftBurp, TsundereSoundCategory.MinecraftEat, TsundereActStyle.MinecraftChomp,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.88f, 0.34f,
                    "Ик!.. Это звук пищеварения аристократки, забудь немедленно!",
                    "Burp!.. That was an aristocratic digestion cue, erase your memory!"),

                // --- 3. Quest Call Interrupts (2) ---
                Make(IdQuestCallKill, TsundereSoundCategory.QuestCall, TsundereActStyle.AlarmClockKick,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.92f, 9.61f,
                    "ЕЩЕ РАЗ ПОЗВОНИШЬ - ПОЖАЛЕЕШЬ! Кто там отвлекает МОЕГО ранчера?!",
                    "CALL ONE MORE TIME AND REGRET IT! Who dares distract MY rancher?!"),
                Make(IdQuestCallHotline, TsundereSoundCategory.QuestCall, TsundereActStyle.CaptainHelm,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein, 0.88f, 11.00f,
                    "Алло, станция связи? Бросай трубку, квесты подождут, а мои бантики - нет!",
                    "Hello, comm station? Hang up right now, quests can wait, my ribbons cannot!"),

                // --- 4. Anime Reactions, Songs & Plush Toy SFX (15) ---
                Make(IdNomNom, TsundereSoundCategory.AnimeReaction, TsundereActStyle.MinecraftChomp,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.FoodCrumbs, 0.90f, 1.49f,
                    "Ням-ням-ням... Ну ладно, три звезды Мишлен из пяти, не зазнавайся!",
                    "Nom-nom-nom... Fine, three Michelin stars out of five, don't get smug!"),
                Make(IdTsunSong, TsundereSoundCategory.AnimeSong, TsundereActStyle.IdolTsunDance,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.MusicNotes, 0.92f, 17.81f,
                    "Я не дере, я цун-цундере! Отвернись, я тут вообще-то репетирую соло!",
                    "Not a dere, tsun-tsundere! Look away, this is a strictly private idol rehearsal!"),
                Make(IdWakeup, TsundereSoundCategory.AnimeReaction, TsundereActStyle.AlarmClockKick,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.92f, 7.67f,
                    "ПОРА ВСТАВАТЬ, СОНЯ! Солнце над Оранжереей, а кубничка сама себя не соберет!",
                    "RISE AND SHINE, SLEEPYHEAD! Sun is up over the Conservatory and cuberries won't pick themselves!"),
                Make(IdYahoo, TsundereSoundCategory.AnimeReaction, TsundereActStyle.IdolTsunDance,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.90f, 1.08f,
                    "Яхууу! ...Кхм, это была проверка аэродинамики хвостиков, не радуйся!",
                    "Yahooo! ...Ahem, that was a strict twintail aerodynamics test, stop smiling!"),
                Make(IdTuturu, TsundereSoundCategory.AnimeReaction, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Happy, TsundereEmoteKind.MusicNotes, 0.90f, 1.11f,
                    "Ту-ту-руу~ Я просто мимо прыгала, вовсе не тебя караулила!",
                    "Tu-tu-ruu~ I was just hopping past, definitely not waiting by the corral!"),
                Make(IdOhayo, TsundereSoundCategory.AnimeReaction, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Happy, TsundereEmoteKind.FloatingHearts, 0.90f, 3.37f,
                    "Охаешечки-даттебаешечки! Раз уж ты пришла, неси фрукты, бака!",
                    "Ohayo-dattebayo! Since you finally showed up, hand over the fruit, baka!"),
                Make(IdNyaa, TsundereSoundCategory.AnimeReaction, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts, 0.92f, 0.44f,
                    "Няа! ...Т-ты ослышалась! Это полосатый слайм за забором!",
                    "Nyaa! ...Y-you misheard! That was clearly a Tabby Slime behind the fence!"),
                Make(IdGirlVoice, TsundereSoundCategory.AnimeReaction, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts, 0.90f, 1.88f,
                    "Эй, Беатрикс... посмотри на меня секунду. Ладно, хватит, отворачивайся!",
                    "Hey, Beatrix... look at me for one second. Okay, time's up, look away!"),
                Make(IdYamete, TsundereSoundCategory.AnimeReaction, TsundereActStyle.YameteShiver,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.88f, 4.57f,
                    "Я-ямете кудасай! Убери свой пылесос, у меня вся укладка в трубочку!",
                    "Y-yamete kudasai! Put that vacpack away, my drill-curls are getting tangled!"),
                Make(IdAnimeAhExt, TsundereSoundCategory.AnimeReaction, TsundereActStyle.YameteShiver,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.85f, 10.35f,
                    "Я-ямете!! Хватит меня смущать, у меня бантики сейчас взлетят!",
                    "Y-yamete!! Stop flustering me, my bows are about to lift off!"),
                Make(IdAnimeAh, TsundereSoundCategory.AnimeReaction, TsundereActStyle.YameteShiver,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.86f, 0.57f,
                    "Ах!! Бестактная! Перед тем как хватать принцессу, подают заявку!",
                    "Ah!! So rude! You need a signed permit before grabbing jelly royalty!"),
                Make(IdSempai, TsundereSoundCategory.AnimeReaction, TsundereActStyle.YameteShiver,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts, 0.86f, 1.88f,
                    "С-семпай?! Отойди на два метра, а то у меня щеки расплавят загон!",
                    "S-sempai?! Step back two meters before my blush melts the corral walls!"),
                Make(IdJoJo, TsundereSoundCategory.AnimeSong, TsundereActStyle.JoJoMenacingPose,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.92f, 10.21f,
                    "АЙ-ЯЙ-ЯЙ-ЯЙ! Пробудились древние бантики! Узри угрожающую позу цундере!",
                    "AYAYAYAY! Awaken, my crimson ribbons! Behold my menacing tsundere stance!"),
                Make(IdRomance, TsundereSoundCategory.AnimeSong, TsundereActStyle.SaxophoneRomance,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts, 0.90f, 5.81f,
                    "Саксофон?! Н-нет, это не романтика, просто акустика в загоне странная!",
                    "Saxophone?! N-no, it's not romantic, the corral acoustics are just weirdly smooth!"),
                Make(IdToySqueak, TsundereSoundCategory.AnimeReaction, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts, 0.88f, 0.42f,
                    "Писк-дзинь! ...Э-это плюшевая игрушка пискнула, а вовсе не я!",
                    "Squeak-ding! ...T-that was the plushie squeaking, definitely not me!"),

                // --- 5. Meme Reactions & Songs (49) ---
                Make("snd_meme_9convert", TsundereSoundCategory.MemeSong, TsundereActStyle.BoomboxSquat,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.86f, 13.76f,
                    "Бумбокс сам включился - не смей говорить, что я смешно притопываю!",
                    "The boombox started by itself - don't you dare call my footwork goofy!"),
                Make("snd_meme_zhenshchina", TsundereSoundCategory.MemeReaction, TsundereActStyle.EmergencySiren,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.82f, 17.08f,
                    "АААААА ЖЕНЩИНА С ВАКПАКОМ! Мигалка на максимум, тревога по всем Полям!",
                    "AAAAAA WOMAN WITH A VACPACK! Sirens blazing across Rainbow Fields, scatter!"),
                Make("snd_meme_monster_kill", TsundereSoundCategory.MemeReaction, TsundereActStyle.TankProbitie,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein, 0.88f, 2.77f,
                    "МОНСТЕР КИЛЛ! Разнесла твою самооценку танковым залпом, бака!",
                    "MONSTER KILL! Obliterated your ego with a tank salvo, baka!"),
                Make("snd_meme_bobuliatsiia", TsundereSoundCategory.MemeSong, TsundereActStyle.UfoAbduction,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.86f, 17.00f,
                    "Протокол Бобуляция активирован! Тарелка уже зависла над загоном!",
                    "Protocol Bobuliatsiia engaged! The saucer is hovering right over the corral!"),
                Make("snd_meme_cat_laugh", TsundereSoundCategory.MemeReaction, TsundereActStyle.LaughGiggle,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.None, 0.86f, 3.31f,
                    "Пф-ха-ха-ха! Ты правда промахнулась фруктом в упор?! Гений!",
                    "Pff-ha-ha-ha! You really missed a point-blank fruit toss?! Pure genius!"),
                Make("snd_meme_da_zavali", TsundereSoundCategory.MemeReaction, TsundereActStyle.AnvilCrush,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.86f, 3.09f,
                    "Да тише ты уже! Сейчас 100-тонная наковальня сверху прилетит!",
                    "Pipe down already! A 100-ton anvil is about to drop on your head!"),
                Make("snd_meme_dimon", TsundereSoundCategory.MemeSong, TsundereActStyle.EagleDiveScream,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.MusicNotes, 0.80f, 10.26f,
                    "ДИМООООН! Включаем драматический слоу-мо побег из загона!",
                    "DIMOOOON! Cue the tragic slow-motion corral breakout soundtrack!"),
                Make("snd_meme_chekushka", TsundereSoundCategory.MemeSong, TsundereActStyle.BoomboxSquat,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.85f, 16.07f,
                    "Оп-оп, бумбокс на полную! Даже элитный аниме-слайм не устоит перед таким басом!",
                    "Hop-hop, boombox at max! Even an elite anime slime can't resist this bass!"),
                Make("snd_meme_est_probitie", TsundereSoundCategory.MemeReaction, TsundereActStyle.TankProbitie,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein, 0.90f, 1.09f,
                    "Есть пробитие! Прямо сквозь твою броню равнодушия, бака!",
                    "Armor penetrated! Straight through your oblivious shell, baka!"),
                Make("snd_meme_fart_funk", TsundereSoundCategory.MemeSong, TsundereActStyle.BoomboxSquat,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.84f, 12.03f,
                    "Это не я! Это... это бумбокс под загоном барахлит, честно!",
                    "That wasn't me! That's... that's the corral boombox glitching, I swear!"),
                Make("snd_meme_gimn_ukrainy", TsundereSoundCategory.MemeSong, TsundereActStyle.TankProbitie,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.86f, 17.50f,
                    "Смирно! Всем слаймам равнение на королевский бантик, парад открыт!",
                    "Atten-tion! All slimes eyes front on the royal ribbon, parade begins!"),
                Make("snd_meme_goida", TsundereSoundCategory.MemeReaction, TsundereActStyle.TankProbitie,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.88f, 1.48f,
                    "ГОЙДА! Боевой клич 50-сантиметровой ярости на мини-танке!",
                    "GOIDA! The battle cry of 50 centimeters of mini-tank fury!"),
                Make("snd_meme_hub_intro", TsundereSoundCategory.MemeReaction, TsundereActStyle.SaxophoneRomance,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.86f, 2.94f,
                    "ЭЙ!! Почему ты так подозрительно быстро узнала этот ритм, извращенка?!",
                    "HEY!! Why did you recognize that drum beat in 0.2 seconds, weirdo?!"),
                Make("snd_meme_turbina", TsundereSoundCategory.MemeSong, TsundereActStyle.AirplaneCrash,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.84f, 13.34f,
                    "ТУРБИНА ДЫМИТ! САМОЛЕТ ПАДАЕТ ПРЯМО В ЗАГОН! Я вообще не при делах!",
                    "TURBINE SMOKING! AIRPLANE DIVING INTO THE CORRAL! I swear I didn't do it!"),
                Make("snd_meme_triada", TsundereSoundCategory.MemeReaction, TsundereActStyle.AnvilCrush,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.84f, 6.75f,
                    "Цензура и 100-тонная наковальня - все потому что ты довела приличного слайма!",
                    "Bleeps and a 100-ton anvil - all YOUR fault for pushing a classy slime this far!"),
                Make("snd_meme_tf2_klass", TsundereSoundCategory.MemeReaction, TsundereActStyle.LaughGiggle,
                    TsundereFaceExpr.Happy, TsundereEmoteKind.MusicNotes, 0.88f, 3.57f,
                    "Класс! Прям как во втором Team Fortress, только шапок еще больше!",
                    "Awesome! Just like Team Fortress 2, except my hair ribbons cost more!"),
                Make("snd_meme_samokat", TsundereSoundCategory.MemeSong, TsundereActStyle.ScooterDrift,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.86f, 13.40f,
                    "Лечу на самокате по Оранжерее! Тормозов нет, уступай дорогу!",
                    "Blasting past the Conservatory on a scooter! No brakes, clear the lane!"),
                Make("snd_meme_lobotomy", TsundereSoundCategory.MemeReaction, TsundereActStyle.GiantBonkHammer,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.86f, 10.25f,
                    "БОНК! Мой последний нейрон вышел из чата... Ошибка 404: цундере зависла.",
                    "BONK! My final braincell left the chat... Error 404: tsundere stopped responding."),
                Make("snd_meme_brain_fart", TsundereSoundCategory.MemeReaction, TsundereActStyle.UfoAbduction,
                    TsundereFaceExpr.Blink, TsundereEmoteKind.SweatDrop, 0.84f, 11.77f,
                    "Луч НЛО забрал последнюю мысль... Я вообще забыла, почему на тебя злилась!",
                    "UFO beam stole my last thought... I forgot why I was even mad at you!"),
                Make("snd_meme_meow_long", TsundereSoundCategory.MemeReaction, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts, 0.90f, 1.29f,
                    "М-я-я-у... Я не котик! Просто горло пересохло без кубнички!",
                    "M-e-o-w... Not a kitty! My throat is just dry from a cuberry shortage!"),
                Make("snd_meme_mama_pokakal", TsundereSoundCategory.MemeReaction, TsundereActStyle.BabyPacifier,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.84f, 14.17f,
                    "Я ВЫДАЛА ПЛОРТ-СЕРДЕЧКО! И убери эту соску, я взрослая!",
                    "I DROPPED A HEART PLORT! And get that pacifier away, I am grown up!"),
                Make("snd_meme_meow_short", TsundereSoundCategory.MemeReaction, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Happy, TsundereEmoteKind.FloatingHearts, 0.90f, 0.21f,
                    "Мяу! ...Подпиши соглашение о неразглашении, живо!",
                    "Meow! ...Sign this non-disclosure agreement right now!"),
                Make("snd_meme_mogged", TsundereSoundCategory.MemeReaction, TsundereActStyle.CameraIdolPose,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.None, 0.88f, 3.88f,
                    "Щелк! Снимай лучший ракурс - тебя только что переиграла желешка с бантиком.",
                    "Snap! Catch my good angle - you just got mogged by a jelly ball in ribbons."),
                Make("snd_meme_nuaggh_scream", TsundereSoundCategory.MemeReaction, TsundereActStyle.EagleDiveScream,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.AngerVein, 0.84f, 3.55f,
                    "НУААААГХ!! Не подкрадывайся со спины, чуть колокольчик не проглотила!",
                    "NUAAAGH!! Quit sneaking up behind me, I almost swallowed my neck bell!"),
                Make("snd_meme_pokazyval", TsundereSoundCategory.MemeReaction, TsundereActStyle.EmergencySiren,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.84f, 17.00f,
                    "СКАНДАЛ НА РАНЧО! Вызывайте полицию Оранжереи, здесь дети-слаймы!",
                    "RANCH SCANDAL! Call the Conservatory police, there are baby slimes here!"),
                Make("snd_meme_perduliatsiia", TsundereSoundCategory.MemeSong, TsundereActStyle.BoomboxSquat,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.85f, 17.00f,
                    "Пердуляция через бумбокс! Акустика Оранжереи трещит по швам!",
                    "Chaos acoustics blasting on the boombox! The Conservatory walls are rattling!"),
                Make("snd_meme_popue", TsundereSoundCategory.MemeReaction, TsundereActStyle.LaughGiggle,
                    TsundereFaceExpr.Happy, TsundereEmoteKind.None, 0.88f, 0.78f,
                    "Попуэ! Попробуй засмеяться - получишь хвостиком по носу!",
                    "Popue! Laugh one single time and you get a twintail slap!"),
                Make("snd_meme_punch", TsundereSoundCategory.MemeReaction, TsundereActStyle.GiantBonkHammer,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.90f, 0.59f,
                    "БОНК! Профилактический удар молотком за то, что смотрела на других слаймов!",
                    "BONK! Preventive mallet smash for glancing at other slimes!"),
                Make("snd_meme_bomba_vzryv", TsundereSoundCategory.MemeReaction, TsundereActStyle.AirplaneCrash,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.AngerVein, 0.86f, 3.50f,
                    "БУМ! Критический перегрев турбины цундере! Эвакуируйте загон!",
                    "BOOM! Critical tsundere turbine meltdown! Evacuate the corral!"),
                Make("snd_meme_budilnik", TsundereSoundCategory.MemeSong, TsundereActStyle.AlarmClockKick,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.86f, 17.00f,
                    "ПОДЪЕМ, ЛЕНТЯЙКА! Отныне я твой будильник без кнопки отложить!",
                    "WAKE UP, SLACKER! I am now your alarm clock with no snooze button!"),
                Make("snd_meme_sad_meow", TsundereSoundCategory.MemeSong, TsundereActStyle.RaincloudStorm,
                    TsundereFaceExpr.Cry, TsundereEmoteKind.SweatDrop, 0.88f, 17.20f,
                    "Мяу-мяу-мяу... Ну и пусть надо мной ливень, я просто растаю в лужицу...",
                    "Meow-meow-meow... Let the raincloud pour, I'll just melt into a puddle..."),
                Make("snd_meme_batia_doma", TsundereSoundCategory.MemeReaction, TsundereActStyle.BatiaSwagger,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein, 0.88f, 5.87f,
                    "Салют! Главный авторитет загона вернулся - тащите кубничку!",
                    "Oi! The undisputed corral boss is home - bring out the cuberries!"),
                Make("snd_meme_sania", TsundereSoundCategory.MemeSong, TsundereActStyle.ChekushkaFolkHop,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.82f, 16.50f,
                    "Эй, там! Хватит делать вид, что ты меня не слышишь, иди сюда!",
                    "Hey you! Quit pretending you didn't hear me and walk over here!"),
                Make("snd_meme_shocked", TsundereSoundCategory.MemeReaction, TsundereActStyle.DazzledShield,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.88f, 1.42f,
                    "АЙ, ГЛАЗА! Выключи прожектор, я тебе не светоотражатель!",
                    "MY EYES! Kill the spotlight, I am not a roadside reflector!"),
                Make("snd_meme_sosat_amerika", TsundereSoundCategory.MemeSong, TsundereActStyle.TankProbitie,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.84f, 13.46f,
                    "Танковый марш! Всем слаймам равнение на мои элитные локоны!",
                    "Armored parade! Every slime on this ranch salute my elite drill-curls!"),
                Make("snd_meme_soundpad", TsundereSoundCategory.MemeSong, TsundereActStyle.BoomboxSquat,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.85f, 13.11f,
                    "Кто пустил слайма за бумбокс и саундпад?! Поздно, я жму все кнопки!",
                    "Who let a slime near the boombox and soundboard?! Too late, pressing every button!"),
                Make("snd_meme_ston_rashidy", TsundereSoundCategory.MemeReaction, TsundereActStyle.YameteShiver,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.78f, 4.08f,
                    "ВЫКЛЮЧИ ЭТО НЕМЕДЛЕННО! У меня бантики сейчас сгорят от стыда!",
                    "TURN THAT OFF RIGHT NOW! My bows are about to ignite from embarrassment!"),
                Make("snd_meme_max_verstappen", TsundereSoundCategory.MemeSong, TsundereActStyle.ScooterDrift,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.90f, 7.64f,
                    "ТУ-ТУ-ТУ-ДУ! МАКС ФЕРСТАППЕН! Новый рекорд дрифта на самокате!",
                    "DU-DU-DU-DU! MAX VERSTAPPEN! New scooter drift record around the corral!"),
                Make("snd_meme_uzbeki_spiat", TsundereSoundCategory.MemeReaction, TsundereActStyle.StealthNinjaSquat,
                    TsundereFaceExpr.Blink, TsundereEmoteKind.SweatDrop, 0.90f, 4.56f,
                    "Тссс... Режим плоского блинчика-ниндзя. Ты меня вообще не видишь...",
                    "Shhh... Flat ninja-pancake stealth mode. You see nothing here..."),
                Make("snd_meme_shchibonka", TsundereSoundCategory.MemeReaction, TsundereActStyle.GiantBonkHammer,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.88f, 2.61f,
                    "БОНК! Вместо мыслей одна шибонка! Вот до чего доводит дефицит ягод!",
                    "BONK! Zero thoughts, pure jelly static! This is what berry deprivation does!"),
                Make("snd_meme_vania", TsundereSoundCategory.MemeSong, TsundereActStyle.HelicopterSpin,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.82f, 17.00f,
                    "Цундере-коптер на взлет! Пробиваю сетку крыши на чистом винте!",
                    "TsundereCopter liftoff! Testing the air net warranty at full rotor speed!"),
                Make("snd_meme_vinks_fonk", TsundereSoundCategory.MemeSong, TsundereActStyle.FairyWingsFly,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.86f, 11.84f,
                    "Винкс-фонк! Волшебные крылышки и превращение в самого дерзкого слайма!",
                    "Winx Phonk! Magical fairy wings and sassiest transformation on Rainbow Island!"),
                Make("snd_meme_sobachka", TsundereSoundCategory.MemeReaction, TsundereActStyle.RaincloudStorm,
                    TsundereFaceExpr.Cry, TsundereEmoteKind.SweatDrop, 0.86f, 15.36f,
                    "Вот такая вот дождливая реальность ранчера, собачка... Смирись!",
                    "Such is the rainy harsh life of a slime rancher, buddy... Accept your fate!"),
                Make("snd_meme_weird_route", TsundereSoundCategory.MemeReaction, TsundereActStyle.UfoAbduction,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.88f, 1.44f,
                    "...Подожди. Ты только что призвала НЛО по Странному Руту?!",
                    "...Hold on. Did you just summon a UFO via the Weird Route?!"),
                Make("snd_meme_wrong_buzzer", TsundereSoundCategory.MemeReaction, TsundereActStyle.GiantBonkHammer,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.88f, 1.13f,
                    "БЗЗЗ! БОНК! Неправильная еда, забирай обратно и неси кубничку!",
                    "BZZZT! BONK! Wrong menu, take that away and bring me cuberries!"),
                Make("snd_meme_zaika_davai", TsundereSoundCategory.MemeSong, TsundereActStyle.IdolTsunDance,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts, 0.84f, 16.97f,
                    "Зайка, давай! ...Кхм, это я не тебе пою, не вздумай краснеть!",
                    "Come on, bunny! ...Ahem, I am NOT singing to you, stop blushing!"),
                Make("snd_meme_elmo_god", TsundereSoundCategory.MemeReaction, TsundereActStyle.UfoAbduction,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.None, 0.88f, 13.63f,
                    "Здравствуйте, ничтожные смертные! Тарелка забирает Богиню Желе на орбиту!",
                    "Greetings, insignificant mortals! The saucer is beaming the Jelly Goddess skyward!"),
                Make("snd_meme_zvuk_orla", TsundereSoundCategory.MemeReaction, TsundereActStyle.AirplaneCrash,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.None, 0.88f, 5.53f,
                    "КРИК ОРЛА! Воздушная тревога над всем Радужным Островом!",
                    "EAGLE SCREECH! Air raid over all of Rainbow Island!"),
                Make(IdShturval, TsundereSoundCategory.MemeSong, TsundereActStyle.CaptainHelm,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.88f, 12.48f,
                    "ПОЛНЫЙ ВПЕРЕД! Штурвал удовольствия в лапках капитана Цундере!",
                    "FULL STEAM AHEAD! Captain Tsundere is taking the helm!"),

                // --- 6. Organized Downloads Whitelist Pack (31) ---
                Make("snd_dl_metal_pipe", TsundereSoundCategory.MemeReaction, TsundereActStyle.MetalPipeDrop,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.86f, 3.13f,
                    "БЗДЫНЬ!! КТО УРОНИЛ МЕТАЛЛИЧЕСКУЮ ТРУБУ ПРЯМО В ЗАГОН?!",
                    "CLANG!! WHO JUST DROPPED A STEEL PIPE RIGHT INTO MY CORRAL?!"),
                Make("snd_dl_za_warudo", TsundereSoundCategory.AnimeReaction, TsundereActStyle.ZaWarudoStop,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.90f, 7.05f,
                    "ЗА ВАРУДО!! Время замерло, Беатрикс - теперь вся кубничка МОЯ!",
                    "ZA WARUDO!! Time has stopped, Beatrix - all the cuberries are MINE now!"),
                Make("snd_dl_king_crimson", TsundereSoundCategory.AnimeReaction, TsundereActStyle.ZaWarudoStop,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein, 0.88f, 0.63f,
                    "КИНГ КРИМСОН! Я стерла те 10 секунд, когда я якобы покраснела!",
                    "KING CRIMSON! I erased the 10 seconds where I supposedly blushed!"),
                Make("snd_dl_made_in_heaven", TsundereSoundCategory.AnimeReaction, TsundereActStyle.ZaWarudoStop,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.88f, 7.86f,
                    "МЭЙД ИН ХЭВЕН! Ускоряю время до следующего ужина с кубничкой!",
                    "MADE IN HEAVEN! Accelerating time straight to the next cuberry dinner!"),
                Make("snd_dl_kira_theme", TsundereSoundCategory.AnimeSong, TsundereActStyle.ZaWarudoStop,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.None, 0.88f, 11.81f,
                    "Я просто хочу спокойной жизни на ранчо... и три ящика кубнички.",
                    "I just want a quiet life on the ranch... and three crates of cuberries."),
                Make("snd_dl_stavliu_dushu", TsundereSoundCategory.AnimeReaction, TsundereActStyle.ZaWarudoStop,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.90f, 4.39f,
                    "СТАВЛЮ ДУШУ СВОЕГО ПЛОРТА! Я точно не влюбилась в тебя, бака!",
                    "I BET MY PLORT'S SOUL! I am definitely not falling for you, baka!"),
                Make("snd_dl_aot_theme", TsundereSoundCategory.AnimeSong, TsundereActStyle.TitanLightning,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.88f, 15.07f,
                    "МОЛНИЯ ТИТАНА! В этот день ранчеры вспомнили страх перед цундере!",
                    "TITAN LIGHTNING! On that day, ranchers remembered the terror of tsundere!"),
                Make("snd_dl_titan_roar", TsundereSoundCategory.AnimeReaction, TsundereActStyle.TitanLightning,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.86f, 7.34f,
                    "РРРААААР!! Режим Колоссального Цундере-слайма активирован!",
                    "RRRAAARGH!! Colossal Tsundere Slime transformation engaged!"),
                Make("snd_dl_colossal_steps", TsundereSoundCategory.AnimeReaction, TsundereActStyle.TitanLightning,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.SweatDrop, 0.88f, 5.19f,
                    "БУМ... БУМ... Земля дрожит? Это я иду проверять автокормушку!",
                    "BOOM... BOOM... Ground shaking? That is just me checking the auto-feeder!"),
                Make("snd_dl_pult_iaderki", TsundereSoundCategory.MemeReaction, TsundereActStyle.NuclearButton,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.88f, 18.29f,
                    "Просто дайте уже пульт от ядерки! Я наведу порядок в этом загоне!",
                    "Just hand over the nuke briefcase already! I will restore order to this corral!"),
                Make("snd_dl_pozharnaia", TsundereSoundCategory.MemeSong, TsundereActStyle.EmergencySiren,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.AngerVein, 0.84f, 14.22f,
                    "ПОЖАРНАЯ ТРЕВОГА! У меня щеки перегрелись от твоих комплиментов!",
                    "FIRE ALARM! My cheeks overheated from your ridiculous compliments!"),
                Make("snd_dl_eas_alarm", TsundereSoundCategory.MemeReaction, TsundereActStyle.EmergencySiren,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.82f, 10.02f,
                    "ЭКСТРЕННОЕ ОПОВЕЩЕНИЕ! В загоне критическая нехватка кубнички!",
                    "EMERGENCY BROADCAST! Critical cuberry shortage detected in this corral!"),
                Make("snd_dl_yippee", TsundereSoundCategory.AnimeReaction, TsundereActStyle.YippeeParty,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.FloatingHearts, 0.90f, 0.90f,
                    "ЙИППИИ!! ...Кхм, этот праздничный колпак мне просто ветром надуло!",
                    "YIPPEE!! ...Ahem, the wind clearly blew this party hat onto my head!"),
                Make("snd_dl_ichi_ni_san_nya", TsundereSoundCategory.AnimeSong, TsundereActStyle.FairyWingsFly,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts, 0.88f, 9.96f,
                    "Ичи, ни, сан, няа~ Аригато! ...Не смотри на мои волшебные крылышки!",
                    "Ichi, ni, san, nyaa~ Arigato! ...Stop staring at my magical fairy wings!"),
                Make("snd_dl_aguliatsiia", TsundereSoundCategory.MemeReaction, TsundereActStyle.BabyPacifier,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.86f, 7.49f,
                    "Агуляция?! Я не маленький слайм! Убери эту розовую соску, бака!",
                    "Baby mode?! I am NOT a tiny slime! Get that pink pacifier away, baka!"),
                Make("snd_dl_gugugaga_1", TsundereSoundCategory.MemeSong, TsundereActStyle.BabyPacifier,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.85f, 12.14f,
                    "Гу-гу-га-га?! КТО ПОДКРУТИЛ МНЕ СОСКУ?! Не смей это записывать!",
                    "Goo-goo-ga-ga?! WHO GAVE ME A PACIFIER?! Do not dare record this!"),
                Make("snd_dl_gugugaga_2", TsundereSoundCategory.MemeReaction, TsundereActStyle.BabyPacifier,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.AngerVein, 0.86f, 8.22f,
                    "Гу-гу-га... ТЬФУ! Я суровая принцесса, а не пупсик с соской!",
                    "Goo-goo-ga... BAH! I am a fierce princess, not a toddler with a pacifier!"),
                Make("snd_dl_chiki_briki", TsundereSoundCategory.MemeSong, TsundereActStyle.BoomboxSquat,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.88f, 10.75f,
                    "ЧИКИ-БРИКИ И В ДАМКИ! Врубай хардбасс на весь Радужный Остров!",
                    "CHEEKI BREEKI! Crank the hardbass across all of Rainbow Island!"),
                Make("snd_dl_1738_boombox", TsundereSoundCategory.MemeSong, TsundereActStyle.BoomboxSquat,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.86f, 17.20f,
                    "17-38! Эй, Беатрикс, оцени этот уличный бумбокс-кач!",
                    "17-38! Hey Beatrix, rate these street boombox squat moves!"),
                Make("snd_dl_uensdei", TsundereSoundCategory.MemeSong, TsundereActStyle.BoomboxSquat,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.86f, 17.20f,
                    "Девочка Уэнсдэй на танцполе! Готический вайб и алые бантики!",
                    "Wednesday on the dance floor! Gothic sass with crimson ribbons!"),
                Make("snd_dl_sistema_poiska", TsundereSoundCategory.MemeReaction, TsundereActStyle.RadarHoloScan,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.SweatDrop, 0.86f, 14.96f,
                    "Радар включен! Сканирую загон на предмет подозрительных баков!",
                    "Radar online! Scanning the corral for suspicious bakas!"),
                Make("snd_dl_robloks", TsundereSoundCategory.MemeReaction, TsundereActStyle.RadarHoloScan,
                    TsundereFaceExpr.Blink, TsundereEmoteKind.SweatDrop, 0.86f, 9.70f,
                    "Результаты по запросу Роблокс... Беатрикс, что ты там ищешь в терминале?!",
                    "Search results for Roblox... Beatrix, what are you typing on my radar?!"),
                Make("snd_dl_skachai_maks", TsundereSoundCategory.MemeReaction, TsundereActStyle.RadarHoloScan,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.86f, 8.86f,
                    "Скачай Макс?! Нет, лучше скачай мне грузовик свежей кубнички!",
                    "Download what?! No, download me a whole truckload of fresh cuberries!"),
                Make("snd_dl_do_slobody", TsundereSoundCategory.MemeReaction, TsundereActStyle.NuclearButton,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein, 0.86f, 6.75f,
                    "До Слободы доеду? Да я с этим чемоданчиком до луны долечу!",
                    "Going far? With this briefcase button I am launching straight to orbit!"),
                Make("snd_dl_bliaiaiat", TsundereSoundCategory.MemeReaction, TsundereActStyle.RaincloudStorm,
                    TsundereFaceExpr.Cry, TsundereEmoteKind.SweatDrop, 0.82f, 1.93f,
                    "ДА НУ ВСЕ!! Опять кубничка укатилась за забор прямо под дождем!",
                    "OH COME ON!! My cuberry rolled outside the corral in the rain again!"),
                Make("snd_dl_vinovat", TsundereSoundCategory.MemeReaction, TsundereActStyle.RoyalCrownOjou,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.None, 0.86f, 8.05f,
                    "Кто виноват? Конечно ТЫ, бака! Королева Цундере никогда не ошибается!",
                    "Whose fault is it? Obviously YOURS, baka! Queen Tsundere makes zero mistakes!"),
                Make("snd_dl_ty_sho", TsundereSoundCategory.MemeReaction, TsundereActStyle.AnvilCrush,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.86f, 1.69f,
                    "Эй, ты чего творишь?! Лови 100-тонную наковальню вежливости!",
                    "Hey, what are you doing?! Catch this 100-ton anvil of manners!"),
                Make("snd_dl_orchestra_hit", TsundereSoundCategory.MemeSong, TsundereActStyle.TitanLightning,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.MusicNotes, 0.88f, 13.18f,
                    "ОРКЕСТРОВЫЙ УДАР! Сейчас будет самый эпичный момент на всем ранчо!",
                    "ORCHESTRA HIT! Brace for the most dramatic plot twist on the ranch!"),
                Make("snd_dl_balloon_laugh", TsundereSoundCategory.MemeReaction, TsundereActStyle.LaughGiggle,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.None, 0.86f, 2.47f,
                    "Хи-хи-хи! Ха-ха-ха! Батарейки от фонарика я тебе не отдам!",
                    "Hi-hi-hi! Ha-ha-ha! I am not giving back your flashlight batteries!"),
                Make("snd_dl_horror_hit", TsundereSoundCategory.MemeReaction, TsundereActStyle.TitanLightning,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.88f, 3.03f,
                    "БУУУМ!! ...Сзади точно нет тарра?! У меня хвостики дыбом встали!",
                    "BWOOOM!! ...There is no Tarr behind me, right?! My twintails stood straight up!"),
                Make("snd_dl_sucked_vortex", TsundereSoundCategory.MemeReaction, TsundereActStyle.UfoAbduction,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.88f, 6.44f,
                    "ВЖУУУУХ!! Меня засасывает в портал НЛО! Держи мои бантики!",
                    "WHOOOOSH!! The UFO vortex is sucking me in! Hold onto my ribbons!"),

                // --- 7. Cartoon Comedy SFX Pack (8) ---
                Make("snd_new_helicopter", TsundereSoundCategory.MemeReaction, TsundereActStyle.HelicopterSpin,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.88f, 4.60f,
                    "ХЕЛИКОПТЕР-ХЕЛИКОПТЕР! Запускаю винт над головой, пошла на взлет!",
                    "HELICOPTER-HELICOPTER! Engaging head rotor, clearing the corral airspace!"),
                Make("snd_new_anvil_drop", TsundereSoundCategory.MemeReaction, TsundereActStyle.AnvilCrush,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.88f, 3.20f,
                    "Фьююю-БДЫЩ!! Сто тонн железа... звездочки летают... ой-ой-ой...",
                    "Wheee-CLANG!! One hundred tons of iron... seeing little stars... ouch..."),
                Make("snd_new_royal_fanfare", TsundereSoundCategory.AnimeReaction, TsundereActStyle.RoyalCrownOjou,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.FloatingHearts, 0.90f, 3.80f,
                    "ФАНФАРЫ! Склоните колени перед Ее Величеством Принцессой Цундере!",
                    "ROYAL FANFARE! Kneel before Her Majesty Princess Tsundere!"),
                Make("snd_new_magical_wings", TsundereSoundCategory.AnimeReaction, TsundereActStyle.FairyWingsFly,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.FloatingHearts, 0.90f, 4.40f,
                    "Магические крылышки! Б-без паники, это просто временный режим феи!",
                    "Magical fairy wings! D-don't panic, this is just a temporary mahou mode!"),
                Make("snd_new_storm_violin", TsundereSoundCategory.MemeReaction, TsundereActStyle.RaincloudStorm,
                    TsundereFaceExpr.Cry, TsundereEmoteKind.SweatDrop, 0.88f, 5.00f,
                    "Гром, ливень и грустная скрипка... Совсем забросила бедного слайма...",
                    "Thunder, rain, and the world's smallest violin... Totally abandoned me..."),
                Make("snd_new_police_siren", TsundereSoundCategory.MemeReaction, TsundereActStyle.EmergencySiren,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.86f, 4.30f,
                    "ВИУ-ВИУ-ВИУ! Полиция стиля Оранжереи! Руки вверх, Беатрикс!",
                    "WEE-WOO-WEE-WOO! Conservatory Style Police! Hands up, Beatrix!"),
                Make("snd_new_dj_airhorn", TsundereSoundCategory.MemeReaction, TsundereActStyle.BoomboxSquat,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.88f, 4.20f,
                    "БВААА-БВААА-БВАААА!! Диджей Цундере за вертушкой, плорты вверх!",
                    "BWAH-BWAH-BWAAAAH!! DJ Tsundere on the decks, put your plorts up!"),
                Make("snd_new_confetti_pop", TsundereSoundCategory.AnimeReaction, TsundereActStyle.YippeeParty,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.FloatingHearts, 0.90f, 2.20f,
                    "ХЛОП! Конфетти и колпачок! ...Н-нет, вечеринка вовсе не в твою честь!",
                    "POP! Confetti and party hat! ...N-no, this party is totally not for you!")
            };

            try
            {
                var elEntries = TsundereElevenVoicePack.Entries;
                if (elEntries != null && elEntries.Count > 0)
                {
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i] != null && !string.IsNullOrEmpty(list[i].Id))
                            seen.Add(list[i].Id);
                    }
                    for (int i = 0; i < elEntries.Count; i++)
                    {
                        var item = elEntries[i];
                        if (item != null && !string.IsNullOrEmpty(item.Id) && seen.Add(item.Id))
                            list.Add(item);
                    }
                }
            }
            catch
            {
                // Keep base 75 sounds intact if voice pack initialization ever fails
            }

            return list;
        }
    }
}
