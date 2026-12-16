// Canal de voz de uma sala em mesh: uma RTCPeerConnection por participante. O servidor só repassa a sinalização.
// Quem entra faz a oferta para cada um que já estava; quem já estava só responde, então nunca há ofertas cruzadas.
// Na LAN não há STUN/TURN: os candidatos locais bastam.
//
// Reconexão: se a conexão com alguém falha (ou fica "disconnected" por um tempo), ela é refeita do zero com uma nova
// RTCPeerConnection, até algumas vezes; só depois disso aparece o aviso. Para não haver ofertas cruzadas, quem refaz a oferta
// é sempre a ponta com o menor id de sessão; a outra só pede ("restart") e responde. Cada conexão refeita ganha uma época
// ("epoch") que vai em todo sinal: o sinal de uma época nova substitui a conexão antiga, e o de uma época velha é ignorado.
window.starChatVoice = (() => {
    const maxAttempts = 3;
    const retryDelayMs = 8000;
    const disconnectedGraceMs = 5000;
    let session;

    function closePeer(peer) {
        clearTimeout(peer.disconnectedTimer);
        peer.pc.close();
        if (peer.audio) peer.audio.srcObject = null;
    }

    function close() {
        const current = session;
        session = undefined;
        if (!current) return;
        clearInterval(current.meterTimer);
        current.recovery.forEach(recovery => clearTimeout(recovery.timer));
        current.recovery.clear();
        current.peers.forEach(closePeer);
        current.peers.clear();
        current.stream?.getTracks().forEach(track => track.stop());
        current.meterContext?.close().catch(() => { });
    }

    const send = (current, peerId, peer, message) => {
        if (session === current) current.receiver.invokeMethodAsync("OnLocalSignal", peerId, JSON.stringify({ ...message, epoch: peer.epoch })).catch(() => { });
    };

    // Regra fixa de quem refaz a oferta: as duas pontas chegam à mesma resposta sem combinar nada.
    const isRestarter = (current, peerId) => current.selfId != null && current.selfId < peerId;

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
    function peerFor(current, peerId, epoch = 0) {
        let peer = current.peers.get(peerId);
        if (peer) return peer;

        const pc = new RTCPeerConnection({ iceServers: [] });
        peer = { pc, chain: Promise.resolve(), candidates: [], epoch };
        current.peers.set(peerId, peer);
        // Sem microfone, a conexão é só de recepção: ouve os outros sem enviar áudio.
        if (current.stream) current.stream.getTracks().forEach(track => pc.addTrack(track, current.stream));
        else pc.addTransceiver("audio", { direction: "recvonly" });

        pc.onicecandidate = event => { if (event.candidate) send(current, peerId, peer, { candidate: event.candidate }); };
        pc.ontrack = event => {
            const remote = event.streams[0] ?? new MediaStream([event.track]);
            peer.audio = new Audio();
            peer.audio.autoplay = true;
            peer.audio.srcObject = remote;
            peer.audio.play().catch(() => { });
            peer.meter = watchLevel(current, remote, `voice-${peerId}`);
        };
        pc.onconnectionstatechange = () => {
            if (session !== current || current.peers.get(peerId) !== peer) return;
            clearTimeout(peer.disconnectedTimer);
            if (pc.connectionState === "connected") recovered(current, peerId);
            else if (pc.connectionState === "failed") startRecovery(current, peerId);
            // "disconnected" pode voltar sozinho; se demorar, é tratado como falha.
            else if (pc.connectionState === "disconnected")
                peer.disconnectedTimer = setTimeout(() => {
                    if (current.peers.get(peerId) === peer && pc.connectionState === "disconnected") startRecovery(current, peerId);
                }, disconnectedGraceMs);
        };
        return peer;
    }

    function startRecovery(current, peerId) {
        if (current.recovery.has(peerId)) return;
        const recovery = { attempts: 0 };
        current.recovery.set(peerId, recovery);
        attempt(current, peerId, recovery);
    }

    // Uma tentativa por vez; se a conexão não voltar no prazo, tenta de novo, e depois da última avisa e desiste.
    function attempt(current, peerId, recovery) {
        if (session !== current || current.recovery.get(peerId) !== recovery) return;
        if (recovery.attempts++ >= maxAttempts) {
            current.recovery.delete(peerId);
            drop(current, peerId);
            current.receiver.invokeMethodAsync("OnPeerFailed", peerId).catch(() => { });
            return;
        }

        const peer = current.peers.get(peerId);
        if (isRestarter(current, peerId)) reoffer(current, peerId);
        else if (peer) send(current, peerId, peer, { restart: true });
        recovery.timer = setTimeout(() => attempt(current, peerId, recovery), retryDelayMs);
    }

    function recovered(current, peerId) {
        const recovery = current.recovery.get(peerId);
        if (!recovery) return;
        clearTimeout(recovery.timer);
        current.recovery.delete(peerId);
    }

    // Troca a conexão por uma nova, numa época seguinte, e faz a oferta. Só quem é o "restarter" chama.
    function reoffer(current, peerId) {
        const epoch = (current.peers.get(peerId)?.epoch ?? 0) + 1;
        drop(current, peerId);
        enqueue(peerId, offer, epoch);
    }

    async function offer(current, peer, peerId) {
        await peer.pc.setLocalDescription();
        send(current, peerId, peer, { description: peer.pc.localDescription });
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
    function enqueue(peerId, step, epoch) {
        const current = session;
        if (!current) return;
        const peer = peerFor(current, peerId, epoch);
        peer.chain = peer.chain
            .then(() => session === current && current.peers.get(peerId) === peer ? step(current, peer, peerId) : undefined)
            .catch(error => console.error("Falha no canal de voz", error));
    }

    return {
        // Pede o microfone. Retorna "ok", "listen" (sem microfone: só ouve), "unsupported", "denied" ou "nomic".
        async prepare(receiver) {
            close();
            if (!window.RTCPeerConnection) return "unsupported";

            const current = session = { receiver, peers: new Map(), meters: [], recovery: new Map() };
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

        // Quem acabou de entrar oferece a conexão a cada um que já estava no canal. selfId é a sessão desta aba.
        connect(selfId, peerIds) {
            if (!session) return;
            session.selfId = selfId;
            for (const peerId of peerIds) enqueue(peerId, offer);
        },

        signal(peerId, payload) {
            const current = session;
            if (!current) return;
            const { description, candidate, restart, epoch = 0 } = JSON.parse(payload);
            const existing = current.peers.get(peerId);
            // Sinal de uma conexão que já foi substituída.
            if (existing && epoch < existing.epoch) return;
            if (restart) {
                if (existing && epoch === existing.epoch && isRestarter(current, peerId)) startRecovery(current, peerId);
                return;
            }
            // A outra ponta refez a conexão: a antiga dá lugar a uma nova, na mesma época.
            if (existing && epoch > existing.epoch) drop(current, peerId);

            enqueue(peerId, async (current, peer) => {
                const pc = peer.pc;
                if (description) {
                    await pc.setRemoteDescription(description);
                    if (description.type === "offer") {
                        await pc.setLocalDescription();
                        send(current, peerId, peer, { description: pc.localDescription });
                    }
                    for (const pending of peer.candidates.splice(0)) await pc.addIceCandidate(pending);
                } else if (candidate) {
                    if (pc.remoteDescription) await pc.addIceCandidate(candidate);
                    else peer.candidates.push(candidate);
                }
            }, epoch);
        },

        // Fecha as conexões de quem saiu do canal.
        sync(peerIds) {
            const current = session;
            if (!current) return;
            const present = new Set(peerIds);
            for (const peerId of [...current.peers.keys()])
                if (!present.has(peerId)) drop(current, peerId);
            for (const [peerId, recovery] of [...current.recovery])
                if (!present.has(peerId)) {
                    clearTimeout(recovery.timer);
                    current.recovery.delete(peerId);
                }
        },

        setMuted(muted) {
            session?.stream?.getAudioTracks().forEach(track => track.enabled = !muted);
        },

        close,
    };
})();
