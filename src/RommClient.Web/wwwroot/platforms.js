// Platforms page: the search box and the filter buttons narrow the list of systems (they appear only when this script runs; the page lists everything without it).
(function () {
    document.addEventListener('DOMContentLoaded', function () {
        var finder = document.getElementById('finder');
        if (!finder) return;
        finder.hidden = false;
        var chipBar = document.getElementById('chips');
        if (chipBar) chipBar.hidden = false;
        var input = document.getElementById('finder-input');
        var count = document.getElementById('finder-count');
        var none = document.getElementById('finder-none');
        var rows = Array.prototype.slice.call(document.querySelectorAll('[data-row]'));
        var makers = Array.prototype.slice.call(document.querySelectorAll('[data-maker]'));
        var chips = Array.prototype.slice.call(document.querySelectorAll('[data-chip]'));
        var filter = 'all';

        function passes(row) {
            if (filter === 'all') return true;
            if (filter === 'format') return row.getAttribute('data-format') === '1';
            return row.getAttribute('data-need') === filter;
        }

        function apply() {
            var words = input.value.toLowerCase().split(/\s+/).filter(Boolean);
            var shown = 0;
            rows.forEach(function (row) {
                var text = row.getAttribute('data-find');
                var match = passes(row) && words.every(function (w) { return text.indexOf(w) !== -1; });
                row.hidden = !match;
                if (match) shown++;
            });
            makers.forEach(function (m) { m.hidden = !m.querySelector('[data-row]:not([hidden])'); });
            none.hidden = shown !== 0;
            count.textContent = shown + (shown === 1 ? ' system' : ' systems');
        }

        chips.forEach(function (chip) {
            chip.addEventListener('click', function () {
                filter = chip.getAttribute('data-chip');
                chips.forEach(function (c) {
                    var on = c === chip;
                    c.classList.toggle('on', on);
                    c.setAttribute('aria-pressed', on ? 'true' : 'false');
                });
                apply();
            });
            chip.setAttribute('aria-pressed', chip.classList.contains('on') ? 'true' : 'false');
        });

        input.addEventListener('input', apply);
        apply();
    });
})();
