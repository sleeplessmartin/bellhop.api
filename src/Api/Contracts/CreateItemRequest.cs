namespace Bellhop.Api.Contracts;

/// <summary>
/// Request body for POST /api/v1/items. Properties are nullable so missing values reach the
/// Application validator and come back as a ValidationProblem rather than a binding error.
/// </summary>
public sealed record CreateItemRequest(string? Name, string? Description);
