using System.ComponentModel.DataAnnotations;

namespace BaseAccountSystem.Server.DTOs.Email
{
    public class PasswordResetDto
    {
        [Required]
        public string? UserId { get; set; }
        [Required]
        public string? Code { get; set; }
        [Required]
        public string? NewPassword { get; set; }
    }
}
