window.meeplePhotoBackground = (() => {
    const maxSide = 850;
    const maxBytes = 2 * 1024 * 1024;

    async function remove(dataUrl) {
        const image = new Image();
        image.src = dataUrl;
        try {
            await image.decode();
        } catch {
            throw new Error("De afbeelding kon niet worden geopend.");
        }

        const scale = Math.min(1, maxSide / Math.max(image.naturalWidth, image.naturalHeight));
        const canvas = document.createElement("canvas");
        canvas.width = Math.max(1, Math.round(image.naturalWidth * scale));
        canvas.height = Math.max(1, Math.round(image.naturalHeight * scale));
        const context = canvas.getContext("2d", { willReadFrequently: true });
        context.drawImage(image, 0, 0, canvas.width, canvas.height);
        const frame = context.getImageData(0, 0, canvas.width, canvas.height);
        const pixels = frame.data;
        const width = canvas.width;
        const height = canvas.height;
        const total = width * height;
        const visited = new Uint8Array(total);
        const queue = new Int32Array(total);
        let head = 0;
        let tail = 0;

        function colorAt(index) {
            const offset = index * 4;
            return [pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]];
        }

        function similar(a, b) {
            const dr = Math.abs(a[0] - b[0]);
            const dg = Math.abs(a[1] - b[1]);
            const db = Math.abs(a[2] - b[2]);
            return dr <= 22 && dg <= 22 && db <= 22 && dr + dg + db <= 45;
        }

        const cornerX = Math.max(0, Math.round(width * 0.02));
        const cornerY = Math.max(0, Math.round(height * 0.02));
        const corners = [
            colorAt(cornerY * width + cornerX),
            colorAt(cornerY * width + width - 1 - cornerX),
            colorAt((height - 1 - cornerY) * width + cornerX),
            colorAt((height - 1 - cornerY) * width + width - 1 - cornerX)
        ];
        const background = corners.find(color => color[3] > 16
            && corners.filter(other => other[3] > 16 && similar(color, other)).length >= 3);
        if (!background) return { status: "no-background" };

        function nearBackground(index) {
            const color = colorAt(index);
            return color[3] > 16 && similar(color, background);
        }

        function enqueue(index) {
            if (visited[index] || !nearBackground(index)) return;
            visited[index] = 1;
            queue[tail++] = index;
        }

        for (let x = 0; x < width; x++) {
            enqueue(x);
            enqueue((height - 1) * width + x);
        }
        for (let y = 0; y < height; y++) {
            enqueue(y * width);
            enqueue(y * width + width - 1);
        }
        while (head < tail) {
            const index = queue[head++];
            const x = index % width;
            if (x > 0) enqueue(index - 1);
            if (x + 1 < width) enqueue(index + 1);
            if (index >= width) enqueue(index - width);
            if (index + width < total) enqueue(index + width);
        }

        if (tail < total * 0.005)
            return { status: "no-background" };
        if (tail > total * 0.9)
            return { status: "too-much" };

        let removedFromCenter = 0;
        const centerLeft = Math.floor(width * 0.3);
        const centerRight = Math.ceil(width * 0.7);
        const centerTop = Math.floor(height * 0.3);
        const centerBottom = Math.ceil(height * 0.7);
        for (let y = centerTop; y < centerBottom; y++) {
            for (let x = centerLeft; x < centerRight; x++)
                removedFromCenter += visited[y * width + x];
        }
        if (removedFromCenter > (centerRight - centerLeft) * (centerBottom - centerTop) * 0.01)
            return { status: "too-much" };

        for (let i = 0; i < total; i++) {
            if (visited[i]) pixels[i * 4 + 3] = 0;
        }
        context.putImageData(frame, 0, 0);
        const result = canvas.toDataURL("image/png");
        if ((result.length - result.indexOf(",") - 1) * 0.75 > maxBytes)
            return { status: "too-large" };
        return { status: "ok", dataUrl: result };
    }

    return { remove };
})();
