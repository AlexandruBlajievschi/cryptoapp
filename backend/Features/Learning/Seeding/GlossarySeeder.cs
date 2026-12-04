using backend.Features.Learning.Entities;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Learning.Seeding;

internal static class GlossarySeeder
{
    public static void Seed(DbContext context, IReadOnlyList<GlossaryTerm> seeds)
    {
        Apply(context, seeds, context.Set<GlossaryTerm>().ToList());
    }

    public static async Task SeedAsync(DbContext context, IReadOnlyList<GlossaryTerm> seeds, CancellationToken cancellationToken)
    {
        Apply(context, seeds, await context.Set<GlossaryTerm>().ToListAsync(cancellationToken));
    }

    private static void Apply(DbContext context, IReadOnlyList<GlossaryTerm> seeds, List<GlossaryTerm> existingTerms)
    {
        var termsByName = existingTerms.ToDictionary(term => term.Term);
        foreach (var seed in seeds)
        {
            if (!termsByName.TryGetValue(seed.Term, out var term))
            {
                context.Set<GlossaryTerm>().Add(seed);
                continue;
            }

            term.Definition = seed.Definition;
        }
    }
}
