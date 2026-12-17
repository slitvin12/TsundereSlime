<p align="center">
  <a href="https://slitvin12.github.io/TsundereSlime/"><img src="docs/media/banner.webp" width="100%" alt="Tsundere Slime 4.0.0 — мод для Slime Rancher 2"></a>
</p>

<p align="center">
  <a href="https://github.com/slitvin12/TsundereSlime/releases/download/v4.0.0/TsundereSlime-4.0.0-with-CottonForge-0.3.3.zip"><img src="docs/media/btn-download.png" width="35%" alt="Скачать Tsundere Slime v4.0.0 с CottonForge"></a>
  <a href="https://slitvin12.github.io/TsundereSlime/#watch"><img src="docs/media/btn-watch.png" width="26%" alt="Смотреть трейлер, 40 секунд"></a>
  <a href="https://slitvin12.github.io/TsundereSlime/"><img src="docs/media/btn-site.png" width="29%" alt="Открыть сайт мода"></a>
</p>

<p align="center">
  <strong>Цундере-слайм, Сияющая форма, 22 ларго, 24 анимации и аниме-озвучка для Slime Rancher 2.</strong><br>
  <a href="#установка">Установка</a> · <a href="https://github.com/slitvin12/TsundereSlime/releases/tag/v4.0.0">Релиз 4.0.0</a> · <a href="docs/MANUAL.md">Полное руководство</a> · <a href="https://slitvin12.github.io/TsundereSlime/?lang=en" lang="en">English</a>
</p>

## Характер, танцы и аниме-озвучка

Лови **Цундере-слайма** на Радужных полях и Звёздном береге: 4-ярусные хвостики на 9-костной пружинной физике, матросский чокер-колокольчик, 8 выражений лица и 41 триггер реплик даже из слота вакпака. По умолчанию слаймы говорят голосами **ElevenLabs** на японском — переключатель на русский или оба языка ждёт прямо в меню `Esc`.

<p align="center">
  <a href="https://slitvin12.github.io/TsundereSlime/#trailer"><img src="docs/media/trio.webp" width="49%" alt="Цундере-слайм, Сияющая форма и сердце-плорт на Радужных полях"></a>
  <a href="https://slitvin12.github.io/TsundereSlime/#guide"><img src="docs/media/chat.webp" width="49%" alt="Цундере-ларго с сохранением ушек, крыльев и окраса второго родителя"></a>
</p>

Задержи взгляд — она вспыхнет и отвернётся на 180°, пусти импульсную волну СКМ — растрепает локоны, угости **кубничкой** — схрумает её с 3D-крошками в стиле Minecraft и тайком подбросит тебе подарочный плорт.

## Слаймопедия и особенности

| Раздел | Что внутри в v4.0.0 | Совет для ранчо |
| :--- | :--- | :--- |
| <img src="docs/media/icon-tsundere.webp" width="40" alt="" align="absmiddle"> **Цундере-слайм** | Радужные поля и Звёздный берег | Не пялься слишком долго: есть при тебе не станет, пока не отвернёшься. |
| <img src="docs/media/icon-radiant.webp" width="40" alt="" align="absmiddle"> **Сияющая форма** | `RADIANT_BASE` + сияющие ларго | Сапфировые банты, переливы и отдельная карточка в Сияющей Слаймопедии. |
| <img src="docs/media/icon-largo.webp" width="40" alt="" align="absmiddle"> **22 Ларго** | Все ванильные + `ClassicSlimes` | Локоны крепятся на `FACE_ATTACH`, сохраняя уши, крылья, плавники и окрас. |
| <img src="docs/media/icon-voice.webp" width="40" alt="" align="absmiddle"> **Озвучка и Вакпак** | ElevenLabs JP/RU + 24 танца | 3D-звук до 11 м, чат из кармана вакпака и ревность к звонкам терминала. |
| <img src="docs/media/icon-plort.webp" width="40" alt="" align="absmiddle"> **Плорт и Доверие** | Сердце-кристалл (база 46) | Корми кубничкой: при `Trust >= 0.55` сама принесёт подарок и успокоит соседей. |

[Посмотреть все анимации и реакции →](https://slitvin12.github.io/TsundereSlime/#guide)

## Установка

Нужны **Slime Rancher 2 1.3.0** для Windows и [MelonLoader 0.7+](https://github.com/LavaGang/MelonLoader/releases). Сторонние модели или файлы первой части не требуются.

1. Закрой игру и сделай копию сохранений. Если уже есть папка `UserData\TsundereSlime`, скопируй и её.
2. Установи MelonLoader. Запусти игру один раз и закрой, чтобы появилась папка `Mods`.
3. [Скачай ZIP с модом и CottonForge 0.3.3](https://github.com/slitvin12/TsundereSlime/releases/download/v4.0.0/TsundereSlime-4.0.0-with-CottonForge-0.3.3.zip) (39,6 МБ). Распакуй оба файла прямо в `Slime Rancher 2\Mods`. При обновлении замени старые версии.
4. Запусти игру. В первый раз генерация ларго занимает несколько секунд.

```text
Slime Rancher 2/
└── Mods/
    ├── TsundereSlime.dll
    └── CottonLibrary.dll
```

<details>
<summary><b>Как проверить, что мод загрузился?</b></summary>

В `MelonLoader\Latest.log` найди `Tsundere Slime v4.0.0` и `CottonForge 0.3.3`. В папке `Mods` должна быть только одна копия `CottonLibrary.dll`. Контрольные суммы опубликованы в [SHA256SUMS.txt](https://github.com/slitvin12/TsundereSlime/releases/download/v4.0.0/SHA256SUMS.txt).

</details>

<details>
<summary><b>Совместимость с Classic Slimes, Creator Toolkit и кооперативом?</b></summary>

Мод работает на одном **CottonForge 0.3.3** с [Classic Slimes](https://github.com/slitvin12/ClassicSlimes): доступны все 5 кросс-модовых ларго (`RadTsundere`, `QuantumTsundere`, `MosaicTsundere`, `QuicksilverTsundere`, `GlitchTsundere`), совместная 28-ячеечная Сияющая Слаймопедия и 30-слотовое табло маркета. См. [совместимость и ограничения](docs/MANUAL.md#совместимость-с-другими-модами).

</details>

<details>
<summary><b>Что сохранить перед удалением?</b></summary>

Закрой игру и сделай резервную копию сохранений вместе с `UserData\TsundereSlime`. При обычном сохранении игры без мода его слаймы, ларго и плорты пропадают из `.sav`, а индивидуальный `Trust` хранится отдельно в `UserData\TsundereSlime\save_state.json`.

</details>

## Документация

[Новое в 4.0.0](docs/MANUAL.md#новое-в-400) · [Механики](docs/MANUAL.md#что-добавлено-механики-v10--v40) · [Настройки](docs/MANUAL.md#настройки-melonpreferencescfg-категория-tsundereslime) · [Сборка из исходников](docs/MANUAL.md#сборка) · [Сообщить об ошибке](https://github.com/slitvin12/TsundereSlime/issues)

---

Автор мода — [slitvin12](https://github.com/slitvin12). Tsundere Slime — бесплатный неофициальный фанатский мод. Slime Rancher, персонажи и игровые материалы © Monomi Park. [Подробнее о материалах](docs/MANUAL.md#права).
