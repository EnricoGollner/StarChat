const storeName = "stickers";
let database;

function openDatabase() {
    database ??= new Promise((resolve, reject) => {
        const request = indexedDB.open("StarChatMedia", 1);
        request.onupgradeneeded = () => {
            const store = request.result.createObjectStore(storeName, { keyPath: ["owner", "id"] });
            store.createIndex("owner", "owner");
        };
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
    }).catch(error => {
        database = undefined;
        throw error;
    });
    return database;
}

async function withStore(mode, action) {
    const db = await openDatabase();
    return new Promise((resolve, reject) => {
        const transaction = db.transaction(storeName, mode);
        const request = action(transaction.objectStore(storeName));
        transaction.oncomplete = () => resolve(request.result);
        transaction.onabort = () => reject(transaction.error);
    });
}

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

export function createStickerLibrary(owner) {
    const previews = new Map();

    function dropPreview(id) {
        const url = previews.get(id);
        if (url) URL.revokeObjectURL(url);
        previews.delete(id);
    }

    return {
        async list() {
            const stickers = await withStore("readonly", store => store.index("owner").getAll(owner));
            const activeIds = new Set(stickers.map(sticker => sticker.id));
            for (const id of previews.keys()) {
                if (!activeIds.has(id)) dropPreview(id);
            }

            const entries = stickers.sort((a, b) => b.createdAt - a.createdAt).map(({ id, name, favorite, blob }) => {
                if (!previews.has(id)) previews.set(id, URL.createObjectURL(blob));
                return { id, name, favorite, contentType: blob.type, preview: previews.get(id) };
            });
            return new Blob([JSON.stringify(entries)], { type: "application/json" });
        },

        async importFiles(input, limits) {
            const files = Array.from(input.files ?? []);
            input.value = "";
            const errors = [];
            let imported = 0;

            for (const file of files) {
                let blob;
                try {
                    blob = await prepareSticker(file, limits);
                } catch (error) {
                    if (errors.length < 3) errors.push(`${file.name}: ${error.message}`);
                    continue;
                }

                const id = Array.from(crypto.getRandomValues(new Uint32Array(4)), number => number.toString(16).padStart(8, "0")).join("");
                const baseName = file.name.replace(/\.[^.]+$/, "").trim();
                const name = Array.from(baseName).slice(0, 100).join("") || "Figurinha";
                try {
                    await withStore("readwrite", store => store.add({ owner, id, name, blob, favorite: false, createdAt: Date.now() }));
                    imported++;
                } catch {
                    if (errors.length < 3) errors.push(`${file.name}: não foi possível salvar no navegador.`);
                }
            }
            return { imported, failed: files.length - imported, errors };
        },

        async setFavorite(id, favorite) {
            await withStore("readwrite", store => {
                const request = store.get([owner, id]);
                request.onsuccess = () => {
                    if (request.result) store.put({ ...request.result, favorite });
                };
                return request;
            });
        },

        async remove(id) {
            await withStore("readwrite", store => store.delete([owner, id]));
            dropPreview(id);
        },

        async open(id) {
            const sticker = await withStore("readonly", store => store.get([owner, id]));
            if (!sticker) throw new Error("Figurinha não encontrada.");
            return sticker.blob;
        },

        release() {
            for (const id of previews.keys()) dropPreview(id);
        }
    };
}
