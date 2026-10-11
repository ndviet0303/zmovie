using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using Xunit;
using ZMovie.Application.Identity;
using ZMovie.Domain.Identity;

namespace ZMovie.Api.Tests.Application.Identity;

public sealed class VipWebhookTests
{
    private static readonly DateTimeOffset InitialTime = new(2026, 9, 3, 12, 0, 0, TimeSpan.Zero);
    private const string ChecksumKey = "secret_checksum_key_123";

    // Sample webhook from https://payos.vn/docs/tich-hop-webhook/kiem-tra-du-lieu-voi-signature
    private const string PayOsDocsChecksumKey = "1a54716c8f0efb2744fb28b6e38b25da7f67a925d98bc1c18bd8faaecadd7675";
    private const string PayOsDocsSignature = "412e915d2871504ed31be63c8f62a149a4410d34c4c42affc9006ef9917eaa03";
    private const string PayOsDocsData = """
        {
          "orderCode": 123,
          "amount": 3000,
          "description": "VQRIO123",
          "accountNumber": "12345678",
          "reference": "TF230204212323",
          "transactionDateTime": "2023-02-04 18:25:00",
          "currency": "VND",
          "paymentLinkId": "124c33293c43417ab7879e14c8d9eb18",
          "code": "00",
          "desc": "Thành công",
          "counterAccountBankId": "",
          "counterAccountBankName": "",
          "counterAccountName": "",
          "counterAccountNumber": "",
          "virtualAccountName": "",
          "virtualAccountNumber": ""
        }
        """;

    [Fact]
    public void VerifyPayOsSignature_accepts_payos_documented_vector()
    {
        var data = JsonDocument.Parse(PayOsDocsData).RootElement;

        VipWebhookSecurity.VerifyPayOsSignature(data, PayOsDocsSignature, PayOsDocsChecksumKey).Should().BeTrue();
        VipWebhookSecurity.VerifyPayOsSignature(data, PayOsDocsSignature.ToUpperInvariant(), PayOsDocsChecksumKey).Should().BeTrue();
    }

    [Theory]
    [InlineData("\"amount\": 3000", "\"amount\": 3001")]
    [InlineData("\"description\": \"VQRIO123\"", "\"description\": \"ZMVIP f81d4fae-7dec-11d0-a765-00a0c91e6bf6 VIP12\"")]
    [InlineData("\"counterAccountName\": \"\"", "\"counterAccountName\": \"X\"")]
    public void VerifyPayOsSignature_rejects_tampered_field(string original, string tampered)
    {
        var data = JsonDocument.Parse(PayOsDocsData.Replace(original, tampered)).RootElement;

        VipWebhookSecurity.VerifyPayOsSignature(data, PayOsDocsSignature, PayOsDocsChecksumKey).Should().BeFalse();
    }

    [Fact]
    public void VerifyPayOsSignature_rejects_wrong_signature_or_key()
    {
        var data = JsonDocument.Parse(PayOsDocsData).RootElement;

        VipWebhookSecurity.VerifyPayOsSignature(data, "invalid_sig_12345", PayOsDocsChecksumKey).Should().BeFalse();
        VipWebhookSecurity.VerifyPayOsSignature(data, PayOsDocsSignature, ChecksumKey).Should().BeFalse();
    }

