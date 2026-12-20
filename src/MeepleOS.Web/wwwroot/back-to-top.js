window.meepleBackToTop = (() => {
  const buttons = new Set();

  function update() {
    for (const button of buttons) {
      button.classList.toggle("is-visible", window.scrollY > 300);
    }
  }

  function scrollToTop() {
    window.scrollTo({
      top: 0,
      behavior: window.matchMedia("(prefers-reduced-motion: reduce)").matches
        ? "auto"
        : "smooth",
    });
  }

  function setup(button) {
    if (!button || buttons.has(button)) {
      return;
    }
    buttons.add(button);
    button.addEventListener("click", scrollToTop);
    if (buttons.size === 1) {
      window.addEventListener("scroll", update, { passive: true });
    }
    update();
  }

  function disconnect(button) {
    if (!buttons.delete(button)) {
      return;
    }
    button.removeEventListener("click", scrollToTop);
    if (buttons.size === 0) {
      window.removeEventListener("scroll", update);
    }
  }

  return { setup, disconnect };
})();
