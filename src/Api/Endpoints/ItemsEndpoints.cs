using System.Diagnostics;
using Bellhop.Api.Contracts;
using Bellhop.Api.Security;
using Bellhop.Application.Items;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Bellhop.Api.Endpoints;

public static class ItemsEndpoints
{
    public static IEndpointRouteBuilder MapItemsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/items")
            .RequireAuthorization(SecurityPolicies.ItemsWrite)
            .WithTags("Items");

        group.MapPost("", CreateItemAsync)
            .WithName("CreateItem");

        return app;
    }

    private static async Task<Results<Created<ItemResponse>, ValidationProblem>> CreateItemAsync(
        CreateItemRequest request,
        CreateItemUseCase useCase,
        CancellationToken cancellationToken)
    {
        var result = await useCase.ExecuteAsync(
            new CreateItemCommand(request.Name, request.Description), cancellationToken);

        return result switch
        {
            // No GET endpoint exists yet, so no Location header (uri: null).
            CreateItemResult.Created created => TypedResults.Created((string?)null, ItemResponse.From(created.Item)),
            CreateItemResult.Invalid invalid => TypedResults.ValidationProblem(invalid.Errors.ToDictionary()),
            _ => throw new UnreachableException(),
        };
    }
}
