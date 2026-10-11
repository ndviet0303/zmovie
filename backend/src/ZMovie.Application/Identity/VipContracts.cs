using System.Globalization;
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
    Task AddOrderAsync(VipOrder order, CancellationToken ct);
    Task<VipOrder?> FindOrderAsync(string code, CancellationToken ct);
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

// Field names follow SePay's webhook body: https://developer.sepay.vn/en/sepay-webhooks/tich-hop-webhook
public sealed record SePayWebhookPayload(
    long Id,
    string? Gateway,
    string? TransactionDate,
    string? AccountNumber,
    string? SubAccount,
    string? Code,
    string? Content,
    string? TransferType,
    decimal TransferAmount,
    decimal Accumulated,
    string? ReferenceCode,
    string? Description);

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

internal static class VipPaymentFulfillment
{
    // Matches VipOrder codes anywhere in the memo; banks may prepend text or change case. The suffix class is
    // VipOrder's alphabet, so a stray "ZMVIP" typed before the real code cannot swallow it.
    private static readonly Regex OrderCodePattern = new(@"ZMVIP\s*([A-HJ-NP-Z2-9]{8})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Always acknowledges (true) so the gateway stops retrying; grants only for a known order paid in full.
    public static async Task<bool> FulfillAsync(
        IVipSubscriptionRepository vipRepo,
        IUserRepository userRepo,
        TimeProvider timeProvider,
        string gateway,
        string reference,
        string? memo,
        decimal amountVnd,
        CancellationToken ct)
    {
        // Idempotency guard: gateways retry, and the reference identifies one bank transaction.
        if (await vipRepo.FindByGatewayReferenceAsync(gateway, reference, ct) != null)
        {
            return true;
        }

        var match = OrderCodePattern.Match(memo ?? "");
        var order = match.Success
            ? await vipRepo.FindOrderAsync(VipOrder.CodePrefix + match.Groups[1].Value.ToUpperInvariant(), ct)
            : null;
        var plan = order is null ? null : VipPlan.FromCode(order.PlanCode);
        // Compare with the current plan price, not the quoted one, so an old order code cannot lock in an old price.
        if (order is null || plan is null || amountVnd < plan.PriceVnd)
        {
            // Unknown order or underpaid: grant nothing.
            return true;
        }

        var user = await userRepo.FindByIdAsync(order.UserId, ct);
        if (user == null)
        {
            return true;
        }

        var now = timeProvider.GetUtcNow();
        // No separate user save: both repositories share the scoped IdentityDbContext, so AddAsync commits the
        // extension and the idempotency row together, and a duplicate rolls back on the (gateway, reference) index.
        user.ExtendVip(plan.Code, plan.DurationMonths, now);

        var subscription = VipSubscription.Create(
            VipSubscriptionId.New(),
            user.Id,
            plan.Code,
            amountVnd,
            gateway,
            reference,
            now,
            user.VipExpiresAt ?? now.AddMonths(plan.DurationMonths));

        await vipRepo.AddAsync(subscription, ct);

        return true;
    }
}

public sealed class ProcessPayOsWebhookHandler(
    IVipSubscriptionRepository vipRepo,
    IUserRepository userRepo,
    TimeProvider timeProvider) : IRequestHandler<ProcessPayOsWebhookCommand, ErrorOr<bool>>
{
    public async Task<ErrorOr<bool>> Handle(ProcessPayOsWebhookCommand request, CancellationToken ct)
    {
        // Fail closed: a missing checksum key, signature or data object is rejected like a bad signature.
        if (!VipWebhookSecurity.VerifyPayOsSignature(request.Payload.Data, request.Payload.Signature, request.ChecksumKey))
        {
            return Error.Unauthorized("payos.signature.invalid", "Chữ ký webhook PayOS không hợp lệ.");
        }

        var data = request.Payload.Data.Deserialize<PayOsWebhookData>(JsonSerializerOptions.Web)!;
        var reference = string.IsNullOrWhiteSpace(data.Reference) ? data.OrderCode.ToString(CultureInfo.InvariantCulture) : data.Reference;

        return await VipPaymentFulfillment.FulfillAsync(vipRepo, userRepo, timeProvider, "PayOS", reference, data.Description, data.Amount, ct);
    }
}

public sealed class ProcessSePayWebhookHandler(
    IVipSubscriptionRepository vipRepo,
    IUserRepository userRepo,
    TimeProvider timeProvider) : IRequestHandler<ProcessSePayWebhookCommand, ErrorOr<bool>>
{
    public async Task<ErrorOr<bool>> Handle(ProcessSePayWebhookCommand request, CancellationToken ct)
    {
        // Fail closed when no API key is configured; the key is a secret, so compare case-sensitively.
        if (string.IsNullOrWhiteSpace(request.ExpectedApiKey)
            || !(request.AuthorizationHeader ?? string.Empty).Contains(request.ExpectedApiKey, StringComparison.Ordinal))
        {
            return Error.Unauthorized("sepay.auth.invalid", "Mã xác thực SePay không hợp lệ.");
        }

        // SePay also reports outgoing transfers, with a positive amount; only money coming in can pay for VIP.
        if (!string.Equals(request.Payload.TransferType, "in", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return await VipPaymentFulfillment.FulfillAsync(
            vipRepo, userRepo, timeProvider, "SePay", request.Payload.Id.ToString(CultureInfo.InvariantCulture), request.Payload.Content, request.Payload.TransferAmount, ct);
    }
}

public sealed record VipCheckoutResponse(
    string OrderCode,
    string Tier,
    int Amount,
    string QrCodeUrl,
    string AccountNumber,
    string AccountName,
    string BankName,
    string Description,
    DateTimeOffset ExpiresAt);

public sealed record CreateVipCheckoutCommand(Guid UserId, string Tier, int Months) : ICommand<VipCheckoutResponse>;

public sealed class CreateVipCheckoutHandler(
    IVipSubscriptionRepository vipRepo,
    TimeProvider timeProvider) : IRequestHandler<CreateVipCheckoutCommand, ErrorOr<VipCheckoutResponse>>
{
    public async Task<ErrorOr<VipCheckoutResponse>> Handle(CreateVipCheckoutCommand request, CancellationToken ct)
    {
        var plan = VipPlan.All.FirstOrDefault(p => p.DurationMonths == request.Months);
        if (plan is null)
        {
            return Error.Validation(nameof(CreateVipCheckoutCommand.Months), "Unsupported VIP duration; choose 1, 3 or 12 months.");
        }

        var now = timeProvider.GetUtcNow();
        var order = VipOrder.Create(new UserId(request.UserId), plan, now);
        await vipRepo.AddOrderAsync(order, ct);

        // The order code is the whole transfer memo: the payment webhooks resolve it back to this user and plan.
        var amount = (int)plan.PriceVnd;
        var description = order.Id;

        // Standard VietQR QuickLink (Napas 247) format
        // https://img.vietqr.io/image/<BANK_ID>-<ACCOUNT_NO>-<TEMPLATE>.png?amount=<AMOUNT>&addInfo=<DESCRIPTION>&accountName=<ACCOUNT_NAME>
        var qrCodeUrl = $"https://img.vietqr.io/image/970422-0988888888-compact2.png?amount={amount}&addInfo={Uri.EscapeDataString(description)}&accountName={Uri.EscapeDataString("CONG TY ZMOVIE VIETNAM")}";

        return new VipCheckoutResponse(
            OrderCode: order.Id,
            Tier: plan.Code,
            Amount: amount,
            QrCodeUrl: qrCodeUrl,
            AccountNumber: "0988888888",
            AccountName: "CONG TY ZMOVIE VIETNAM",
            BankName: "MBBank (Ngân hàng Quân Đội)",
            Description: description,
            ExpiresAt: now.AddMinutes(15));
    }
}
