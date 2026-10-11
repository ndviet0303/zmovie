using System.Security.Cryptography;
using ZMovie.Domain.Common;

namespace ZMovie.Domain.Identity;

/// <summary>A VIP checkout whose short code is the bank-transfer memo; payment webhooks resolve the code back to the user and plan.</summary>
public sealed class VipOrder : IEntity<string>
{
    public const string CodePrefix = "ZMVIP";
    public const int CodeSuffixLength = 8;

    // No 0/O/1/I so a code typed by hand is not misread. Letters and digits only: VietQR and banks strip anything else.
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private VipOrder() { }

    /// <summary>The transfer memo, e.g. ZMVIP7K2Q9XHA (13 chars, within VietQR's 25-char memo limit).</summary>
    public string Id { get; private set; } = string.Empty;
    public UserId UserId { get; private set; }
    public string PlanCode { get; private set; } = string.Empty;
    public decimal AmountVnd { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static VipOrder Create(UserId userId, VipPlan plan, DateTimeOffset createdAt)
    {
        return new VipOrder
        {
            Id = CodePrefix + RandomNumberGenerator.GetString(CodeAlphabet, CodeSuffixLength),
            UserId = userId,
            PlanCode = plan.Code,
            AmountVnd = plan.PriceVnd,
            CreatedAt = createdAt
        };
    }
}
