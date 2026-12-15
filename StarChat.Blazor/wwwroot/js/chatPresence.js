// Detecta inatividade do usuário: depois de um tempo sem usar a aba, avisa o servidor para mostrá-lo como ausente.
window.starChatPresence = (() => {
    const events = ["pointerdown", "pointermove", "keydown", "wheel", "touchstart", "focus"];
    let receiver;
    let timer;
    let idle = false;
    let idleAfterMs = 0;

    function setIdle(value) {
        if (idle === value || !receiver) return;
        idle = value;
        receiver.invokeMethodAsync("OnIdleChanged", value).catch(() => { });
    }

    function onActivity() {
        setIdle(false);
        clearTimeout(timer);
        timer = setTimeout(() => setIdle(true), idleAfterMs);
    }

    return {
        start(dotNetReceiver, idleMinutes) {
            this.stop();
            receiver = dotNetReceiver;
            idleAfterMs = idleMinutes * 60 * 1000;
            events.forEach(name => window.addEventListener(name, onActivity, { passive: true }));
            onActivity();
        },
        stop() {
            events.forEach(name => window.removeEventListener(name, onActivity));
            clearTimeout(timer);
            receiver = undefined;
            idle = false;
        }
    };
})();
