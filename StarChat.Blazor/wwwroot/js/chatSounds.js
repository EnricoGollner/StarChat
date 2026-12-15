// Efeitos sonoros do chat, sintetizados com a Web Audio API (não há arquivos de áudio).
// O navegador só libera o som depois de o usuário interagir com a página; o primeiro clique ou tecla "destrava" o áudio.
window.starChatSounds = (() => {
    const MUTED_KEY = "starchat.sounds.muted";
    const MIN_GAP_MS = 1500;
    let ctx;
    let lastPlayedAt = 0;

    function context() {
        const Ctor = window.AudioContext || window.webkitAudioContext;
        if (!Ctor) return null;
        ctx ??= new Ctor();
        return ctx;
    }

    function unlock() {
        const c = context();
        if (c && c.state === "suspended") c.resume().catch(() => { });
    }

    ["pointerdown", "keydown", "touchstart"].forEach(name => window.addEventListener(name, unlock, { passive: true }));

    function tone(c, { type = "sine", from, to = from, start = 0, duration = 0.3, gain = 0.25 }) {
        const t0 = c.currentTime + start;
        const osc = c.createOscillator();
        const amp = c.createGain();
        osc.type = type;
        osc.frequency.setValueAtTime(from, t0);
        if (to !== from) osc.frequency.exponentialRampToValueAtTime(to, t0 + duration);
        amp.gain.setValueAtTime(0.0001, t0);
        amp.gain.exponentialRampToValueAtTime(gain, t0 + 0.02);
        amp.gain.exponentialRampToValueAtTime(0.0001, t0 + duration);
        osc.connect(amp).connect(c.destination);
        osc.start(t0);
        osc.stop(t0 + duration + 0.05);
    }

    function noise(c, { start = 0, duration = 0.1, gain = 0.2, freq = 4000, q = 0.7 }) {
        const t0 = c.currentTime + start;
        const buffer = c.createBuffer(1, Math.max(1, Math.floor(c.sampleRate * duration)), c.sampleRate);
        const data = buffer.getChannelData(0);
        for (let i = 0; i < data.length; i++) data[i] = Math.random() * 2 - 1;
        const src = c.createBufferSource();
        const filter = c.createBiquadFilter();
        const amp = c.createGain();
        src.buffer = buffer;
        filter.type = "bandpass";
        filter.frequency.value = freq;
        filter.Q.value = q;
        amp.gain.setValueAtTime(gain, t0);
        amp.gain.exponentialRampToValueAtTime(0.0001, t0 + duration);
        src.connect(filter).connect(amp).connect(c.destination);
        src.start(t0);
    }

    const recipes = {
        buzina: c => { tone(c, { type: "sawtooth", from: 220, duration: 0.5, gain: 0.2 }); tone(c, { type: "sawtooth", from: 277, start: 0.6, duration: 0.7, gain: 0.2 }); },
        aplausos: c => { for (let i = 0; i < 40; i++) noise(c, { start: Math.random() * 1.6, duration: 0.05 + Math.random() * 0.05, gain: 0.12, freq: 2500 + Math.random() * 3000 }); },
        bateria: c => { tone(c, { from: 160, to: 50, duration: 0.18, gain: 0.5 }); tone(c, { from: 120, to: 40, start: 0.22, duration: 0.2, gain: 0.5 }); noise(c, { start: 0.5, duration: 0.6, gain: 0.25, freq: 7000 }); },
        sino: c => { [880, 1760, 2640].forEach((f, i) => tone(c, { from: f, duration: 1.4 - i * 0.3, gain: 0.2 / (i + 1) })); },
        alerta: c => { for (let i = 0; i < 4; i++) tone(c, { type: "square", from: i % 2 ? 660 : 880, start: i * 0.2, duration: 0.18, gain: 0.12 }); },
        moeda: c => { tone(c, { type: "square", from: 988, duration: 0.08, gain: 0.12 }); tone(c, { type: "square", from: 1319, start: 0.08, duration: 0.5, gain: 0.12 }); },
        erro: c => { tone(c, { type: "sawtooth", from: 220, to: 110, duration: 0.5, gain: 0.2 }); },
        vitoria: c => { [523, 659, 784, 1047].forEach((f, i) => tone(c, { type: "triangle", from: f, start: i * 0.14, duration: i === 3 ? 0.7 : 0.16, gain: 0.25 })); },
        pop: c => { tone(c, { from: 300, to: 900, duration: 0.12, gain: 0.35 }); },
        sirene: c => { tone(c, { type: "triangle", from: 600, to: 1000, duration: 0.5, gain: 0.2 }); tone(c, { type: "triangle", from: 1000, to: 600, start: 0.5, duration: 0.5, gain: 0.2 }); },
    };

    return {
        isMuted: () => localStorage.getItem(MUTED_KEY) === "1",
        setMuted(muted) {
            if (muted) localStorage.setItem(MUTED_KEY, "1"); else localStorage.removeItem(MUTED_KEY);
        },
        // Toca um som recebido (ou o próprio, ao enviar). Respeita o silenciar e ignora uma rajada de sons.
        playReceived(id) {
            const recipe = recipes[id];
            if (!recipe || this.isMuted()) return false;
            const now = Date.now();
            if (now - lastPlayedAt < MIN_GAP_MS) return false;
            const c = context();
            if (!c || c.state !== "running") return false;
            lastPlayedAt = now;
            recipe(c);
            return true;
        },
    };
})();
