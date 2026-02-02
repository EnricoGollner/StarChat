using Microsoft.AspNetCore.Components.Forms;

namespace StarChat.Blazor.Data.Entity
{
    public class UploadAttachment
    {
        public string Name { get; set; } = default!;
        public string ContentType { get; set; } = default!;
        public byte[] Bytes { get; set; } = default!;
    }
}
