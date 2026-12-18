using MelonLoader;

namespace TsundereSlime
{
    public enum TsundereVoiceLanguage
    {
        Japanese = 0,
        Russian = 1,
        JapaneseAndRussian = 2,
        JpBlipsOnly = 3,
        Off = 4
    }

    public static class TsundereConfig
    {
        public static MelonPreferences_Category Category;
        public static MelonPreferences_Entry<bool> Enabled;
        public static MelonPreferences_Entry<float> SpawnShare;
        public static MelonPreferences_Entry<bool> SpeechBubbles;
        public static MelonPreferences_Entry<float> SpeechCooldown;
        public static MelonPreferences_Entry<bool> StareBlush;
        public static MelonPreferences_Entry<bool> JealousyBoop;
        public static MelonPreferences_Entry<int> PinchDamage;
        public static MelonPreferences_Entry<bool> DereGifts;
        public static MelonPreferences_Entry<bool> DereCalmAura;
        public static MelonPreferences_Entry<bool> Diagnostics;

        // v2.0 Audio, Choreography, Vacpack Inventory Chat, Quest Call & Curl Physics Settings
        public static MelonPreferences_Entry<TsundereVoiceLanguage> VoiceoverLanguage;
        public static MelonPreferences_Entry<float> MaxSoundDistance;
        public static MelonPreferences_Entry<float> SoundVolume;
        public static MelonPreferences_Entry<bool> RandomMemeSounds;
        public static MelonPreferences_Entry<float> MemeIntervalSeconds;
        public static MelonPreferences_Entry<bool> InventoryChat;
        public static MelonPreferences_Entry<bool> QuestCallSound;
        public static MelonPreferences_Entry<bool> JapaneseTalkVoice;
        public static MelonPreferences_Entry<bool> CurlJumpPhysics;
        public static MelonPreferences_Entry<bool> RadiantEnabled;
        public static MelonPreferences_Entry<int> ConfigRevision;

        // v4.1.0 Wild Spawn Homes, Plort Market Plushie Toy & Absurd 3D Prop Theater
        public static MelonPreferences_Entry<bool> SpawnHomes;
        public static MelonPreferences_Entry<bool> GuaranteedHabitatGroves;
        public static MelonPreferences_Entry<bool> PlortMarketToySpawn;
        public static MelonPreferences_Entry<bool> AbsurdPropSkits;
        public static MelonPreferences_Entry<bool> CalmInCorral;

        public static TsundereVoiceLanguage CurrentVoiceLanguage =>
            VoiceoverLanguage != null ? VoiceoverLanguage.Value : TsundereVoiceLanguage.Japanese;

        public static bool AllowElevenJapanese =>
            CurrentVoiceLanguage == TsundereVoiceLanguage.Japanese ||
            CurrentVoiceLanguage == TsundereVoiceLanguage.JapaneseAndRussian;

        public static bool AllowElevenRussian =>
            CurrentVoiceLanguage == TsundereVoiceLanguage.Russian ||
            CurrentVoiceLanguage == TsundereVoiceLanguage.JapaneseAndRussian;

        public static bool AllowJpTalkBlips =>
            CurrentVoiceLanguage == TsundereVoiceLanguage.Japanese ||
            CurrentVoiceLanguage == TsundereVoiceLanguage.JapaneseAndRussian ||
            CurrentVoiceLanguage == TsundereVoiceLanguage.JpBlipsOnly;

        public static bool IsPhraseVoiceMuted =>
            CurrentVoiceLanguage == TsundereVoiceLanguage.Off;

