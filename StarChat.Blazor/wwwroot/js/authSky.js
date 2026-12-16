// Céu da página de entrada: estrelas que cintilam, uma estrela cadente de vez em quando e uma constelação em forma de
// balão de conversa que se desenha no painel. Na entrada é um balão com "digitando..."; no cadastro, duas mensagens trocadas.
// O canvas cobre o cartão inteiro; o painel (clip-path no CSS) mostra só a parte dele, então as estrelas ficam paradas
// enquanto o painel varre por cima.

const STAR = "255, 244, 228";
const DRAW_MS = 1500;
const FADE_MS = 350;

// Balões em coordenadas de uma caixa 1 x 0.7; a ponta (o "rabinho") fica embaixo à esquerda.
const BUBBLE = [
    [0.08, 0], [0.92, 0], [1, 0.1], [1, 0.48], [0.92, 0.58], [0.3, 0.58], [0.1, 0.7], [0.16, 0.58], [0.08, 0.58], [0, 0.48], [0, 0.1]
];

const SHAPES = {
    // Um balão com três pontos de "digitando".
    login: {
        size: 0.17,
        bubbles: [{ x: 0, y: 0, scale: 1, flip: false }],
        dots: [[0.3, 0.29], [0.5, 0.29], [0.7, 0.29]]
    },
    // Uma mensagem e a resposta, com a ponta virada para o outro lado.
    register: {
        size: 0.12,
        bubbles: [{ x: 0, y: 0, scale: 1, flip: false }, { x: 0.55, y: 0.78, scale: 0.75, flip: true }],
        dots: []
    }
};

// Onde a constelação fica em cada modo, em fração do cartão (a parte mais larga do painel, ao lado do planeta).
const ANCHOR = { login: { x: 0.38, y: 0.66 }, register: { x: 0.6, y: 0.64 } };

export function mount(canvas, mode) {
    const sky = new Sky(canvas, mode);
    return {
        setMode: next => sky.setMode(next),
        destroy: () => sky.destroy()
    };
}

class Sky {
    constructor(canvas, mode) {
        this.canvas = canvas;
        this.ctx = canvas.getContext("2d");
        this.mode = mode === "register" ? "register" : "login";
        this.reduced = window.matchMedia?.("(prefers-reduced-motion: reduce)").matches ?? false;
        this.accent = getComputedStyle(document.documentElement).getPropertyValue("--mud-palette-primary").trim() || "#f4775a";
        this.pointer = { x: 0, y: 0, tx: 0, ty: 0 };
        this.stars = Array.from({ length: 170 }, () => ({
            x: Math.random(),
            y: Math.random(),
            r: 0.4 + Math.random() ** 2 * 1.3,
            a: 0.25 + Math.random() * 0.65,
            speed: 0.6 + Math.random() * 1.6,
            phase: Math.random() * Math.PI * 2,
            depth: 0.2 + Math.random() * 0.8
        }));
        this.constellation = this.build(this.mode, performance.now() + 500);
        this.leaving = null;
        this.meteor = null;
        this.nextMeteor = performance.now() + 2500 + Math.random() * 3000;

        this.resize = this.resize.bind(this);
        this.frame = this.frame.bind(this);
        this.onPointer = this.onPointer.bind(this);

        this.observer = new ResizeObserver(this.resize);
        this.observer.observe(canvas);
        this.host = canvas.closest(".auth-card") ?? canvas;
        this.host.addEventListener("pointermove", this.onPointer);
        this.resize();
        this.raf = requestAnimationFrame(this.frame);
    }

    setMode(mode) {
        mode = mode === "register" ? "register" : "login";
        if (mode === this.mode)
            return;

        const now = performance.now();
        this.mode = mode;
        this.leaving = { shape: this.constellation, start: now };
        // A nova constelação começa a se desenhar quando o painel termina de chegar.
        this.constellation = this.build(mode, now + 750);
        if (this.reduced)
            this.draw(now + 100000);
    }

