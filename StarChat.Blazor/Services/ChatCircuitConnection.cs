using Microsoft.AspNetCore.Components.Server.Circuits;

namespace StarChat.Blazor.Services
{
    public sealed class ChatCircuitConnection : CircuitHandler
    {
        private bool _connectedOnce;
        public event Action? Reconnected;

        public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
        {
            if (_connectedOnce)
                Reconnected?.Invoke();

            _connectedOnce = true;
            return Task.CompletedTask;
        }
    }
}
