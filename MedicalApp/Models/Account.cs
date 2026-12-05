namespace MedicalApi.Models;

public class Account
{
    public int Id { get; set; }
    public string Login { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "Patient";
    public int? PatientId { get; set; }            // для пациента: номер его карточки в Patients
    public int FailedLogins { get; set; }          // неудачных попыток подряд
    public DateTime? LockedUntil { get; set; }     // вход заблокирован до этого времени
    public string? TwoFactorSecret { get; set; }   // секрет 2FA, null если 2FA выключена
}