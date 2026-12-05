namespace MedicalApi.Models;

public class LoginRequest
{
    public string Login { get; set; } = "";
    public string Password { get; set; } = "";
    public string? Code { get; set; }   // код 2FA, если она включена
}