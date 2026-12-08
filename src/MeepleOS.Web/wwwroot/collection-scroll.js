window.meepleCollectionScroll = (() => {
    let observer;
    function stateKey() {
        return location.pathname === "/expansions" ? "meepleos-expansions-state" : "meepleos-games-state";
    }

    function load() {
        try { return JSON.parse(sessionStorage.getItem(stateKey())); }
        catch { return null; }
    }

    function save(state) {
        try {
            state.scrollY = load()?.scrollY ?? 0;
            sessionStorage.setItem(stateKey(), JSON.stringify(state));
        } catch { /* Collection still works when storage is unavailable. */ }
    }

    function saveScroll() {
        if (location.pathname !== "/games" && location.pathname !== "/expansions") return;
        const state = load();
        if (!state) return;
        state.scrollY = window.scrollY;
        try { sessionStorage.setItem(stateKey(), JSON.stringify(state)); } catch { }
    }

    document.addEventListener("click", event => {
        if (event.target?.closest?.("a[href]")) saveScroll();
    }, true);
    window.addEventListener("pagehide", saveScroll);

    function restoreScroll(y) {
        requestAnimationFrame(() => window.scrollTo(0, y));
    }

    function disconnect() {
        observer?.disconnect();
        observer = undefined;
    }

    function observe(element, dotNetReference) {
        disconnect();
        if (!element || !dotNetReference) return;
        observer = new IntersectionObserver(entries => {
            if (!entries.some(entry => entry.isIntersecting)) return;
            disconnect();
            dotNetReference.invokeMethodAsync("LoadMore").catch(() => {});
        }, { rootMargin: "1200px 0px" });
        observer.observe(element);
    }

    return { observe, disconnect, load, save, restoreScroll };
})();
