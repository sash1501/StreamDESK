// StreamDESK: page navigation ("pagenav") for the Pult in the L. Swiping the upper half while the Fold stands half
// open moves the phone; this widget on the lower half turns the pages instead: two large arrows with the page you are
// on between them, and below them a labelled button per page (the ticked ones, or all) to jump straight there.
// In the L, `pages` holds only the upper half's pages, so the buttons and arrows move the upper half.
import '../streamdesk-pagenav-de.js';
import { curPage, gotoPageRef, h, haptic, pages, rich, tp } from '../main.js';
import { W } from '../registry.js';

W.pagenav = {
  bare: true, needs: ['tick'],
  create(box, { o }) {
    const showArrows = o.arrows !== false, showJump = o.jump !== false, wrap = o.wrap !== false;
    const btn = (cls, label, aria, fn) => {
      const b = h('button', cls, label);
      b.type = 'button';
      b.setAttribute('aria-label', aria);
      b.onclick = (e) => { e.stopPropagation(); haptic(); fn(); };
      return b;
    };
    const step = (d) => {
      const n = pages.length;
      if (n < 2) return;
      let i = curPage + d;
      if (i < 0 || i >= n) { if (!wrap) return; i = (i + n) % n; }
      gotoPageRef(i + 1);
    };
    const prev = btn('pn-arrow', '‹', tp('Previous page'), () => step(-1));
    const next = btn('pn-arrow', '›', tp('Next page'), () => step(1));
    const icon = h('span', 'pn-icon'), name = h('span', 'pn-name'), pos = h('span', 'pn-pos');
    const now = h('div', 'pn-now', icon, h('span', 'pn-text', name, pos));
    const bar = h('div', 'pn-bar', prev, now, next);
    const list = h('div', 'pn-list');
    if (showArrows) box.append(bar);
    if (showJump) box.append(list);
    box.classList.toggle('pn-arrows-only', !showJump);
    box.classList.toggle('pn-jump-only', !showArrows);

    let shown = '', fitted = '';
    const fit = () => {
      const n = list.children.length, Wd = list.clientWidth, Ht = list.clientHeight;
      if (!n || !Wd || !Ht) return;
      // buttons about three times as wide as tall, so the names fit, with few empty cells
      let best = 1, score = Infinity;
      for (let cols = 1; cols <= n; cols++) {
        const rows = Math.ceil(n / cols);
        const s = Math.abs(Math.log((Wd / cols) / (Ht / rows) / 3)) + 0.15 * (cols * rows - n);
        if (s < score) { score = s; best = cols; }
      }
      const value = `repeat(${best}, minmax(0, 1fr))`;
      if (value !== fitted) { fitted = value; list.style.gridTemplateColumns = value; }
    };
    const render = () => {
      const p = pages[curPage];
      const ic = p?.icon || '';
      if (icon.dataset.v !== ic) { icon.dataset.v = ic; icon.replaceChildren(ic ? rich(ic) : ''); }
      name.textContent = p?.title || `${curPage + 1}`;
      pos.textContent = `${curPage + 1} / ${pages.length}`;
      prev.disabled = !wrap && curPage <= 0;
      next.disabled = !wrap && curPage >= pages.length - 1;
      if (showJump) {
        const ids = Array.isArray(o.ids) ? o.ids : [];
        let items = pages.map((pg, i) => ({ pg, i })).filter(({ pg }) => !ids.length || ids.includes(pg.id));
        if (!items.length) items = pages.map((pg, i) => ({ pg, i })); // the ticked pages are gone: show them all
        const key = items.map(({ pg, i }) => `${i}:${pg.id}:${pg.icon || ''}:${pg.title}`).join('|');
        if (key !== shown) {
          shown = key;
          list.replaceChildren(...items.map(({ pg, i }) => {
            const b = btn('pn-jump', [pg.icon ? h('span', 'pn-ji', rich(pg.icon)) : null, h('span', 'pn-jt', pg.title || `${i + 1}`)].filter(Boolean),
              `${i + 1} · ${pg.title || ''}`, () => gotoPageRef(i + 1));
            b.dataset.i = i;
            return b;
          }));
          fit();
        }
        for (const b of list.children) b.classList.toggle('on', +b.dataset.i === curPage);
      }
    };
    const watch = typeof ResizeObserver === 'function' ? new ResizeObserver(fit) : null;
    watch?.observe(list);
    render();
    return { update: render, destroy() { watch?.disconnect(); } };
  },
};
