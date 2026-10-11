using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ErrorOr;
using MediatR;
using ZMovie.Application.Common;
using ZMovie.Domain.Identity;

namespace ZMovie.Application.Identity;

public interface IVipSubscriptionRepository
{
    Task<VipSubscription?> FindByGatewayReferenceAsync(string gateway, string reference, CancellationToken ct);
    Task AddAsync(VipSubscription subscription, CancellationToken ct);
    Task<IReadOnlyList<VipSubscription>> ListByUserIdAsync(UserId userId, CancellationToken ct);
}

public sealed record PayOsWebhookData(
    long OrderCode,
    long Amount,
    string Description,
    string? AccountNumber,
    string? Reference,
    string? TransactionDateTime,
    string? Currency,
    string? PaymentLinkId,
    string? Code,
    string? Desc);

public sealed record PayOsWebhookPayload(
    string Code,
    string Desc,
    bool Success,
    JsonElement Data, // kept raw: the PayOS signature covers every field, including ones PayOsWebhookData omits
    string? Signature);

public sealed record ProcessPayOsWebhookCommand(
    PayOsWebhookPayload Payload,
    string? ChecksumKey) : ICommand<bool>;

public sealed record SePayWebhookPayload(
    long Id,
    string? Gateway,
    string? TransactionDate,
    string? AccountNumber,
    string? SubAccount,
    decimal AmountIn,
    decimal AmountOut,
    decimal Accumulated,
    string? Code,
    string? TransactionContent,
    string? ReferenceNumber,
    string? Body);

public sealed record ProcessSePayWebhookCommand(
    SePayWebhookPayload Payload,
    string? AuthorizationHeader,
    string? ExpectedApiKey) : ICommand<bool>;

public static class VipWebhookSecurity
{
    public static bool VerifyPayOsSignature(JsonElement data, string? signature, string? checksumKey)
    {
        if (string.IsNullOrWhiteSpace(signature) || string.IsNullOrWhiteSpace(checksumKey) || data.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(ComputePayOsSignature(data, checksumKey)),
            Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant()));
    }

    // https://payos.vn/docs/tich-hop-webhook/kiem-tra-du-lieu-voi-signature: every `data` field, sorted by key, null as "", empty kept.
    public static string ComputePayOsSignature(JsonElement data, string checksumKey)
    {
        var rawData = string.Join("&", data.EnumerateObject()
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => $"{p.Name}={PayOsSignatureValue(p.Value)}"));
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(checksumKey), Encoding.UTF8.GetBytes(rawData)));
    }

    // Numbers and bools use the raw JSON token, which is culture-invariant.
    // ponytail: arrays/objects are not re-serialized with PayOS's key-sorted JSON.stringify, so they fail closed; payment webhooks send none.
    private static string PayOsSignatureValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => "",
        JsonValueKind.String => value.GetString() is "null" or "undefined" ? "" : value.GetString()!,
        _ => value.GetRawText()
    };
}

