namespace KustoMcp.Engine;

public sealed class ParameterValidationException : Exception
{
    public ParameterValidationException(string message)
        : base(message)
    {
    }
}
