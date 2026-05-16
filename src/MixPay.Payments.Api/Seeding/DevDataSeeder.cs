using BCrypt.Net;
using Microsoft.EntityFrameworkCore;
using MixPay.Payments.Api.Data;

namespace MixPay.Payments.Api.Seeding;

public static class DevDataSeeder
{
    public const string DemoApiKey = "mpay_dev_acme_demo_key_2026";
    public static readonly Guid DemoClientId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MixPayDbContext>();

        if (!await db.Clients.AnyAsync(c => c.Id == DemoClientId))
        {
            db.Clients.Add(new ClientEntity
            {
                Id = DemoClientId,
                Name = "Acme Crypto Commerce",
                Email = "billing@acme-crypto.example",
                Status = "active",
                CreatedAt = DateTime.UtcNow,
            });
        }

        if (!await db.ApiKeys.AnyAsync())
        {
            db.ApiKeys.Add(new ApiKeyEntity
            {
                Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                ClientId = DemoClientId,
                KeyPrefix = DemoApiKey[..8],
                KeyHash = BCrypt.HashPassword(DemoApiKey),
                Scopes = "payments:read,payments:write",
                CreatedAt = DateTime.UtcNow,
            });
        }

        await db.SaveChangesAsync();
    }
}