public sealed class ProcessPayOsWebhookHandler(
    IVipSubscriptionRepository vipRepo,
    IUserRepository userRepo,
    TimeProvider timeProvider) : IRequestHandler<ProcessPayOsWebhookCommand, ErrorOr<bool>>
{
    private static readonly Regex OrderPattern = new(@"ZMVIP[\s_-]*([a-f0-9\-]{36})[\s_-]*([a-zA-Z0-9]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public async Task<ErrorOr<bool>> Handle(ProcessPayOsWebhookCommand request, CancellationToken ct)
    {
        // Fail closed: a missing checksum key, signature or data object is rejected like a bad signature.
        if (!VipWebhookSecurity.VerifyPayOsSignature(request.Payload.Data, request.Payload.Signature, request.ChecksumKey))
        {
            return Error.Unauthorized("payos.signature.invalid", "Chữ ký webhook PayOS không hợp lệ.");
        }

        var data = request.Payload.Data.Deserialize<PayOsWebhookData>(JsonSerializerOptions.Web)!;
        var reference = string.IsNullOrWhiteSpace(data.Reference) ? data.OrderCode.ToString() : data.Reference;

        // Idempotency guard: if already processed, return immediately
        var existing = await vipRepo.FindByGatewayReferenceAsync("PayOS", reference, ct);
        if (existing != null)
        {
            return true;
        }

        var match = OrderPattern.Match(data.Description ?? "");
        if (!match.Success || !Guid.TryParse(match.Groups[1].Value, out var parsedGuid))
        {
            // If description doesn't match pattern, return success to acknowledge webhook without upgrade
            return true;
        }

        var planCode = match.Groups[2].Value;
        var plan = VipPlan.FromCode(planCode) ?? VipPlan.Monthly;

        if (data.Amount < plan.PriceVnd)
        {
            // Underpaid: acknowledge so the gateway stops retrying, but grant nothing.
            return true;
        }

        var user = await userRepo.FindByIdAsync(new UserId(parsedGuid), ct);
        if (user == null)
        {
            return true;
        }

        var now = timeProvider.GetUtcNow();
        user.ExtendVip(plan.Code, plan.DurationMonths, now);
        await userRepo.SaveChangesAsync(ct);

        var subscription = VipSubscription.Create(
            VipSubscriptionId.New(),
            user.Id,
            plan.Code,
            data.Amount,
            "PayOS",
            reference,
            now,
            user.VipExpiresAt ?? now.AddMonths(plan.DurationMonths));

        await vipRepo.AddAsync(subscription, ct);

        return true;
    }
}

public sealed class ProcessSePayWebhookHandler(
    IVipSubscriptionRepository vipRepo,
    IUserRepository userRepo,
    TimeProvider timeProvider) : IRequestHandler<ProcessSePayWebhookCommand, ErrorOr<bool>>
{
    private static readonly Regex ContentPattern = new(@"ZMVIP[\s_-]*([a-f0-9\-]{36})[\s_-]*([a-zA-Z0-9]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public async Task<ErrorOr<bool>> Handle(ProcessSePayWebhookCommand request, CancellationToken ct)
    {
        // Fail closed when no API key is configured; the key is a secret, so compare case-sensitively.
        if (string.IsNullOrWhiteSpace(request.ExpectedApiKey)
            || !(request.AuthorizationHeader ?? string.Empty).Contains(request.ExpectedApiKey, StringComparison.Ordinal))
        {
            return Error.Unauthorized("sepay.auth.invalid", "Mã xác thực SePay không hợp lệ.");
        }

        var reference = request.Payload.Id.ToString();
        var existing = await vipRepo.FindByGatewayReferenceAsync("SePay", reference, ct);
        if (existing != null)
        {
            return true;
        }

        var match = ContentPattern.Match(request.Payload.TransactionContent ?? "");
        if (!match.Success || !Guid.TryParse(match.Groups[1].Value, out var parsedGuid))
        {
            return true;
        }

        var planCode = match.Groups[2].Value;
        var plan = VipPlan.FromCode(planCode) ?? VipPlan.Monthly;

        if (request.Payload.AmountIn < plan.PriceVnd)
        {
            // Underpaid: acknowledge so the gateway stops retrying, but grant nothing.
            return true;
        }

        var user = await userRepo.FindByIdAsync(new UserId(parsedGuid), ct);
        if (user == null)
        {
            return true;
        }

        var now = timeProvider.GetUtcNow();
        user.ExtendVip(plan.Code, plan.DurationMonths, now);
        await userRepo.SaveChangesAsync(ct);

        var subscription = VipSubscription.Create(
            VipSubscriptionId.New(),
            user.Id,
            plan.Code,
            request.Payload.AmountIn,
            "SePay",
            reference,
            now,
            user.VipExpiresAt ?? now.AddMonths(plan.DurationMonths));

        await vipRepo.AddAsync(subscription, ct);

        return true;
    }
}
