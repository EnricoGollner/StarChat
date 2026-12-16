// Canal de voz de uma sala em mesh: uma RTCPeerConnection por participante. O servidor só repassa a sinalização.
// Quem entra faz a oferta para cada um que já estava; quem já estava só responde, então nunca há ofertas cruzadas.
// Na LAN não há STUN/TURN: os candidatos locais bastam.
window.starChatVoice = (() => {
    let session;

    function closePeer(peer) {
        peer.pc.close();
        if (peer.audio) peer.audio.srcObject = null;
    }

    function close() {
        const current = session;
        session = undefined;
        if (!current) return;
        clearInterval(current.meterTimer);
        current.peers.forEach(closePeer);
        current.peers.clear();
        current.stream?.getTracks().forEach(track => track.stop());
        current.meterContext?.close().catch(() => { });
    }

    const send = (current, peerId, message) => {
        if (session === current) current.receiver.invokeMethodAsync("OnLocalSignal", peerId, JSON.stringify(message)).catch(() => { });
    };

    // Contexto de áudio e medidor de quem fala: usados tanto pelo microfone local quanto pelos remotos.
    function startMeters(current) {
        const Ctor = window.AudioContext || window.webkitAudioContext;
        current.meterContext = new Ctor();
        current.meterContext.resume().catch(() => { });
        current.meterTimer = setInterval(() => updateLevels(current), 100);
    }

    function watchLevel(current, stream, elementId) {
        const analyser = current.meterContext.createAnalyser();
        analyser.fftSize = 512;
        const source = current.meterContext.createMediaStreamSource(stream);
        source.connect(analyser);
        const meter = { analyser, source, elementId, samples: new Uint8Array(analyser.fftSize) };
        current.meters.push(meter);
        return meter;
    }

    // Marca quem está falando direto no DOM, sem passar pelo servidor.
    function updateLevels(current) {
        for (const { analyser, elementId, samples } of current.meters) {
            analyser.getByteTimeDomainData(samples);
            const rms = Math.sqrt(samples.reduce((sum, value) => sum + ((value - 128) / 128) ** 2, 0) / samples.length);
            const muted = elementId === "voice-local" && !current.stream.getAudioTracks()[0]?.enabled;
            document.getElementById(elementId)?.classList.toggle("speaking", !muted && rms > 0.03);
        }
    }

    // Cria a conexão com um participante na primeira vez que ele aparece (por oferta recebida ou por ser chamado).
    function peerFor(current, peerId) {
        let peer = current.peers.get(peerId);
        if (peer) return peer;

        const pc = new RTCPeerConnection({ iceServers: [] });
        peer = { pc, chain: Promise.resolve(), candidates: [] };
        current.peers.set(peerId, peer);
        // Sem microfone, a conexão é só de recepção: ouve os outros sem enviar áudio.
        if (current.stream) current.stream.getTracks().forEach(track => pc.addTrack(track, current.stream));
        else pc.addTransceiver("audio", { direction: "recvonly" });

        pc.onicecandidate = event => { if (event.candidate) send(current, peerId, { candidate: event.candidate }); };
        pc.ontrack = event => {
            const remote = event.streams[0] ?? new MediaStream([event.track]);
            peer.audio = new Audio();
            peer.audio.autoplay = true;
            peer.audio.srcObject = remote;
            peer.audio.play().catch(() => { });
            peer.meter = watchLevel(current, remote, `voice-${peerId}`);
        };
        pc.onconnectionstatechange = () => {
            if (pc.connectionState === "failed" && current.peers.get(peerId) === peer) {
                drop(current, peerId);
                current.receiver.invokeMethodAsync("OnPeerFailed", peerId).catch(() => { });
            }
        };
        return peer;
    }

    function drop(current, peerId) {
        const peer = current.peers.get(peerId);
        if (!peer) return;
        current.peers.delete(peerId);
        if (peer.meter) {
            peer.meter.source.disconnect();
            current.meters.splice(current.meters.indexOf(peer.meter), 1);
        }
        closePeer(peer);
    }

    // Os passos de cada conexão são assíncronos e precisam ocorrer na ordem em que foram pedidos.
    function enqueue(peerId, step) {
        const current = session;
        if (!current) return;
        const peer = peerFor(current, peerId);
        peer.chain = peer.chain
            .then(() => session === current && current.peers.get(peerId) === peer ? step(current, peer) : undefined)
            .catch(error => console.error("Falha no canal de voz", error));
    }

    return {
        // Pede o microfone. Retorna "ok", "listen" (sem microfone: só ouve), "unsupported", "denied" ou "nomic".
        async prepare(receiver) {
            close();
            if (!window.RTCPeerConnection) return "unsupported";

            const current = session = { receiver, peers: new Map(), meters: [] };
            // Fora de contexto seguro (HTTP) o navegador não entrega o microfone; a pessoa só ouve.
            if (!navigator.mediaDevices?.getUserMedia) {
                startMeters(current);
                return "listen";
            }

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

            startMeters(current);
            watchLevel(current, current.stream, "voice-local");
            return "ok";
        },

        // Quem acabou de entrar oferece a conexão a cada um que já estava no canal.
        connect(peerIds) {
            for (const peerId of peerIds) {
                enqueue(peerId, async (current, peer) => {
                    await peer.pc.setLocalDescription();
                    send(current, peerId, { description: peer.pc.localDescription });
                });
            }
        },

        signal(peerId, payload) {
            enqueue(peerId, async (current, peer) => {
                const { description, candidate } = JSON.parse(payload);
                const pc = peer.pc;
                if (description) {
                    await pc.setRemoteDescription(description);
                    if (description.type === "offer") {
                        await pc.setLocalDescription();
                        send(current, peerId, { description: pc.localDescription });
                    }
                    for (const pending of peer.candidates.splice(0)) await pc.addIceCandidate(pending);
                } else if (candidate) {
                    if (pc.remoteDescription) await pc.addIceCandidate(candidate);
                    else peer.candidates.push(candidate);
                }
            });
        },

        // Fecha as conexões de quem saiu do canal.
        sync(peerIds) {
            const current = session;
            if (!current) return;
            const present = new Set(peerIds);
            for (const peerId of [...current.peers.keys()])
                if (!present.has(peerId)) drop(current, peerId);
        },

        setMuted(muted) {
            session?.stream?.getAudioTracks().forEach(track => track.enabled = !muted);
        },

        close,
    };
})();
