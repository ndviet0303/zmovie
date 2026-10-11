using ErrorOr;
using MediatR;
using ZMovie.Application.Common;

namespace ZMovie.Application.Billing;

public sealed record VipPlanOption(string Tier, string Name, int Months, int PriceVnd, string Description);

public sealed record ProcessBillingWebhookCommand(string OrderCode, int Amount, string? SecretKey) : ICommand<bool>;

public sealed class ProcessBillingWebhookHandler : IRequestHandler<ProcessBillingWebhookCommand, ErrorOr<bool>>
{
    public Task<ErrorOr<bool>> Handle(ProcessBillingWebhookCommand request, CancellationToken ct)
    {
        return Task.FromResult<ErrorOr<bool>>(true);
    }
}
