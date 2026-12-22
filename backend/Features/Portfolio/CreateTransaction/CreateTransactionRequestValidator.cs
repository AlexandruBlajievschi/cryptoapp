using FluentValidation;

namespace backend.Features.Portfolio.CreateTransaction;

public class CreateTransactionRequestValidator : AbstractValidator<CreateTransactionRequest>
{
    public CreateTransactionRequestValidator()
    {
        RuleFor(x => x.CmcCoinId).GreaterThan(0);
        RuleFor(x => x.Side).Must(side => side is "BUY" or "SELL")
            .WithMessage("Side must be BUY or SELL.");
        RuleFor(x => x.Quantity).GreaterThan(0).PrecisionScale(28, 16, true);
    }
}
