using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MixPay.Payments.Api.Configuration;
using MixPay.Payments.Api.Data;
using MixPay.Payments.Api.Models;

namespace MixPay.Payments.Api.Services;

public interface IFeeCalculationService
{
    Task<FeeBreakdownDto> CalculateAsync(Guid clientId, Guid? tokenId, decimal notionalUsd, string context, CancellationToken ct = default);
}

public class FeeCalculationService : IFeeCalculationService
{
    private readonly MixPayDbContext _db;
    private readonly FeeEngineOptions _opts;

    public FeeCalculationService(MixPayDbContext db, Microsoft.Extensions.Options.IOptions<FeeEngineOptions> opts)
    {
        _db = db;
        _opts = opts.Value;
    }

    public async Task<FeeBreakdownDto> CalculateAsync(
        Guid clientId, Guid? tokenId, decimal notionalUsd, string context, CancellationToken ct = default)
    {
        var schedule = await _db.Set<FeeScheduleEntity>().AsNoTracking()
            .Include(s => s.Rules)
            .Where(s => s.Active && s.EffectiveFrom <= DateTime.UtcNow)
            .OrderByDescending(s => s.EffectiveFrom)
            .FirstOrDefaultAsync(ct);

        var overrides = await _db.Set<ClientFeeOverrideEntity>().AsNoTracking()
            .Where(o => o.ClientId == clientId && (o.WaiveUntil == null || o.WaiveUntil > DateTime.UtcNow))
            .ToListAsync(ct);

        decimal platform = ApplyRule(schedule?.Rules.FirstOrDefault(r => r.FeeType == "platform"), overrides, "platform", notionalUsd);
        decimal conversion = context == "conversion"
            ? ApplyRule(schedule?.Rules.FirstOrDefault(r => r.FeeType == "conversion"), overrides, "conversion", notionalUsd)
            : 0m;
        decimal fx = ApplyRule(schedule?.Rules.FirstOrDefault(r => r.FeeType == "fx_spread"), overrides, "fx_spread", notionalUsd);
        decimal network = 2.50m; // mock gas pass-through estimate

        var items = new List<FeeLineItemDto>
        {
            new("platform", platform.ToString("F4"), "USD"),
            new("conversion", conversion.ToString("F4"), "USD"),
            new("fx_spread", fx.ToString("F4"), "USD"),
            new("network_pass_through", network.ToString("F4"), "USD"),
        };

        return new FeeBreakdownDto(
            platform.ToString("F4"),
            conversion.ToString("F4"),
            fx.ToString("F4"),
            network.ToString("F4"),
            (platform + conversion + fx + network).ToString("F4"),
            items);
    }

    private decimal ApplyRule(FeeRuleEntity? rule, List<ClientFeeOverrideEntity> overrides, string feeType, decimal notional)
    {
        var ov = overrides.FirstOrDefault(o => o.FeeType == feeType);
        if (ov?.RateBps == 0 && ov.FlatAmount == 0) return 0;

        var bps = ov?.RateBps ?? rule?.RateBps ?? 0;
        var fee = notional * bps / 10000m;
        if (rule?.MinFee is decimal min) fee = Math.Max(fee, min);
        if (rule?.MaxFee is decimal max) fee = Math.Min(fee, max);
        if (ov?.FlatAmount is decimal flat) fee += flat;
        return fee;
    }
}
