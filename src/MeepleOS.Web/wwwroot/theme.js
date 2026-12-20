window.meepleTheme = (() => {
  const key = "meepleos-theme";
  let stored;
  try {
    stored = localStorage.getItem(key);
  } catch {
    /* Storage can be unavailable. */
  }
  let hasExplicitChoice = stored === "dark" || stored === "light";
  let theme = hasExplicitChoice ? stored : "light";
  let transitioning = false;
  const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");

  function apply() {
    document.documentElement.dataset.theme = theme;
    document.documentElement.style.colorScheme = theme;
    sync();
  }

  function sync() {
    const dark = theme === "dark";
    document.querySelectorAll(".theme-toggle").forEach((button) => {
      button.setAttribute(
        "aria-label",
        dark ? "Lichte modus inschakelen" : "Donkere modus inschakelen",
      );
      button.setAttribute("title", dark ? "Lichte modus" : "Donkere modus");
      button.setAttribute("aria-pressed", String(dark));
    });
  }

  function toggle(clientX, clientY) {
    if (transitioning) return;
    const button = document.activeElement?.closest?.(".theme-toggle");
    const bounds = button?.getBoundingClientRect();
    const x =
      clientX > 0
        ? clientX
        : bounds
          ? bounds.left + bounds.width / 2
          : window.innerWidth / 2;
    const y =
      clientY > 0
        ? clientY
        : bounds
          ? bounds.top + bounds.height / 2
          : window.innerHeight / 2;

    if (!document.startViewTransition || reducedMotion.matches) {
      changeTheme();
      return;
    }

    transitioning = true;
    document.documentElement.classList.add("theme-reveal");
    const radius = Math.hypot(
      Math.max(x, window.innerWidth - x),
      Math.max(y, window.innerHeight - y),
    );
    let transition;
    try {
      transition = document.startViewTransition(changeTheme);
    } catch {
      finishTransition();
      changeTheme();
      return;
    }
    transition.ready
      .then(() => {
        document.documentElement.animate(
          {
            clipPath: [
              `circle(0px at ${x}px ${y}px)`,
              `circle(${radius}px at ${x}px ${y}px)`,
            ],
          },
          {
            duration: 750,
            easing: "ease-in-out",
            pseudoElement: "::view-transition-new(root)",
          },
        );
      })
      .catch(() => {
        /* The browser may skip an interrupted transition. */
      });
    transition.finished.then(finishTransition, finishTransition);
  }

  function finishTransition() {
    transitioning = false;
    document.documentElement.classList.remove("theme-reveal");
  }

  function changeTheme() {
    theme = theme === "dark" ? "light" : "dark";
    hasExplicitChoice = true;
    try {
      localStorage.setItem(key, theme);
    } catch {
      /* Keep the choice for this page. */
    }
    apply();
  }

  window.addEventListener("storage", (event) => {
    if (event.key !== key) return;
    hasExplicitChoice = event.newValue === "dark" || event.newValue === "light";
    theme = hasExplicitChoice ? event.newValue : "light";
    apply();
  });
  window.addEventListener("pageshow", apply);
  apply();
  return { apply, toggle };
})();
