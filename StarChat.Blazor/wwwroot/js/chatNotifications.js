// Notificações do sistema (API Notification do navegador). Exigem HTTPS e a permissão do usuário.
// A preferência (all, important ou off) fica no navegador, separada por usuário.
window.starChatNotifications = (() => {
    const storageKey = userId => `starchat.notifications.${userId}`;
    const supported = () => "Notification" in window && window.isSecureContext;
    const permission = () => supported() ? Notification.permission : "unsupported";

    return {
        getState(userId) {
            let mode = null;
            try { mode = localStorage.getItem(storageKey(userId)); } catch { }
            return { mode: mode ?? "off", permission: permission() };
        },

        // Pede a permissão (se ainda não foi decidida) e só salva a preferência quando ela é concedida.
        async enable(userId, mode) {
            if (!supported()) return "unsupported";

            let result = Notification.permission;
            if (result === "default") result = await Notification.requestPermission();
            if (result === "granted") {
                try { localStorage.setItem(storageKey(userId), mode); } catch { }
            }
            return result;
        },

        disable(userId) {
            try { localStorage.setItem(storageKey(userId), "off"); } catch { }
        },

        // Só notifica com a aba em segundo plano. A mesma tag em várias abas gera uma notificação só.
        show(receiver, title, body, tag, conversationId) {
            if (!document.hidden || permission() !== "granted") return;

            try {
                const notification = new Notification(title, { body, tag, icon: "images/star_chat_logo_icon.png" });
                notification.onclick = () => {
                    window.focus();
                    notification.close();
                    receiver?.invokeMethodAsync("OpenNotifiedConversation", conversationId).catch(() => { });
                };
            } catch {
                // Navegadores móveis só aceitam notificações por service worker; o aviso na aba continua valendo.
            }
        }
    };
})();
