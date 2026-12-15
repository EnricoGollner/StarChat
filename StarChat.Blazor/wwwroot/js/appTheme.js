// Guarda no navegador a cor de destaque do app escolhida pelo usuário.
window.starChatTheme = {
    key: "starchat.appAccent",
    get() {
        try { return localStorage.getItem(this.key); } catch { return null; }
    },
    set(color) {
        try { color ? localStorage.setItem(this.key, color) : localStorage.removeItem(this.key); } catch { }
    }
};
