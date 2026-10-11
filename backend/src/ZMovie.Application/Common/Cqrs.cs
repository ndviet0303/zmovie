using ErrorOr;
using MediatR;

namespace ZMovie.Application.Common;

public interface IQuery<TResponse> : IRequest<ErrorOr<TResponse>>;
public interface ICommand<TResponse> : IRequest<ErrorOr<TResponse>>;

public static class Locale
{
    public static string Normalize(string? locale)
    {
        if (string.IsNullOrWhiteSpace(locale)) return "vi";
        var trimmed = locale.Trim();
        if (string.Equals(trimmed, "en", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("en-", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("en_", StringComparison.OrdinalIgnoreCase))
        {
            return "en";
        }
        return "vi";
    }
}
