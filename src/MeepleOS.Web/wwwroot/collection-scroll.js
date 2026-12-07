window.meepleCollectionScroll = (() => {
    let observer;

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

    return { observe, disconnect };
})();
