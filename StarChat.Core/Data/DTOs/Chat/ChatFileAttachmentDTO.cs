using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace StarChat.Core.Data.DTOs.Chat
{
    public class ChatAttachmentDTO
    {
        public string FileName { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public long Size { get; set; }
        public string Base64Data { get; set; } = string.Empty;
    }
}
