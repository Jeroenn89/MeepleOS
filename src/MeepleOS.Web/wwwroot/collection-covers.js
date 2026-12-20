window.meepleCollectionCovers = (() => {
  function sizeCover(img) {
    if (!img.complete || !img.naturalWidth || !img.naturalHeight) {
      return;
    }
    img
      .closest(".game-card-cover, .game-profile-cover")
      ?.classList.toggle(
        "is-very-tall",
        img.naturalHeight / img.naturalWidth > 2.25,
      );
  }

  function scan(root) {
    if (
      root instanceof HTMLImageElement &&
      root.matches(".game-card-cover img, .game-profile-cover img")
    ) {
      sizeCover(root);
    }
    root
      .querySelectorAll?.(".game-card-cover img, .game-profile-cover img")
      .forEach(sizeCover);
  }

  document.addEventListener(
    "load",
    (event) => {
      if (
        event.target instanceof HTMLImageElement &&
        event.target.matches(".game-card-cover img, .game-profile-cover img")
      ) {
        sizeCover(event.target);
      }
    },
    true,
  );
  new MutationObserver((records) => {
    for (const record of records) {
      for (const node of record.addedNodes) {
        if (node instanceof Element) {
          scan(node);
        }
      }
    }
  }).observe(document.body, { childList: true, subtree: true });
  scan(document.body);
  return {};
})();
