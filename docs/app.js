'use strict';

const find = selector => document.querySelector(selector);
const all = selector => Array.from(document.querySelectorAll(selector));
const english = new URL(location.href).searchParams.get('lang') === 'en';
const localize = (ru, en) => english ? en : ru;
const reduceMotion = matchMedia('(prefers-reduced-motion: reduce)');
const language = find('#language');
const header = find('header');
const menu = find('.menu');
const cinema = find('#cinema');
const film = find('#film');
const demo = find('#demo');
const toggle = find('#toggle');
const tabs = all('#guide [role="tab"]');
const profile = find('#profile');
const verTabs = all('#updates [role="tab"]');
const verPanel = find('#ver-panel');

if (english) {
  document.documentElement.lang = 'en';
  document.title = 'Tsundere Slime — a mod for Slime Rancher 2';
  all('[data-en]').forEach(el => { el.textContent = el.dataset.en; });
  all('[data-label]').forEach(el => el.setAttribute('aria-label', el.dataset.label));
  language.textContent = 'RU';
  language.lang = 'ru';
  language.setAttribute('aria-label', 'Русский');
}
function languageURL() {
  const url = new URL(location.href);
  if (english) url.searchParams.delete('lang');
  else url.searchParams.set('lang', 'en');
  language.href = url.href;
}
languageURL();
window.addEventListener('hashchange', languageURL);

function setMenu(open) {
  header.classList.toggle('open', open);
  menu.setAttribute('aria-expanded', String(open));
}
menu.addEventListener('click', () => setMenu(!header.classList.contains('open')));
document.addEventListener('click', e => {
  if (!menu.contains(e.target)) setMenu(false);
});
document.addEventListener('keydown', e => {
  if (e.key === 'Escape' && header.classList.contains('open')) {
    setMenu(false);
    menu.focus();
  }
});
header.addEventListener('focusout', e => {
  if (!header.contains(e.relatedTarget)) setMenu(false);
});

const entries = {
  tsundere: [
    localize('Родные рощи в 4 зонах: Радужные поля, Звёздный берег, Тлеющая долина и Утёсы снегопада', 'Wild Home Groves across 4 zones: Rainbow Fields, Starlight Strand, Ember Valley & Powderfall Bluffs'),
    localize('Вспыхивает от пристального взгляда, отворачивается на 180°, растрёпывает хвостики от волны СКМ и брезгливо отпинывает овощи. Любимое угощение — кубничка.',
             'Blushes and turns 180° away if you stare too long, ruffles her curls from your MMB Pulse Wave, and kicks away veggies. Favourite food: Cuberry.')
  ],
  radiant: [
    localize('Дикий спавн + раздел «Лучистые слаймы»', 'Wild Radiant Bag + Radiant Slimepedia'),
    localize('Редкий призматический вариант с жемчужно-сакуровым телом, сапфировыми бантами, сияющими глазами и 4 настроениями. Работает и на сияющих ларго!',
             'A rare prismatic Radiant form with pearlescent glow, sapphire bows, starry cyan-gold eyes and full Radiant Largo support.')
  ],
  largo: [
    localize('Все 22 ларго (включая Classic Slimes)', 'All 22 Largos (including Classic Slimes)'),
    localize('Хвостики и бантики крепятся в слот FACE_ATTACH, поэтому сохраняют уши, рога, крылья, плавники и окрас второго родителя, подкрашивая локоны под палитру ларго.',
             'Twin-tails attach on FACE_ATTACH so partner ears, horns, wings, fins and body patterns stay intact while tinting curls to match.')
  ],
  voice: [
    localize('Меню Esc → Настройки (151 звук, JP по умолчанию)', 'Esc Pause Menu (151 sounds, Japanese default)'),
    localize('29 реплик ElevenLabs (JP/RU), 94+ мем/аниме-трека, 23 абсурдные 3D-сценки Театра пропов, 45 хореографий, пространственный 3D-звук и чат в вакпаке.',
             '29 ElevenLabs JP/RU lines, 94+ meme/anime tracks, 23 Absurd 3D Prop Theater skits, 45 choreographies, 3D proximity audio and vacpack pocket chat.')
  ],
  plort: [
    localize('Плюшевая игрушка у Маркета + подарочный плорт при Trust >= 0.55', 'Market Plushie + gift plort at Trust >= 0.55'),
    localize('Фирменная 3D-игрушка «Плюшевая Бака-Цундере» ждёт у Маркета плортов (и падает за 1-й и каждые 12 плортов), пищит, успокаивает истерики и надёжно сохраняется.',
             'The 3D Baka-Ribbon Plushie spawns at the Plort Market (and drops on your 1st & every 12th Tsundere Plort), squeaks, calms tantrums and persists cleanly.')
  ]
};

