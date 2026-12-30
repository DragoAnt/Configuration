namespace DragoAnt.Configuration.Expressions.Registration;

/// <summary>Finds the known name that a wrong one was probably meant to be.</summary>
internal static class NearName
{
    // A third of the letters: one mistake in a name of three letters, and no suggestion for a shorter one.
    private const int LettersForOneMistake = 3;

    public static string? Find(string name, IEnumerable<string> known) => known
        .Select(each => (Name: each, Mistakes: CountMistakes(name.ToUpperInvariant(), each.ToUpperInvariant())))
        .Where(each => each.Mistakes <= Math.Min(name.Length, each.Name.Length) / LettersForOneMistake)
        .OrderBy(each => each.Mistakes)
        .Select(each => each.Name)
        .FirstOrDefault();

    /// <summary>Counts missing, added, wrong and swapped letters.</summary>
    private static int CountMistakes(string left, string right)
    {
        var counts = new int[left.Length + 1, right.Length + 1];
        for (var row = 0; row <= left.Length; row++)
            counts[row, 0] = row;
        for (var column = 0; column <= right.Length; column++)
            counts[0, column] = column;

        for (var row = 1; row <= left.Length; row++)
        {
            for (var column = 1; column <= right.Length; column++)
            {
                var wrong = left[row - 1] == right[column - 1] ? 0 : 1;
                var count = Math.Min(
                    Math.Min(counts[row - 1, column], counts[row, column - 1]) + 1,
                    counts[row - 1, column - 1] + wrong);
                if (row > 1 && column > 1 && left[row - 1] == right[column - 2] && left[row - 2] == right[column - 1])
                    count = Math.Min(count, counts[row - 2, column - 2] + 1);
                counts[row, column] = count;
            }
        }

        return counts[left.Length, right.Length];
    }
}
