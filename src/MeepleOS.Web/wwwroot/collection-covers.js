window.meepleCollectionCovers = (() => {
    function findBounds(pixels, width, height) {
        if (width < 2 || height < 2) return null;
        const insetX = Math.min(Math.floor(width * 0.02), width - 1);
        const insetY = Math.min(Math.floor(height * 0.02), height - 1);
        const cornerAlpha = [
            (insetY * width + insetX) * 4 + 3,
            (insetY * width + width - 1 - insetX) * 4 + 3,
            ((height - 1 - insetY) * width + insetX) * 4 + 3,
            ((height - 1 - insetY) * width + width - 1 - insetX) * 4 + 3
        ];
        // Only transparent pixels are certainly empty. Color-based trimming can
        // mistake a box edge for its background and cut off the package.
        if (cornerAlpha.filter(offset => pixels[offset] <= 16).length < 3) return null;

        let left = width, top = height, right = -1, bottom = -1;
        for (let y = 0; y < height; y++) {
            for (let x = 0; x < width; x++) {
                if (pixels[(y * width + x) * 4 + 3] <= 8) continue;
                left = Math.min(left, x);
                top = Math.min(top, y);
                right = Math.max(right, x);
                bottom = Math.max(bottom, y);
            }
        }
        if (right < left || bottom < top) return null;
        const cropWidth = right - left + 1;
        const cropHeight = bottom - top + 1;
        if (cropWidth * cropHeight < width * height * 0.01
            || (cropWidth >= width * 0.9 && cropHeight >= height * 0.9)) return null;
        const margin = Math.max(2, Math.round(Math.min(width, height) * 0.04));
        left = Math.max(0, left - margin);
        top = Math.max(0, top - margin);
        right = Math.min(width - 1, right + margin);
        bottom = Math.min(height - 1, bottom + margin);
        return { x: left, y: top, width: right - left + 1, height: bottom - top + 1 };
    }

    function normalize(img) {
        if (img.matches('.game-card-cover img, .game-profile-cover img') && img.naturalWidth && img.naturalHeight) {
            img.closest('.game-card-cover, .game-profile-cover').classList.toggle('is-very-tall',
                img.naturalHeight / img.naturalWidth > 2.25);
        }
        if (img.dataset.coverNormalized === '1' || !img.complete || !img.naturalWidth) return;
        img.dataset.coverNormalized = '1';
        const originalSrc = img.getAttribute('src');
        try {
            const source = document.createElement('canvas');
            source.width = img.naturalWidth;
            source.height = img.naturalHeight;
            const context = source.getContext('2d', { willReadFrequently: true });
            if (!context) return;
            context.drawImage(img, 0, 0);
            const frame = context.getImageData(0, 0, source.width, source.height);
            const crop = findBounds(frame.data, source.width, source.height);
            if (!crop) return;
            const cropped = document.createElement('canvas');
            cropped.width = crop.width;
            cropped.height = crop.height;
            cropped.getContext('2d').drawImage(source, crop.x, crop.y,
                crop.width, crop.height, 0, 0, crop.width, crop.height);
            cropped.toBlob(blob => {
                if (!blob || !img.isConnected || img.getAttribute('src') !== originalSrc) return;
                const url = URL.createObjectURL(blob);
                img.addEventListener('load', () => URL.revokeObjectURL(url), { once: true });
                img.src = url;
            }, 'image/png');
        } catch {
            // Keep the original cover when the browser cannot inspect it.
        }
    }

    function scan() {
        document.querySelectorAll('.game-card-cover img, .game-profile-cover img').forEach(normalize);
    }

    document.addEventListener('load', event => {
        if (event.target instanceof HTMLImageElement
            && event.target.matches('.game-card-cover img, .game-profile-cover img')) normalize(event.target);
    }, true);
    new MutationObserver(records => {
        for (const record of records) {
            if (record.type === 'attributes' && record.target instanceof HTMLImageElement
                && !record.target.getAttribute('src')?.startsWith('blob:'))
                record.target.dataset.coverNormalized = '0';
        }
        scan();
    }).observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['src'] });
    scan();
    return { findBounds };
})();
