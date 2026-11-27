using StarChat.Core;
using StarChat.Data;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace StarChat.API.Data.Entities.Chat
{
    public class UserSticker
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }

        [Required]
        public string UserId { get; set; } = null!;

        [ForeignKey(nameof(UserId))]
        public ApplicationUser User { get; set; } = null!;

        [Required]
        [MaxLength(AttachmentRules.MaxStickerNameLength)]
        public string Name { get; set; } = null!;

        [Required]
        [MaxLength(100)]
        public string ContentType { get; set; } = null!;

        public long Size { get; set; }

        [Required]
        [MaxLength(500)]
        public string StorageKey { get; set; } = null!;

        public bool Favorite { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
