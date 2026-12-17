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
        CameraIdolPose = 24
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

        private const int MaxWeightedHistory = 26;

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

        public static TsundereSoundEntry PickRandom(TsundereSoundCategory category)
        {
            if (!ByCategory.TryGetValue(category, out var rawPool) || rawPool.Count == 0)
                return null;

            List<TsundereSoundEntry> pool = FilterByVoiceConfig(rawPool);
            if (pool.Count == 0)
                pool = rawPool;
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

        public static TsundereSoundEntry PickRandomWeighted(bool preferAnime = true)
        {
            // When preferAnime == true: 65% Anime (34% filtered ElevenLabs if non-empty else AnimeReaction,
            // 25% AnimeReaction, 6% AnimeSong), 35% Meme (30% MemeReaction, 5% MemeSong).
            // When preferAnime == false: 80% Meme (58% MemeReaction, 22% MemeSong),
            // 20% Anime (8% filtered ElevenLabs if non-empty else AnimeReaction, 7% AnimeReaction, 5% AnimeSong).
            List<TsundereSoundEntry> filteredEleven = GetFilteredElevenEntries();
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
                : PickFromCategoryAvoiding(target, RecentWeighted);
            if (chosen == null)
                chosen = PickRandom(target);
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
            if (!item.Id.StartsWith("snd_el_", StringComparison.OrdinalIgnoreCase))
                return true;
            if (item.Id.StartsWith("snd_el_jp_", StringComparison.OrdinalIgnoreCase))
                return TsundereConfig.AllowElevenJapanese;
            if (item.Id.StartsWith("snd_el_ru_", StringComparison.OrdinalIgnoreCase))
                return TsundereConfig.AllowElevenRussian;
            return TsundereConfig.AllowElevenJapanese || TsundereConfig.AllowElevenRussian;
        }

        private static List<TsundereSoundEntry> GetFilteredElevenEntries()
        {
            var filtered = new List<TsundereSoundEntry>(ElevenEntries.Count);
            for (int i = 0; i < ElevenEntries.Count; i++)
            {
                var item = ElevenEntries[i];
                if (IsAllowedByVoiceConfig(item))
                    filtered.Add(item);
            }
            return filtered;
        }

        private static List<TsundereSoundEntry> FilterByVoiceConfig(List<TsundereSoundEntry> pool)
        {
            var filtered = new List<TsundereSoundEntry>(pool.Count);
            for (int i = 0; i < pool.Count; i++)
            {
                var item = pool[i];
                if (IsAllowedByVoiceConfig(item))
                    filtered.Add(item);
            }
            return filtered;
        }

        private static TsundereSoundEntry PickFromCategoryAvoiding(TsundereSoundCategory category, Queue<string> globalRecent)
        {
            if (!ByCategory.TryGetValue(category, out var rawPool) || rawPool.Count == 0)
                return null;
            List<TsundereSoundEntry> pool = FilterByVoiceConfig(rawPool);
            if (pool.Count == 0)
                pool = rawPool;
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
            var list = new List<TsundereSoundEntry>(96)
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
                Make(IdQuestCallKill, TsundereSoundCategory.QuestCall, TsundereActStyle.MorningAlarmTantrum,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.92f, 9.61f,
                    "ЕЩЕ РАЗ ПОЗВОНИШЬ - ПОЖАЛЕЕШЬ! Кто там отвлекает МОЕГО ранчера?!",
                    "CALL ONE MORE TIME AND REGRET IT! Who dares distract MY rancher?!"),
                Make(IdQuestCallHotline, TsundereSoundCategory.QuestCall, TsundereActStyle.BatiaSwagger,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein, 0.88f, 11.00f,
                    "Алло, станция связи? Бросай трубку, квесты подождут, а мои бантики - нет!",
                    "Hello, comm station? Hang up right now, quests can wait, my ribbons cannot!"),

                // --- 4. Anime Reactions & Songs (13) ---
                Make(IdNomNom, TsundereSoundCategory.AnimeReaction, TsundereActStyle.MinecraftChomp,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.FoodCrumbs, 0.90f, 1.49f,
                    "Ням-ням-ням... Ну ладно, три звезды Мишлен из пяти, не зазнавайся!",
                    "Nom-nom-nom... Fine, three Michelin stars out of five, don't get smug!"),
                Make(IdTsunSong, TsundereSoundCategory.AnimeSong, TsundereActStyle.IdolTsunDance,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.MusicNotes, 0.92f, 17.81f,
                    "Я не дере, я цун-цундере! Отвернись, я тут вообще-то репетирую соло!",
                    "Not a dere, tsun-tsundere! Look away, this is a strictly private idol rehearsal!"),
                Make(IdWakeup, TsundereSoundCategory.AnimeReaction, TsundereActStyle.MorningAlarmTantrum,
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
                Make(IdAnimeAh, TsundereSoundCategory.AnimeReaction, TsundereActStyle.YameteShiver,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.86f, 0.57f,
                    "Ах!! Бестактная! Перед тем как хватать принцессу, подают заявку!",
                    "Ah!! So rude! You need a signed permit before grabbing jelly royalty!"),
                Make(IdSempai, TsundereSoundCategory.AnimeReaction, TsundereActStyle.YameteShiver,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts, 0.86f, 1.88f,
                    "С-семпай?! Отойди на два метра, а то у меня щеки расплавят загон!",
                    "S-sempai?! Step back two meters before my blush melts the corral walls!"),
                Make(IdJoJo, TsundereSoundCategory.AnimeSong, TsundereActStyle.JoJoMenacingPose,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.92f, 8.50f,
                    "АЙ-ЯЙ-ЯЙ-ЯЙ! Пробудились древние бантики! Узри угрожающую позу цундере!",
                    "AYAYAYAY! Awaken, my crimson ribbons! Behold my menacing tsundere stance!"),
                Make(IdRomance, TsundereSoundCategory.AnimeSong, TsundereActStyle.SaxophoneRomance,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts, 0.90f, 5.81f,
                    "Саксофон?! Н-нет, это не романтика, просто акустика в загоне странная!",
                    "Saxophone?! N-no, it's not romantic, the corral acoustics are just weirdly smooth!"),

                // --- 5. Meme Reactions & Songs (48) ---
                Make("snd_meme_9convert", TsundereSoundCategory.MemeSong, TsundereActStyle.ChekushkaFolkHop,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.86f, 8.50f,
                    "Бит сам включился - не смей говорить, что я смешно притопываю!",
                    "The beat started by itself - don't you dare call my footwork goofy!"),
                Make("snd_meme_zhenshchina", TsundereSoundCategory.MemeReaction, TsundereActStyle.PanicZhenshchina,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.82f, 8.50f,
                    "АААААА ЖЕНЩИНА С ВАКПАКОМ! Тревога по всем Радужным Полям, врассыпную!",
                    "AAAAAA WOMAN WITH A VACPACK! Red alert across Rainbow Fields, scatter!"),
                Make("snd_meme_monster_kill", TsundereSoundCategory.MemeReaction, TsundereActStyle.BatiaSwagger,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein, 0.88f, 2.74f,
                    "МОНСТЕР КИЛЛ! Разнесла твою самооценку одним взглядом, бака!",
                    "MONSTER KILL! Obliterated your ego with a single side-eye, baka!"),
                Make("snd_meme_bobuliatsiia", TsundereSoundCategory.MemeSong, TsundereActStyle.BobuliatsiiaChaos,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.86f, 8.80f,
                    "Протокол Бобуляция активирован! Держите плорты, сейчас будет хаос!",
                    "Protocol Bobuliatsiia engaged! Secure your plorts, pure chaos inbound!"),
                Make("snd_meme_cat_laugh", TsundereSoundCategory.MemeReaction, TsundereActStyle.LaughGiggle,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.None, 0.86f, 3.30f,
                    "Пф-ха-ха-ха! Ты правда промахнулась фруктом в упор?! Гений!",
                    "Pff-ha-ha-ha! You really missed a point-blank fruit toss?! Pure genius!"),
                Make("snd_meme_da_zavali", TsundereSoundCategory.MemeReaction, TsundereActStyle.MorningAlarmTantrum,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.86f, 3.08f,
                    "Да тише ты уже! Из-за твоего шума у меня ахогэ в узел завязалось!",
                    "Pipe down already! Your racket just tied my ahoge into a knot!"),
                Make("snd_meme_dimon", TsundereSoundCategory.MemeSong, TsundereActStyle.EagleDiveScream,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.MusicNotes, 0.80f, 8.70f,
                    "ДИМООООН! Включаем драматический слоу-мо побег из загона!",
                    "DIMOOOON! Cue the tragic slow-motion corral breakout soundtrack!"),
                Make("snd_meme_chekushka", TsundereSoundCategory.MemeSong, TsundereActStyle.ChekushkaFolkHop,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.85f, 9.30f,
                    "Оп-оп, вприсядку! Даже элитный аниме-слайм не устоит перед таким басом!",
                    "Hop-hop, folk-squat overdrive! Even an elite anime slime can't resist this bass!"),
                Make("snd_meme_est_probitie", TsundereSoundCategory.MemeReaction, TsundereActStyle.BatiaSwagger,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein, 0.90f, 1.08f,
                    "Есть пробитие! Прямо сквозь твою броню равнодушия, бака!",
                    "Armor penetrated! Straight through your oblivious shell, baka!"),
                Make("snd_meme_fart_funk", TsundereSoundCategory.MemeSong, TsundereActStyle.BobuliatsiiaChaos,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.84f, 9.00f,
                    "Это не я! Это... это сабвуфер под загоном барахлит, честно!",
                    "That wasn't me! That's... that's the corral subwoofer glitching, I swear!"),
                Make("snd_meme_gimn_ukrainy", TsundereSoundCategory.MemeSong, TsundereActStyle.MarchParade,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.86f, 9.00f,
                    "Смирно! Всем слаймам равнение на королевский бантик, парад открыт!",
                    "Atten-tion! All slimes eyes front on the royal ribbon, parade begins!"),
                Make("snd_meme_goida", TsundereSoundCategory.MemeReaction, TsundereActStyle.EagleDiveScream,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.88f, 1.48f,
                    "ГОЙДА! Боевой клич 50-сантиметровой ярости с двумя хвостиками!",
                    "GOIDA! The battle cry of 50 centimeters of pure twintail fury!"),
                Make("snd_meme_hub_intro", TsundereSoundCategory.MemeReaction, TsundereActStyle.SaxophoneRomance,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.86f, 2.93f,
                    "ЭЙ!! Почему ты так подозрительно быстро узнала этот ритм, извращенка?!",
                    "HEY!! Why did you recognize that drum beat in 0.2 seconds, weirdo?!"),
                Make("snd_meme_turbina", TsundereSoundCategory.MemeSong, TsundereActStyle.HairRuffleFix,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.84f, 8.80f,
                    "ТУРБИНА ДУЕТ ПРЯМО В ЛОКОНЫ! Вырубай реактивную тягу, я час их крутила!",
                    "JET TURBINE STRAIGHT INTO MY CURLS! Kill the thrust, I spent an hour styling them!"),
                Make("snd_meme_triada", TsundereSoundCategory.MemeReaction, TsundereActStyle.BatiaSwagger,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.84f, 6.74f,
                    "Цензура пикает, потому что ты довела приличного слайма до ручки!",
                    "The censor bleeps are YOUR fault for pushing a classy slime this far!"),
                Make("snd_meme_tf2_klass", TsundereSoundCategory.MemeReaction, TsundereActStyle.LaughGiggle,
                    TsundereFaceExpr.Happy, TsundereEmoteKind.MusicNotes, 0.88f, 3.57f,
                    "Класс! Прям как во втором Team Fortress, только шапок еще больше!",
                    "Awesome! Just like Team Fortress 2, except my hair ribbons cost more!"),
                Make("snd_meme_samokat", TsundereSoundCategory.MemeSong, TsundereActStyle.PhonkDriftSpin,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.86f, 8.80f,
                    "Лечу на самокате по Оранжерее! Тормозов нет, уступай дорогу!",
                    "Blasting past the Conservatory on a scooter! No brakes, clear the lane!"),
                Make("snd_meme_lobotomy", TsundereSoundCategory.MemeReaction, TsundereActStyle.LobotomyTwitch,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.86f, 6.20f,
                    "Мой последний нейрон вышел из чата... Ошибка 404: цундере зависла.",
                    "My final braincell left the chat... Error 404: tsundere stopped responding."),
                Make("snd_meme_brain_fart", TsundereSoundCategory.MemeReaction, TsundereActStyle.SleepyHeadNod,
                    TsundereFaceExpr.Blink, TsundereEmoteKind.SweatDrop, 0.84f, 9.00f,
                    "М-м-м... я не сплю... я просто... забыла, за что на тебя злилась... ХА?!",
                    "M-mm... I am not dozing off... I just... forgot why I was mad at you... HUH?!"),
                Make("snd_meme_meow_long", TsundereSoundCategory.MemeReaction, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts, 0.90f, 1.28f,
                    "М-я-я-у... Я не котик! Просто горло пересохло без кубнички!",
                    "M-e-o-w... Not a kitty! My throat is just dry from a cuberry shortage!"),
                Make("snd_meme_mama_pokakal", TsundereSoundCategory.MemeReaction, TsundereActStyle.PanicZhenshchina,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.84f, 9.20f,
                    "Я ВЫДАЛА ПЛОРТ-СЕРДЕЧКО! Отвернись немедленно, нечего глазеть!",
                    "I DROPPED A HEART PLORT! Turn around immediately, stop staring!"),
                Make("snd_meme_meow_short", TsundereSoundCategory.MemeReaction, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Happy, TsundereEmoteKind.FloatingHearts, 0.90f, 0.21f,
                    "Мяу! ...Подпиши соглашение о неразглашении, живо!",
                    "Meow! ...Sign this non-disclosure agreement right now!"),
                Make("snd_meme_mogged", TsundereSoundCategory.MemeReaction, TsundereActStyle.CameraIdolPose,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.None, 0.88f, 3.75f,
                    "Щелк! Снимай лучший ракурс - тебя только что переиграла желешка с бантиком.",
                    "Snap! Catch my good angle - you just got mogged by a jelly ball in ribbons."),
                Make("snd_meme_nuaggh_scream", TsundereSoundCategory.MemeReaction, TsundereActStyle.EagleDiveScream,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.AngerVein, 0.84f, 3.55f,
                    "НУААААГХ!! Не подкрадывайся со спины, чуть колокольчик не проглотила!",
                    "NUAAAGH!! Quit sneaking up behind me, I almost swallowed my neck bell!"),
                Make("snd_meme_pokazyval", TsundereSoundCategory.MemeReaction, TsundereActStyle.PanicZhenshchina,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.84f, 8.80f,
                    "СКАНДАЛ НА РАНЧО! Закройте глаза розовым слаймам, здесь дети!",
                    "RANCH SCANDAL! Cover the Pink Slimes' eyes, there are kids here!"),
                Make("snd_meme_perduliatsiia", TsundereSoundCategory.MemeSong, TsundereActStyle.BobuliatsiiaChaos,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.85f, 8.80f,
                    "Пердуляция в прямом эфире! Акустика Оранжереи трещит по швам!",
                    "Chaos acoustics live on air! The Conservatory walls are rattling!"),
                Make("snd_meme_popue", TsundereSoundCategory.MemeReaction, TsundereActStyle.LaughGiggle,
                    TsundereFaceExpr.Happy, TsundereEmoteKind.None, 0.88f, 0.77f,
                    "Попуэ! Попробуй засмеяться - получишь хвостиком по носу!",
                    "Popue! Laugh one single time and you get a twintail slap!"),
                Make("snd_meme_punch", TsundereSoundCategory.MemeReaction, TsundereActStyle.BatiaSwagger,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.90f, 0.58f,
                    "БАМ! Профилактический тумак за то, что смотрела на других слаймов!",
                    "POW! Preventive bonk for glancing at other slimes!"),
                Make("snd_meme_bomba_vzryv", TsundereSoundCategory.MemeReaction, TsundereActStyle.EagleDiveScream,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.AngerVein, 0.86f, 3.38f,
                    "БУМ! Критический перегрев цундере! Эвакуируйте загон!",
                    "BOOM! Critical tsundere meltdown! Evacuate the corral!"),
                Make("snd_meme_budilnik", TsundereSoundCategory.MemeSong, TsundereActStyle.MorningAlarmTantrum,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.86f, 8.80f,
                    "ПОДЪЕМ, ЛЕНТЯЙКА! Отныне я твой будильник без кнопки отложить!",
                    "WAKE UP, SLACKER! I am now your alarm clock with no snooze button!"),
                Make("snd_meme_sad_meow", TsundereSoundCategory.MemeSong, TsundereActStyle.SadViolinPuddle,
                    TsundereFaceExpr.Cry, TsundereEmoteKind.SweatDrop, 0.88f, 9.00f,
                    "Мяу-мяу-мяу... Ну и иди к своим котам, я просто растаю в лужицу...",
                    "Meow-meow-meow... Go pet your Tabbies then, I'll just melt into a puddle..."),
                Make("snd_meme_batia_doma", TsundereSoundCategory.MemeReaction, TsundereActStyle.BatiaSwagger,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.AngerVein, 0.88f, 5.86f,
                    "Салют! Главный авторитет загона вернулся - тащите кубничку!",
                    "Oi! The undisputed corral boss is home - bring out the cuberries!"),
                Make("snd_meme_sania", TsundereSoundCategory.MemeSong, TsundereActStyle.ChekushkaFolkHop,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.82f, 8.50f,
                    "Эй, там! Хватит делать вид, что ты меня не слышишь, иди сюда!",
                    "Hey you! Quit pretending you didn't hear me and walk over here!"),
                Make("snd_meme_shocked", TsundereSoundCategory.MemeReaction, TsundereActStyle.DazzledShield,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.88f, 1.23f,
                    "АЙ, ГЛАЗА! Выключи прожектор, я тебе не светоотражатель!",
                    "MY EYES! Kill the spotlight, I am not a roadside reflector!"),
                Make("snd_meme_sosat_amerika", TsundereSoundCategory.MemeSong, TsundereActStyle.MarchParade,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.84f, 9.00f,
                    "Торжественный марш! Всем слаймам равнение на мои элитные локоны!",
                    "Grand march! Every slime on this ranch salute my elite drill-curls!"),
                Make("snd_meme_soundpad", TsundereSoundCategory.MemeSong, TsundereActStyle.BobuliatsiiaChaos,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.85f, 8.50f,
                    "Кто пустил слайма за пульт саундпада?! Поздно, я жму все кнопки!",
                    "Who let a slime near the soundboard?! Too late, pressing every button!"),
                Make("snd_meme_ston_rashidy", TsundereSoundCategory.MemeReaction, TsundereActStyle.YameteShiver,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.SweatDrop, 0.78f, 4.07f,
                    "ВЫКЛЮЧИ ЭТО НЕМЕДЛЕННО! У меня бантики сейчас сгорят от стыда!",
                    "TURN THAT OFF RIGHT NOW! My bows are about to ignite from embarrassment!"),
                Make("snd_meme_max_verstappen", TsundereSoundCategory.MemeSong, TsundereActStyle.PhonkDriftSpin,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.90f, 7.64f,
                    "ТУ-ТУ-ТУ-ДУ! МАКС ФЕРСТАППЕН! Новый рекорд круга по загону!",
                    "DU-DU-DU-DU! MAX VERSTAPPEN! New lap record around the corral!"),
                Make("snd_meme_uzbeki_spiat", TsundereSoundCategory.MemeReaction, TsundereActStyle.StealthNinjaSquat,
                    TsundereFaceExpr.Blink, TsundereEmoteKind.SweatDrop, 0.90f, 4.55f,
                    "Тссс... Режим плоского блинчика-ниндзя. Ты меня вообще не видишь...",
                    "Shhh... Flat ninja-pancake stealth mode. You see nothing here..."),
                Make("snd_meme_shchibonka", TsundereSoundCategory.MemeReaction, TsundereActStyle.LobotomyTwitch,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.88f, 2.61f,
                    "Вместо мыслей одна шибонка! Вот до чего доводит дефицит ягод!",
                    "Zero thoughts, pure jelly static! This is what berry deprivation does!"),
                Make("snd_meme_vania", TsundereSoundCategory.MemeSong, TsundereActStyle.ChekushkaFolkHop,
                    TsundereFaceExpr.Elated, TsundereEmoteKind.MusicNotes, 0.82f, 8.80f,
                    "Турбо-подскок! Пробиваю сетку крыши на чистом энтузиазме!",
                    "Turbo bounce mode! Testing the air net warranty on pure hype!"),
                Make("snd_meme_vinks_fonk", TsundereSoundCategory.MemeSong, TsundereActStyle.IdolTsunDance,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.MusicNotes, 0.86f, 9.00f,
                    "Винкс-фонк! Волшебное превращение в самого дерзкого слайма на острове!",
                    "Winx Phonk! Magical girl transformation into the sassiest slime on Rainbow Island!"),
                Make("snd_meme_sobachka", TsundereSoundCategory.MemeReaction, TsundereActStyle.TalkBounce,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.SweatDrop, 0.86f, 9.00f,
                    "Вот такая вот суровая реальность ранчера, собачка... Смирись!",
                    "Such is the harsh life of a slime rancher, buddy... Accept your fate!"),
                Make("snd_meme_weird_route", TsundereSoundCategory.MemeReaction, TsundereActStyle.JoJoMenacingPose,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.SweatDrop, 0.88f, 1.43f,
                    "...Подожди. Ты только что открыла секретный Странный Рут?!",
                    "...Hold on. Did you seriously just unlock the Weird Route?!"),
                Make("snd_meme_wrong_buzzer", TsundereSoundCategory.MemeReaction, TsundereActStyle.PickyFoodKick,
                    TsundereFaceExpr.Angry, TsundereEmoteKind.AngerVein, 0.88f, 1.11f,
                    "БЗЗЗ! НЕПРАВИЛЬНАЯ ЕДА! Забирай эту дрянь обратно и неси кубничку!",
                    "BZZZT! WRONG MENU! Kick that junk away and bring me cuberries!"),
                Make("snd_meme_zaika_davai", TsundereSoundCategory.MemeSong, TsundereActStyle.IdolTsunDance,
                    TsundereFaceExpr.Blush, TsundereEmoteKind.FloatingHearts, 0.84f, 8.50f,
                    "Зайка, давай! ...Кхм, это я не тебе пою, не вздумай краснеть!",
                    "Come on, bunny! ...Ahem, I am NOT singing to you, stop blushing!"),
                Make("snd_meme_elmo_god", TsundereSoundCategory.MemeReaction, TsundereActStyle.ElmoGodAscension,
                    TsundereFaceExpr.Smug, TsundereEmoteKind.None, 0.88f, 9.20f,
                    "Здравствуйте, ничтожные смертные! Узрите вознесение Богини Желе!",
                    "Greetings, insignificant mortals! Witness the ascension of the Jelly Goddess!"),
                Make("snd_meme_zvuk_orla", TsundereSoundCategory.MemeReaction, TsundereActStyle.EagleDiveScream,
                    TsundereFaceExpr.Shock, TsundereEmoteKind.None, 0.88f, 5.51f,
                    "КРИК ОРЛА! Свободный полет над всем Радужным Островом!",
                    "EAGLE SCREECH! Majestic freedom soaring above Rainbow Island!")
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
