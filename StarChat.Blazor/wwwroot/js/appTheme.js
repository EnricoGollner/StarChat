// Guarda no navegador a aparência do app escolhida pelo usuário: cor de destaque e tema (escuro, claro ou do sistema).
window.starChatTheme = {
    key: "starchat.appAccent",
    modeKey: "starchat.appTheme",
    systemQuery: window.matchMedia?.("(prefers-color-scheme: light)"),
    get() {
        try { return localStorage.getItem(this.key); } catch { return null; }
    },
    set(color) {
        try { color ? localStorage.setItem(this.key, color) : localStorage.removeItem(this.key); } catch { }
    },
    getMode() {
        try { return localStorage.getItem(this.modeKey); } catch { return null; }
    },
    setMode(mode) {
        try { mode && mode !== "dark" ? localStorage.setItem(this.modeKey, mode) : localStorage.removeItem(this.modeKey); } catch { }
    },
    // O sistema está em tema claro agora.
    systemIsLight() {
        return !!this.systemQuery?.matches;
    },
    // Avisa o .NET quando o tema do sistema muda (só importa no modo "do sistema").
    watchSystem(receiver) {
        this.systemQuery?.addEventListener("change", event =>
            receiver.invokeMethodAsync("OnSystemThemeChanged", event.matches).catch(() => { }));
    },
    // Marca o tema no <html> para o CSS próprio que não usa as variáveis do MudBlazor.
    applyTheme(light) {
        document.documentElement.dataset.theme = light ? "light" : "dark";
        document.documentElement.style.colorScheme = light ? "light" : "dark";
    }
};
