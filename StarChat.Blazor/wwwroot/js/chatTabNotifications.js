window.chatTabNotifications = (() => {
    let titleText;
    let originalTitle;
    let notificationTitle;
    let messageCount = 0;

    document.addEventListener("visibilitychange", () => {
        if (document.hidden || messageCount === 0) return;

        if (titleText.isConnected && titleText.data === notificationTitle) {
            titleText.data = originalTitle;
        }

        titleText = undefined;
        messageCount = 0;
    });

    return {
        messageReceived() {
            if (!document.hidden) return;

            // Altera o texto dentro do <title> gerenciado pelo Blazor, preservando o nó.
            const currentTitleText = document.head.querySelector("title")?.firstChild;
            if (currentTitleText?.nodeType !== Node.TEXT_NODE) return;

            if (currentTitleText !== titleText || currentTitleText.data !== notificationTitle) {
                titleText = currentTitleText;
                originalTitle = titleText.data;
                messageCount = 0;
            }

            messageCount++;
            const label = messageCount === 1 ? "nova mensagem" : "novas mensagens";
            notificationTitle = `${messageCount} ${label} — ${originalTitle}`;
            titleText.data = notificationTitle;
        }
    };
})();
