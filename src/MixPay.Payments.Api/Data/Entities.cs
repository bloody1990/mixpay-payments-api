namespace MixPay.Payments.Api.Data;

public class ClientEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Status { get; set; } = "active";
    public DateTime CreatedAt { get; set; }
    public DateTime? SuspendedAt { get; set; }

    public ICollection<ApiKeyEntity> ApiKeys { get; set; } = [];
    public ICollection<ConnectionEntity> Connections { get; set; } = [];
    public ICollection<PaymentLinkEntity> PaymentLinks { get; set; } = [];
    public ICollection<TransferEntity> Transfers { get; set; } = [];
}

public class ApiKeyEntity
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public string KeyPrefix { get; set; } = "";
    public string KeyHash { get; set; } = "";
    public string Scopes { get; set; } = "payments:read,payments:write";
    public bool Revoked { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastUsedAt { get; set; }

    public ClientEntity Client { get; set; } = null!;
}

public class ConnectionEntity
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public string Type { get; set; } = "";
    public string Provider { get; set; } = "";
    public string Label { get; set; } = "";
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; }

    public ClientEntity Client { get; set; } = null!;
}

public class PaymentLinkEntity
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public string Amount { get; set; } = "";
    public string Currency { get; set; } = "";
    public string Status { get; set; } = "pending";
    public DateTime ExpiresAt { get; set; }
    public string CheckoutUrl { get; set; } = "";
    public string? MetadataJson { get; set; }
    public DateTime CreatedAt { get; set; }

    public ClientEntity Client { get; set; } = null!;
}

public class TransferEntity
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public string SourceType { get; set; } = "";
    public Guid SourceId { get; set; }
    public string DestinationAddress { get; set; } = "";
    public string Amount { get; set; } = "";
    public string Asset { get; set; } = "";
    public string? Network { get; set; }
    public string Status { get; set; } = "queued";
    public string? ExternalRef { get; set; }
    public DateTime CreatedAt { get; set; }

    public ClientEntity Client { get; set; } = null!;
}
