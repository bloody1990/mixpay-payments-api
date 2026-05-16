using Microsoft.EntityFrameworkCore;

namespace MixPay.Payments.Api.Data;

public class MixPayDbContext : DbContext
{
    public MixPayDbContext(DbContextOptions<MixPayDbContext> options) : base(options) { }

    public DbSet<ClientEntity> Clients => Set<ClientEntity>();
    public DbSet<ApiKeyEntity> ApiKeys => Set<ApiKeyEntity>();
    public DbSet<ConnectionEntity> Connections => Set<ConnectionEntity>();
    public DbSet<PaymentLinkEntity> PaymentLinks => Set<PaymentLinkEntity>();
    public DbSet<TransferEntity> Transfers => Set<TransferEntity>();
    public DbSet<TokenEntity> Tokens => Set<TokenEntity>();
    public DbSet<TokenImageEntity> TokenImages => Set<TokenImageEntity>();
    public DbSet<TokenPriceSnapshotEntity> TokenPriceSnapshots => Set<TokenPriceSnapshotEntity>();
    public DbSet<ClientSupportedTokenEntity> ClientSupportedTokens => Set<ClientSupportedTokenEntity>();
    public DbSet<PayerAcceptedTokenEntity> PayerAcceptedTokens => Set<PayerAcceptedTokenEntity>();
    public DbSet<ConversionRouteEntity> ConversionRoutes => Set<ConversionRouteEntity>();
    public DbSet<ConversionQuoteEntity> ConversionQuotes => Set<ConversionQuoteEntity>();
    public DbSet<FeeScheduleEntity> FeeSchedules => Set<FeeScheduleEntity>();
    public DbSet<FeeRuleEntity> FeeRules => Set<FeeRuleEntity>();
    public DbSet<ClientFeeOverrideEntity> ClientFeeOverrides => Set<ClientFeeOverrideEntity>();
    public DbSet<ClientConversionConfigEntity> ClientConversionConfigs => Set<ClientConversionConfigEntity>();
    public DbSet<CheckoutSessionEntity> CheckoutSessions => Set<CheckoutSessionEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClientEntity>(e =>
        {
            e.ToTable("Clients");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(320);
            e.Property(x => x.Status).HasMaxLength(32);
        });

        modelBuilder.Entity<ApiKeyEntity>(e =>
        {
            e.ToTable("ApiKeys");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.KeyPrefix);
            e.Property(x => x.KeyPrefix).HasMaxLength(16);
            e.Property(x => x.KeyHash).HasMaxLength(128);
            e.HasOne(x => x.Client).WithMany(c => c.ApiKeys).HasForeignKey(x => x.ClientId);
        });

        modelBuilder.Entity<ConnectionEntity>(e =>
        {
            e.ToTable("Connections");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Client).WithMany(c => c.Connections).HasForeignKey(x => x.ClientId);
        });

        modelBuilder.Entity<PaymentLinkEntity>(e =>
        {
            e.ToTable("PaymentLinks");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Client).WithMany(c => c.PaymentLinks).HasForeignKey(x => x.ClientId);
        });

        modelBuilder.Entity<TransferEntity>(e =>
        {
            e.ToTable("Transfers");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Client).WithMany(c => c.Transfers).HasForeignKey(x => x.ClientId);
        });

        modelBuilder.Entity<CheckoutSessionEntity>(e =>
        {
            e.ToTable("CheckoutSessions");
            e.HasKey(x => x.Id);
            e.HasOne(x => x.PaymentLink).WithMany().HasForeignKey(x => x.PaymentLinkId);
        });
    }
}
