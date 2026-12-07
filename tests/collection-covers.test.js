const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');

const sandbox = {
    window: {},
    document: {
        body: {},
        addEventListener() {},
        querySelectorAll() { return []; }
    },
    MutationObserver: class { observe() {} },
    HTMLImageElement: class {}
};
vm.runInNewContext(fs.readFileSync('src/MeepleOS.Web/wwwroot/collection-covers.js', 'utf8'), sandbox);
const { findBounds } = sandbox.window.meepleCollectionCovers;

function image(background, box, transparent = false, inset = 35) {
    const data = new Uint8ClampedArray(100 * 100 * 4);
    for (let y = 0; y < 100; y++) {
        for (let x = 0; x < 100; x++) {
            const inside = x >= inset && x < 100 - inset && y >= inset && y < 100 - inset;
            const color = inside ? box : background;
            data.set([...color, transparent && !inside ? 0 : 255], (y * 100 + x) * 4);
        }
    }
    return data;
}

const transparent = findBounds(image([0, 0, 0], [255, 0, 0], true), 100, 100);
assert.equal(transparent.x, 31);
assert.equal(transparent.width, 38);

const flatMargin = findBounds(image([240, 240, 240], [10, 80, 120]), 100, 100);
assert.equal(flatMargin, null);

assert.equal(findBounds(image([240, 240, 240], [10, 80, 120], false, 5), 100, 100), null);
assert.equal(findBounds(image([0, 0, 0], [255, 0, 0], true, 5), 100, 100), null);
console.log('collection-covers: transparent margins shrink; opaque and full-sized covers remain complete.');
