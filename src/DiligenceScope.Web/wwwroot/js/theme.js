// Light/dark theme (CLAUDE.md section 7b). Loaded in <head> without defer, so the saved theme is applied before
// the page paints. The toggle in the user menu switches and saves it.
(() => {
    'use strict';

    const storageKey = 'diligencescope-theme';
    const root = document.documentElement;

    const saved = () => {
        try {
            const value = localStorage.getItem(storageKey);
            return value === 'light' || value === 'dark' ? value : null;
        } catch {
            return null;
        }
    };

    const preferred = () =>
        saved() ?? (window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');

    const apply = theme => root.setAttribute('data-bs-theme', theme);

    apply(preferred());

    document.addEventListener('DOMContentLoaded', () => {
        const toggle = document.getElementById('theme-toggle');
        if (!toggle) {
            return;
        }

        const icon = toggle.querySelector('[data-theme-icon]');
        const label = toggle.querySelector('[data-theme-label]');

        const render = () => {
            const dark = root.getAttribute('data-bs-theme') === 'dark';
            toggle.setAttribute('aria-pressed', String(dark));
            label.textContent = dark ? 'Light theme' : 'Dark theme';
            icon.classList.toggle('bi-sun', dark);
            icon.classList.toggle('bi-moon-stars', !dark);
        };

        toggle.addEventListener('click', () => {
            const next = root.getAttribute('data-bs-theme') === 'dark' ? 'light' : 'dark';
            apply(next);
            try {
                localStorage.setItem(storageKey, next);
            } catch {
                // Storage blocked: the theme still applies for this page.
            }
            render();
        });

        render();
    });
})();
