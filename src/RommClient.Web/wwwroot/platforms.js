// Platforms page: the search box filters the systems (it appears only when this script runs; the page lists everything without it).
(function () {
    document.addEventListener('DOMContentLoaded', function () {
        var finder = document.getElementById('finder');
        if (!finder) return;
        finder.hidden = false;
        var input = document.getElementById('finder-input');
        var count = document.getElementById('finder-count');
        var none = document.getElementById('finder-none');
        var rows = Array.prototype.slice.call(document.querySelectorAll('[data-row]'));
        var makers = Array.prototype.slice.call(document.querySelectorAll('[data-maker]'));

        function apply() {
            var words = input.value.toLowerCase().split(/\s+/).filter(Boolean);
            var shown = 0;
            rows.forEach(function (row) {
                var text = row.getAttribute('data-find');
                var match = words.every(function (w) { return text.indexOf(w) !== -1; });
                row.hidden = !match;
                if (match) shown++;
            });
            makers.forEach(function (m) { m.hidden = !m.querySelector('[data-row]:not([hidden])'); });
            none.hidden = shown !== 0;
            count.textContent = shown + (shown === 1 ? ' system' : ' systems');
        }

        input.addEventListener('input', apply);
        apply();
    });
})();