    destroy() {
        cancelAnimationFrame(this.raf);
        this.observer.disconnect();
        this.host.removeEventListener("pointermove", this.onPointer);
    }

    onPointer(event) {
        const rect = this.host.getBoundingClientRect();
        this.pointer.tx = (event.clientX - rect.left) / rect.width - 0.5;
        this.pointer.ty = (event.clientY - rect.top) / rect.height - 0.5;
    }

    resize() {
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        this.w = this.canvas.clientWidth;
        this.h = this.canvas.clientHeight;
        this.canvas.width = Math.round(this.w * dpr);
        this.canvas.height = Math.round(this.h * dpr);
        this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
        // No celular o céu deixa de cobrir o cartão e vira uma faixa no topo (CSS).
        this.narrow = getComputedStyle(this.canvas.parentElement).position !== "absolute";
        if (this.reduced)
            this.draw(performance.now() + 100000);
    }

    // Monta os pontos da constelação em fração do cartão.
    build(mode, start) {
        const shape = SHAPES[mode];
        const anchor = ANCHOR[mode];
        const edges = [];
        const vertices = [];
        for (const bubble of shape.bubbles) {
            const points = BUBBLE.map(([px, py]) => [bubble.flip ? 1 - px : px, py])
                .map(([px, py]) => [bubble.x + px * bubble.scale, bubble.y + py * bubble.scale]);
            points.forEach((point, i) => {
                vertices.push(point);
                edges.push([point, points[(i + 1) % points.length]]);
            });
        }
        return { mode, size: shape.size, anchor, edges, vertices, dots: shape.dots, start };
    }

    // Converte um ponto da caixa da constelação para pixels. No celular ela vai para o canto da faixa do céu.
    place(shape, [px, py]) {
        if (this.narrow) {
            const size = Math.min(this.w * 0.28, 110);
            return [this.w - size - 24 + px * size, 24 + py * size];
        }
        const size = shape.size * this.w;
        const x = shape.anchor.x * this.w - size / 2;
        const y = shape.anchor.y * this.h - size * 0.35;
        return [x + px * size, y + py * size];
    }

    frame(now) {
        if (!this.reduced)
            this.draw(now);
        this.raf = requestAnimationFrame(this.frame);
    }

    draw(now) {
        const { ctx, w, h } = this;
        if (!w || !h)
            return;

        ctx.clearRect(0, 0, w, h);
        const t = now / 1000;
        const p = this.pointer;
        p.x += (p.tx - p.x) * 0.04;
        p.y += (p.ty - p.y) * 0.04;

        for (const star of this.stars) {
            const twinkle = this.reduced ? 1 : 0.55 + 0.45 * Math.sin(t * star.speed + star.phase);
            const x = star.x * w - p.x * 14 * star.depth;
            const y = star.y * h - p.y * 10 * star.depth;
            ctx.fillStyle = `rgba(${STAR}, ${star.a * twinkle})`;
            ctx.beginPath();
            ctx.arc(x, y, star.r, 0, Math.PI * 2);
            ctx.fill();
        }

        if (!this.reduced)
            this.drawMeteor(now);

        if (this.leaving) {
            const fade = 1 - (now - this.leaving.start) / FADE_MS;
            if (fade <= 0)
                this.leaving = null;
            else
                this.drawConstellation(this.leaving.shape, now, fade, true);
        }
        this.drawConstellation(this.constellation, now, 1, false);
    }

