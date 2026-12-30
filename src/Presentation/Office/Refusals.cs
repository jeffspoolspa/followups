using Application.FollowUps;
using Application.Ports;
using Domain;

namespace Presentation.Office;

/// <summary>A broken rule or an older page comes back as the reason, for the page to show.</summary>
internal static class Refusals
{
    public static async ValueTask<object?> Say(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try { return await next(context); }
        catch (RuleBroken broken) { return Because(broken, StatusCodes.Status422UnprocessableEntity); }
        catch (Exception moved) when (moved is CatalogMoved or FollowUpMoved) { return Because(moved, StatusCodes.Status409Conflict); }
        catch (NoSuchLink none) { return Because(none, StatusCodes.Status404NotFound); }
        catch (Exception down) when (down is CantLookUp or NotSentYet) { return Because(down, StatusCodes.Status503ServiceUnavailable); }
    }

    private static IResult Because(Exception why, int status) => Results.Json(new { problem = why.Message }, statusCode: status);
}
