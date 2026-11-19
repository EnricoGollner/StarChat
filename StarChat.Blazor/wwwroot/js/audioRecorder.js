// O navegador libera o microfone em contexto seguro (HTTPS ou localhost).
window.audioRecorder = (function () {
    let session = null;
    let mimeType = '';
    const candidates = ['audio/webm;codecs=opus', 'audio/webm', 'audio/mp4', 'audio/ogg;codecs=opus'];

    function release(recording) {
        clearTimeout(recording.timeout);
        recording.stream?.getTracks().forEach(track => track.stop());
        recording.context?.close().catch(() => { });
        recording.stream = recording.context = recording.analyser = null;
    }

    function requestStop(recording) {
        if (recording.recorder?.state === 'recording') recording.recorder.stop();
    }

    function cancel() {
        if (!session) return;

        const recording = session;
        session = null;
        requestStop(recording);
        release(recording);
    }

    window.addEventListener('pagehide', cancel);

    return {
        support: () => ({
            secure: window.isSecureContext === true,
            available: !!navigator.mediaDevices?.getUserMedia && typeof MediaRecorder !== 'undefined'
        }),

        start: async function (limitMs) {
            cancel();
            const recording = {};
            session = recording;

            try {
                recording.stream = await navigator.mediaDevices.getUserMedia({ audio: true });
                if (session !== recording) {
                    release(recording);
                    return 'error';
                }

                const preferredMime = candidates.find(type => MediaRecorder.isTypeSupported(type));
                const recorder = new MediaRecorder(recording.stream, preferredMime ? { mimeType: preferredMime } : undefined);
                recording.recorder = recorder;
                mimeType = recorder.mimeType || preferredMime || '';

                const chunks = [];
                recorder.ondataavailable = ({ data }) => {
                    if (session === recording && data.size > 0) chunks.push(data);
                };
                recording.finished = new Promise(resolve => {
                    recorder.onstop = () => {
                        release(recording);
                        if (session === recording && chunks.length > 0) {
                            mimeType = chunks[0].type || recorder.mimeType || mimeType;
                            resolve(new Blob(chunks, { type: mimeType }));
                        } else {
                            resolve(null);
                        }
                    };
                });

                const AudioContext = window.AudioContext || window.webkitAudioContext;
                if (AudioContext) {
                    recording.context = new AudioContext();
                    recording.analyser = recording.context.createAnalyser();
                    recording.analyser.fftSize = 256;
                    recording.levelBuffer = new Uint8Array(recording.analyser.fftSize);
                    recording.context.createMediaStreamSource(recording.stream).connect(recording.analyser);
                    recording.context.resume().catch(() => { });
                }

                recorder.start(250);
                recording.timeout = setTimeout(() => requestStop(recording), limitMs);
                return null;
            } catch (error) {
                release(recording);
                if (session === recording) session = null;
                if (error?.name === 'NotAllowedError' || error?.name === 'SecurityError') return 'denied';
                if (error?.name === 'NotFoundError') return 'notfound';
                return 'error';
            }
        },

        getLevel: function () {
            if (!session?.analyser) return 0;
            session.analyser.getByteTimeDomainData(session.levelBuffer);
            let peak = 0;
            for (const value of session.levelBuffer) peak = Math.max(peak, Math.abs(value - 128));
            return Math.min(1, peak / 64);
        },

        getMimeType: () => mimeType.split(';')[0],

        stop: async function () {
            const recording = session;
            if (!recording?.finished) return null;

            requestStop(recording);
            const blob = await recording.finished;
            if (session !== recording) return null;

            session = null;
            // A chamada JSON pode devolver null ou transportar a referência de stream como propriedade.
            return blob?.size > 0 ? { stream: DotNet.createJSStreamReference(blob) } : null;
        },

        cancel
    };
})();
