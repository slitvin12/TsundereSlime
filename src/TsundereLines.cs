using System;
using System.Collections.Generic;
using Il2Cpp;
using UnityEngine.Localization.Settings;

namespace TsundereSlime
{
    public enum TsundereMood
    {
        ProudTsun = 0,
        PoutTurnAway = 1,
        JealousTantrum = 2,
        FlusteredBlush = 3,
        SecretDere = 4
    }

    public enum TsundereTrigger
    {
        Idle = 0,
        StareClose = 1,
        StareEatRefuse = 2,
        WalkAway = 3,
        FedNormal = 4,
        FedFavorite = 5,
        Hungry = 6,
        VacTug = 7,
        WaterSpray = 8,
        JealousNearby = 9,
        ToyGift = 10,
        DereGift = 11,
        HighTrustDere = 12,
        BeatrixSprint = 13,
        BeatrixJump = 14,
        BeatrixJetpack = 15,
        BeatrixSneak = 16,
        BeatrixSpin = 17,
        BeatrixPulse = 18,
        BeatrixAfk = 19,
        BeatrixWakeUp = 20,
        BeatrixHurt = 21,
        BeatrixArrive = 22,
        InvCaptured = 23,
        InvSelected = 24,
        InvScrolledPast = 25,
        InvCrowded = 26,
        InvRivalNeighbor = 27,
        InvShaken = 28,
        InvFiredOut = 29,
        InvPocketIdle = 30,
        QuestCallInterrupt = 31,
        HitByObject = 32,
        WrongFoodSnub = 33,
        FlashlightBlind = 34,
        TarrPanic = 35,
        NightDrowsy = 36,
        LargoGrowShock = 37,
        TsundereRivalChat = 38,
        PhotoPose = 39,
        RainWindFuss = 40
    }

    public static class TsundereLines
    {
        private readonly struct LineEntry
        {
            public readonly TsundereMood? Mood;
            public readonly string En;
            public readonly string Ru;

            public LineEntry(TsundereMood? mood, string en, string ru)
            {
                Mood = mood;
                En = en;
                Ru = ru;
            }
        }

        private static readonly System.Random Rng = new System.Random();
        private static readonly Dictionary<TsundereTrigger, List<int>> Bags = new Dictionary<TsundereTrigger, List<int>>();
        private static readonly Dictionary<TsundereTrigger, int> LastPicked = new Dictionary<TsundereTrigger, int>();

        private static readonly Dictionary<TsundereTrigger, LineEntry[]> Lines = new Dictionary<TsundereTrigger, LineEntry[]>
        {
            [TsundereTrigger.Idle] = new[]
            {
                new LineEntry(TsundereMood.ProudTsun,
                    "Hmph! Don't act like I hopped over here for you!",
                    "Хмпф! Даже не думай, будто я припрыгала сюда ради тебя!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "My twin-tails? The breeze messed them up! I'm NOT fixing them for you!",
                    "Хвостики? Пф, просто ветер растрепал! Не ради тебя я их поправляю!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "I'm NOT waiting for Cuberries... I'm just busy ignoring you.",
                    "Я вовсе НЕ жду кубничку... просто занята тем, что тебя игнорирую."),
                new LineEntry(TsundereMood.ProudTsun,
                    "Hands off the vacpack, rancher! These drill-curls aren't for sucking up!",
                    "Руки прочь от вакпака, фермер! Эти локоны не для твоего пылесоса!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "W-what?! I wasn't humming! You're imagining things!",
                    "Ч-чего?! Я вовсе не напевала! Тебе показалось!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Fine, this corral isn't completely awful... t-that's not a compliment!",
                    "Ладно, в этом загоне хотя бы не скучно... н-но это не комплимент!")
            },

            [TsundereTrigger.StareClose] = new[]
            {
                new LineEntry(TsundereMood.PoutTurnAway,
                    "S-stop staring at me like that!! B-baka!",
                    "П-перестань на меня так пялиться!! Д-дурак!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Wh-why are you looking so close?! My face is NOT red!",
                    "З-зачем так близко смотришь?! Моё лицо ВОВСЕ не красное!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Hmph! Eyes elsewhere, rancher! Who gave you permission to stare?!",
                    "Хмпф! Глаза отведи, фермер! Кто вообще разрешал глазеть?!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "D-don't stare at my ribbons!! They just happened to tie themselves neatly!!",
                    "Н-не пялься на мои бантики!! Они просто случайно идеально завязаны!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Are you memorizing my face or something?! Creep! Turn around!",
                    "Ты что, меня разглядывать вздумал?! Нахал! Отвернись сейчас же!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Hmph, I'm turning around! Stop grinning at the back of my head!!",
                    "Хмпф, я отворачиваюсь! И хватит так ухмыляться мне в спину!!")
            },

            [TsundereTrigger.StareEatRefuse] = new[]
            {
                new LineEntry(TsundereMood.PoutTurnAway,
                    "I am NOT eating while you watch me!! Look away first!",
                    "Я НЕ буду есть, пока ты смотришь!! Сначала отвернись!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "I do NOT eat with an audience! I have a reputation — turn around!",
                    "При свидетелях не ем! У меня, между прочим, репутация — отвернись!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Nuh-uh! Not a single bite until those eyes are off me!",
                    "Ни за что! Ни кусочка не съем, пока ты не отведёшь взгляд!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "I-I'm not shy about eating! I just hate an audience, okay?!",
                    "Я-я не стесняюсь есть! Просто не выношу зрителей, ясно?!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Hmph! Keep staring and that fruit can rot for all I care!",
                    "Хмпф! Будешь пялиться — пусть этот фрукт хоть протухнет!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Turn around already!! M-my stomach is definitely NOT growling!",
                    "Да отвернись ты уже!! У меня в животе ВОВСЕ не урчит!")
            },

            [TsundereTrigger.WalkAway] = new[]
            {
                new LineEntry(TsundereMood.PoutTurnAway,
                    "H-hey! Leaving already?! N-not that I wanted you to stay!!",
                    "Э-эй! Уже уходишь?! Н-не то чтобы я хотела, чтобы ты остался!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Fine, walk away then! See if I care! ...Wait, come back a second!",
                    "Ну и уходи! Очень надо! ...Стой, вернись на секунду!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Oh, sure, stare at my sailor bow and just walk off! Unbelievable!",
                    "Ну конечно, нагляделся на мой чокер и ушёл! Невероятная наглость!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Don't think you can just wander off without saying goodbye, b-baka!",
                    "Не думай, что можно вот так уйти, даже не попрощавшись, д-дурак!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "I'm totally fine alone! ...H-hey, why are you walking away so fast?!",
                    "Мне и одной отлично! ...Эй, почему ты так быстро уходишь?!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Hmph... hurry back before I forget who feeds me, okay?",
                    "Хмпф... возвращайся поскорее, пока я не забыла, кто меня кормит, ладно?")
            },

            [TsundereTrigger.FedNormal] = new[]
            {
                new LineEntry(TsundereMood.ProudTsun,
                    "I-I only ate it so it wouldn't go to waste! Don't grin!",
                    "Я-я съела это только чтобы не пропало! И не ухмыляйся!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Pfft... edible, I guess. Barely a C-plus for presentation!",
                    "Пф... съедобно. С натяжкой на троечку с плюсом!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "It's not like your fruit tasted good or anything... hmph!",
                    "Не то чтобы твой фрукт был вкусным или типа того... хмпф!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Don't expect a thank-you just for tossing me fruit, b-baka!",
                    "Не жди «спасибо» за то, что просто кинул мне фрукт, д-дурак!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Tch... okay, maybe I was a little hungry. Wipe that smirk off!",
                    "Тц... ну ладно, чуть-чуть проголодалась. Закрой рот!"),
                new LineEntry(TsundereMood.SecretDere,
                    "You picked a decent one this time... n-not bad, rancher.",
                    "В этот раз ты выбрал неплохой... н-неплохо, фермер.")
            },

            [TsundereTrigger.FedFavorite] = new[]
            {
                new LineEntry(TsundereMood.FlusteredBlush,
                    "A C-Cuberry?! I didn't ask for it!! ...Why is it so sweet?!",
                    "К-кубничка?! Я ведь не просила!! ...Почему она такая вкусная?!"),
                new LineEntry(TsundereMood.SecretDere,
                    "N-no fair using Cuberries against me! You did that on purpose!!",
                    "Н-нечестно подкупать меня кубничкой! Ты это нарочно подстроил!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Mmph! Fine!! Maybe I like Cuberries a tiny little bit! Happy now?!",
                    "Ммпф! Ладно!! Может, мне чуть-чуть нравятся кубнички! Доволен?!"),
                new LineEntry(TsundereMood.SecretDere,
                    "H-how did you remember my favorite?! ...B-baka, I'm not smiling!",
                    "О-откуда ты запомнил мою любимую еду?! ...Д-дурак, я не улыбаюсь!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Stop looking so smug! Anyone would bounce for a ripe Cuberry!",
                    "Прекрати так самодовольно сиять! От спелой кубнички кто угодно запрыгает!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Ugh, fine! Two plorts, just so we're even — don't read into it!!",
                    "Ох, ладно! На два плорта, чтобы мы были в расчёте — ничего себе не выдумывай!!")
            },

            [TsundereTrigger.Hungry] = new[]
            {
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Hmph! Are you starving me on purpose?! Where's my fruit?!",
                    "Хмпф! Ты что, специально моришь меня голодом?! Где фрукты?!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "My tummy is NOT growling! ...Okay, feed me right now!!",
                    "У меня в животе НЕ урчит! ...Ладно, покорми меня немедленно!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Excuse me?! Zero-star service at the Conservatory! Where's my fruit?!",
                    "Простите?! Сервис в Оранжерее на ноль звёзд! Где мои фрукты?!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Don't just stand there! Bring me a Cuberry before I snap!",
                    "Не стой столбом! Тащи кубничку, пока я не разозлилась!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "A slime with twin-tails this fabulous shouldn't be starving, b-baka!!",
                    "Слайм с такими хвостиками не должен голодать, д-дурак!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Zero stars! Would not recommend this rancher! ...Feed me!!",
                    "Ноль звёзд! Не рекомендую этого фермера! ...Корми меня!!")
            },

