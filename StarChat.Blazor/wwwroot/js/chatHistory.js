window.starChatHistory = {
    focusMessage(id) {
        const message = document.getElementById(id);
        if (!message) return;

        message.focus({ preventScroll: true });
        message.scrollIntoView({ block: "center", inline: "nearest" });
    }
};
