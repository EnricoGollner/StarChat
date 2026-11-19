// Dar play em uma mensagem de voz pausa a anterior.
window.audioPlayer = (function () {
    let current = null;
    const listeners = new WeakMap();

    async function play(audio, rate) {
        if (current && current !== audio) current.pause();
        current = audio;
        audio.playbackRate = rate;
        try {
            await audio.play();
            return true;
        } catch (error) {
            if (current === audio && audio.paused) current = null;
            // Pausar enquanto play() aguarda, por exemplo ao tocar outra mensagem, é esperado.
            return error?.name === 'AbortError';
        }
    }

    return {
        init: function (audio, dotNet, root) {
            const controller = new AbortController();
            const player = { controller, pendingPosition: null, rate: 1 };
            listeners.set(audio, player);

            const notify = (method, ...args) => dotNet.invokeMethodAsync(method, ...args).catch(() => { });
            const on = (event, handler) => audio.addEventListener(event, handler, { signal: controller.signal });
            const updateDuration = () => {
                if (Number.isFinite(audio.duration)) notify('OnDurationChanged', audio.duration);
            };

            // O Safari exige que play() comece no próprio gesto do usuário.
            root.querySelector('.audio-play-button').addEventListener('click', async () => {
                if (!audio.paused) {
                    audio.pause();
                } else if (!await play(audio, player.rate)) {
                    notify('OnPlaybackError');
                }
            }, { signal: controller.signal });

            on('loadedmetadata', () => {
                if (player.pendingPosition !== null) {
                    audio.currentTime = Math.min(player.pendingPosition, audio.duration);
                    player.pendingPosition = null;
                    notify('OnTimeUpdate', audio.currentTime);
                }
                updateDuration();
            });
            on('timeupdate', () => {
                if (player.pendingPosition === null) notify('OnTimeUpdate', audio.currentTime);
            });
            on('playing', () => notify('OnPlaying'));
            on('ended', () => {
                if (current === audio) current = null;
                notify('OnEnded');
            });
            on('pause', () => {
                if (current === audio && audio.paused) current = null;
                notify('OnPaused');
            });
            on('error', () => {
                if (current === audio) current = null;
                notify('OnPlaybackError');
            });

            updateDuration();
            return !!audio.error;
        },

        play,

        pause: audio => audio.pause(),
        seek: (audio, seconds) => {
            const player = listeners.get(audio);
            if (audio.readyState === 0 && player) player.pendingPosition = seconds;
            else audio.currentTime = Math.min(seconds, audio.duration);
        },
        setRate: (audio, rate) => {
            const player = listeners.get(audio);
            if (player) player.rate = rate;
            audio.playbackRate = rate;
        },

        reload: function (audio, url, position) {
            const player = listeners.get(audio);
            if (player) player.pendingPosition = position;
            audio.src = url;
        },

        dispose: function (audio) {
            if (!audio) return;

            listeners.get(audio)?.controller.abort();
            listeners.delete(audio);
            if (current === audio) current = null;
            audio.pause();
        }
    };
})();