            [TsundereTrigger.VacTug] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "Kyaa!! Put me down! Do NOT point that vacpack at me!!",
                    "Кья-я!! Немедленно отпусти! Не смей направлять на меня свой вакпак!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "H-hey!! You're messing up my twin-tails!! Let go!!",
                    "Э-эй!! Ты же мне все хвостики растреплешь!! Отпусти!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Hands off — nozzle off!! Who said you could pick me up?!",
                    "Убери свой пылесос!! Кто разрешал меня поднимать?!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "W-wait, that's way too close!! Drop me gently or else!!",
                    "С-стой, слишком близко!! Опусти аккуратно, а не то пожалеешь!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "I am NOT some plort you can just vacuum up, b-baka!!",
                    "Я тебе не плорт, чтобы просто пылесосить меня, д-дурак!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Unbelievable! Let me go right now before I pinch you!!",
                    "Неслыханно! Выпусти немедленно, пока я тебя не ущипнула!!")
            },

            [TsundereTrigger.WaterSpray] = new[]
            {
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Pwah!! C-cold! Fine, I'll calm down — stop splashing me!!",
                    "Пфух!! Х-холодно! Ладно, я успокоюсь — хватит брызгаться!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "My silk ribbons!! Do you have any idea how long I styled those?!",
                    "Мои шёлковые бантики!! Ты хоть знаешь, сколько я их поправляла?!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "B-baka!! I wasn't overheating, my cheeks are always this warm!",
                    "Д-дурак!! Я вовсе не перегрелась, у меня щёки всегда такие тёплые!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Hmph... fine, the cool splash actually felt kinda nice. Don't brag!",
                    "Фыр... ладно, прохладная водичка и правда освежила. Но молчи!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "What am I, a raging Tarr?! A splash wasn't necessary!!",
                    "Я что тебе, буйный варр?! Зачем сразу водой поливать?!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "S-so wet... don't look at me while my curls are dripping!!",
                    "М-мокрая вся... не смей смотреть, пока с локонов капает!!")
            },

            [TsundereTrigger.JealousNearby] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "Wh-who is THAT slime?! Carrying them right in front of me?!",
                    "Э-это ещё что за слайм?! Таскаешь его прямо у меня под носом?!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Oh, so you prefer OTHER slimes now?! Fine! Take this, b-baka!!",
                    "Ах, значит тебе ДРУГИЕ слаймы милее?! Ну держись, д-дурак!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Back off, rival!! This rancher's fruit belongs to ME! ...N-not the rancher!",
                    "Отойди отсюда, соперник!! Фрукты этого фермера МОИ! ...Н-не сам фермер!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "I'm NOT jealous!! That slime just looks ridiculously tacky!!",
                    "Я НЕ ревную!! Просто этот слайм выглядит до смешного безвкусно!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "You dare pamper someone else while I'm standing right here?!",
                    "Ты смеешь нянчиться с кем-то другим прямо у меня на глазах?!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Shoo! Shoo! Nobody asked for extra slimes around here!!",
                    "Брысь! Брысь! Никто не звал сюда лишних слаймов!!")
            },

            [TsundereTrigger.ToyGift] = new[]
            {
                new LineEntry(TsundereMood.FlusteredBlush,
                    "A plush toy... f-for me?! I didn't ask! ...It's kinda soft though.",
                    "Плюшевая игрушка... м-мне?! Я не просила! ...Но вообще-то она мягкая."),
                new LineEntry(TsundereMood.SecretDere,
                    "I'm only hugging it to test its stitching! Don't get cute ideas!",
                    "Я обнимаю её только чтобы проверить швы! Не выдумывай лишнего!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Hmph! Even a proud slime deserves a plushie... strictly for decor!",
                    "Хмпф! Ладно, даже гордому слайму положена игрушка... для декора!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Since you dragged it all the way here... fine, I'll babysit it!",
                    "Раз уж ты притащил её сюда... так и быть, присмотрю за ней!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Don't smile like that! I'm totally NOT naming this plushie!",
                    "Не улыбайся так! Я вовсе НЕ придумываю этой игрушке имя!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Okay, maybe your taste in toys isn't completely hopeless...",
                    "Ладно, вкус на игрушки у тебя, может, и не совсем безнадёжный..."),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "W-what is THAT plushie?! It does NOT look like me!! ...Why does it squeak so cute?!",
                    "Ч-что это за плюшка?! Она ВОВСЕ на меня не похожа!! ...Почему она так мило пищит?!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Crimson bows and twin-tails?! Flattering knockoff, b-baka — give it here!!",
                    "Алые бантики и два хвостика?! Наглая подделка, д-дурак — а ну дай сюда!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Squeak-squeak! Hey, that plushie's golden bell is totally copying my choker!!",
                    "Писк-писк! Эй, золотой колокольчик у этой игрушки нагло копирует мой чокер!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Did you grab this Baka-Ribbon plushie at the Plort Market?! ...Hmph, I'll confiscate it!",
                    "Ты добыл эту плюшевую Бака-Цундере у Маркета плортов?! ...Хмпф, конфискую!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Stop grinning!! I'm ONLY cuddling this mini-me because it's soft — NOT because it's cute!!",
                    "Хватит ухмыляться!! Я обнимаю эту мини-копию только за мягкость — вовсе не из-за милоты!!")
            },

            [TsundereTrigger.DereGift] = new[]
            {
                new LineEntry(TsundereMood.SecretDere,
                    "H-here! I only tossed this plort because it was in my way!!",
                    "Н-на! Я кинула этот плорт только потому, что он мне мешался!!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Take it before I change my mind, b-baka!! It's NOT a present!",
                    "Забирай, пока я не передумала, д-дурак!! И это ВОВСЕ не подарок!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "I had an extra plort lying around, okay?! Don't make a big deal of it!",
                    "У меня просто завалялся лишний плорт, ясно?! Не делай из этого сцену!"),
                new LineEntry(TsundereMood.SecretDere,
                    "It's heart-shaped by pure coincidence!! Just pick it up already!!",
                    "Он в форме сердечка чисто случайно!! Просто подбери его уже!!"),
                new LineEntry(TsundereMood.SecretDere,
                    "D-don't look at me! Just take the plort and pretend I dropped it!",
                    "Н-не смотри на меня! Просто забери плорт и сделай вид, что я его уронила!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "N-no, I wasn't waiting to give this to you!! Shut up and take it!!",
                    "Н-нет, я вовсе не ждала тебя, чтобы его отдать!! Молчи и бери!!")
            },

            [TsundereTrigger.HighTrustDere] = new[]
            {
                new LineEntry(TsundereMood.SecretDere,
                    "Listen... you're actually a pretty decent rancher. Don't tell anyone!",
                    "Слушай... ты вообще-то довольно неплохой фермер. Только никому ни слова!"),
                new LineEntry(TsundereMood.SecretDere,
                    "I guess... I don't mind when you visit. Only a little, okay?!",
                    "Пожалуй... я даже не против, когда ты заходишь. Совсем чуть-чуть, ясно?!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Hmph... if anyone messes with you, I'll pinch them for you. Probably.",
                    "Хмпф... если кто-то тебя обидит, я их ущипну за тебя. Наверное."),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "You're the only rancher allowed to fix my ribbons... b-baka.",
                    "Ты единственный фермер, кому можно поправлять мои бантики... д-дурак."),
                new LineEntry(TsundereMood.SecretDere,
                    "Hey... thanks for the Cuberries and all. N-not that I needed them!",
                    "Эй... спасибо за кубнички и всё такое. Н-не то чтобы они мне были нужны!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Stay a bit longer this time... just so the other slimes behave, obviously!",
                    "Задержись в этот раз подольше... исключительно чтобы остальные слаймы не баловались!")
            },

            [TsundereTrigger.BeatrixSprint] = new[]
            {
                new LineEntry(TsundereMood.PoutTurnAway,
                    "H-hey!! Slow down, you're messing up my twin-tails with that wind!!",
                    "Э-эй!! Помедленнее, ты мне ветром все хвостики растрепал!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "What's the big rush?! Running away from me or something, b-baka?!",
                    "Куда это ты несёшься?! От меня, что ли, убегаешь, д-дурак?!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Whoa, watch the dust!! I just brushed my silk ribbons!!",
                    "Эй, осторожнее с пылью!! Я только что бантики поправила!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Sprinting past without even saying hi?! Unbelievable!!",
                    "Пронёсся мимо и даже не поздоровался?! Неслыханно!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Hmph! Show-off! Think you can outrun a Cuberry delivery?!",
                    "Хмпф! Выпендрёжник! Думаешь, от доставки кубничек убежишь?!")
            },

            [TsundereTrigger.BeatrixJump] = new[]
            {
                new LineEntry(TsundereMood.ProudTsun,
                    "Are you mocking my hops?! My bounce is WAY cuter than yours!!",
                    "Ты что, мои прыжки передразниваешь?! Я прыгаю куда милее!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Stop bouncing around like a hyper Pink Slime, b-baka!!",
                    "Хватит скакать как неугомонный розовый слайм, д-дурак!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Hmph! Think you're a Cotton Slime now?! Watch where you land!",
                    "Хмпф! Возомнил себя хлопковым слаймом?! Смотри, куда приземляешься!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Boing, boing, boing... you look ridiculous! ...N-no, I'm NOT giggling!",
                    "Прыг-скок, прыг-скок... смешно же! ...Н-нет, я вовсе не хихикаю!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Careful!! Step on my ribbons and you're getting pinched!!",
                    "Осторожнее!! Наступишь на бантик — получишь щипок!!")
            },

            [TsundereTrigger.BeatrixJetpack] = new[]
            {
                new LineEntry(TsundereMood.PoutTurnAway,
                    "H-hey!! Come down from there! Showing off that noisy jetpack?!",
                    "Э-эй!! А ну спускайся! Решил своим шумным ранцем похвастаться?!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Tch, flying around like a Flutter Slime... I could jump higher if I tried!",
                    "Тц, летает тут как порхающий слайм... Я бы выше прыгнула, если б захотела!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Watch your jet wash!! You're blowing my ahoge sideways!!",
                    "Осторожнее со струёй!! Ты мне антеннку на макушке сдуваешь!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Hey, don't run out of energy up there! ...N-not that I'd catch you!!",
                    "Эй, смотри не кончи энергию наверху! ...Н-не то чтобы я тебя ловила!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Up in the clouds again, b-baka?! Eyes down here!!",
                    "Опять в облаках витаешь, д-дурак?! Глаза вниз!!")
            },

            [TsundereTrigger.BeatrixSneak] = new[]
            {
                new LineEntry(TsundereMood.PoutTurnAway,
                    "H-hey! Why are you tiptoeing?! Think I can't see you, creep?!",
                    "Э-эй! Чего это ты крадёшься?! Думаешь, я тебя не вижу, хитрец?!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Sneaking up on me?! What are you plotting, b-baka?!",
                    "Подкрадываешься ко мне?! Что ты там задумал, д-дурак?!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "I have eyes on the back of my twin-tails! Stop creeping!!",
                    "У меня даже на хвостиках глаза есть! Хватит красться!!"),
                new LineEntry(TsundereMood.SecretDere,
                    "W-wait... if you're sneaking over with a Cuberry, I might allow it...",
                    "С-стой... если ты крадёшься с кубничкой, я так и быть разрешу..."),
                new LineEntry(TsundereMood.ProudTsun,
                    "Hmph! Worst ninja on Rainbow Island! I heard your boots a mile away!",
                    "Хмпф! Худший ниндзя на Радужных островах! Тебя за версту слышно!")
            },

            [TsundereTrigger.BeatrixSpin] = new[]
            {
                new LineEntry(TsundereMood.FlusteredBlush,
                    "S-stop circling me!! You're making me dizzy, b-baka!!",
                    "П-перестань кружить вокруг меня!! У меня голова кружится, д-дурак!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "What is this, a Dervish impression?! Stand still already!!",
                    "Это что, пародия на дервиша?! Стой уже спокойно!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Hey! Admiring me from all 360 degrees?! Shameless!!",
                    "Эй! Решил рассмотреть меня со всех сторон?! Бесстыдник!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Quit spinning around before you trip over your own boots!!",
                    "Хватит вертеться, пока через собственные сапоги не грохнулся!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Ugh, my ribbons are twisting just watching you spin!!",
                    "Ох, у меня аж бантики закручиваются, глядя на тебя!!")
            },

            [TsundereTrigger.BeatrixPulse] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "Kyaa!! That pulse wave blew my twin-tail curls into a tornado!!",
                    "Кья-я!! Твоя ударная волна превратила мои локоны в торнадо!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "H-hey!! Pulse-waving right in my face?! My hairdo took hours, b-baka!!",
                    "Э-эй!! Ударной волной прямо в лицо?! Я эту укладку два часа делала, д-дурак!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "My drill-curls!! My silk ribbons!! Do I look like a pile of leaves to you?!",
                    "Мои локоны!! Мои бантики!! Я тебе что, куча осенних листьев?!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "W-whoa!! My ahoge nearly snapped off from that air blast!! Apologize!!",
                    "О-ой!! От этого порыва моя антеннка чуть не улетела!! Извинись!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Stop flexing that pulse wave near royalty!! Look what you did to my bangs!!",
                    "Хватит махать своей волной рядом со мной!! Посмотри на мою чёлку!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Hmph! One more shockwave through my twin-tails and I'm pinching your boots!!",
                    "Хмпф! Ещё одна волна по моим хвостикам — и я тебя за сапог ущипну!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "B-baka!! Warn me before blasting wind! My sailor bow went sideways!!",
                    "Д-дурак!! Предупреждай, прежде чем дуть! Матросский бантик съехал!!")
            },

            [TsundereTrigger.BeatrixAfk] = new[]
            {
                new LineEntry(TsundereMood.PoutTurnAway,
                    "H-hey... earth to rancher! Did your brain freeze?!",
                    "Э-эй... фермер, приём! У тебя мозг завис, что ли?!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Ignoring me right to my face?! Rude!! Wake up, b-baka!!",
                    "Игнорируешь меня прямо в упор?! Наглость!! Очнись, д-дурак!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Hello?! Standing there like a Ringtail statue isn't funny!!",
                    "Ау?! Стоять тут как каменный кольцехвост вовсе не смешно!!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Psst... are you asleep standing up? ...W-well, don't catch a cold!",
                    "Псс... ты что, стоя уснул? ...Н-ну смотри не простудись!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Hmph! Fine, stand there forever! I'll just stare at your boots!",
                    "Хмпф! Ну и стой столбом! Буду просто сверлить твои сапоги взглядом!")
            },

            [TsundereTrigger.BeatrixWakeUp] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "Finally awake, sleepyhead?! My breakfast is ALREADY late!!",
                    "Наконец-то проснулся, соня?! Мой завтрак УЖЕ опаздывает!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Good morning, b-baka!! ...N-not that I waited outside your door!",
                    "Доброе утро, д-дурак!! ...Н-не то чтобы я ждала под дверью!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Rise and shine, rancher! Cuberries don't pick themselves!!",
                    "Подъём, фермер! Кубнички сами себя не соберут!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Hmph! Slept all night while I kept my twin-tails flawless!",
                    "Хмпф! Проспал всю ночь, пока я держала хвостики в идеале!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Ohayou... I-I mean, get moving already!! You look half-asleep!",
                    "Охаё... Т-то есть, шевелись уже!! Глаза ещё сонные!")
            },

            [TsundereTrigger.BeatrixHurt] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "H-hey!! Are you okay?! Who dared hit you — I'll pinch them!!",
                    "Э-эй!! Ты в порядке?! Кто посмел тебя ударить — я их ущипну!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "B-baka!! Watch where you're going!! Don't scare me like that!!",
                    "Д-дурак!! Смотри под ноги!! Не пугай меня так больше!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Idiot!! If you get knocked out, who's gonna bring me Cuberries?!",
                    "Балда!! Если тебя нокаутируют, кто мне кубнички носить будет?!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Tch, so clumsy... stay behind me for a second, okay?!",
                    "Тц, какой неуклюжий... постой секунду за моей спиной, ясно?!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Ow! Even I felt that! Be careful already, you reckless rancher!!",
                    "Ай! Даже мне больно стало! Будь осторожнее, безрассудный фермер!!")
            },

            [TsundereTrigger.BeatrixArrive] = new[]
            {
                new LineEntry(TsundereMood.ProudTsun,
                    "Oh, look who finally remembered I exist! Hmph!",
                    "О, смотрите, кто наконец вспомнил о моём существовании! Хмпф!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "I wasn't waiting for you!! I just happened to be facing the path!!",
                    "Я тебя вовсе не ждала!! Просто случайно смотрела на тропинку!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Took you long enough, b-baka!! Did you bring Cuberries at least?!",
                    "Долго же ты шёл, д-дурак!! Хоть кубничек принёс?!"),
                new LineEntry(TsundereMood.SecretDere,
                    "H-hey... welcome back. Not that I noticed you were gone or anything!",
                    "Э-эй... с возвращением. Не то чтобы я заметила, что тебя не было!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Back already? Fine, I suppose I can spare five seconds for you!",
                    "Уже вернулся? Ладно, так и быть, уделю тебе пять секунд!")
            },

            [TsundereTrigger.InvCaptured] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "Kyaa!! Let me out of this glass tank right now, b-baka!!",
                    "Кья-я!! Выпусти меня из этой колбы немедленно, д-дурак!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "H-hey!! My twin-tails are squished against the glass!!",
                    "Э-эй!! Мои хвостики прижало к стеклу!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Did you seriously just pocket me?! You have ZERO manners!!",
                    "Ты серьёзно засунул меня в карман?! Никаких манер!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "I am NOT luggage!! Put me somewhere scenic immediately!!",
                    "Я тебе не багаж!! Немедленно высади в красивом месте!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "W-wait, it's actually kind of cozy in here... N-NO IT'S NOT!!",
                    "С-стой, а тут даже уютно... Н-НЕТ, ВОВСЕ НЕТ!!")
            },

            [TsundereTrigger.InvSelected] = new[]
            {
                new LineEntry(TsundereMood.FlusteredBlush,
                    "O-oh! You picked my slot! About time you paid attention!!",
                    "О-о! Выбрал мой слот! Давно пора было обратить внимание!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Hmph! Good choice. Obviously I'm your number-one slot!",
                    "Хмпф! Правильный выбор. Разумеется, я твой слот номер один!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "W-what?! Ready to let me out, or just admiring my icon?!",
                    "Ч-чего?! Решил выпустить или просто любуешься моей иконкой?!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Aim somewhere soft if you're launching me, b-baka!!",
                    "Целься куда-нибудь помягче, если собрался стрелять, д-дурак!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Hey! Easy on the eject button — my twin-tails aren't aero-tested!!",
                    "Эй! Полегче с кнопкой выброса — мои хвостики не для полётов!!")
            },

            [TsundereTrigger.InvScrolledPast] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "H-hey!! You just scrolled right past me!! Go back!!",
                    "Э-эй!! Ты только что пролистнул меня!! А ну вернись!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Excuse me?! Skipped my slot like I'm a plain Carrot?!",
                    "Простите?! Пропустил мой слот, будто я какая-то морковка?!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Oh, sure, scroll past the best slime in your pack! B-baka!!",
                    "Ну конечно, пролистывай лучшего слайма в рюкзаке! Д-дурак!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Tch! Fine, pick whatever boring slot you wanted! See if I care!",
                    "Тц! Ну и выбирай свой скучный слот! Очень надо!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Hey! One click back! I saw you hesitate on my slot!!",
                    "Эй! Щелчок назад! Я видела, как ты замешкался на моём слоте!!")
            },

            [TsundereTrigger.InvCrowded] = new[]
            {
                new LineEntry(TsundereMood.FlusteredBlush,
                    "S-so cramped!! Ten of us in one tank?! Whose bow is in my face?!",
                    "Т-тесно же!! Десятеро в одной колбе?! Чей бантик у меня в лице?!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Personal space, hello?! My curls are getting tangled!!",
                    "Личное пространство, ау?! Мои локоны сейчас запутаются!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "B-baka!! Upgrade your tank or let half of us out!!",
                    "Д-дурак!! Прокачай бак или выпусти половину из нас!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Quit squishing me!! I'm a delicate Tsundere, not canned fruit!!",
                    "Хватит меня сдавливать!! Я нежный слайм, а не компот в банке!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Way too crowded!! One more slime and I'm pinching the glass!!",
                    "Слишком тесно!! Ещё один слайм — и я ущипну стекло!!")
            },

            [TsundereTrigger.InvRivalNeighbor] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "Eww!! Why is THAT rival slime in the slot right next to me?!",
                    "Фу!! Почему этот слайм-соперник сидит в соседнем слоте?!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Move them to another slot!! They're staring through the glass!!",
                    "Пересади его подальше!! Он пялится на меня через стекло!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "You're carrying OTHER slimes beside me?! Unfaithful rancher!!",
                    "Ты носишь ДРУГИХ слаймов рядом со мной?! Предатель!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Hmph! Tell your neighbor slot to stop hogging the view!!",
                    "Хмпф! Скажи соседу по слоту, чтобы не загораживал вид!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "I'm NOT jealous of slot next door! Their ears just look tacky!!",
                    "Я НЕ ревную к соседнему слоту! Просто у него уши безвкусные!!")
            },

            [TsundereTrigger.InvShaken] = new[]
            {
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Whoa!! Stop shaking the vacpack!! I'm getting motion-sick!!",
                    "Ой!! Хватит трясти вакпак!! Меня сейчас укачает!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Slow down, b-baka!! I'm bouncing off every wall in here!!",
                    "Тормози, д-дурак!! Я тут обо все стенки бьюсь!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Jetpacking with me in your pocket?! Zero safety standards!!",
                    "Летаешь на ранце со мной в кармане?! Никакой техники безопасности!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Kyaa!! My ribbons!! Smooth out your landing right now!!",
                    "Кья-я!! Мои бантики!! Садись плавнее немедленно!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Am I a slime or a milkshake to you?! Quit sprinting!!",
                    "Я тебе слайм или молочный коктейль?! Хватит бегать!!")
            },

            [TsundereTrigger.InvFiredOut] = new[]
            {
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Yahooo — w-wait, I mean OW!! Don't cannon-launch me, b-baka!!",
                    "Яху-у — т-то есть АЙ!! Не стреляй мной из пушки, д-дурак!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Finally free!! ...Hmph, next time set me down like royalty!",
                    "Наконец-то на свободе!! ...Хмпф, в следующий раз спускай бережнее!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Wheee — ahem!! That was NOT fun at all!! You're so rough!!",
                    "Уи-и — кхм!! Это было ВОВСЕ не весело!! Какой же ты грубый!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Landed on my ribbons!! Give me a Cuberry for emotional damages!!",
                    "Приземлилась на бантики!! Гони кубничку за моральный ущерб!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Out at last! Don't expect me to hop back in willingly!!",
                    "Свобода! И не жди, что я добровольно залезу обратно!!")
            },

            [TsundereTrigger.InvPocketIdle] = new[]
            {
                new LineEntry(TsundereMood.ProudTsun,
                    "Psst... where are we going? Better be somewhere with Cuberries!",
                    "Псс... куда мы идём? Надеюсь, туда, где растут кубнички!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Are we there yet? Just asking — not like I enjoy riding along!",
                    "Мы уже пришли? Просто спрашиваю — вовсе не рада с тобой гулять!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Hmph... fine, the view from your vacpack is pretty nice. Don't tell!",
                    "Хмпф... ладно, вид из твоего вакпака и правда красивый. Молчи!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Hey, rancher! Don't forget I'm in here while you loot pods!!",
                    "Эй, фермер! Не забудь про меня, пока тут капсулы ищешь!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "My crimson ribbons are the only stylish thing in your vacpack!",
                    "Мои алые бантики — единственная стильная вещь в твоём вакпаке!")
            },

            [TsundereTrigger.QuestCallInterrupt] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "WHO is calling you?! Hang up right now before I snap!!",
                    "КТО это тебе звонит?! Клади трубку, пока я не разозлилась!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Another rancher calling?! Tell them NEVER to dial this number again!!",
                    "Опять какой-то фермер звонит?! Скажи, чтоб больше не смели!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "H-hey!! Eyes off that holo-screen!! Talk to ME instead, b-baka!!",
                    "Э-эй!! Глаза от экрана!! Со МНОЙ разговаривай, д-дурак!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "One more phone call and I'm biting the Comm Station cable!!",
                    "Ещё один звонок — и я перегрызу кабель станции связи!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "I'm NOT jealous of your quest caller!! They just talk way too much!!",
                    "Я НЕ ревную к твоему звонку!! Просто болтают слишком много!!")
            },

            [TsundereTrigger.HitByObject] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "Ow!! Watch where you chuck things — you almost dented my crown!!",
                    "Ай!! Смотри, куда кидаешься — чуть мне макушку не помял!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Kyaa!! Did you just bonk me?! My twin-tails are NOT a target, b-baka!!",
                    "Кья-я!! Ты только что в меня попал?! Мои хвостики не мишень, д-дурак!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Hey!! That hit my hairpin!! Do you know how hard gold is to polish?!",
                    "Эй!! Прямо по заколке!! Знаешь, как трудно полировать сердечко?!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Unbelievable!! Throwing junk at a lady?! Prepare to get pinched!!",
                    "Неслыханно!! Кидаться вещами в даму?! Готовься к щипку!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Oof!! Who threw that?! If my ribbons are crooked, you owe me Cuberries!!",
                    "Уф!! Кто это кинул?! Если бантик перекосило — расплатишься кубничками!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "B-baka!! Keep your flying plorts out of my personal airspace!!",
                    "Д-дурак!! Убери летающие плорты из моего воздушного пространства!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Ow-ow-ow!! I'm NOT a bowling pin!! Apologize right this second!!",
                    "Ай-ай-ай!! Я тебе не кегля!! Извиняйся сию же секунду!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Tch!! Direct hit to my pride... okay, and my cheek! Watch it!!",
                    "Тц!! Прямое попадание по гордости... ну и по щеке! Осторожнее!!")
            },

            [TsundereTrigger.WrongFoodSnub] = new[]
            {
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Eww!! A veggie?! Do I look like a Rock Slime to you, b-baka?!",
                    "Фу!! Овощ?! Я тебе что, скалистый слайм, д-дурак?!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Get that dirt-flavored Carrot out of my sight! Fruit ONLY!!",
                    "Убери эту морковку с глаз долой! Только фрукты!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "A Hen Hen?! Gross!! Keep your noisy poultry for the Tabby Slimes!!",
                    "Курица?! Фу-у!! Оставь свою пернатую добычу мяуровым слаймам!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Hmph! Offering me veggies when Cuberries exist? Zero taste!!",
                    "Хмпф! Предлагать овощи, когда в мире есть кубнички? Никакого вкуса!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Tch! Kicking that right back! Read the Slimepedia next time!!",
                    "Тц! Пинаю обратно! В следующий раз читай Слаймопедию!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "I have refined fruit standards, rancher! Not whatever THAT is!!",
                    "У меня утончённый фруктовый вкус, фермер! А не вот ЭТО!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Meat?! Veggies?! Are you trying to ruin my complexion, b-baka?!",
                    "Мясо?! Овощи?! Ты мне цвет лица испортить решил, д-дурак?!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Nope! Hard pass! Bring something sweet or don't bother!!",
                    "Нет уж! Мимо! Неси что-нибудь сладкое или не подходи!!")
            },

            [TsundereTrigger.FlashlightBlind] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "Kyaa!! My eyes!! Turn off that blinding flashlight, b-baka!!",
                    "Кья-я!! Глаза!! Выключи этот слепящий фонарик, д-дурак!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "H-hey!! Stop shining a spotlight in my face! I'm not on stage yet!!",
                    "Э-эй!! Хватит светить мне прожектором в лицо! Я ещё не на сцене!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Gah!! Too bright!! You're gonna ruin my dramatic blush lighting!!",
                    "Ай!! Слишком ярко!! Ты мне весь драматичный свет румянца портишь!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Who taught you flashlight manners?! Aim it at the ground!!",
                    "Кто тебя учил пользоваться фонариком?! Свети под ноги!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "B-blinded!! Even a Phosphor Slime isn't this obnoxious at night!!",
                    "О-ослепла!! Даже фосфорный слайм ночью так не наглеет!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Click that off right now or I'm hiding behind my twin-tails!!",
                    "Выключай сейчас же, а не то спрячусь за хвостиками!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Ow, my eyes!! Checking if my curls sparkle in the dark?! Creep!!",
                    "Ай, мои глаза!! Проверяешь, блестят ли локоны в темноте?! Нахал!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Hmph! Wanted to see my cute face? Wait till sunrise like normal people!!",
                    "Хмпф! Хотел полюбоваться моим лицом? Дождался бы рассвета!!")
            },

            [TsundereTrigger.TarrPanic] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "Kyaa!! A TARR!! Grab the water tank — don't just stand there!!",
                    "Кья-я!! ВАРР!! Хватай водяной бак — не стой столбом!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "I-I'm NOT scared!! I just refuse to get rainbow-goo on my ribbons!!",
                    "Я-я НЕ боюсь!! Просто не хочу испачкать бантики радужной слизью!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Splash it!! Splash it NOW, b-baka!! It's staring at my curls!!",
                    "Поливай его!! Поливай СЕЙЧАС ЖЕ, д-дурак!! Он на мои локоны пялится!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Rancher, do something!! If it eats me, who's gonna scold you?!",
                    "Фермер, сделай что-нибудь!! Если он меня съест, кто тебя ругать будет?!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Eek!! Stay back, ugly monster!! Beatrix, stand in FRONT of me!!",
                    "И-ик!! Прочь, жуткий монстр!! Беатрикс, встань передо мной!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Why is there a Tarr here?! Whose sloppy corral caused this?!",
                    "Откуда тут варр?! Чей неряшливый загон это устроил?!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "N-no!! Not my sailor bow!! Spray it before I cry — I mean, snap!!",
                    "Н-нет!! Только не мой чокер!! Смой его, пока я не разозлилась!!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Save me first, lecture later!! ...N-not that I need saving!!",
                    "Сначала спасай, потом поговорим!! ...Н-не то чтобы меня надо спасать!!")
            },

            [TsundereTrigger.NightDrowsy] = new[]
            {
                new LineEntry(TsundereMood.FlusteredBlush,
                    "*yawn*... W-who's sleepy?! I'm wide awake!! ...Five more minutes...",
                    "*зевок*... К-кто сонный?! Я бодрая!! ...Ещё пять минуточек..."),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "It's past midnight, b-baka... why are you wandering the ranch?!",
                    "Уже за полночь, д-дурак... чего ты бродишь по ранчо?!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "N-no, my head didn't droop! I was just... inspecting the grass...",
                    "Н-нет, я не клевала носом! Я просто... разглядывала траву..."),
                new LineEntry(TsundereMood.SecretDere,
                    "Hmph... go back to the Conservatory bed before you pass out, idiot.",
                    "Хмпф... иди спать в Оранжерею, пока с ног не свалился, балда."),
                new LineEntry(TsundereMood.SecretDere,
                    "So quiet under the stars... d-don't wake me unless it's Cuberries...",
                    "Так тихо под звёздами... н-не буди меня, если это не кубнички..."),
                new LineEntry(TsundereMood.ProudTsun,
                    "Wha—?! I wasn't dozing!! A proud slime stays alert 24/7!! *yawn*",
                    "А?! Я не дремала!! Гордый слайм всегда начеку!! *зевок*"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Even my ahoge is drooping... stop laughing and go to sleep!!",
                    "Даже моя антеннка клонится ко сну... хватит смеяться, иди спать!!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Fine... stay beside me till morning if you're scared of the dark...",
                    "Ладно... можешь посидеть рядом до утра, если боишься темноты...")
            },

            [TsundereTrigger.LargoGrowShock] = new[]
            {
                new LineEntry(TsundereMood.FlusteredBlush,
                    "K-kyaa!! Why am I HUGE?! Did I just become a Largo?! Don't look!!",
                    "К-кья!! Почему я ОГРОМНАЯ?! Я что, стала ларго?! Не смотри!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "W-wait, my twin-tails doubled in size!! ...Actually, they look majestic!",
                    "С-стой, мои хвостики стали вдвое пышнее!! ...Хотя, выглядит роскошно!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "WHO left that random plort next to my fruit?! You set me up, b-baka!!",
                    "КТО оставил чужой плорт рядом с фруктами?! Ты это подстроил, д-дурак!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "I-I'm NOT chubby!! I'm just... extra high-definition now!! Shut up!!",
                    "Я-я НЕ пухлая!! Я просто... теперь в увеличенном масштабе!! Молчи!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Don't even think about calling me big!! My ribbons still fit perfectly!!",
                    "Даже не смей называть меня большой!! Бантики сидят идеально!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Great, now I need DOUBLE the Cuberries! Hope your garden is ready!!",
                    "Отлично, теперь мне нужно ВДВОЕ больше кубничек! Готовь грядки!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Hmph! Fine — I'm the fanciest Largo on Rainbow Island anyway!!",
                    "Хмпф! Ладно — всё равно я самый шикарный ларго на Радужных островах!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Whoa... the ground looks tiny from up here!! ...Stop laughing!!",
                    "Ого... земля отсюда кажется такой мелкой!! ...Только не смейся!!")
            },

            [TsundereTrigger.TsundereRivalChat] = new[]
            {
                new LineEntry(TsundereMood.JealousTantrum,
                    "Hmph! Copycat!! Who told you to tie your twin-tails like MINE?!",
                    "Хмпф! Повторюшка!! Кто разрешил завязывать хвостики как у МЕНЯ?!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Excuse me?! MY crimson ribbons are clearly ten times silkier!!",
                    "Простите?! МОИ алые бантики явно в десять раз шелковистее!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Back off! This rancher's Cuberries have MY name on them — not yours!!",
                    "Отойди! Кубнички этого фермера МОИ — и не мечтай!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Pfft, your ahoge is tilted! Step aside and let a pro pose!!",
                    "Пф, у тебя антеннка набок! Подвинься, дай профессионалке встать!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Calling ME dramatic?! Look who's blushing brighter, rival!!",
                    "Это Я драматизирую?! Посмотри, кто тут краснее, соперница!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Don't copy my 'Hmph!' — I patented that glare first!!",
                    "Не копируй моё «Хмпф!» — я этот взгляд первой запатентовала!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Two Tsunderes in one corral?! This rancher is asking for trouble!!",
                    "Две цундере в одном загоне?! Этот фермер сам нарывается!!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Fine, truce — ONLY while we judge the rancher's messy hair together!",
                    "Ладно, перемирие — ТОЛЬКО пока вместе обсуждаем растрёпанного фермера!")
            },

            [TsundereTrigger.PhotoPose] = new[]
            {
                new LineEntry(TsundereMood.FlusteredBlush,
                    "W-wait, taking a picture?! Hold on — catch my good side!!",
                    "С-стой, ты меня фотографируешь?! Погоди — снимай с удачного ракурса!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Hmph! If you're framing a screenshot, keep my bows dead-center!!",
                    "Хмпф! Раз уж делаешь скриншот, следи, чтобы бантики влезли в кадр!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "I-I'm NOT posing for you!! My twin-tails are just naturally iconic!!",
                    "Я-я НЕ позирую!! Мои хвостики просто сами по себе фотогеничны!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Fine, three seconds of my idol angle — don't blink, b-baka!!",
                    "Ладно, три секунды моего айдол-ракурса — не моргай, д-дурак!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "Say 'Cuberry'? No way! ...Okay, one tiny smirk. Delete it later!!",
                    "Сказать «Кубничка»? Ни за что! ...Ладно, крошечная ухмылка. Потом удали!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Get the golden hairpin in the light! ...N-not that I care!!",
                    "Поймай свет на золотой заколке! ...Н-не то чтобы мне важен свет!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Paparazzi on the ranch?! At least wait till my ahoge bounces!!",
                    "Папарацци на ранчо?! Хоть дождись, пока антеннка подпрыгнет!!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Hmph... fine, this angle is 10 out of 10. Don't let it go to your head!",
                    "Хмпф... ладно, этот ракурс реально на 10 из 10. Только не зазнавайся!")
            },

            [TsundereTrigger.RainWindFuss] = new[]
            {
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Ugh, rain?! My drill-curls are going to frizz up in this humidity!!",
                    "Ох, дождь?! В такую сырость мои локоны совсем разовьются!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "This wind is ruining my silk bows!! Build a roof over my corral, b-baka!!",
                    "Этот ветер портит мои бантики!! Построй крышу над загоном, д-дурак!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Brrr!! Wet ribbons feel awful! Bring me a towel — and a Cuberry!!",
                    "Брр!! Мокрые ленточки — ужас! Неси полотенце — и кубничку!!"),
                new LineEntry(TsundereMood.JealousTantrum,
                    "Hey! Why aren't you holding an umbrella over me?! Worst ranch ever!!",
                    "Эй! Почему ты не держишь надо мной зонтик?! Худшее ранчо!!"),
                new LineEntry(TsundereMood.ProudTsun,
                    "Hmph! A little cyclone won't stop my ahoge from standing tall!!",
                    "Хмпф! Какой-то циклон не сломит гордую стойку моей антеннки!!"),
                new LineEntry(TsundereMood.FlusteredBlush,
                    "S-stop staring while the rain flattens my bangs!! Look away!!",
                    "П-перестань смотреть, пока дождь примял мою чёлку!! Отвернись!!"),
                new LineEntry(TsundereMood.PoutTurnAway,
                    "Great, now my sailor choker is damp... hope you're happy, weather!!",
                    "Отлично, ещё и матросский чокер промок... довольна, погода?!"),
                new LineEntry(TsundereMood.SecretDere,
                    "Fine, huddling closer is strictly for wind shelter... don't smile!!",
                    "Ладно, прижаться поближе — чисто от ветра... и не улыбайся!!")
            }
        };

        public static string Pick(TsundereTrigger trigger, TsundereMood mood, bool? forceRussian = null)
        {
            if (!Lines.TryGetValue(trigger, out var pool) || pool == null || pool.Length == 0)
                pool = Lines[TsundereTrigger.Idle];

            bool ru = forceRussian.HasValue ? forceRussian.Value : IsRussianLocale();
            int pickedIdx = DrawFromBag(trigger, pool, mood);
            LastPicked[trigger] = pickedIdx;

            var entry = pool[pickedIdx];
            return ru ? entry.Ru : entry.En;
        }

        private static int DrawFromBag(TsundereTrigger trigger, LineEntry[] pool, TsundereMood mood)
        {
            if (!Bags.TryGetValue(trigger, out var bag) || bag == null || bag.Count == 0)
            {
                bag = RefillBag(trigger, pool.Length);
                Bags[trigger] = bag;
            }

            // Prefer an unused line in the current bag matching the active mood
            int matchPos = -1;
            for (int i = bag.Count - 1; i >= 0; i--)
            {
                int candidate = bag[i];
                if (pool[candidate].Mood == mood)
                {
                    matchPos = i;
                    break;
                }
            }

            if (matchPos < 0)
                matchPos = bag.Count - 1;

            int idx = bag[matchPos];
            bag.RemoveAt(matchPos);
            return idx;
        }

        private static List<int> RefillBag(TsundereTrigger trigger, int count)
        {
            var bag = new List<int>(count);
            for (int i = 0; i < count; i++)
                bag.Add(i);

            for (int i = count - 1; i > 0; i--)
            {
                int j = Rng.Next(i + 1);
                (bag[i], bag[j]) = (bag[j], bag[i]);
            }

            // Avoid immediate repeat across bag boundaries (drawn from the end of list)
            if (count > 1 && LastPicked.TryGetValue(trigger, out int last) && bag[count - 1] == last)
            {
                int swapIdx = Rng.Next(count - 1);
                (bag[count - 1], bag[swapIdx]) = (bag[swapIdx], bag[count - 1]);
            }

            return bag;
        }

        public static bool IsRussianLocale()
        {
            string code = ReadGameLocaleCode();
            return !string.IsNullOrEmpty(code) &&
                   code.Trim().StartsWith("ru", StringComparison.OrdinalIgnoreCase);
        }

        private static string ReadGameLocaleCode()
        {
            try
            {
                var sys = SystemContext.Instance;
                if (sys != null)
                {
                    var dir = sys.LocalizationDirector;
                    if (dir != null)
                    {
                        string code = dir.GetCurrentLocaleCode();
                        if (!string.IsNullOrEmpty(code)) return code;
                    }
                }
            }
            catch { }

            try
            {
                var loc = LocalizationSettings.SelectedLocale;
                if (loc != null)
                {
                    string code = loc.Identifier.Code;
                    if (!string.IsNullOrEmpty(code)) return code;
                }
            }
            catch { }

            return "";
        }

        public static bool TryParseTrigger(string name, out TsundereTrigger trigger)
        {
            trigger = TsundereTrigger.Idle;
            if (string.IsNullOrWhiteSpace(name)) return false;
            string s = name.Trim();
            if (Enum.TryParse(s, true, out trigger) && Enum.IsDefined(typeof(TsundereTrigger), trigger))
                return true;

            switch (s.ToLowerInvariant())
            {
                case "idle":
                    trigger = TsundereTrigger.Idle; return true;
                case "stare":
                case "stareclose":
                case "close":
                    trigger = TsundereTrigger.StareClose; return true;
                case "refuse":
                case "eatrefuse":
                case "stareeatrefuse":
                    trigger = TsundereTrigger.StareEatRefuse; return true;
                case "walk":
                case "walkaway":
                case "leave":
                    trigger = TsundereTrigger.WalkAway; return true;
                case "fed":
                case "fednormal":
                case "eat":
                    trigger = TsundereTrigger.FedNormal; return true;
                case "fav":
                case "favorite":
                case "fedfav":
                case "fedfavorite":
                    trigger = TsundereTrigger.FedFavorite; return true;
                case "hungry":
                case "hunger":
                    trigger = TsundereTrigger.Hungry; return true;
                case "vac":
                case "vactug":
                case "tug":
                    trigger = TsundereTrigger.VacTug; return true;
                case "water":
                case "waterspray":
                case "spray":
                    trigger = TsundereTrigger.WaterSpray; return true;
                case "jealous":
                case "jealousnearby":
                case "rival":
                    trigger = TsundereTrigger.JealousNearby; return true;
                case "toy":
                case "toygift":
                    trigger = TsundereTrigger.ToyGift; return true;
                case "gift":
                case "deregift":
                    trigger = TsundereTrigger.DereGift; return true;
                case "dere":
                case "hightrust":
                case "hightrustdere":
                case "trust":
                    trigger = TsundereTrigger.HighTrustDere; return true;
                case "sprint":
                case "beatrixsprint":
                    trigger = TsundereTrigger.BeatrixSprint; return true;
                case "jump":
                case "bunny":
                case "beatrixjump":
                    trigger = TsundereTrigger.BeatrixJump; return true;
                case "jetpack":
                case "hover":
                case "beatrixjetpack":
                    trigger = TsundereTrigger.BeatrixJetpack; return true;
                case "sneak":
                case "creep":
                case "beatrixsneak":
                    trigger = TsundereTrigger.BeatrixSneak; return true;
                case "spin":
                case "orbit":
                case "beatrixspin":
                    trigger = TsundereTrigger.BeatrixSpin; return true;
                case "pulse":
                case "pulsewave":
                case "ruffle":
                case "beatrixpulse":
                    trigger = TsundereTrigger.BeatrixPulse; return true;
                case "afk":
                case "beatrixafk":
                    trigger = TsundereTrigger.BeatrixAfk; return true;
                case "wakeup":
                case "wake":
                case "sleep":
                case "beatrixwakeup":
                    trigger = TsundereTrigger.BeatrixWakeUp; return true;
                case "hurt":
                case "damage":
                case "beatrixhurt":
                    trigger = TsundereTrigger.BeatrixHurt; return true;
                case "arrive":
                case "arrival":
                case "beatrixarrive":
                    trigger = TsundereTrigger.BeatrixArrive; return true;
                case "captured":
                case "invcaptured":
                    trigger = TsundereTrigger.InvCaptured; return true;
                case "selected":
                case "invselected":
                    trigger = TsundereTrigger.InvSelected; return true;
                case "scrolled":
                case "scrolledpast":
                case "invscrolledpast":
                    trigger = TsundereTrigger.InvScrolledPast; return true;
                case "crowded":
                case "overcrowded":
                case "invcrowded":
                    trigger = TsundereTrigger.InvCrowded; return true;
                case "rivalneighbor":
                case "neighbor":
                case "invrivalneighbor":
                    trigger = TsundereTrigger.InvRivalNeighbor; return true;
                case "shaken":
                case "invshaken":
                    trigger = TsundereTrigger.InvShaken; return true;
                case "fired":
                case "firedout":
                case "invfiredout":
                    trigger = TsundereTrigger.InvFiredOut; return true;
                case "pocket":
                case "pocketidle":
                case "invpocketidle":
                    trigger = TsundereTrigger.InvPocketIdle; return true;
                case "quest":
                case "questcall":
                case "call":
                case "questcallinterrupt":
                    trigger = TsundereTrigger.QuestCallInterrupt; return true;
                case "hit":
                case "bonk":
                case "hitbyobject":
                    trigger = TsundereTrigger.HitByObject; return true;
                case "wrongfood":
                case "snub":
                case "carrot":
                case "veggie":
                case "wrongfoodsnub":
                    trigger = TsundereTrigger.WrongFoodSnub; return true;
                case "flashlight":
                case "blind":
                case "dazzle":
                case "light":
                case "flashlightblind":
                    trigger = TsundereTrigger.FlashlightBlind; return true;
                case "tarr":
                case "tarrpanic":
                    trigger = TsundereTrigger.TarrPanic; return true;
                case "night":
                case "drowsy":
                case "sleepy":
                case "nightdrowsy":
                    trigger = TsundereTrigger.NightDrowsy; return true;
                case "largo":
                case "largogrow":
                case "largogrowshock":
                    trigger = TsundereTrigger.LargoGrowShock; return true;
                case "rivalchat":
                case "tsundererival":
                case "tsundererivalchat":
                    trigger = TsundereTrigger.TsundereRivalChat; return true;
                case "photo":
                case "pose":
                case "camera":
                case "photopose":
                    trigger = TsundereTrigger.PhotoPose; return true;
                case "rain":
                case "wind":
                case "rainwind":
                case "weather":
                case "rainwindfuss":
                    trigger = TsundereTrigger.RainWindFuss; return true;
                default:
                    return false;
            }
        }

        public static bool TryParseMood(string name, out TsundereMood mood)
        {
            mood = TsundereMood.ProudTsun;
            if (string.IsNullOrWhiteSpace(name)) return false;
            string s = name.Trim();
            if (Enum.TryParse(s, true, out mood) && Enum.IsDefined(typeof(TsundereMood), mood))
                return true;

            switch (s.ToLowerInvariant())
            {
                case "proud":
                case "tsun":
                case "proudtsun":
                    mood = TsundereMood.ProudTsun; return true;
                case "pout":
                case "turn":
                case "turnaway":
                case "poutturnaway":
                    mood = TsundereMood.PoutTurnAway; return true;
                case "jealous":
                case "tantrum":
                case "anger":
                case "jealoustantrum":
                    mood = TsundereMood.JealousTantrum; return true;
                case "blush":
                case "flustered":
                case "flusteredblush":
                    mood = TsundereMood.FlusteredBlush; return true;
                case "dere":
                case "secret":
                case "secretdere":
                    mood = TsundereMood.SecretDere; return true;
                default:
                    return false;
            }
        }
    }
}
