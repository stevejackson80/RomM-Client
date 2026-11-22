namespace RommClient.Contracts;

/// <summary>A refusal that says what is wrong with the report, field by field.</summary>
public sealed record ReportProblem(string Title, IReadOnlyDictionary<string, string[]> Errors);
