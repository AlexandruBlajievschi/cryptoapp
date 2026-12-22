using FluentValidation;

namespace backend.Features.Portfolio.GetTransactions;

public class GetTransactionsRequest
{
    public int Page { get; set; } = 1;
    public int Limit { get; set; } = 10;
}

public class GetTransactionsRequestValidator : AbstractValidator<GetTransactionsRequest>
{
    public GetTransactionsRequestValidator()
    {
        RuleFor(r => r.Limit).InclusiveBetween(1, 50);
        RuleFor(r => r.Page).GreaterThan(0)
            .Must((r, page) => ((long)page - 1) * r.Limit <= int.MaxValue)
            .WithMessage("Page is too large for this limit.");
    }
}
