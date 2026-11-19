using Microsoft.AspNetCore.Components;

namespace StarChat.Blazor.Components.Pages.Chat
{
    [EventHandler("onclipboardresult", typeof(ClipboardResultEventArgs))]
    public static class EventHandlers { }

    public sealed class ClipboardResultEventArgs : EventArgs
    {
        public string Status { get; set; } = string.Empty;
        public bool IsImage { get; set; }
        public string? ImageId { get; set; }
    }
}