let visible = false;
let userPaused = reduceMotion.matches || !!navigator.connection?.saveData;
let current;
function refreshToggle() {
  const playing = !demo.paused;
  toggle.querySelector('use').setAttribute('href', playing ? '#i-pause' : '#i-play');
  toggle.setAttribute('aria-label', playing ? localize('Пауза', 'Pause clip') : localize('Воспроизвести', 'Play clip'));
}
function playClip() {
  if (!demo.hasAttribute('src')) {
    demo.src = 'media/tab-' + current + '.mp4';
    demo.muted = true;
  }
  demo.play().catch(refreshToggle);
}
function updateClip() {
  if (userPaused || !visible || cinema.open || document.hidden) demo.pause();
  else playClip();
}
function select(tab) {
  const key = tab.dataset.slime;
  if (current === key) return;
  const initial = !current;
  current = key;
  tabs.forEach(other => {
    other.setAttribute('aria-selected', String(other === tab));
    other.tabIndex = other === tab ? 0 : -1;
  });
  profile.setAttribute('aria-labelledby', tab.id);
  const name = tab.getAttribute('aria-label');
  find('#name').textContent = name;
  find('#habitat').textContent = entries[key][0];
  find('#tip').textContent = entries[key][1];
  demo.pause();
  demo.setAttribute('aria-label', name);
  demo.removeAttribute('src');
  demo.poster = 'media/tab-' + key + '.webp';
  demo.load();
  if (!initial && !reduceMotion.matches) {
    find('.entry').animate([{opacity: .3, transform: 'translateY(8px)'}, {opacity: 1, transform: 'none'}], {duration: 250});
  }
  updateClip();
}
tabs.forEach((tab, i) => {
  tab.addEventListener('click', () => select(tab));
  tab.addEventListener('keydown', e => {
    const dest = {ArrowLeft: (i + tabs.length - 1) % tabs.length, ArrowRight: (i + 1) % tabs.length, Home: 0, End: tabs.length - 1}[e.key];
    if (dest === undefined) return;
    e.preventDefault();
    tabs[dest].focus();
    select(tabs[dest]);
  });
});
select(tabs[0]);

