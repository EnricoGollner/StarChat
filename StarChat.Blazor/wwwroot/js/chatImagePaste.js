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
            console.error("Falha ao adicionar as imagens coladas.", error);
        } finally {
            DotNet.disposeJSObjectReference(batch);
            revokePreviews(previews.filter(preview => !accepted.includes(preview)));
        }
    });
}

export function revokePreviews(previews) {
    for (const preview of previews) URL.revokeObjectURL(preview);
}
