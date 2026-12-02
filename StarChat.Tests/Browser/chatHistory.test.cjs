const { test } = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { resolve } = require('node:path');
const { runInNewContext } = require('node:vm');

function setup() {
    const listeners = new Map();
    const frames = new Map();
    const observers = [];
    let nextFrame = 0;
    let top = 0;
    const container = {
        isConnected: true, scrollHeight: 1800, clientHeight: 500, children: [{}],
        get scrollTop() { return top; },
        set scrollTop(value) { top = Math.min(value, this.scrollHeight - this.clientHeight); },
        addEventListener(name, callback) { listeners.set(name, callback); },
        removeEventListener(name) { listeners.delete(name); }
    };
    class Observer {
        constructor(callback) { this.callback = callback; this.active = false; observers.push(this); }
        observe() { this.active = true; }
        disconnect() { this.active = false; }
    }
    const message = { focus() {}, scrollIntoView() { container.scrollTop = 200; } };
    const window = {};
    runInNewContext(readFileSync(resolve(__dirname, '../../StarChat.Blazor/wwwroot/js/chatHistory.js'), 'utf8'), {
        window, document: { querySelector: () => container, getElementById: () => message },
        ResizeObserver: Observer, MutationObserver: Observer,
        requestAnimationFrame(callback) { frames.set(++nextFrame, callback); return nextFrame; },
        cancelAnimationFrame(id) { frames.delete(id); }
    });
    const flush = () => { const pending = [...frames.values()]; frames.clear(); pending.forEach(callback => callback()); };
    const resize = height => { container.scrollHeight = height; observers.filter(observer => observer.active).forEach(observer => observer.callback()); flush(); };
    return { history: window.starChatHistory, container, listeners, observers, flush, resize };
}

test('entrada e reload chegam ao fim mesmo após virtualização e carregamento de mídia', () => {
    for (let reload = 0; reload < 2; reload++) {
        const view = setup();
        view.history.scrollToBottom();
        view.flush();
        assert.equal(view.container.scrollTop, 1300);
        view.resize(3500);
        assert.equal(view.container.scrollTop, 3000);
        view.container.scrollHeight = 4100;
        view.listeners.get('load')();
        view.flush();
        assert.equal(view.container.scrollTop, 3600);
    }
});

test('rolagem manual libera a leitura do histórico sem puxar o usuário de volta', () => {
    const view = setup();
    view.history.scrollToBottom();
    view.flush();
    view.listeners.get('wheel')();
    view.container.scrollTop = 250;
    view.resize(4000);
    assert.equal(view.container.scrollTop, 250);
    assert.ok(view.observers.every(observer => !observer.active));
    assert.equal(view.listeners.size, 0);
});

test('abrir mensagem citada interrompe o acompanhamento do fim da conversa', () => {
    const view = setup();
    view.history.scrollToBottom();
    view.flush();
    view.history.focusMessage('chat-message-1');
    view.resize(5000);
    assert.equal(view.container.scrollTop, 200);
});

test('sair do chat cancela a rolagem que ainda aguardava um frame', () => {
    const view = setup();
    view.history.scrollToBottom();
    view.history.stopFollowing();
    view.flush();
    assert.equal(view.container.scrollTop, 0);
    assert.equal(view.listeners.size, 0);
});