const changelog = {
  '4.2.1': {
    tag: localize('v4.2.1 · 18.12.2026 · Актуальная', 'v4.2.1 · Dec 18, 2026 · Latest'),
    title: localize('Защита сейвов и стабильность IL2CPP', 'Save Safety & IL2CPP Stability'),
    url: 'https://github.com/slitvin12/TsundereSlime/releases/tag/v4.2.1',
    items: english ? [
      ['Drone Quantum Cloud:', 'fixes the vanilla SR2 1.3.0 load crash on removed modded items (', 'DroneCloudModel.Push', ') and stores Tsundere cloud items in per-save ', 'drone_cloud_state.json', '.'],
      ['Radiant Slimes (RadiantSlimesV03):', 'full ', 'radiants_state.json', ' sidecar (counts, shuffle bags & lost-radiant queues including largos), cross-save isolation and session reset via ', 'SceneContext.OnSessionEnded', '.'],
      ['Pre-Load Registration & Slimepedia:', 'hooks ', 'CreateLoadReferenceTranslation', ' & ', 'LoadFallbackSave', ' before push, and unlocks the general Radiant Slimepedia entry (', 'GeneralEntry', ').'],
      ['IL2CPP / GC Safety:', 'replaced 55+ inverted ', 'WasCollected', ' checks with ', 'TsundereMod.Alive', ' (incl. ', 'IsClipAlive', ') and switched IL2CPP array writes to GC write-barriers (', 'Gc.Array', ').']
    ] : [
      ['Облако дронов (Quantum Cloud):', 'добавлена защита ', 'DroneCloudModel.Push', ' от ванильного краша SR2 1.3.0 на предметах удалённых модов и отдельный сайдкар ', 'drone_cloud_state.json', '.'],
      ['Сияющие слаймы (RadiantSlimesV03):', 'полный сайдкар ', 'radiants_state.json', ' (счётчики, мешки, очередь потерянных с ларго), изоляция слотов сейвов и сброс через ', 'SceneContext.OnSessionEnded', '.'],
      ['Загрузка сейвов и Слаймопедия:', 'предзагрузочная регистрация через ', 'CreateLoadReferenceTranslation', ' и ', 'LoadFallbackSave', ', разблокировка общей статьи «Лучистые слаймы» (', 'GeneralEntry', ').'],
      ['IL2CPP / GC и чистота кода:', 'исправлены 55+ проверок ', 'WasCollected', ' через ', 'TsundereMod.Alive', ' (включая ', 'IsClipAlive', ') и переведены записи в массивы на GC write-barriers (', 'Gc.Array', ').']
    ]
  },
  '4.2.0': {
    tag: localize('v4.2.0 · Декабрь 2026', 'v4.2.0 · Dec 2026'),
    title: localize('23 3D-сценки, 151 звук, Родные рощи и Плюшевая игрушка', '23 3D Skits, 151 Sounds, Home Groves & Plush Toy'),
    url: 'https://github.com/slitvin12/TsundereSlime/releases/tag/v4.2.0',
    items: english ? [
      ['4-Zone Wild Home Groves:', 'stable ', 'SpawnHomes', ' across Rainbow Fields, Starlight Strand, Ember Valley & Powderfall Bluffs.'],
      ['Baka-Ribbon Plushie (3D Toy):', 'spawns by the Plort Market, drops on your 1st & every 12th Tsundere Plort sold, squeaks and calms tantrums.'],
      ['23 Absurd 3D Prop Theater Skits & 151 Sounds:', '94+ uncut meme/anime clips, 29 JP/RU ElevenLabs lines, comedy SFX and sculpted 3D props (airplane, zawarudo, titan, anvil, crown, helicopter and more).']
    ] : [
      ['Родные рощи в 4 зонах:', 'стабильные ', 'SpawnHomes', ' в Радужных полях, Звёздном береге, Тлеющей долине и Утёсах снегопада.'],
      ['Плюшевая Бака-Цундере (3D-игрушка):', 'ждёт у Маркета плортов, выдаётся за 1-й и каждые 12 проданных плортов, пищит и успокаивает истерики.'],
      ['23 абсурдные 3D-сценки и 151 звук:', '94+ мем/аниме-трека без обрезки, 29 реплик ElevenLabs (JP/RU), комедийные SFX и 3D-пропы (самолёт, zawarudo, титан, наковальня, корона, вертолёт и др.).']
    ]
  },
  '4.0.0': {
    tag: localize('v4.0.0 · Декабрь 2026', 'v4.0.0 · Dec 2026'),
    title: localize('Сияющая форма, 22 ларго, Слаймопедия и озвучка', 'Radiant Form, 22 Largos, Slimepedia & Voiceover'),
    url: 'https://github.com/slitvin12/TsundereSlime/releases/tag/v4.0.0',
    items: english ? [
      ['Radiant Variant & All 22 Largos:', 'pearlescent Radiant Tsundere with sapphire bows and partner-preserving largos on ', 'FACE_ATTACH', ' (including Classic Slimes).'],
      ['Slimepedia & JP/RU Voiceover:', 'native Base + Radiant Slimepedia entries, 24 procedural choreographies, 9-bone curl physics and Esc pause settings.']
    ] : [
      ['Сияющая форма и 22 ларго:', 'жемчужная Сияющая Цундере с сапфировыми бантами и сохранением ушек/крыльев второго родителя на ', 'FACE_ATTACH', ' (включая Classic Slimes).'],
      ['Слаймопедия и озвучка JP/RU:', 'родные карточки в обычной и Сияющей Слаймопедии, 24 хореографии, 9-костная физика локонов и меню настроек в Esc.']
    ]
  }
};

