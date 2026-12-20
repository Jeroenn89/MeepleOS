const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");

let onLoad;
let isTall = false;
class Element {}
class HTMLImageElement extends Element {
  complete = true;
  naturalWidth = 100;
  naturalHeight = 300;
  matches() {
    return true;
  }
  closest() {
    return {
      classList: {
        toggle(_name, enabled) {
          isTall = enabled;
        },
      },
    };
  }
}
const sandbox = {
  window: {},
  Element,
  HTMLImageElement,
  document: {
    body: {
      querySelectorAll() {
        return [];
      },
    },
    addEventListener(name, callback) {
      if (name === "load") onLoad = callback;
    },
  },
  MutationObserver: class {
    observe() {}
  },
};
vm.runInNewContext(
  fs.readFileSync("src/MeepleOS.Web/wwwroot/collection-covers.js", "utf8"),
  sandbox,
);
const image = new HTMLImageElement();
onLoad({ target: image });
assert.equal(isTall, true);
image.naturalHeight = 150;
onLoad({ target: image });
assert.equal(isTall, false);
console.log(
  "collection-covers: tall covers are sized without reading image pixels.",
);
