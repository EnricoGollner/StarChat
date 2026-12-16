// Cópia no navegador da aparência do app (cor de destaque e tema escuro, claro ou do sistema); o original fica na conta.
// Além do localStorage, mantém o cookie starchat.appearance, que o servidor lê para a página já abrir com o tema certo
// (formato "modo.l|d.rrggbb", lido em AppThemeState.TryParseCookie). O script inline do App.razor aplica o tema antes da pintura.
window.starChatTheme = {
    key: "starchat.appAccent",
    modeKey: "starchat.appTheme",
    cookieName: "starchat.appearance",
    systemQuery: window.matchMedia?.("(prefers-color-scheme: light)"),
    get() {
        try { return localStorage.getItem(this.key); } catch { return null; }
    },
    set(color) {
        try { color ? localStorage.setItem(this.key, color) : localStorage.removeItem(this.key); } catch { }
        this.syncCookie();
    },
    getMode() {
        try { return localStorage.getItem(this.modeKey); } catch { return null; }
    },
    setMode(mode) {
        try { mode && mode !== "dark" ? localStorage.setItem(this.modeKey, mode) : localStorage.removeItem(this.modeKey); } catch { }
        this.syncCookie();
    },
    // O sistema está em tema claro agora.
    systemIsLight() {
        return !!this.systemQuery?.matches;
    },
    // Avisa o .NET quando o tema do sistema muda (só importa no modo "do sistema").
    watchSystem(receiver) {
        this.systemQuery?.addEventListener("change", event => {
            this.syncCookie();
            receiver.invokeMethodAsync("OnSystemThemeChanged", event.matches).catch(() => { });
        });
    },
    // Marca o tema no <html> para o CSS próprio que não usa as variáveis do MudBlazor.
    applyTheme(light) {
        const root = document.documentElement;
        root.dataset.theme = light ? "light" : "dark";
        root.style.colorScheme = light ? "light" : "dark";
        root.style.backgroundColor = light ? "#f4f4f8" : "#1a1a27";
        this.syncCookie();
    },
    syncCookie() {
        const mode = this.getMode() || "dark";
        const accent = (this.get() || "").replace("#", "");
        const value = `${mode}.${this.systemIsLight() ? "l" : "d"}.${accent}`;
        document.cookie = `${this.cookieName}=${value}; path=/; max-age=31536000; SameSite=Lax`;
    }
};