function renderVersion(tab, animate) {
  const data = changelog[tab.dataset.ver];
  if (!data) return;
  verTabs.forEach(other => {
    other.setAttribute('aria-selected', String(other === tab));
    other.tabIndex = other === tab ? 0 : -1;
  });
  verPanel.setAttribute('aria-labelledby', tab.id);
  find('#ver-tag').textContent = data.tag;
  find('#ver-title').textContent = data.title;
  find('#ver-link').href = data.url;
  const list = find('#ver-list');
  list.textContent = '';
  data.items.forEach(parts => {
    const li = document.createElement('li');
    const strong = document.createElement('strong');
    strong.textContent = parts[0] + ' ';
    li.appendChild(strong);
    for (let i = 1; i < parts.length; i++) {
      if (i % 2 === 0) {
        const code = document.createElement('code');
        code.textContent = parts[i];
        li.appendChild(code);
      } else {
        li.appendChild(document.createTextNode(parts[i]));
      }
    }
    list.appendChild(li);
  });
  if (animate && !reduceMotion.matches) {
    verPanel.animate([{opacity: .5, transform: 'translateY(8px)'}, {opacity: 1, transform: 'none'}], {duration: 220});
  }
}

if (verTabs.length) {
  verTabs.forEach((tab, i) => {
    tab.addEventListener('click', () => renderVersion(tab, true));
    tab.addEventListener('keydown', e => {
      const dest = {ArrowLeft: (i + verTabs.length - 1) % verTabs.length, ArrowRight: (i + 1) % verTabs.length, Home: 0, End: verTabs.length - 1}[e.key];
      if (dest === undefined) return;
      e.preventDefault();
      verTabs[dest].focus();
      renderVersion(verTabs[dest], true);
    });
  });
  renderVersion(verTabs[0], false);
}
demo.addEventListener('play', refreshToggle);
demo.addEventListener('pause', refreshToggle);
refreshToggle();
toggle.addEventListener('click', () => {
  userPaused = !demo.paused;
  if (userPaused) demo.pause();
  else playClip();
});
if ('IntersectionObserver' in window) {
  const observer = new IntersectionObserver(([entry]) => {
    visible = entry.isIntersecting && entry.intersectionRatio >= .15;
    updateClip();
  }, {threshold: [0, .15]});
  observer.observe(demo);
}
reduceMotion.addEventListener('change', e => {
  if (e.matches) { userPaused = true; updateClip(); }
});
document.addEventListener('visibilitychange', updateClip);

if (typeof cinema.showModal === 'function') {
  function openPlayer(link, autoplay) {
    demo.pause();
    cinema.showModal();
    if (!film.hasAttribute('src')) {
      film.src = link.href;
      if (english) film.textTracks[1].mode = 'showing';
    }
    if (autoplay) film.play().catch(() => film.focus());
  }
  all('[data-watch]').forEach(link => link.addEventListener('click', e => {
    if (e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    e.preventDefault();
    openPlayer(link, true);
  }));
  if (location.hash === '#watch') openPlayer(find('[data-watch]'), false);
  find('#close').addEventListener('click', () => cinema.close());
  cinema.addEventListener('click', e => {
    if (e.target === cinema) cinema.close();
  });
  cinema.addEventListener('close', () => {
    film.pause();
    if (location.hash === '#watch') {
      history.replaceState(null, '', location.pathname + location.search);
      languageURL();
    }
    updateClip();
  });
}

const scene = find('.scenery img');
const desktop = matchMedia('(min-width: 1101px) and (prefers-reduced-motion: no-preference)');
let scheduled = false;
function depth() {
  if (scheduled) return;
  scheduled = true;
  requestAnimationFrame(() => {
    const fraction = Math.min(1, Math.max(0, scrollY / innerHeight));
    scene.style.transform = desktop.matches ? 'scale(' + (1 + .065 * fraction) + ')' : '';
    scheduled = false;
  });
}
window.addEventListener('scroll', depth, {passive: true});
desktop.addEventListener('change', depth);
depth();
