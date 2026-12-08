namespace PokEV.Engine.Ranges;

/// <summary>
/// Exception thrown when a poker range expression cannot be parsed.
/// </summary>
public sealed class RangeParseException : FormatException
{
    public RangeParseException(string message) : base(message)
    {
    }

    public RangeParseException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
