namespace KustoMcp.Engine;

public sealed record ToolExecutionResult(bool Success, string Content)
{
    public static ToolExecutionResult Ok(string content) => new(true, content);

    public static ToolExecutionResult Error(string content) => new(false, content);
}
