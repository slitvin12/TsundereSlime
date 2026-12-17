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
const tabs = all('[role="tab"]');
const profile = find('#profile');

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
    localize('Радужные поля и Звёздный берег (8%)', 'Rainbow Fields & Starlight Strand (8%)'),
    localize('Вспыхивает от пристального взгляда, отворачивается на 180°, растрёпывает хвостики от волны СКМ и брезгливо отпинывает овощи. Любимое угощение — кубничка.',
             'Blushes and turns 180° away if you stare too long, ruffles her curls from your MMB Pulse Wave, and kicks away veggies. Favourite food: Cuberry.')
  ],
  radiant: [
    localize('Дикий спавн + раздел «Лучистые слаймы»', 'Wild Radiant Bag + Radiant Slimepedia'),
    localize('Редкий призматический вариант с жемчужно-сакуровым телом, сапфировыми бантами, сияющими глазами и 4-мя настроениями. Работает и на сияющих ларго!',
             'A rare prismatic Radiant form with pearlescent glow, sapphire bows, starry cyan-gold eyes and full Radiant Largo support.')
  ],
  largo: [
    localize('Все 22 ларго (включая Classic Slimes)', 'All 22 Largos (including Classic Slimes)'),
    localize('Хвостики и бантики крепятся в слот FACE_ATTACH, поэтому сохраняют уши, рога, крылья, плавники и окрас второго родителя, подкрашивая локоны под палитру ларго.',
             'Twin-tails attach on FACE_ATTACH so partner ears, horns, wings, fins and body patterns stay intact while tinting curls to match.')
  ],
  voice: [
    localize('Меню Esc -> Настройки (JP по умолчанию)', 'Esc Pause Menu (Japanese default)'),
    localize('21 реплика ElevenLabs (JP/RU), пространственный 3D-звук до 11 м, 24 хореографии, карманный чат в вакпаке и ревность при звонке квестового терминала.',
             '21 ElevenLabs JP/RU lines, 11m proximity 3D audio, 24 procedural dances, vacpack pocket chat and quest-call jealousy.')
  ],
  plort: [
    localize('При Trust >= 0.55 приносит плорт сама', 'Secret gift plort arc at Trust >= 0.55'),
    localize('Схрумает фрукт с 3D-крошками в стиле Minecraft, поднимет доверие и подбросит тебе подарочный Цундере-плорт, попутно открывая карточки в Слаймопедии и сохраняясь в .sav.',
             'Crunches fruit with Minecraft-style crumbs, raises Trust to toss you a gift plort, and persists natively in SR2 .sav files.')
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
