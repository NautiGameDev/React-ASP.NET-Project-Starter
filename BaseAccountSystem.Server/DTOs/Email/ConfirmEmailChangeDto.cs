using System.ComponentModel.DataAnnotations;

namespace BaseAccountSystem.Server.DTOs.Email
{
    public class ConfirmEmailChangeDto
    {
        [Required]
        public string? UserId { get; set; }
        [Required]
        public string? ConfirmationCode { get; set; }
        [Required]
        public string? NewEmail { get; set; }
    }
}
