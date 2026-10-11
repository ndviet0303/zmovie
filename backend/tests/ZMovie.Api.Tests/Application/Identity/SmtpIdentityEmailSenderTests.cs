using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;
using ZMovie.Infrastructure.Identity;
using Xunit;

namespace ZMovie.Api.Tests.Application.Identity;

public sealed class SmtpIdentityEmailSenderTests
{
    [Theory]
    [InlineData("Production", false)]
    [InlineData("Development", true)]
    public async Task Missing_smtp_only_logs_the_reset_token_in_development(string environmentName, bool expectToken)
    {
        var logger = new CapturingLogger();
        var sender = new SmtpIdentityEmailSender(
            new ConfigurationBuilder().Build(),
            new HostingEnvironment { EnvironmentName = environmentName },
            logger);

        await sender.SendPasswordResetAsync("fan@example.test", "Movie Fan", "secret-reset-token", default);

        var logged = logger.Messages.Should().ContainSingle().Subject;
        logged.Contains("secret-reset-token").Should().Be(expectToken);
        if (!expectToken)
            logged.Should().NotContain("fan@example.test");
    }

    private sealed class CapturingLogger : ILogger<SmtpIdentityEmailSender>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));
    }
}
