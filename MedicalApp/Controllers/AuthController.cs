using System.Text;
using MedicalApi.Data;
using MedicalApi.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OtpNet;
using Microsoft.AspNetCore.Authorization;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly MedicalDbContext _db;
    private readonly IConfiguration _config;
    private readonly PasswordHasher<Account> _hasher = new PasswordHasher<Account>();

    public AuthController(MedicalDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<ActionResult> Register(LoginRequest request)
    {
        if (await _db.Accounts.AnyAsync(a => a.Login == request.Login))
        {
            return BadRequest("Такой логин уже занят");
        }

        Account account = new Account { Login = request.Login, Role = "Patient" };   // роль не из запроса
        account.PasswordHash = _hasher.HashPassword(account, request.Password);
        _db.Accounts.Add(account);
        await _db.SaveChangesAsync();
        return Ok();
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<string>> Login(LoginRequest request)
    {
        Account? account = await _db.Accounts.FirstOrDefaultAsync(a => a.Login == request.Login);
        if (account == null)
        {
            return Unauthorized("Неверный логин или пароль");
        }

        if (account.LockedUntil > DateTime.UtcNow)
        {
            return Unauthorized("Слишком много неудачных попыток. Попробуйте через 5 минут");
        }

        PasswordVerificationResult result = _hasher.VerifyHashedPassword(account, account.PasswordHash, request.Password);
        if (result == PasswordVerificationResult.Failed)
        {
            account.FailedLogins++;
            if (account.FailedLogins >= 5)
            {
                account.LockedUntil = DateTime.UtcNow.AddMinutes(5);
                account.FailedLogins = 0;
            }
            await _db.SaveChangesAsync();
            return Unauthorized("Неверный логин или пароль");

        }
        if (account.TwoFactorSecret != null)
        {
            if (request.Code == null)
            {
                return Unauthorized("Введите код из приложения-аутентификатора");
            }

            Totp totp = new Totp(Base32Encoding.ToBytes(account.TwoFactorSecret));
            if (!totp.VerifyTotp(request.Code, out _, VerificationWindow.RfcSpecifiedNetworkDelay))
            {
                return Unauthorized("Неверный код");
            }
        }

        account.FailedLogins = 0;

        await _db.SaveChangesAsync();
        return CreateToken(account);
    }


    [Authorize]
    [HttpPost("2fa")]
    public async Task<ActionResult<string>> EnableTwoFactor()
    {
        int accountId = int.Parse(User.FindFirst("sub")!.Value);
        Account? account = await _db.Accounts.FindAsync(accountId);
        if (account == null)
        {
            return NotFound();
        }

        account.TwoFactorSecret = Base32Encoding.ToString(KeyGeneration.GenerateRandomKey(20));
        await _db.SaveChangesAsync();
        return account.TwoFactorSecret;
    }

    private string CreateToken(Account account)
    {
        Dictionary<string, object> claims = new Dictionary<string, object>
        {
            ["sub"] = account.Id.ToString(),
            ["role"] = account.Role,
        };
        if (account.PatientId != null)
        {
            claims["patientId"] = account.PatientId.Value;
        }

        SymmetricSecurityKey key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]!));
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Claims = claims,
            Issuer = "MedicalApi",
            Audience = "MedicalApi",
            Expires = DateTime.UtcNow.AddHours(1),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });
    }
}