    [Fact]
    public async Task PayOsWebhookHandler_rejects_unsigned_payload_without_upgrading()
    {
        var (user, order, userRepo, vipRepo) = CreateFixture(VipPlan.Monthly);
        var signed = SignedPayOsPayload(new PayOsWebhookData(1001, 49000, order.Id, null, "TX1001", null, null, null, null, null));

        var result = await PayOsHandler(vipRepo, userRepo).Handle(new ProcessPayOsWebhookCommand(signed with { Signature = null }, ChecksumKey), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("payos.signature.invalid");
        user.IsVipActive(InitialTime).Should().BeFalse();
        vipRepo.StoredSubscription.Should().BeNull();
        userRepo.FindByIdCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task PayOsWebhookHandler_rejects_when_checksum_key_missing(string? configuredKey)
    {
        var (user, order, userRepo, vipRepo) = CreateFixture(VipPlan.Monthly);
        var payload = SignedPayOsPayload(new PayOsWebhookData(1001, 49000, order.Id, null, "TX1001", null, null, null, null, null));

        var result = await PayOsHandler(vipRepo, userRepo).Handle(new ProcessPayOsWebhookCommand(payload, configuredKey), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("payos.signature.invalid");
        user.IsVipActive(InitialTime).Should().BeFalse();
        vipRepo.StoredSubscription.Should().BeNull();
        userRepo.FindByIdCalls.Should().Be(0);
    }

    [Fact]
    public async Task PayOsWebhookHandler_is_idempotent_when_reference_already_exists()
    {
        // A real order in the memo, so only the idempotency guard stops a second grant.
        var (user, order, userRepo, vipRepo) = CreateFixture(VipPlan.Monthly);
        vipRepo.StoredSubscription = VipSubscription.Create(
            VipSubscriptionId.New(), user.Id, "VIP1", 49000, "PayOS", "REF999", InitialTime, InitialTime.AddMonths(1));
        var payload = SignedPayOsPayload(new PayOsWebhookData(999, 49000, order.Id, null, "REF999", null, null, null, null, null));

        var result = await PayOsHandler(vipRepo, userRepo).Handle(new ProcessPayOsWebhookCommand(payload, ChecksumKey), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.Should().BeTrue();
        userRepo.FindByIdCalls.Should().Be(0);
        user.IsVipActive(InitialTime).Should().BeFalse();
    }

    [Fact]
    public async Task SePayWebhookHandler_grants_once_when_the_same_transaction_is_retried()
    {
        var (user, order, userRepo, vipRepo) = CreateFixture(VipPlan.Monthly);
        var command = new ProcessSePayWebhookCommand(SePayPayload(order.Id, 49000), "Apikey secret_key_123", "secret_key_123");

        await SePayHandler(vipRepo, userRepo).Handle(command, CancellationToken.None);
        await SePayHandler(vipRepo, userRepo).Handle(command, CancellationToken.None);

        user.VipExpiresAt.Should().Be(InitialTime.AddMonths(1));
    }

    [Fact]
    public async Task PayOsWebhookHandler_fulfills_the_order_named_in_the_memo()
    {
        var (user, order, userRepo, vipRepo) = CreateFixture(VipPlan.Monthly);
        var payload = SignedPayOsPayload(new PayOsWebhookData(1001, 49000, order.Id, null, "TX1001", null, null, null, null, null));

        var result = await PayOsHandler(vipRepo, userRepo).Handle(new ProcessPayOsWebhookCommand(payload, ChecksumKey), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.Should().BeTrue();
        user.IsVipActive(InitialTime).Should().BeTrue();
        user.SubscriptionTier.Should().Be("VIP1");
        vipRepo.StoredSubscription.Should().NotBeNull();
        vipRepo.StoredSubscription!.TransactionReference.Should().Be("TX1001");
    }

    [Theory]
    [InlineData("VIP12", 1000)]
    [InlineData("VIP12", 498999)]
    [InlineData("VIP1", 48999)]
    public async Task PayOsWebhookHandler_does_not_upgrade_when_underpaid(string planCode, long amount)
    {
        var (user, order, userRepo, vipRepo) = CreateFixture(VipPlan.FromCode(planCode)!);
        var payload = SignedPayOsPayload(new PayOsWebhookData(1001, amount, order.Id, null, "TX1001", null, null, null, null, null));

        var result = await PayOsHandler(vipRepo, userRepo).Handle(new ProcessPayOsWebhookCommand(payload, ChecksumKey), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.Should().BeTrue();
        user.IsVipActive(InitialTime).Should().BeFalse();
        vipRepo.StoredSubscription.Should().BeNull();
    }

    [Theory]
    [InlineData("ZMVIPABCDEFGH")] // well-formed but never checked out
    [InlineData("ZMVIP f81d4fae-7dec-11d0-a765-00a0c91e6bf6 VIP12")] // old user-GUID format is no longer trusted
    [InlineData("chuyen tien")]
    public async Task PayOsWebhookHandler_acknowledges_memo_without_a_known_order(string memo)
    {
        var (user, _, userRepo, vipRepo) = CreateFixture(VipPlan.Yearly);
        var payload = SignedPayOsPayload(new PayOsWebhookData(1001, 499000, memo, null, "TX1001", null, null, null, null, null));

        var result = await PayOsHandler(vipRepo, userRepo).Handle(new ProcessPayOsWebhookCommand(payload, ChecksumKey), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.Should().BeTrue();
        user.IsVipActive(InitialTime).Should().BeFalse();
        vipRepo.StoredSubscription.Should().BeNull();
    }

    [Theory]
    [InlineData(498999, false)]
    [InlineData(499000, true)]
    [InlineData(600000, true)]
    public async Task SePayWebhookHandler_upgrades_only_when_amount_covers_the_order(decimal transferAmount, bool expectVip)
    {
        var (user, order, userRepo, vipRepo) = CreateFixture(VipPlan.Yearly);

        var result = await SePayHandler(vipRepo, userRepo).Handle(
            new ProcessSePayWebhookCommand(SePayPayload(order.Id, transferAmount), "Apikey secret_key_123", "secret_key_123"),
            CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.Should().BeTrue();
        user.IsVipActive(InitialTime).Should().Be(expectVip);
        (vipRepo.StoredSubscription is not null).Should().Be(expectVip);
    }

    [Fact]
    public async Task SePayWebhookHandler_ignores_outgoing_transfer_with_the_order_code()
    {
        var (user, order, userRepo, vipRepo) = CreateFixture(VipPlan.Yearly);

        var result = await SePayHandler(vipRepo, userRepo).Handle(
            new ProcessSePayWebhookCommand(SePayPayload(order.Id, 499000, "out"), "Apikey secret_key_123", "secret_key_123"),
            CancellationToken.None);

        result.IsError.Should().BeFalse();
        user.IsVipActive(InitialTime).Should().BeFalse();
        vipRepo.StoredSubscription.Should().BeNull();
    }

    [Theory]
    [InlineData("MBVCB.3278907687.{0}.CT tu 0123499999 toi 0988888888")] // bank prefix and suffix
    [InlineData("{1}")] // lowercased by the bank
    [InlineData("ZMVIP {2}")] // space inserted after the prefix
    [InlineData("{0}FT26284")] // bank reference appended without a separator
    [InlineData("ZMVIP {0}")] // prefix typed by hand before the pasted code
    public async Task SePayWebhookHandler_finds_the_order_code_inside_bank_memo(string memoFormat)
    {
        var (user, order, userRepo, vipRepo) = CreateFixture(VipPlan.Monthly);
        var memo = string.Format(CultureInfo.InvariantCulture, memoFormat, order.Id, order.Id.ToLowerInvariant(), order.Id[VipOrder.CodePrefix.Length..]);

        await SePayHandler(vipRepo, userRepo).Handle(
            new ProcessSePayWebhookCommand(SePayPayload(memo, 49000), "Apikey secret_key_123", "secret_key_123"),
            CancellationToken.None);

        user.IsVipActive(InitialTime).Should().BeTrue();
    }

    [Fact]
    public async Task SePayWebhookHandler_binds_sepay_documented_payload()
    {
        var (user, order, userRepo, vipRepo) = CreateFixture(VipPlan.Quarterly);
        // Shape of SePay's sample webhook body: https://developer.sepay.vn/en/sepay-webhooks/tich-hop-webhook
        var payload = JsonSerializer.Deserialize<SePayWebhookPayload>($$"""
            {
              "id": 92704,
              "gateway": "Vietcombank",
              "transactionDate": "2023-03-25 14:02:37",
              "accountNumber": "0123499999",
              "code": null,
              "content": "{{order.Id}} chuyen tien",
              "transferType": "in",
              "transferAmount": 129000,
              "accumulated": 19077000,
              "subAccount": null,
              "referenceCode": "MBVCB.3278907687",
              "description": ""
            }
            """, JsonSerializerOptions.Web)!;

        var result = await SePayHandler(vipRepo, userRepo).Handle(
            new ProcessSePayWebhookCommand(payload, "Apikey secret_key_123", "secret_key_123"),
            CancellationToken.None);

        result.IsError.Should().BeFalse();
        user.SubscriptionTier.Should().Be("VIP3");
        vipRepo.StoredSubscription!.TransactionReference.Should().Be("92704");
        vipRepo.StoredSubscription.AmountVnd.Should().Be(129000m);
    }

    [Fact]
    public async Task SePayWebhookHandler_rejects_unauthorized_token()
    {
        var result = await CreateSePayHandler().Handle(
            new ProcessSePayWebhookCommand(SePayPayload(), "Apikey wrong_key", "secret_key_123"),
            CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("sepay.auth.invalid");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task SePayWebhookHandler_rejects_when_api_key_not_configured(string? configuredKey)
    {
        var result = await CreateSePayHandler().Handle(
            new ProcessSePayWebhookCommand(SePayPayload(), "Apikey anything", configuredKey),
            CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("sepay.auth.invalid");
    }

    [Fact]
    public async Task SePayWebhookHandler_compares_api_key_case_sensitively()
    {
        var result = await CreateSePayHandler().Handle(
            new ProcessSePayWebhookCommand(SePayPayload(), "Apikey SECRET_KEY_123", "secret_key_123"),
            CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("sepay.auth.invalid");
    }

    [Theory]
    [InlineData(1, "VIP1", 49000)]
    [InlineData(3, "VIP3", 129000)]
    [InlineData(12, "VIP12", 499000)]
    public async Task Checkout_stores_an_order_whose_code_is_the_transfer_memo(int months, string planCode, int price)
    {
        var userId = Guid.NewGuid();
        var vipRepo = new FakeVipSubscriptionRepository();

        var result = await new CreateVipCheckoutHandler(vipRepo, new FixedTimeProvider(InitialTime))
            .Handle(new CreateVipCheckoutCommand(userId, "ignored", months), CancellationToken.None);

        result.IsError.Should().BeFalse();
        var checkout = result.Value;
        checkout.OrderCode.Should().MatchRegex("^ZMVIP[A-HJ-NP-Z2-9]{8}$");
        checkout.Description.Should().Be(checkout.OrderCode);
        checkout.Tier.Should().Be(planCode);
        checkout.Amount.Should().Be(price);
        checkout.QrCodeUrl.Should().Contain($"amount={price}&addInfo={checkout.OrderCode}&");
        checkout.ExpiresAt.Should().Be(InitialTime.AddMinutes(15));

        var order = vipRepo.Orders[checkout.OrderCode];
        order.UserId.Should().Be(new UserId(userId));
        order.PlanCode.Should().Be(planCode);
        order.AmountVnd.Should().Be(price);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(24)]
    public async Task Checkout_rejects_unsupported_duration(int months)
    {
        var vipRepo = new FakeVipSubscriptionRepository();

        var result = await new CreateVipCheckoutHandler(vipRepo, new FixedTimeProvider(InitialTime))
            .Handle(new CreateVipCheckoutCommand(Guid.NewGuid(), "VIP1", months), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Type.Should().Be(ErrorOr.ErrorType.Validation);
        vipRepo.Orders.Should().BeEmpty();
    }

    [Fact]
    public async Task Checkout_memo_paid_through_sepay_grants_the_checked_out_plan()
    {
        var user = User.Create(UserId.New(), new ExternalIdentity("google-vip"), "vip@test.com", "VIP User", null, Role.Member, InitialTime);
        var userRepo = new FakeUserRepository(user);
        var vipRepo = new FakeVipSubscriptionRepository();
        var checkout = (await new CreateVipCheckoutHandler(vipRepo, new FixedTimeProvider(InitialTime))
            .Handle(new CreateVipCheckoutCommand(user.Id.Value, "VIP12", 12), CancellationToken.None)).Value;

        await SePayHandler(vipRepo, userRepo).Handle(
            new ProcessSePayWebhookCommand(SePayPayload(checkout.Description, checkout.Amount), "Apikey secret_key_123", "secret_key_123"),
            CancellationToken.None);

        user.SubscriptionTier.Should().Be("VIP12");
        user.VipExpiresAt.Should().Be(InitialTime.AddMonths(12));
    }

    private static PayOsWebhookPayload SignedPayOsPayload(PayOsWebhookData data)
    {
        var raw = JsonSerializer.SerializeToElement(data, JsonSerializerOptions.Web);
        return new PayOsWebhookPayload("00", "success", true, raw, VipWebhookSecurity.ComputePayOsSignature(raw, ChecksumKey));
    }

    private static (User User, VipOrder Order, FakeUserRepository UserRepo, FakeVipSubscriptionRepository VipRepo) CreateFixture(VipPlan plan)
    {
        var user = User.Create(UserId.New(), new ExternalIdentity("google-vip"), "vip@test.com", "VIP User", null, Role.Member, InitialTime);
        var order = VipOrder.Create(user.Id, plan, InitialTime);
        var vipRepo = new FakeVipSubscriptionRepository();
        vipRepo.Orders[order.Id] = order;
        return (user, order, new FakeUserRepository(user), vipRepo);
    }

    private static ProcessPayOsWebhookHandler PayOsHandler(FakeVipSubscriptionRepository vipRepo, FakeUserRepository userRepo) =>
        new(vipRepo, userRepo, new FixedTimeProvider(InitialTime));

    private static ProcessSePayWebhookHandler SePayHandler(FakeVipSubscriptionRepository vipRepo, FakeUserRepository userRepo) =>
        new(vipRepo, userRepo, new FixedTimeProvider(InitialTime));

    private static ProcessSePayWebhookHandler CreateSePayHandler() =>
        SePayHandler(new FakeVipSubscriptionRepository(), new FakeUserRepository());

    private static SePayWebhookPayload SePayPayload(string content = "ZMVIP test", decimal transferAmount = 49000, string transferType = "in") =>
        new(123, "MBBank", "2026-09-03 10:00:00", "0988888888", null, null, content, transferType, transferAmount, 100000, "MBVCB.123", "");

    private sealed class FakeVipSubscriptionRepository(VipSubscription? initial = null) : IVipSubscriptionRepository
    {
        public VipSubscription? StoredSubscription { get; set; } = initial;

        public Task<VipSubscription?> FindByGatewayReferenceAsync(string gateway, string reference, CancellationToken ct) =>
            Task.FromResult(StoredSubscription?.PaymentGateway == gateway && StoredSubscription?.TransactionReference == reference
                ? StoredSubscription
                : null);

        public Task AddAsync(VipSubscription subscription, CancellationToken ct)
        {
            StoredSubscription = subscription;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<VipSubscription>> ListByUserIdAsync(UserId userId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<VipSubscription>>(StoredSubscription != null ? [StoredSubscription] : []);

        public Dictionary<string, VipOrder> Orders { get; } = [];

        public Task AddOrderAsync(VipOrder order, CancellationToken ct)
        {
            Orders.Add(order.Id, order);
            return Task.CompletedTask;
        }

        public Task<VipOrder?> FindOrderAsync(string code, CancellationToken ct) =>
            Task.FromResult(Orders.GetValueOrDefault(code));
    }

    private sealed class FakeUserRepository(User? initial = null) : IUserRepository
    {
        public User? StoredUser { get; set; } = initial;
        public int FindByIdCalls { get; private set; }

        public Task<User?> FindByIdAsync(UserId id, CancellationToken ct)
        {
            FindByIdCalls++;
            return Task.FromResult(StoredUser?.Id == id ? StoredUser : null);
        }

        public Task<User?> FindByExternalIdentityAsync(ExternalIdentity externalIdentity, CancellationToken ct) =>
            Task.FromResult(StoredUser?.ExternalIdentity == externalIdentity ? StoredUser : null);

        public Task<User?> FindByLoginAsync(string login, CancellationToken ct) =>
            Task.FromResult(StoredUser is not null && (StoredUser.Username == login || StoredUser.Email == login) ? StoredUser : null);

        public Task<User?> FindByEmailAsync(string email, CancellationToken ct) =>
            Task.FromResult(StoredUser?.Email == email ? StoredUser : null);

        public void Add(User user) => StoredUser = user;

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        public Task<SetRoleOutcome> ChangeRoleWithLastAdminGuardAsync(UserId userId, Role newRole, bool guardLastAdmin, CancellationToken ct) =>
            Task.FromResult(SetRoleOutcome.Updated);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
