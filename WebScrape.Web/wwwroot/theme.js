// Light / dark mode (Bootstrap 5.3's data-bs-theme). Loaded in <head> without defer, so the theme is set before the
// page is drawn (no white flash in dark mode). The choice (auto, light or dark) is remembered per browser in
// localStorage; auto follows the OS/browser setting, live. The navbar button cycles auto -> light -> dark; it's found by
// its data-theme-toggle attribute with one click listener, so Blazor re-rendering the layout doesn't matter.
(function () {
    const key = "novelfetcher.theme";
    const choices = ["auto", "light", "dark"];
    const prefersDark = window.matchMedia("(prefers-color-scheme: dark)");

    function saved() {
        try {
            const value = localStorage.getItem(key);
            return choices.includes(value) ? value : "auto";
        } catch {
            return "auto"; // storage blocked (private window etc.): just follow the OS
        }
    }

    function apply(choice) {
        const dark = choice === "dark" || (choice === "auto" && prefersDark.matches);
        const root = document.documentElement;
        root.setAttribute("data-bs-theme", dark ? "dark" : "light");
        root.setAttribute("data-theme-choice", choice);
    }

    apply(saved());
    prefersDark.addEventListener("change", () => { if (saved() === "auto") { apply("auto"); } });

    document.addEventListener("click", (event) => {
        if (!event.target.closest("[data-theme-toggle]")) { return; }
        const next = choices[(choices.indexOf(saved()) + 1) % choices.length];
        try { localStorage.setItem(key, next); } catch { /* not remembered, still applied */ }
        apply(next);
    });
})();
