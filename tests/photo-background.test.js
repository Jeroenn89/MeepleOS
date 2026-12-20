const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");

const width = 100;
const height = 100;
let source;
let output;
const context = {
  drawImage() {},
  getImageData() {
    return { data: new Uint8ClampedArray(source) };
  },
  putImageData(frame) {
    output = frame.data;
  },
};
const sandbox = {
  window: {},
  document: {
    createElement() {
      return {
        width,
        height,
        getContext() {
          return context;
        },
        toDataURL() {
          return "data:image/png;base64,AAAA";
        },
      };
    },
  },
  Image: class {
    naturalWidth = width;
    naturalHeight = height;
    async decode() {}
  },
};
vm.runInNewContext(
  fs.readFileSync("src/MeepleOS.Web/wwwroot/photo-background.js", "utf8"),
  sandbox,
);

function makeImage(background, box, transparent = false) {
  const data = new Uint8ClampedArray(width * height * 4);
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      const insideBox = x >= 20 && x < 80 && y >= 20 && y < 80;
      const color = insideBox ? box : background;
      const offset = (y * width + x) * 4;
      data.set([...color, transparent && !insideBox ? 0 : 255], offset);
    }
  }
  return data;
}

function alphaAt(x, y) {
  return output[(y * width + x) * 4 + 3];
}

async function check(background, box, transparent = false) {
  source = makeImage(background, box, transparent);
  output = null;
  const result = await sandbox.window.meeplePhotoBackground.remove(
    "data:image/png;base64,AAAA",
  );
  if (transparent) {
    assert.equal(result.status, "no-background");
    return;
  }
  assert.equal(result.status, "ok");
  assert.equal(alphaAt(2, 2), 0);
  assert.equal(alphaAt(50, 50), 255);
}

(async () => {
  await check([230, 20, 20], [255, 255, 255]);
  await check([255, 255, 255], [230, 20, 20]);
  await check([25, 155, 210], [255, 255, 255]);
  await check([0, 0, 0], [255, 255, 255], true);
  console.log(
    "photo-background: colored and white backgrounds removed; box and transparency preserved.",
  );
})().catch((error) => {
  console.error(error);
  process.exitCode = 1;
});
