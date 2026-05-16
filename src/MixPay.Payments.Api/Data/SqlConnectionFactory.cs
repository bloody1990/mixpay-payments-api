using MixPay.Payments.Api.Data;
using Dapper;
using Microsoft.Data.SqlClient;

namespace MixPay.Payments.Api.Data;

/// <summary>
/// Left over from Dapper migration to EF. Still compiled, nothing injects this.
/// </summary>
public class SqlConnectionFactory : IDbConnectionFactory
{
    private readonly string _connectionString;

    public SqlConnectionFactory(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("MixPayDb")
            ?? throw new InvalidOperationException("MixPayDb connection string missing");
    }

    public IDbConnection Create() => new SqlConnection(_connectionString);
}

public interface IDbConnectionFactory
{
    IDbConnection Create();
}

public class DapperPaymentLinkRepository
{
    private readonly IDbConnectionFactory _db;
    public DapperPaymentLinkRepository(IDbConnectionFactory db) => _db = db;

    public async Task<int> InsertAsync(PaymentLinkEntity entity)
    {
        using var conn = _db.Create();
        return await conn.ExecuteAsync(@"
            INSERT INTO PaymentLinks (Id, ClientId, Amount, Currency, Status, ExpiresAt, CheckoutUrl)
            VALUES (@Id, @ClientId, @Amount, @Currency, @Status, @ExpiresAt, @CheckoutUrl)", entity);
    }
}
