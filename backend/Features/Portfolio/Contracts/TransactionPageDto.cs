namespace backend.Features.Portfolio.Contracts;

public record TransactionPageDto(IReadOnlyList<TransactionDto> Items, int Page, int Limit, bool HasNext);
