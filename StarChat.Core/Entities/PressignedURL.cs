namespace StarChat.Core.Entities
{
    public class PressignedURL
    {
        public string URL { get; set; } = null!;
        public DateTime ExpirationDate { get; set; }
    }
}
