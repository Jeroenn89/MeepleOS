window.meeplePhotoCrop = (() => {
    const previewSize = 360;
    const outputSize = 512;
    const maxInputBytes = 25 * 1024 * 1024;

    function edit(inputId) {
        const file = document.getElementById(inputId)?.files?.[0];
        if (!file) return Promise.resolve(null);
        if (file.size > maxInputBytes) return Promise.reject(new Error("Kies een afbeelding van maximaal 25 MB."));
        if (!file.type.startsWith("image/")) return Promise.reject(new Error("Kies een afbeelding."));

        return new Promise((resolve, reject) => {
            const image = new Image();
            const imageUrl = URL.createObjectURL(file);
            image.onerror = () => {
                URL.revokeObjectURL(imageUrl);
                reject(new Error("De afbeelding kon niet worden geopend."));
            };
            image.onload = () => {
                if (!image.naturalWidth || !image.naturalHeight) {
                    URL.revokeObjectURL(imageUrl);
                    reject(new Error("De afbeelding is ongeldig."));
                    return;
                }

                const overlay = document.createElement("div");
                overlay.className = "photo-crop-overlay";
                overlay.innerHTML = `
                    <div class="photo-crop-dialog" role="dialog" aria-modal="true" aria-labelledby="photo-crop-title" aria-describedby="photo-crop-help">
                        <h2 id="photo-crop-title">Profielfoto plaatsen</h2>
                        <p id="photo-crop-help">Sleep de foto in het ronde kader en zoom zo nodig in.</p>
                        <div class="photo-crop-stage">
                            <canvas width="360" height="360" aria-label="Uitsnede van de profielfoto"></canvas>
                            <div class="photo-crop-guide" aria-hidden="true"></div>
                        </div>
                        <label class="photo-crop-zoom">Inzoomen
                            <input type="range" min="1" max="3" step="0.01" value="1" />
                        </label>
                        <p class="photo-crop-keyboard">Met de pijltjestoetsen kun je de foto ook verplaatsen.</p>
                        <div class="photo-crop-actions">
                            <button type="button" class="secondary photo-crop-cancel">Annuleren</button>
                            <button type="button" class="photo-crop-save">Foto opslaan</button>
                        </div>
                    </div>`;
                document.body.appendChild(overlay);

                const canvas = overlay.querySelector("canvas");
                const stage = overlay.querySelector(".photo-crop-stage");
                const zoomInput = overlay.querySelector("input[type=range]");
                const cancelButton = overlay.querySelector(".photo-crop-cancel");
                const saveButton = overlay.querySelector(".photo-crop-save");
                const context = canvas.getContext("2d");
                const previousFocus = document.activeElement;
                const previousOverflow = document.body.style.overflow;
                document.body.style.overflow = "hidden";

                const baseScale = Math.max(previewSize / image.naturalWidth, previewSize / image.naturalHeight);
                let zoom = 1;
                let offsetX = 0;
                let offsetY = 0;
                let pointer = null;

                function geometry() {
                    const width = image.naturalWidth * baseScale * zoom;
                    const height = image.naturalHeight * baseScale * zoom;
                    return { width, height, x: (previewSize - width) / 2 + offsetX, y: (previewSize - height) / 2 + offsetY };
                }

                function clamp() {
                    const { width, height } = geometry();
                    offsetX = Math.max(-(width - previewSize) / 2, Math.min((width - previewSize) / 2, offsetX));
                    offsetY = Math.max(-(height - previewSize) / 2, Math.min((height - previewSize) / 2, offsetY));
                }

                function draw() {
                    const { x, y, width, height } = geometry();
                    context.clearRect(0, 0, previewSize, previewSize);
                    context.drawImage(image, x, y, width, height);
                }

                function finish(value) {
                    document.removeEventListener("keydown", onKeyDown);
                    overlay.remove();
                    document.body.style.overflow = previousOverflow;
                    URL.revokeObjectURL(imageUrl);
                    previousFocus?.focus?.();
                    resolve(value);
                }

                function onKeyDown(event) {
                    if (event.key === "Escape") {
                        event.preventDefault();
                        finish(null);
                        return;
                    }
                    if (event.key === "Tab") {
                        const focusable = [zoomInput, cancelButton, saveButton];
                        const index = focusable.indexOf(document.activeElement);
                        if (event.shiftKey && index <= 0) { event.preventDefault(); saveButton.focus(); }
                        else if (!event.shiftKey && index === focusable.length - 1) { event.preventDefault(); zoomInput.focus(); }
                    }
                    if (document.activeElement === zoomInput) return;
                    const moves = { ArrowLeft: [10, 0], ArrowRight: [-10, 0], ArrowUp: [0, 10], ArrowDown: [0, -10] };
                    if (moves[event.key]) {
                        event.preventDefault();
                        offsetX += moves[event.key][0];
                        offsetY += moves[event.key][1];
                        clamp();
                        draw();
                    }
                }

                stage.addEventListener("pointerdown", event => {
                    pointer = { id: event.pointerId, x: event.clientX, y: event.clientY };
                    stage.setPointerCapture(event.pointerId);
                });
                stage.addEventListener("pointermove", event => {
                    if (!pointer || pointer.id !== event.pointerId) return;
                    const ratio = previewSize / stage.getBoundingClientRect().width;
                    offsetX += (event.clientX - pointer.x) * ratio;
                    offsetY += (event.clientY - pointer.y) * ratio;
                    pointer.x = event.clientX;
                    pointer.y = event.clientY;
                    clamp();
                    draw();
                });
                stage.addEventListener("pointerup", () => { pointer = null; });
                stage.addEventListener("pointercancel", () => { pointer = null; });
                zoomInput.addEventListener("input", () => { zoom = Number(zoomInput.value); clamp(); draw(); });
                cancelButton.addEventListener("click", () => finish(null));
                overlay.addEventListener("click", event => { if (event.target === overlay) finish(null); });
                saveButton.addEventListener("click", () => {
                    try {
                        const output = document.createElement("canvas");
                        output.width = output.height = outputSize;
                        const outContext = output.getContext("2d");
                        const { x, y, width, height } = geometry();
                        const ratio = outputSize / previewSize;
                        outContext.fillStyle = "#fff";
                        outContext.fillRect(0, 0, outputSize, outputSize);
                        outContext.drawImage(image, x * ratio, y * ratio, width * ratio, height * ratio);
                        finish(output.toDataURL("image/jpeg", 0.88).split(",")[1]);
                    } catch (error) {
                        document.removeEventListener("keydown", onKeyDown);
                        overlay.remove();
                        document.body.style.overflow = previousOverflow;
                        URL.revokeObjectURL(imageUrl);
                        reject(error);
                    }
                });
                document.addEventListener("keydown", onKeyDown);
                draw();
                zoomInput.focus();
            };
            image.src = imageUrl;
        });
    }

    return { edit };
})();