        public static void Init()
        {
            Category = MelonPreferences.CreateCategory("TsundereSlime", "Tsundere Slime");
            Enabled = Category.CreateEntry("Enabled", true, "Enable the Tsundere Slime (requires restart)");
            SpawnShare = Category.CreateEntry("SpawnShare", 0.08f, "Wild spawn share (0..0.9) across Rainbow Fields, Starlight Strand, Ember Valley, and Powderfall Bluffs");
            SpeechBubbles = Category.CreateEntry("SpeechBubbles", true, "Show animated speech bubbles above Tsundere slimes");
            SpeechCooldown = Category.CreateEntry("SpeechCooldown", 8.0f, "Minimum seconds between ambient/reactive speech bubbles per slime");
            StareBlush = Category.CreateEntry("StareBlush", true, "Turn away in a huff and blush when the player stares directly at her, refusing to eat until they look away");
            JealousyBoop = Category.CreateEntry("JealousyBoop", true, "Get jealous when the player holds or pampers rival slimes and deliver a comic baka boop");
            PinchDamage = Category.CreateEntry("PinchDamage", 4, "Comic pinch damage dealt by an agitated Tsundere slime within 2.6m (0 = disabled)");
            DereGifts = Category.CreateEntry("DereGifts", true, "Reluctantly toss a bonus Tsundere plort gift toward the player at high trust or after favorite meals");
            DereCalmAura = Category.CreateEntry("DereCalmAura", true, "Gently soothe nearby slimes' agitation and fear while in SecretDere mood");
            Diagnostics = Category.CreateEntry("Diagnostics", true, "Enable UserData/TsundereSlime/cmd.txt polling and dev commands");

            VoiceoverLanguage = Category.CreateEntry("VoiceoverLanguage", TsundereVoiceLanguage.Japanese,
                "Voiceover language for Tsundere Slime phrases: Japanese (default), Russian, JapaneseAndRussian, JpBlipsOnly, or Off");
            MaxSoundDistance = Category.CreateEntry("MaxSoundDistance", 11.0f, "Maximum 3D distance in meters at which Tsundere Slime voices, songs, and meme skits are audible");
            SoundVolume = Category.CreateEntry("SoundVolume", 0.85f, "Master volume (0..1) for Tsundere Slime anime/meme voices, songs, and quest-call reactions");
            RandomMemeSounds = Category.CreateEntry("RandomMemeSounds", true, "Allow Tsundere slimes within hearing range to perform spontaneous anime/meme skits and synchronized backup dances");
            MemeIntervalSeconds = Category.CreateEntry("MemeIntervalSeconds", 48.0f, "Average interval in seconds between spontaneous proximity anime/meme skits");
            InventoryChat = Category.CreateEntry("InventoryChat", true, "Show Vacpack pocket chat HUD and reactions while carrying Tsundere slimes");
            QuestCallSound = Category.CreateEntry("QuestCallSound", true, "Play Tsundere's jealous call reaction when answering Comm Station / Holo-Projector rancher calls");
            JapaneseTalkVoice = Category.CreateEntry("JapaneseTalkVoice", true, "Play short Japanese anime vocal blips when Tsundere speech bubbles appear");
            CurlJumpPhysics = Category.CreateEntry("CurlJumpPhysics", true, "Enable dynamic spring-damper jump, landing, and spin bounce physics on twin-tail drill-curls and ahoge");
            RadiantEnabled = Category.CreateEntry("RadiantEnabled", true, "Enable wild Radiant Tsundere Slime spawns, Radiant Largos, and Radiant Slimepedia entry");
            ConfigRevision = Category.CreateEntry("ConfigRevision", 0, "Internal config schema revision");

            SpawnHomes = Category.CreateEntry("SpawnHomes", true, "Enable deterministic Tsundere Home Groves (32% of wild spawners boosted 4x across 4 wild zones)");
            GuaranteedHabitatGroves = Category.CreateEntry("GuaranteedHabitatGroves", true, "Spawn 2 welcoming wild Tsundere slimes when approaching an empty Home Grove");
            PlortMarketToySpawn = Category.CreateEntry("PlortMarketToySpawn", true, "Spawn Baka-Ribbon Tsundere Plushie by the Conservatory Plort Market and dispense bonus plushies on Tsundere Plort sales");
            AbsurdPropSkits = Category.CreateEntry("AbsurdPropSkits", true, "Enable 3D Absurd Prop Theater skits (airplane crash, scooter, tank, helm, bonk hammer, UFO, sax, JoJo, alarm clock)");
            CalmInCorral = Category.CreateEntry("CalmInCorral", true, "Disable anger, jealous tantrums, comic pinch attacks, rivalry fights, and harsh/angry meme skits while inside a corral");

            if (ConfigRevision.Value < 2)
            {
                ConfigRevision.Value = 2;
                if (MemeIntervalSeconds.Value <= 25.0f)
                    MemeIntervalSeconds.Value = 48.0f;
                Save();
            }
        }

        public static TsundereVoiceLanguage CycleVoiceLanguage()
        {
            TsundereVoiceLanguage next;
            switch (CurrentVoiceLanguage)
            {
                case TsundereVoiceLanguage.Japanese: next = TsundereVoiceLanguage.Russian; break;
                case TsundereVoiceLanguage.Russian: next = TsundereVoiceLanguage.JapaneseAndRussian; break;
                case TsundereVoiceLanguage.JapaneseAndRussian: next = TsundereVoiceLanguage.JpBlipsOnly; break;
                case TsundereVoiceLanguage.JpBlipsOnly: next = TsundereVoiceLanguage.Off; break;
                default: next = TsundereVoiceLanguage.Japanese; break;
            }
            SetVoiceLanguage(next);
            return next;
        }

        public static void SetVoiceLanguage(TsundereVoiceLanguage lang)
        {
            if (VoiceoverLanguage != null) VoiceoverLanguage.Value = lang;
            Save();
        }

        public static void Save()
        {
            try { if (Category != null) Category.SaveToFile(false); } catch { }
        }
    }
}
