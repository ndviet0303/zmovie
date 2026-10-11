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
        var (user, userRepo, vipRepo, handler) = CreatePayOsFixture();
        var signed = SignedPayOsPayload(new PayOsWebhookData(1001, 49000, $"ZMVIP {user.Id.Value} VIP12", null, "TX1001", null, null, null, null, null));

        var result = await handler.Handle(new ProcessPayOsWebhookCommand(signed with { Signature = null }, ChecksumKey), CancellationToken.None);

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
        var (user, userRepo, vipRepo, handler) = CreatePayOsFixture();
        var payload = SignedPayOsPayload(new PayOsWebhookData(1001, 49000, $"ZMVIP {user.Id.Value} VIP1", null, "TX1001", null, null, null, null, null));

        var result = await handler.Handle(new ProcessPayOsWebhookCommand(payload, configuredKey), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("payos.signature.invalid");
        user.IsVipActive(InitialTime).Should().BeFalse();
        vipRepo.StoredSubscription.Should().BeNull();
        userRepo.FindByIdCalls.Should().Be(0);
    }

    [Fact]
    public async Task PayOsWebhookHandler_is_idempotent_when_reference_already_exists()
    {
        var existingSub = VipSubscription.Create(
            VipSubscriptionId.New(),
            new UserId(Guid.NewGuid()),
            "VIP1",
            49000,
            "PayOS",
            "REF999",
            InitialTime,
            InitialTime.AddMonths(1));

        var vipRepo = new FakeVipSubscriptionRepository(existingSub);
        var userRepo = new FakeUserRepository();
        var time = new FixedTimeProvider(InitialTime);

        var handler = new ProcessPayOsWebhookHandler(vipRepo, userRepo, time);
        var payload = SignedPayOsPayload(new PayOsWebhookData(999, 49000, "ZMVIP_abc", null, "REF999", null, null, null, null, null));

        var result = await handler.Handle(new ProcessPayOsWebhookCommand(payload, ChecksumKey), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.Should().BeTrue();
        userRepo.FindByIdCalls.Should().Be(0);
    }

    [Fact]
    public async Task PayOsWebhookHandler_fulfills_and_extends_user_vip()
    {
        var (user, _, vipRepo, handler) = CreatePayOsFixture();
        var payload = SignedPayOsPayload(new PayOsWebhookData(1001, 49000, $"ZMVIP_{user.Id.Value}_VIP1", null, "TX1001", null, null, null, null, null));

        var result = await handler.Handle(new ProcessPayOsWebhookCommand(payload, ChecksumKey), CancellationToken.None);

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
    [InlineData("UNKNOWN", 48999)] // unknown codes fall back to the monthly price
    public async Task PayOsWebhookHandler_does_not_upgrade_when_underpaid(string planCode, long amount)
    {
        var (user, _, vipRepo, handler) = CreatePayOsFixture();
        var payload = SignedPayOsPayload(new PayOsWebhookData(1001, amount, $"ZMVIP {user.Id.Value} {planCode}", null, "TX1001", null, null, null, null, null));

        var result = await handler.Handle(new ProcessPayOsWebhookCommand(payload, ChecksumKey), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.Should().BeTrue();
        user.IsVipActive(InitialTime).Should().BeFalse();
        vipRepo.StoredSubscription.Should().BeNull();
    }

    [Theory]
    [InlineData(0, false)] // outgoing transfer carrying the same content
    [InlineData(498999, false)]
    [InlineData(499000, true)]
    public async Task SePayWebhookHandler_upgrades_only_when_amount_covers_plan(decimal amountIn, bool expectVip)
    {
        var user = User.Create(UserId.New(), new ExternalIdentity("google-vip"), "vip@test.com", "VIP User", null, Role.Member, InitialTime);
        var vipRepo = new FakeVipSubscriptionRepository();
        var handler = new ProcessSePayWebhookHandler(vipRepo, new FakeUserRepository(user), new FixedTimeProvider(InitialTime));

        var result = await handler.Handle(
            new ProcessSePayWebhookCommand(SePayPayload($"ZMVIP {user.Id.Value} VIP12", amountIn), "Apikey secret_key_123", "secret_key_123"),
            CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.Should().BeTrue();
        user.IsVipActive(InitialTime).Should().Be(expectVip);
        (vipRepo.StoredSubscription is not null).Should().Be(expectVip);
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

    private static PayOsWebhookPayload SignedPayOsPayload(PayOsWebhookData data)
    {
        var raw = JsonSerializer.SerializeToElement(data, JsonSerializerOptions.Web);
        return new PayOsWebhookPayload("00", "success", true, raw, VipWebhookSecurity.ComputePayOsSignature(raw, ChecksumKey));
    }

    private static (User User, FakeUserRepository UserRepo, FakeVipSubscriptionRepository VipRepo, ProcessPayOsWebhookHandler Handler) CreatePayOsFixture()
    {
        var user = User.Create(UserId.New(), new ExternalIdentity("google-vip"), "vip@test.com", "VIP User", null, Role.Member, InitialTime);
        var userRepo = new FakeUserRepository(user);
        var vipRepo = new FakeVipSubscriptionRepository();
        return (user, userRepo, vipRepo, new ProcessPayOsWebhookHandler(vipRepo, userRepo, new FixedTimeProvider(InitialTime)));
    }

    private static ProcessSePayWebhookHandler CreateSePayHandler() =>
        new(new FakeVipSubscriptionRepository(), new FakeUserRepository(), new FixedTimeProvider(InitialTime));

    private static SePayWebhookPayload SePayPayload(string content = "ZMVIP test", decimal amountIn = 49000) =>
        new(123, "MBBank", "2026-09-03", "123456", null, amountIn, 0, 100000, "ZMVIP", content, "REF123", null);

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