    drawConstellation(shape, now, alpha, complete) {
        const { ctx } = this;
        const progress = complete || this.reduced ? 1 : Math.min(Math.max((now - shape.start) / DRAW_MS, 0), 1);
        if (progress <= 0)
            return;

        const eased = 1 - (1 - progress) ** 3;
        const drawn = eased * shape.edges.length;

        ctx.lineWidth = 1;
        ctx.lineCap = "round";
        ctx.strokeStyle = `rgba(${STAR}, ${0.38 * alpha})`;
        ctx.beginPath();
        shape.edges.forEach(([from, to], i) => {
            const part = Math.min(Math.max(drawn - i, 0), 1);
            if (part <= 0)
                return;
            const [x1, y1] = this.place(shape, from);
            const [x2, y2] = this.place(shape, to);
            ctx.moveTo(x1, y1);
            ctx.lineTo(x1 + (x2 - x1) * part, y1 + (y2 - y1) * part);
        });
        ctx.stroke();

        // Cada vértice é uma estrela mais forte, que acende quando a linha chega nela.
        shape.vertices.forEach((vertex, i) => {
            if (drawn < i)
                return;
            const [x, y] = this.place(shape, vertex);
            const glow = ctx.createRadialGradient(x, y, 0, x, y, 7);
            glow.addColorStop(0, `rgba(${STAR}, ${0.9 * alpha})`);
            glow.addColorStop(1, `rgba(${STAR}, 0)`);
            ctx.fillStyle = glow;
            ctx.beginPath();
            ctx.arc(x, y, 7, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = `rgba(${STAR}, ${alpha})`;
            ctx.beginPath();
            ctx.arc(x, y, 1.6, 0, Math.PI * 2);
            ctx.fill();
        });

        // "Digitando...": os três pontos acendem em sequência depois que o balão fecha.
        if (progress < 1 || !shape.dots.length)
            return;
        const since = (now - shape.start - DRAW_MS) / 1000;
        shape.dots.forEach((dot, i) => {
            const [x, y] = this.place(shape, dot);
            const pulse = this.reduced ? 1 : 0.35 + 0.65 * Math.max(0, Math.sin(since * 4 - i * 0.9));
            const appear = this.reduced ? 1 : Math.min(Math.max(since * 3 - i * 0.3, 0), 1);
            ctx.globalAlpha = alpha * appear;
            ctx.fillStyle = this.accent;
            ctx.shadowColor = this.accent;
            ctx.shadowBlur = 12 * pulse;
            ctx.beginPath();
            ctx.arc(x, y, 2.4 + pulse * 1.6, 0, Math.PI * 2);
            ctx.fill();
            ctx.shadowBlur = 0;
            ctx.globalAlpha = 1;
        });
    }

    drawMeteor(now) {
        const { ctx, w, h } = this;
        if (!this.meteor && now >= this.nextMeteor) {
            // Nasce sobre o lado em que o painel está, para ser vista.
            const left = this.mode === "login" || this.narrow;
            const startX = (left ? 0.05 + Math.random() * 0.3 : 0.6 + Math.random() * 0.3) * w;
            this.meteor = { x: startX, y: Math.random() * h * 0.3, start: now, angle: 0.5 + Math.random() * 0.3 };
        }
        if (!this.meteor)
            return;

        const life = (now - this.meteor.start) / 900;
        if (life >= 1) {
            this.meteor = null;
            this.nextMeteor = now + 5000 + Math.random() * 5000;
            return;
        }

        const distance = life * w * 0.35;
        const headX = this.meteor.x + Math.cos(this.meteor.angle) * distance;
        const headY = this.meteor.y + Math.sin(this.meteor.angle) * distance;
        const tail = 90;
        const tailX = headX - Math.cos(this.meteor.angle) * tail;
        const tailY = headY - Math.sin(this.meteor.angle) * tail;
        const fade = Math.sin(life * Math.PI);
        const gradient = ctx.createLinearGradient(tailX, tailY, headX, headY);
        gradient.addColorStop(0, `rgba(${STAR}, 0)`);
        gradient.addColorStop(1, `rgba(${STAR}, ${0.85 * fade})`);
        ctx.strokeStyle = gradient;
        ctx.lineWidth = 1.4;
        ctx.beginPath();
        ctx.moveTo(tailX, tailY);
        ctx.lineTo(headX, headY);
        ctx.stroke();
    }
}
