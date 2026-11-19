let dropBinding = null;

export function bindImagePaste(composer, receiver, maxFiles) {
    composer.addEventListener("paste", async event => {
        if (!event.target.matches("textarea, input") || !event.clipboardData) return;

        const clipboard = event.clipboardData;
        let images = Array.from(clipboard.files).filter(file => file.type.startsWith("image/"));
        if (images.length === 0) {
            images = Array.from(clipboard.items)
                .filter(item => item.kind === "file" && item.type.startsWith("image/"))
                .map(item => item.getAsFile())
                .filter(Boolean);
        }
        if (images.length === 0) return;

        event.preventDefault();
        await addImages(images, receiver, maxFiles);
    });
}

// Arrastar e soltar imagens (inclusive GIF) em qualquer ponto da página do chat. Sem isso, soltar um arquivo
// fora do campo faria o navegador abrir a imagem e sair do chat.
export function bindImageDrop(composer, receiver, maxFiles) {
    unbindImageDrop();

    const controller = new AbortController();
    const options = { signal: controller.signal };
    const hasFiles = event => Array.from(event.dataTransfer?.types ?? []).includes("Files");
    const highlight = on => { composer.style.outline = on ? "2px dashed var(--mud-palette-primary)" : ""; };
    let depth = 0;

    document.addEventListener("dragenter", event => {
        if (!hasFiles(event)) return;
        depth++;
        highlight(true);
    }, options);

    document.addEventListener("dragleave", event => {
        if (!hasFiles(event)) return;
        depth = Math.max(0, depth - 1);
        if (depth === 0) highlight(false);
    }, options);

    document.addEventListener("dragover", event => {
        if (!hasFiles(event)) return;
        event.preventDefault();
        event.dataTransfer.dropEffect = "copy";
    }, options);

    document.addEventListener("drop", async event => {
        if (!hasFiles(event)) return;

        event.preventDefault();
        depth = 0;
        highlight(false);

        const images = Array.from(event.dataTransfer.files).filter(file => file.type.startsWith("image/"));
        if (images.length > 0) await addImages(images, receiver, maxFiles);
    }, options);

    dropBinding = { controller, highlight };
}

export function unbindImageDrop() {
    if (!dropBinding) return;

    dropBinding.highlight(false);
    dropBinding.controller.abort();
    dropBinding = null;
}

async function addImages(images, receiver, maxFiles) {
    const files = images.slice(0, maxFiles);
    const previews = files.map(file => URL.createObjectURL(file));
    const batch = DotNet.createJSObjectReference({ open: index => files[index] });
    let accepted = [];
    try {
        const metadata = files.map((file, index) => ({
            contentType: file.type,
            size: file.size,
            preview: previews[index]
        }));
        accepted = await receiver.invokeMethodAsync("AddPastedImagesAsync", batch, metadata, images.length > maxFiles);
    } catch (error) {
        console.error("Falha ao adicionar as imagens.", error);
    } finally {
        DotNet.disposeJSObjectReference(batch);
        revokePreviews(previews.filter(preview => !accepted.includes(preview)));
    }
}
export function revokePreviews(previews) {
    for (const preview of previews) URL.revokeObjectURL(preview);
}
