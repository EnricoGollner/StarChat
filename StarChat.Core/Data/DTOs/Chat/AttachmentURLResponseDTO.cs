using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace StarChat.Core.Data.DTOs.Chat
{
    public class AttachmentURLResponseDTO
    {
        public string URL { get; set; } = null!;
        public DateTime ExpiresAt { get; set; }
    }
}
