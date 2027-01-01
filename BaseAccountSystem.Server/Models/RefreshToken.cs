using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace BaseAccountSystem.Server.Models
{
    [Table("RefreshTokens")]
    [Index(nameof(TokenHash), IsUnique = true)]
    public class RefreshToken
    {
        public int Id { get; set; }
        public string? UserId { get; set; }
        [MaxLength(64)]
        public string? TokenHash { get; set; }
        public DateTime Expires { get; set; }
        public DateTime Created { get; set; } = DateTime.UtcNow;
        public string? CreatedByIp { get; set; }
        public DateTime? Revoked { get; set; } //Updated when token is terminated
        public string? ReplacedByToken { get; set; } //Maps to newest token
        [Timestamp]
        public byte[]? RowVersion { get; set; } //Version control to handle race conditions gracefully

        public void Revoke()
        {
            Revoked = DateTime.UtcNow;
        }

        public void Replace(string newToken)
        {
            ReplacedByToken = newToken;
        }
    }
}
