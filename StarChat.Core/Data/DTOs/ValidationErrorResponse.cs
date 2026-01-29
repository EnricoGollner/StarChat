namespace StarChat.Core.Data.DTOs
{
    public sealed class ValidationErrorResponse
    {
        public Dictionary<string, string[]> Errors { get; set; } = [];
    }
}
