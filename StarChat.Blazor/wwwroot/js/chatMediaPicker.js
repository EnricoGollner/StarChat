export function insertEmoji(composerId, emoji, maxLength) {
    const input = document.getElementById(composerId)?.querySelector("textarea, input");
    if (!input || input.disabled || input.readOnly) return false;

    const start = input.selectionStart;
    const end = input.selectionEnd;
    if (input.value.length - (end - start) + emoji.length > maxLength) return false;

    input.setRangeText(emoji, start, end, "end");
    input.dispatchEvent(new Event("input", { bubbles: true }));
    input.focus({ preventScroll: true });
    return true;
}

export function loadRecentEmojis(owner) {
    try {
        const emojis = JSON.parse(localStorage.getItem(`starchat:emojis:${owner}`) ?? "[]");
        return Array.isArray(emojis) ? emojis.filter(emoji => typeof emoji === "string").slice(0, 24) : [];
    } catch {
        return [];
    }
}

export function saveRecentEmojis(owner, emojis) {
    try {
        localStorage.setItem(`starchat:emojis:${owner}`, JSON.stringify(emojis));
    } catch {
        // Os recentes continuam disponíveis enquanto o chat estiver aberto.
    }
}

async function prepareSticker(file, limits) {
    if (!file.size || file.size > limits.maxSourceSize) {
        throw new Error("Selecione uma imagem de até 10 MB.");
    }

    const header = new Uint8Array(await file.slice(0, 12).arrayBuffer());
    const tag = (start, end) => String.fromCharCode(...header.subarray(start, end));
    const webp = tag(0, 4) === "RIFF" && tag(8, 12) === "WEBP";
    const png = header[0] === 0x89 && tag(1, 4) === "PNG";
    const jpeg = header[0] === 0xff && header[1] === 0xd8 && header[2] === 0xff;
    if (!webp && !png && !jpeg) throw new Error("Use um arquivo WebP, PNG ou JPEG.");
    if (webp && file.size > limits.maxSize) throw new Error("O WebP pode ter até 512 KB.");

    const type = webp ? "image/webp" : png ? "image/png" : "image/jpeg";
    const blob = file.slice(0, file.size, type);
    const url = URL.createObjectURL(blob);
    try {
        const image = new Image();
        image.src = url;
        try {
            await image.decode();
        } catch {
            throw new Error("Não foi possível abrir a imagem.");
        }

        const width = image.naturalWidth;
        const height = image.naturalHeight;
        if (webp) {
            if (Math.max(width, height) > limits.maxDimension) {
                throw new Error(`O WebP pode ter até ${limits.maxDimension} pixels de largura e altura.`);
            }
            return blob;
        }

        // Limita a saída PNG a 256 px para manter a transparência dentro do limite de tamanho.
        const scale = Math.min(1, (limits.maxDimension / 2) / Math.max(width, height));
        const canvas = document.createElement("canvas");
        canvas.width = Math.max(1, Math.round(width * scale));
        canvas.height = Math.max(1, Math.round(height * scale));
        canvas.getContext("2d").drawImage(image, 0, 0, canvas.width, canvas.height);
        const resized = await new Promise(resolve => canvas.toBlob(resolve, "image/png"));
        if (!resized || resized.size > limits.maxSize) throw new Error("Não foi possível converter a imagem.");
        return resized;
    } finally {
        URL.revokeObjectURL(url);
    }
}

export async function prepareStickerBatch(input, limits) {
    const files = Array.from(input.files ?? []);
    input.value = "";
    const blobs = new Map();
    const metadata = [];

    for (let index = 0; index < files.length; index++) {
        const file = files[index];
        const baseName = file.name.replace(/\.[^.]+$/, "").trim();
        const name = Array.from(baseName).slice(0, 100).join("") || "Figurinha";
        try {
            const blob = await prepareSticker(file, limits);
            blobs.set(index, blob);
            metadata.push({ index, fileName: file.name, name, contentType: blob.type, error: null });
        } catch (error) {
            metadata.push({ index, fileName: file.name, name, contentType: "", error: error.message });
        }
    }

    return {
        entries() {
            return metadata;
        },
        open(index) {
            const blob = blobs.get(index);
            if (!blob) throw new Error("Figurinha não preparada.");
            return blob;
        },
        release() {
            blobs.clear();
        }
    };
}
