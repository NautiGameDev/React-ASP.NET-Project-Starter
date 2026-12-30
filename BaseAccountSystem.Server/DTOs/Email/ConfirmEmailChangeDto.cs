namespace BaseAccountSystem.Server.DTOs.Email
{
    public class ConfirmEmailChangeDto
    {
        public string? UserId { get; set; }
        public string? ConfirmationCode { get; set; }
        public string? NewEmail { get; set; }
    }
}
