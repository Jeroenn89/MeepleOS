window.meeplePhotoLightbox = (() => {
    const reducedMotion = () => window.matchMedia("(prefers-reduced-motion: reduce)").matches;

    function zoomTransform(trigger, image) {
        const source = (trigger.querySelector("img") ?? trigger).getBoundingClientRect();
        const target = image.getBoundingClientRect();
        if (!source.width || !source.height || !target.width || !target.height) return "none";
        const x = source.left + source.width / 2 - target.left - target.width / 2;
        const y = source.top + source.height / 2 - target.top - target.height / 2;
        const scale = Math.min(source.width / target.width, source.height / target.height);
        return `translate(${x}px, ${y}px) scale(${scale})`;
    }

    async function animate(trigger, backdrop, image, opening) {
        backdrop.style.visibility = "visible";
        if (reducedMotion()) return;
        const small = zoomTransform(trigger, image);
        const timing = { duration: 300, easing: "cubic-bezier(.22, 1, .36, 1)", fill: "forwards" };
        const fade = backdrop.animate(
            [{ opacity: opening ? 0 : 1 }, { opacity: opening ? 1 : 0 }],
            { duration: 240, easing: "ease-in-out", fill: "forwards" });
        const zoom = image.animate(
            [{ transform: opening ? small : "none", opacity: opening ? .8 : 1 },
             { transform: opening ? "none" : small, opacity: opening ? 1 : .8 }],
            timing);
        await Promise.allSettled([fade.finished, zoom.finished]);
    }

    return {
        open: (trigger, backdrop, image) => animate(trigger, backdrop, image, true),
        close: (trigger, backdrop, image) => animate(trigger, backdrop, image, false)
    };
})();
