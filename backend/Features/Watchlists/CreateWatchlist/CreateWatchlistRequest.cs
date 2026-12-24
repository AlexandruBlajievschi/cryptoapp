using System.Text.Json.Serialization;
using FluentValidation;

namespace backend.Features.Watchlists.CreateWatchlist;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record CreateWatchlistRequest(string Name);

public class CreateWatchlistRequestValidator : AbstractValidator<CreateWatchlistRequest>
{
    public CreateWatchlistRequestValidator()
    {
        RuleFor(request => request.Name).NotEmpty().MaximumLength(100);
    }
}
