# Tsundere Slime v4.0 — полное руководство (Slime Rancher 2)

**Цундере-слайм** — контент-мод для **Slime Rancher 2** на базе **CottonForge v0.3.3** (`CottonLibrary.dll`), добавляющий характерного аниме-слайма с 4-ярусными спиральными хвостиками и 9-костной пружинной физикой, призматическую **Сияющую форму** (`Radiant`), полную поддержку **22 Ларго** с сохранением ушей/крыльев/плавников/окрасов второго родителя, **8 выражений лица**, **24 процедурные хореографии**, **японскую и русскую озвучку ElevenLabs**, пространственный 3D-звук, общение в вакпаке и нативное сохранение в `.sav` (в стиле `ClassicSlimes`).

> *English summary:* Tsundere Slime adds the sakura-pink Tsundere Slime, a celestial Radiant variant, all 22 feature-preserving Largos (including `ClassicSlimes`), 9-bone curl & ahoge physics, 8 anime facial expressions, 24 choreographies, 13 Beatrix reactions, ElevenLabs Japanese (default) & Russian voiceover + anime/meme 3D audio, vacpack pocket chat, quest-call jealousy, Slimepedia + Radiant Slimepedia entries, and native `.sav` persistence for Slime Rancher 2 1.3.0 (MelonLoader 0.7+ & CottonForge 0.3.3).

