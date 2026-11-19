export function afterWebStarted(blazor) {
    blazor.registerCustomEventType("clipboardresult", {
        browserEventName: "starchatclipboardresult",
        createEventArgs: event => event.detail
    });

    // O navegador precisa receber a solicitação de escrita durante o clique.
    document.addEventListener("click", async event => {
        const button = event.target.closest?.("button[data-copy-text], button[data-copy-image]");
        if (!button || button.disabled) return;

        const { copyText, copyImage, copyImageId } = button.dataset;
        const isImage = copyImage !== undefined;
        const status = isImage ? await copyImageToClipboard(copyImage) : await copyTextToClipboard(copyText);
        button.dispatchEvent(new CustomEvent("starchatclipboardresult", {
            bubbles: true,
            detail: { status, isImage, imageId: copyImageId }
        }));
    });
}

async function copyTextToClipboard(text) {
    try {
        if (navigator.clipboard?.writeText) {
            await navigator.clipboard.writeText(text);
            return "copied";
        }

        const focused = document.activeElement;
        const field = document.createElement("textarea");
        field.value = text;
        field.readOnly = true;
        field.style.cssText = "position: fixed; inset: 0 auto auto 0; opacity: 0; pointer-events: none";

        document.body.append(field);
        try {
            field.select();
            return document.execCommand("copy") ? "copied" : "failed";
        } finally {
            field.remove();
            focused?.focus({ preventScroll: true });
        }
    } catch {
        return "failed";
    }
}

async function copyImageToClipboard(url) {
    if (!window.isSecureContext) return "insecure";
    if (!navigator.clipboard?.write || typeof ClipboardItem === "undefined") return "unsupported";

    let png;
    let imageUnavailable = false;
    try {
        png = loadImageAsPng(url).catch(error => {
            imageUnavailable = true;
            throw error;
        });
        // Entrega uma promessa ao ClipboardItem para iniciar a escrita antes de esperar o download.
        await navigator.clipboard.write([new ClipboardItem({ "image/png": png })]);
        return "copied";
    } catch {
        // Alguns navegadores rejeitam a escrita sem consumir a promessa da imagem.
        png?.catch(() => {});
        return imageUnavailable ? "imageUnavailable" : "failed";
    }
}

async function loadImageAsPng(url) {
    const response = await fetch(url, { credentials: "omit", cache: "no-store" });
    if (!response.ok) throw new Error("Imagem indisponível.");

    const source = await response.blob();
    if (source.type === "image/png") return source;

    const objectUrl = URL.createObjectURL(source);
    try {
        const image = new Image();
        image.src = objectUrl;
        await image.decode();

        const canvas = document.createElement("canvas");
        canvas.width = image.naturalWidth;
        canvas.height = image.naturalHeight;
        canvas.getContext("2d").drawImage(image, 0, 0);
        return await new Promise((resolve, reject) => canvas.toBlob(blob => {
            if (blob) resolve(blob);
            else reject(new Error("Não foi possível gerar o PNG."));
        }, "image/png"));
    } finally {
        URL.revokeObjectURL(objectUrl);
    }
}
