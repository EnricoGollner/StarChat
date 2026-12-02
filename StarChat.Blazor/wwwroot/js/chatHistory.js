window.starChatHistory = {
    focusComposer(id) {
        requestAnimationFrame(() => {
            const input = document.getElementById(id)?.querySelector("textarea, input");
            if (!input || input.disabled) return;
            input.focus({ preventScroll: true });
            const end = input.value.length;
            input.setSelectionRange(end, end);
        });
    },
    watchVisibility(receiver) {
        this.unwatchVisibility();
        this.onVisibilityChanged = () => {
            receiver.invokeMethodAsync("ConversationVisibilityChanged", !document.hidden).catch(() => {});
        };
        document.addEventListener("visibilitychange", this.onVisibilityChanged);
        return !document.hidden;
    },
    unwatchVisibility() {
        if (!this.onVisibilityChanged) return;
        document.removeEventListener("visibilitychange", this.onVisibilityChanged);
        this.onVisibilityChanged = null;
    },
    stopFollowing() {
        this.cleanup?.();
        this.cleanup = null;
    },
    scrollToBottom() {
        this.stopFollowing();
        const container = document.querySelector('.chat-messages');
        if (!container) return;

        let frame = 0;
        let stopped = false;
        const schedule = () => {
            if (stopped || frame) return;
            frame = requestAnimationFrame(() => {
                frame = 0;
                if (!container.isConnected) { this.stopFollowing(); return; }
                container.scrollTop = container.scrollHeight;
            });
        };
        // Virtualização e mídia podem mudar a altura depois do render do Blazor.
        const resized = new ResizeObserver(schedule);
        const observeChildren = () => {
            resized.disconnect();
            resized.observe(container);
            for (const child of container.children) resized.observe(child);
        };
        const changed = new MutationObserver(() => { observeChildren(); schedule(); });
        const stop = () => this.stopFollowing();
        const stopOnKey = event => {
            if (['ArrowUp', 'ArrowDown', 'PageUp', 'PageDown', 'Home', 'End', ' '].includes(event.key)) stop();
        };
        const inputs = ['wheel', 'touchstart', 'pointerdown'];
        this.cleanup = () => {
            stopped = true;
            cancelAnimationFrame(frame);
            resized.disconnect();
            changed.disconnect();
            container.removeEventListener('load', schedule, true);
            container.removeEventListener('keydown', stopOnKey);
            for (const name of inputs) container.removeEventListener(name, stop);
        };
        for (const name of inputs) container.addEventListener(name, stop, { passive: true });
        container.addEventListener('keydown', stopOnKey);
        container.addEventListener('load', schedule, true);
        changed.observe(container, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ['style'] });
        observeChildren();
        schedule();
    },
    focusMessage(id) {
        this.stopFollowing();
        const message = document.getElementById(id);
        if (!message) return;

        message.focus({ preventScroll: true });
        message.scrollIntoView({ block: "center", inline: "nearest" });
    }
};