**Автор:** [slitvin12](https://github.com/slitvin12) · **Версия:** 4.0.0 · **Требования:** Slime Rancher 2 **1.3.0** (Windows), [MelonLoader](https://github.com/LavaGang/MelonLoader/releases) **0.7+**, [CottonForge](https://github.com/slitvin12/CottonForge) **0.3.3** · Неофициальный фанатский мод, не связан с Monomi Park.

[← На главную](../README.md) · [Сайт мода](https://slitvin12.github.io/TsundereSlime/) · [Готовый ZIP для Windows (39,6 МБ)](https://github.com/slitvin12/TsundereSlime/releases/download/v4.0.0/TsundereSlime-4.0.0-with-CottonForge-0.3.3.zip)

---

## Установка

1. Закрой игру и сделай резервную копию сохранений (`%USERPROFILE%\AppData\LocalLow\MonomiPark\SlimeRancher2\Steam\`). Если уже есть папка `UserData\TsundereSlime`, скопируй и её.
2. Установи [MelonLoader 0.7+](https://github.com/LavaGang/MelonLoader/releases) для **Slime Rancher 2 1.3.0**. Запусти игру один раз и закрой, чтобы появились папки `Mods` и `UserData`.
3. Скачай [ZIP с модом и CottonForge 0.3.3](https://github.com/slitvin12/TsundereSlime/releases/download/v4.0.0/TsundereSlime-4.0.0-with-CottonForge-0.3.3.zip) (`39,6 МБ`) и распакуй оба файла **напрямую в `Slime Rancher 2\Mods`**:
   - `Mods\TsundereSlime.dll`
   - `Mods\CottonLibrary.dll` (если в `Mods` уже есть `CottonLibrary.dll`, оставь только одну актуальную версию CottonForge 0.3.3+).
4. Запусти игру. В `MelonLoader\Latest.log` появятся строки `CottonForge 0.3.3` и `Tsundere Slime v4.0.0`.

## Основные характеристики

- **Среда обитания:** Радужные поля (`RainbowFields`) и Звёздный берег (`StarlightStand`), доля спавна по умолчанию — `8%` (`SpawnShare = 0.08`).
- **Диета:** фрукты (`Fruits`); любимая еда — **кубничка** (`Cuberry`, запасной вариант — погофрукт), при кормлении любимым фруктом даёт 2 плорта.
- **Любимые игрушки:** плюшевые и мягкие игрушки, пляжный мяч, клубок, мячик.
- **Плорт:** Цундере-плорт (`TsunderePlort`), базовая цена `46`, насыщение `8`, стандартная рыночная экономика SR2/Cotton (`PlortGroup` + `PlortGroupDroneExplorer` и расширение свободных слотов `MarketUI` при необходимости).

## Новое в 4.0.0

- **Сияющий цундере-слайм (`TsundereRadiant`):** редкая призматическая форма (`RADIANT_BASE`, `RADIANT_LARGO_0`, `RADIANT_LARGO_1`) с жемчужно-сакуровым и бирюзово-золотым переливом, радужной аурой, сапфирово-золотыми бантами, сияющими глазами и естественным диким спавном через `RadiantSlimeDirector`.
- **Полная поддержка 22 Ларго (`TsundereVisuals.ConfigureLargoStyle`):** скрещивание со всеми ванильными слаймами и слаймами `ClassicSlimes` (`Rad`, `Quantum`, `Mosaic`, `Quicksilver`, `Glitch`). Хвостики и ленты крепятся в слот `FACE_ATTACH`, поэтому никогда не вытесняют уши, рога, гребни и плавники второго родителя, сохраняют фирменный окрас и шейдер партнёра и мягко тонируют локоны под палитру ларго.
- **Слаймопедия и Сияющая Слаймопедия (`TsunderePedia`):** автоматическое открытие страниц обычного и Сияющего цундере-слайма при удержании на насадке вакпака или засасывании в слот (`VacuumItem.ConsumeVacuumable`), иконка плорта в дополнительном слоте, аккуратные отступы артов (`>= 31 px`) и адаптивная 5-рядная сетка раздела «Лучистые слаймы» без наложения при совместной работе с `ClassicSlimes`.
- **Самовосстановление масштаба и окаменение Кольцехвостых (`TsundereChoreography`, `TsundereSlimeBehaviour`):** канонический масштаб читается из префаба (`1.0` для обычного, `2.0` для ларго), хореография не запускается во время захвата вакпаком и автоматически восстанавливает масштаб за `<= 0.30 с`, а окаменевшие днём Кольцехвостые ларго не двигаются до ночи.
- **Нативное сохранение в `.sav` как в `ClassicSlimes` (`TsunderePersistence`):** нативные ключи `Pink.tsundere_slime` и `RadiantPink.radiant_tsundere_slime` в `SaveReferenceTranslation`, `AttachToLive()` при загрузке сейва, защита `RadiantSlimesModel.Push`/`Pull`, `SlimeRadiant.SetRadiantAppearance` и `PullActors`. Индивидуальный `Trust` и настроение сохраняются по `ActorId` в `UserData\TsundereSlime\save_state.json`.

## Что добавлено (механики v1.0 – v4.0)

1. **Смущение от пристального взгляда и еда тайком (`StareBlush`)**
   - Если игрок смотрит прямо на слайма с расстояния до `6.0 м` без преград:
     - через `1.4 с` слайм фыркает (`PoutTurnAway`), выпускает 3D-вену гнева, подпрыгивает и отворачивается на `180°`;
     - через `3.2 с` краснеет (`FlusteredBlush`) с розовыми искрами, паром и 3D-каплей пота.
   - В окне смущения (до `8 с`, откат `20 с`) отказывается есть под прямым взглядом, но стремительно бросается к фрукту, как только Беатрикс отворачивается.
2. **Сенсор ревности и комичный тычок «Бака!» (`JealousyBoop`)**
   - Если игрок в пределах `6.5 м` держит на насадке вакпака другого слайма или сама цундерка голодна и раздражена — вспыхивает ревность (`JealousTantrum`, `5 с`): паника, багровые искры, 3D-вена гнева, отталкивание соперников и щипок (`PinchDamage`, откат `8 с`, радиус `2.6 м`).
3. **Поедание в стиле Minecraft, доверие, подарок и аура (`DereGifts`, `DereCalmAura`)**
   - При съедании фрукта запускается **Minecraft Eating**: серия хрустов (`snd_mc_eat_1..3`) с разлетающимися изо рта 3D-крошками и финальной отрыжкой (`snd_mc_burp`), а через `1.6 с` — смущённая реплика.
   - Шкала доверия `Trust` (`0..1`) растёт от кубнички (`+0.24`), обычных фруктов (`+0.10`) и игрушек рядом (`+0.03`).
   - При `Trust >= 0.55` слайм подпрыгивает к игроку и подбрасывает подарочный Цундере-плорт в дуге прямо перед Беатрикс (`SecretDere`), а при `Trust >= 0.60` снижает раздражение и страх у соседних слаймов в радиусе `6.5 м`.
4. **Озвучка ElevenLabs (по умолчанию — японский!) и 3D-звук (`VoiceoverLanguage`, `MaxSoundDistance`)**
   - В меню паузы (`Esc`, карточка **«Цундере-слайм — Настройки»**) и в `MelonPreferences.cfg` переключается язык озвучки: `Japanese` (JP, по умолчанию), `Russian` (RU), `JapaneseAndRussian`, `JpBlipsOnly` или `Off`.
   - Весь 3D-звук слышен строго вблизи (по умолчанию до `11.0 м` с плавным затуханием в `0`). Соседние Цундере-слаймы синхронно подключаются к подтанцовке.
5. **Реакции на 13 действий Беатрикс (`TsunderePlayerWatcher`)**
   - Реакции на спринт, распрыжку, джетпак, подкрадывание, кружение, **импульсную волну СКМ** (обычный выстрел ЛКМ не задевает, а волна СКМ растрёпывает хвостики через `TriggerRuffle` и включает `HairRuffleFix`), **ослепление фонариком** (`DazzledShield`), **фото-позу** (`CameraIdolPose`), **ночные визиты 01:00–05:00** (`SleepyHeadNod`), долгий AFK, пробуждение, получение урона и возвращение домой.
6. **Физические столкновения и сенсоры мира (`OnCollisionEnter`, `UpdateWorldSensors`)**
   - **Пинок нелюбимой еды (`PickyFoodKick`):** отказ от овощей и мяса с брезгливым разворотом и пинком.
   - **Попадание предметом (`HitByObject`):** истерика при ударе плортом, ящиком, игрушкой или слаймом.
   - **Паника от Варра (`TarrPanic`):** слёзы (`Cry` + `SweatDrop`) и бегство при появлении Варра в радиусе `16 м`.
   - **Перепалка двух Цундере (`TsundereRivalChat`):** спор двух Цундере на расстоянии `<= 2.6 м` за звание обладательницы лучших хвостиков.
   - **Шок роста Ларго (`LargoGrowShock`) и ворчание на непогоду (`RainWindFuss`).**
7. **Общение из инвентаря вакпака (`InventoryChat`) и ревность к звонкам (`QuestCallSound`)**
   - Пока Цундере-слайм находится в слоте вакпака, над хотбаром всплывает карманный HUD с реакциями на поимку, выбор слота, прокрутку, тесноту (`>= 10`), соседа, тряску, выстрел и входящие звонки квестового терминала.
8. **9-костная пружинная физика локонов (`CurlJumpPhysics`, `RefreshSquashWobble`)**
   - Верхняя шапочка волос привязана к многокостным весам тела (`bones 0..5`) с автоподтверждением `SquashWobbleViaShader` без клиппинга при пульсации тела; спиральные 4-ярусные локоны и ахоге реагируют на прыжки, ветер и хореографию.
9. **28-главный режиссёр демонстрации (`TsundereShowcase`)**
   - Команда `tsun showcase start` за `~88 с` проигрывает все 24 хореографии, физику волн, дуэты, карманный чат, звонок, бросок плорта и финал с ларго, сохраняя таймлинию в `UserData\TsundereSlime\showcase_timeline.json`.

## Настройки (`MelonPreferences.cfg`, категория `[TsundereSlime]`)

| Параметр | По умолчанию | Описание |
|---|---|---|
| `Enabled` | `true` | Включить Цундере-слайма (требуется перезапуск игры) |
| `SpawnShare` | `0.08` | Доля естественного спавна в Радужных полях и Звёздном береге (`0..0.9`) |
| `SpeechBubbles` | `true` | Показывать анимированные облачка речи над головой |
| `SpeechCooldown` | `8.0` | Минимальная пауза между обычными репликами одного слайма (сек) |
| `StareBlush` | `true` | Отворачиваться при пристальном взгляде и не есть на глазах у игрока |
| `JealousyBoop` | `true` | Ревновать к другим слаймам и отталкивать соперников |
| `PinchDamage` | `4` | Комичный урон щипком при ревности в пределах `2.6 м` (`0` — выкл.) |
| `DereGifts` | `true` | Подбрасывать игроку подарочный плорт при высоком доверии |
| `DereCalmAura` | `true` | Снижать раздражение и страх у соседних слаймов в состоянии `SecretDere` |
| `VoiceoverLanguage` | `Japanese` | Язык озвучки фраз: `Japanese` (по умолчанию), `Russian`, `JapaneseAndRussian`, `JpBlipsOnly`, `Off` |
| `MaxSoundDistance` | `11.0` | Максимальная дистанция слышимости 3D-голоса, песен и мемов (м) |
| `SoundVolume` | `0.85` | Общая громкость аниме/мем-озвучки, песен и реакции на звонки (`0..1`) |
| `RandomMemeSounds` | `true` | Спонтанные аниме/мем-сценки и синхронные танцы рядом с игроком |
| `MemeIntervalSeconds` | `48.0` | Средний интервал между спонтанными сценками вблизи игрока (сек) |
| `InventoryChat` | `true` | Общение Цундере-слайма из слота вакпака (карманный HUD) |
| `QuestCallSound` | `true` | Ревнивая озвучка при ответе на звонок квестового терминала |
| `JapaneseTalkVoice` | `true` | Озвучка реплик ElevenLabs (RU/JP) и японские аниме-возгласы при диалогах |
| `CurlJumpPhysics` | `true` | Динамическая пружинная физика подпрыгивания локонов и ахоге |
| `RadiantEnabled` | `true` | Естественный спавн Сияющего цундере-слайма и карточка в Сияющей Слаймопедии |
| `Diagnostics` | `true` | Включить опрос `UserData\TsundereSlime\cmd.txt` и dev-команды |

## Совместимость с другими модами

- **[Classic Slimes](https://github.com/slitvin12/ClassicSlimes):** полная совместимость на базе **CottonForge 0.3.3** — кросс-модовые ларго (`RadTsundere`, `QuantumTsundere`, `MosaicTsundere` и др.), совместная 28-ячеечная сетка раздела «Лучистые слаймы» Слаймопедии и 30-слотовое табло маркета плортов.
- **[Creator Toolkit 0.10.1+](https://github.com/slitvin12/SR2-CreatorToolkit):** Цундере-слайм, Сияющий Цундере-слайм и плорт поддерживаются в каталоге спавна.
- **Lycoreia 2.2.0-rc1:** работает без конфликтующих Harmony-патчей.

## Режим разработчика

Команды работают через `UserData\TsundereSlime\cmd.txt` (вывод в `UserData\TsundereSlime\out.txt` и лог) и через консоль CottonForge с префиксом `tsun`:

- `showcase [start|stop|status]` — запустить/остановить 28-главную демонстрацию (`showcase_timeline.json`).
- `spawn [n] [dist]` / `spawnradiant [n] [dist]` — заспавнить обычных или Сияющих Цундере-слаймов.
- `spawnlargo <partner> [n] [dist] [radiant|radiant0|radiant1]` — заспавнить обычного или сияющего ларго (`Tabby`, `Flutter`, `Batty`, `Ringtail`, `Mosaic` и др.).
- `testshrink [scale|status]` — тест самовосстановления канонического масштаба.
- `pose [dist] [seconds] [yaw] [dy]` / `unpose` / `jump [force]` / `curls [...]` — позиционирование, прыжок и отладка пружин локонов.
- `mood <mood> [duration]` / `say <trigger|текст> [mood] [duration]` / `face <expr>` / `emote <kind>` — тестирование мимики, реплик и 3D-эмоций.
- `feed [fav|normal|ident]` / `eatmc [duration]` / `gift` / `boop` / `trust [val]` — механики кормления, подарка и доверия.
- `sound <id|list|random|stop>` / `elvoice [ru|jp|list|<id>]` / `voice [jp|ru|both|blips|off|cycle|status]` — тестирование звука и озвучки.
- `act <style|stop>` / `questcall [hint]` / `inv [...]` / `beatrix <action>` / `react <wrongfood|hit|tarr|rival|largoshock>` — симуляция всех реакций.
- `pedia [open|radiant|unlock|status]` / `status` / `clear` / `vac [on|off]` / `time <hour>` — Слаймопедия и диагностика.

## Известные проблемы

- Сохранение игры без установленного `TsundereSlime.dll` удаляет слаймов, ларго и плорты мода из этого файла сохранения (как для любых модовых акторов в SR2). Всегда делайте резервную копию сейвов перед удалением мода.

## Сборка

```bat
cd src
dotnet build TsundereSlime.csproj -c Release -p:Deploy=true
```

Для пересборки DLL требуются **Slime Rancher 2 1.3.0**, установленный **MelonLoader 0.7+** (для `MelonLoader\Il2CppAssemblies\*.dll`) и `Mods\CottonLibrary.dll` (CottonForge 0.3.3). Результирующий `TsundereSlime.dll` автоматически копируется в `Mods\`.

## Права

Автор мода — [slitvin12](https://github.com/slitvin12). **Tsundere Slime** — бесплатный неофициальный фанатский мод для Slime Rancher 2, не связан с Monomi Park. Оригинальная игра Slime Rancher 2, персонажи и игровые материалы принадлежат © Monomi Park.
