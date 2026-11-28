using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Energy.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace Energy.Api.Services;

public sealed class JwtOptions
{
    public string Secret { get; set; } = "";
    public string Issuer { get; set; } = "energy-consumption";
    public int LifetimeDays { get; set; } = 30;

    public SymmetricSecurityKey Key() => new(Encoding.UTF8.GetBytes(Secret));

    public void Validate()
    {
        if (Encoding.UTF8.GetByteCount(Secret) < 32)
            throw new InvalidOperationException("Jwt:Secret deve essere lungo almeno 32 caratteri (variabile Jwt__Secret).");
    }
}

public sealed class AuthService(UserRepository users, JwtOptions options)
{
    private static readonly PasswordHasher<User> Hasher = new();

    public static string Hash(string password) => Hasher.HashPassword(null!, password);

    public async Task<(string Token, DateTime ExpiresAt, string Username)?> LoginAsync(string username, string password, CancellationToken ct)
    {
        var user = await users.FindAsync(username.Trim(), ct);
        if (user is null)
        {
            Hasher.HashPassword(null!, password); // tempo di risposta uniforme
            return null;
        }
        var result = Hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed) return null;
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            await users.UpdatePasswordAsync(user.Id, Hash(password), ct);

        var expires = DateTime.UtcNow.AddDays(options.LifetimeDays);
        var token = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: options.Issuer,
            claims: [new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()), new Claim(JwtRegisteredClaimNames.UniqueName, user.Username)],
            expires: expires,
            signingCredentials: new SigningCredentials(options.Key(), SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(token), expires, user.Username);
    }

    public async Task<bool> ChangePasswordAsync(int userId, string current, string next, CancellationToken ct)
    {
        var user = await users.GetAsync(userId, ct);
        if (user is null || Hasher.VerifyHashedPassword(user, user.PasswordHash, current) == PasswordVerificationResult.Failed)
            return false;
        await users.UpdatePasswordAsync(userId, Hash(next), ct);
        return true;
    }
}

/// <summary>Crea l'utente all'avvio se il database non ne ha ancora (ADMIN_USERNAME / ADMIN_PASSWORD).</summary>
public sealed class AdminSeeder(UserRepository users, IConfiguration config, ILogger<AdminSeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await users.CountAsync(ct) > 0) return;
        var username = config["Admin:Username"] ?? config["ADMIN_USERNAME"];
        var password = config["Admin:Password"] ?? config["ADMIN_PASSWORD"];
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("Nessun utente presente: imposta ADMIN_USERNAME e ADMIN_PASSWORD per crearlo.");
            return;
        }
        await users.CreateAsync(username.Trim(), AuthService.Hash(password), ct);
        logger.LogInformation("Creato l'utente {Username}", username.Trim());
    }
}
