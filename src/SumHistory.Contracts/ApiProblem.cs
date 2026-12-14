namespace SumHistory.Contracts;

/// <summary>Error body of every failed API call, as problem details. Detail is safe to show to the user.</summary>
public sealed record ApiProblem(int Status, string Title, string Detail);
