using System.ComponentModel.DataAnnotations;

namespace BaseAccountSystem.Server.DTOs.Email
{
    public class ConfirmEmailDto
    {
        [Required]
        public string? UserId { get; set; }
        [Required]
        public string? ConfirmationCode { get; set; }
    }
}
