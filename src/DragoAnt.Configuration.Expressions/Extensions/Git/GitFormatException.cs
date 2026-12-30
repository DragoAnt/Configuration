namespace DragoAnt.Configuration.Expressions;

/// <summary>A repository that cannot be understood; both texts are shown to the user.</summary>
internal sealed class GitFormatException(string problem, string fix) : Exception(problem)
{
    public string Fix { get; } = fix;
}
