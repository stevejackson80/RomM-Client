// Colour theme: follows the device (light or dark) until the visitor picks one; the pick is remembered in this browser.
// It runs in the head so the page is the right colour from the first paint. The page works without it: the CSS follows the device.
(function () {
    var root = document.documentElement;
    var key = 'romm-theme';

    function stored() {
        try { var v = localStorage.getItem(key); return v === 'light' || v === 'dark' ? v : null; } catch (e) { return null; }
    }

    function apply(choice) {
        if (choice) root.setAttribute('data-theme', choice); else root.removeAttribute('data-theme');
        root.setAttribute('data-choice', choice || 'system');
    }

    apply(stored());

    var words = {
        system: 'Colour theme: automatic (follows your device). Click for light.',
        light: 'Colour theme: light. Click for dark.',
        dark: 'Colour theme: dark. Click to follow your device.'
    };

    document.addEventListener('DOMContentLoaded', function () {
        var button = document.getElementById('theme-toggle');
        if (!button) return;

        function refresh() {
            var text = words[root.getAttribute('data-choice') || 'system'];
            button.setAttribute('aria-label', text);
            button.setAttribute('title', text);
        }

        button.addEventListener('click', function () {
            var now = root.getAttribute('data-choice') || 'system';
            var next = now === 'system' ? 'light' : now === 'light' ? 'dark' : null;
            try { if (next) localStorage.setItem(key, next); else localStorage.removeItem(key); } catch (e) { }
            apply(next);
            refresh();
        });
        refresh();
    });
})();
