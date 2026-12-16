// Chamada de voz 1:1 com WebRTC. O servidor só repassa a sinalização; o áudio vai direto entre os navegadores.
// Na LAN não há STUN/TURN: os candidatos locais bastam.
window.starChatCall = (() => {
    let session;

    function close() {
        const current = session;
        session = undefined;
        if (!current) return;
        clearInterval(current.meterTimer);
        current.stream?.getTracks().forEach(track => track.stop());
        current.videoStream?.getTracks().forEach(track => track.stop());
        current.pc?.close();
        current.meterContext?.close().catch(() => { });
        if (current.audio) current.audio.srcObject = null;
    }

    const send = (current, message) => {
        if (session === current) current.receiver.invokeMethodAsync("OnLocalSignal", JSON.stringify(message)).catch(() => { });
    };

    // Os passos do WebRTC são assíncronos e precisam ocorrer na ordem em que foram pedidos.
    function enqueue(step) {
        const current = session;
        if (!current) return;
        current.chain = current.chain
            .then(() => session === current ? step(current) : undefined)
            .catch(error => {
                console.error("Falha na chamada de voz", error);
                if (session === current) current.receiver.invokeMethodAsync("OnCallFailed").catch(() => { });
            });
    }

    // Marca quem está falando direto no DOM, sem passar pelo servidor.
    function watchLevel(current, stream, elementId) {
        const analyser = current.meterContext.createAnalyser();
        analyser.fftSize = 512;
        current.meterContext.createMediaStreamSource(stream).connect(analyser);
        current.meters.push({ analyser, elementId, samples: new Uint8Array(analyser.fftSize) });
    }

    function updateLevels(current) {
        for (const { analyser, elementId, samples } of current.meters) {
            analyser.getByteTimeDomainData(samples);
            const rms = Math.sqrt(samples.reduce((sum, value) => sum + ((value - 128) / 128) ** 2, 0) / samples.length);
            const muted = elementId === "call-local" && !current.stream.getAudioTracks()[0]?.enabled;
            document.getElementById(elementId)?.classList.toggle("speaking", !muted && rms > 0.03);
        }
    }

    // Liga os elementos <video> do painel. Roda no mesmo intervalo do indicador de fala porque o Blazor
    // pode criá-los depois de a mídia chegar.
    function showVideos(current) {
        const views = [
            ["call-video-local", current.videoKind ? current.videoStream : null],
            ["call-video-remote", current.remoteKind ? current.remoteVideo : null],
        ];
        for (const [id, stream] of views) {
            const element = document.getElementById(id);
            if (!element) continue;
            if (element.srcObject !== (stream ?? null)) element.srcObject = stream ?? null;
            element.hidden = !stream;
        }
    }

    const notifyVideo = (current, error) => {
        if (session !== current) return;
        showVideos(current);
        current.receiver.invokeMethodAsync("OnVideoState", current.videoKind ?? null, current.remoteKind ?? null, error ?? null).catch(() => { });
    };

    // Câmera e tela dividem a mesma faixa de vídeo, já negociada: trocar não precisa de nova oferta.
    async function stopVideo(current) {
        const stream = current.videoStream;
        if (!stream) return;
        current.videoStream = current.videoKind = undefined;
        stream.getTracks().forEach(track => track.stop());
        await current.videoSender?.replaceTrack(null);
        if (current.mix) {
            current.mix.sources.forEach(source => source.disconnect());
            current.mix = undefined;
            await current.audioSender?.replaceTrack(current.stream.getAudioTracks()[0]);
        }
        send(current, { video: null });
        notifyVideo(current);
    }

    // O áudio compartilhado vai junto com o microfone na mesma faixa; o mudo continua valendo só para o microfone.
    async function mixAudio(current, shared) {
        const output = current.meterContext.createMediaStreamDestination();
        const sources = [current.stream, new MediaStream([shared])].map(stream => current.meterContext.createMediaStreamSource(stream));
        sources.forEach(source => source.connect(output));
        current.mix = { sources };
        await current.audioSender.replaceTrack(output.stream.getAudioTracks()[0]);
    }

    async function toggleVideo(kind) {
        const current = session;
        if (!current?.videoSender || current.videoBusy) return;
        current.videoBusy = true;
        try {
            const active = current.videoKind;
            if (active === kind) {
                await stopVideo(current);
                return;
            }

            const devices = navigator.mediaDevices;
            if (kind === "screen" && !devices.getDisplayMedia) {
                notifyVideo(current, "unsupported");
                return;
            }
            // "systemAudio: exclude" evita devolver a própria chamada como eco; o áudio de uma aba continua disponível.
            const stream = kind === "screen"
                ? await devices.getDisplayMedia({ video: true, audio: true, systemAudio: "exclude" })
                : await devices.getUserMedia({ video: { width: { ideal: 1280 }, height: { ideal: 720 } } });
            if (session !== current) {
                stream.getTracks().forEach(track => track.stop());
                return;
            }

            await stopVideo(current);
            const track = stream.getVideoTracks()[0];
            current.videoStream = stream;
            current.videoKind = kind;
            // Dispara também quando se para o compartilhamento pela barra do navegador.
            track.onended = () => { if (current.videoStream === stream) stopVideo(current).catch(() => { }); };
            await current.videoSender.replaceTrack(track);
            const shared = stream.getAudioTracks()[0];
            if (shared) await mixAudio(current, shared);
            send(current, { video: kind });
            notifyVideo(current);
        } catch (error) {
            console.error("Falha no vídeo da chamada", error);
            // Fechar o seletor de tela também chega como NotAllowedError e não é erro.
            if (!(kind === "screen" && error.name === "NotAllowedError"))
                notifyVideo(current, error.name === "NotAllowedError" ? "denied" : "failed");
        } finally {
            current.videoBusy = false;
        }
    }

    // Tratado aqui, e não no servidor: compartilhar a tela exige o clique do próprio usuário no navegador.
    document.addEventListener("click", event => {
        const button = event.target.closest?.("[data-call-video]");
        if (button) toggleVideo(button.dataset.callVideo);
    });
    document.addEventListener("dblclick", event => {
        if (event.target.id === "call-video-remote") event.target.requestFullscreen?.().catch(() => { });
    });

    return {
        // Pede o microfone e cria a conexão. Retorna "ok", "insecure", "denied" ou "nomic".
        async prepare(receiver) {
            close();
            if (!navigator.mediaDevices?.getUserMedia || !window.RTCPeerConnection) return "insecure";

            const current = session = { receiver, chain: Promise.resolve(), candidates: [], meters: [] };
            try {
                const stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true } });
                if (session !== current) {
                    stream.getTracks().forEach(track => track.stop());
                    return "nomic";
                }
                current.stream = stream;
            } catch (error) {
                close();
                return error.name === "NotAllowedError" ? "denied" : "nomic";
            }

            const pc = current.pc = new RTCPeerConnection({ iceServers: [] });
            current.stream.getTracks().forEach(track => current.audioSender = pc.addTrack(track, current.stream));
            current.audio = new Audio();
            current.audio.autoplay = true;
            const Ctor = window.AudioContext || window.webkitAudioContext;
            current.meterContext = new Ctor();
            current.meterContext.resume().catch(() => { });
            watchLevel(current, current.stream, "call-local");
            current.meterTimer = setInterval(() => { updateLevels(current); showVideos(current); }, 100);

            pc.onicecandidate = event => { if (event.candidate) send(current, { candidate: event.candidate }); };
            pc.ontrack = event => {
                if (event.track.kind === "video") {
                    current.remoteVideo = new MediaStream([event.track]);
                    return;
                }
                const remote = event.streams[0] ?? new MediaStream([event.track]);
                current.audio.srcObject = remote;
                current.audio.play().catch(() => { });
                watchLevel(current, remote, "call-remote");
            };
            pc.onconnectionstatechange = () => {
                if (pc.connectionState === "failed" && session === current) current.receiver.invokeMethodAsync("OnCallFailed").catch(() => { });
            };
            return "ok";
        },

        // Quem ligou faz a oferta depois de o outro atender.
        offer() {
            enqueue(async current => {
                current.videoSender = current.pc.addTransceiver("video", { direction: "sendrecv" }).sender;
                await current.pc.setLocalDescription();
                send(current, { description: current.pc.localDescription });
            });
        },

        signal(payload) {
            enqueue(async current => {
                const message = JSON.parse(payload);
                const { description, candidate } = message;
                const pc = current.pc;
                if ("video" in message) {
                    current.remoteKind = message.video;
                    notifyVideo(current);
                } else if (description) {
                    await pc.setRemoteDescription(description);
                    if (description.type === "offer") {
                        const video = pc.getTransceivers().find(transceiver => transceiver.receiver.track.kind === "video");
                        if (video) {
                            video.direction = "sendrecv";
                            current.videoSender = video.sender;
                        }
                        await pc.setLocalDescription();
                        send(current, { description: pc.localDescription });
                    }
                    for (const pending of current.candidates.splice(0)) await pc.addIceCandidate(pending);
                } else if (candidate) {
                    if (pc.remoteDescription) await pc.addIceCandidate(candidate);
                    else current.candidates.push(candidate);
                }
            });
        },

        setMuted(muted) {
            session?.stream?.getAudioTracks().forEach(track => track.enabled = !muted);
        },

        close,
    };
})();
