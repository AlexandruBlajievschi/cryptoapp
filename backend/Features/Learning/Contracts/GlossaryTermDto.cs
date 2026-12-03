namespace backend.Features.Learning.Contracts;

public class GlossaryTermDto
{
    public int Id { get; set; }
    public required string Term { get; set; }
    public required string Definition { get; set; }
}
