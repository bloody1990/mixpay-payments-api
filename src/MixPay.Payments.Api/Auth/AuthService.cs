using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using MixPay.Payments.Api.Data;

namespace MixPay.Payments.Api.Auth;

public interface IAuthService
{
    Task<TokenResponse?> IssueTokenAsync(string apiKey, CancellationToken ct = default);
}

public class AuthService : IAuthService
{
    private readonly MixPayDbContext _db;
    private readonly IConfiguration _config;

    public AuthService(MixPayDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    public async Task<TokenResponse?> IssueTokenAsync(string apiKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || apiKey.Length < 12)
            return null;

        var prefix = apiKey[..8];
        var entity = await _db.ApiKeys
            .Include(k => k.Client)
            .FirstOrDefaultAsync(k => k.KeyPrefix == prefix && !k.Revoked, ct);

        if (entity is null || entity.Client.Status != "active")
            return null;

        if (!BCrypt.Net.BCrypt.Verify(apiKey, entity.KeyHash))
            return null;

        entity.LastUsedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        var scopes = entity.Scopes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var expiryMinutes = _config.GetValue("Jwt:ExpiryMinutes", 60);
        var token = BuildJwt(entity.ClientId, scopes, expiryMinutes);

        return new TokenResponse(token, "Bearer", expiryMinutes * 60, entity.ClientId, scopes);
    }

    private string BuildJwt(Guid clientId, string[] scopes, int expiryMinutes)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:SigningKey"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, clientId.ToString()),
            new(MixPayClaims.ClientId, clientId.ToString()),
            new(MixPayClaims.Scopes, string.Join(' ', scopes)),
        };

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"],
            audience: _config["Jwt:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expiryMinutes),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
