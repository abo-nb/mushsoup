using Analytics.Contracts;
using BuildingBlocks.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Analytics;

internal static class AnalyticsEndpoints
{
    internal static void MapAnalyticsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/analytics");

        // 上报允许匿名：游客的访问也计入。
        group.MapPost("/pageview", (
            TrackPageViewRequest request,
            HttpContext httpContext,
            ICurrentUser currentUser,
            AnalyticsBuffer buffer) =>
        {
            var path = AnalyticsService.NormalizePath(request.Path);
            var day = DateOnly.FromDateTime(DateTime.UtcNow);
            var visitorId = AnalyticsService.VisitorId(
                currentUser.UserId,
                AnalyticsService.ClientIp(httpContext),
                httpContext.Request.Headers.UserAgent.ToString());

            buffer.Record(day, path, visitorId);
            return Results.NoContent();
        });

        group.MapGet("/summary", async (
            int? days,
            ICurrentUser currentUser,
            AnalyticsService analytics,
            CancellationToken cancellationToken) =>
        {
            var summary = await analytics.GetSummaryAsync(
                days,
                currentUser.ClassId,
                currentUser.RequireUserId(),
                cancellationToken);
            return Results.Ok(summary);
        }).RequireAuthorization();
    }
}
