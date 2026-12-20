using FluentValidation;

namespace backend.Features.Watchlists.AddCoin;

public class AddCoinRequestValidator : AbstractValidator<AddCoinRequest>
{
    public AddCoinRequestValidator()
    {
        RuleFor(request => request.CmcCoinId).GreaterThan(0)
            .WithMessage("Coin ID must be greater than zero.");
    }
}
