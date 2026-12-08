using BuildingBlocks.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Admin;

internal static class AdminEndpoints
{
    internal static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin").RequireAuthorization();

        group.MapGet("/overview", async (
            ICurrentUser currentUser,
            AdminService admin,
            CancellationToken cancellationToken) =>
        {
            var overview = await admin.GetOverviewAsync(currentUser, cancellationToken);
            return Results.Ok(overview);
        });

        group.MapGet("/banks", async (
            ICurrentUser currentUser,
            AdminService admin,
            CancellationToken cancellationToken) =>
        {
            var banks = await admin.ListBanksAsync(currentUser, cancellationToken);
            return Results.Ok(banks);
        });

        group.MapGet("/notes", async (
            ICurrentUser currentUser,
            AdminService admin,
            CancellationToken cancellationToken) =>
        {
            var notes = await admin.ListNotesAsync(currentUser, cancellationToken);
            return Results.Ok(notes);
        });

        group.MapGet("/resources", async (
            ICurrentUser currentUser,
            AdminService admin,
            CancellationToken cancellationToken) =>
        {
            var resources = await admin.ListResourcesAsync(currentUser, cancellationToken);
            return Results.Ok(resources);
        });

        group.MapGet("/members", async (
            ICurrentUser currentUser,
            AdminService admin,
            CancellationToken cancellationToken) =>
        {
            var members = await admin.ListMembersAsync(currentUser, cancellationToken);
            return Results.Ok(members);
        });

        group.MapDelete("/banks/{id}", async (
            string id,
            ICurrentUser currentUser,
            AdminService admin,
            CancellationToken cancellationToken) =>
        {
            await admin.DeleteBankAsync(id, currentUser, cancellationToken);
            return Results.NoContent();
        });

        group.MapDelete("/notes/{id}", async (
            string id,
            ICurrentUser currentUser,
            AdminService admin,
            CancellationToken cancellationToken) =>
        {
            await admin.DeleteNoteAsync(id, currentUser, cancellationToken);
            return Results.NoContent();
        });

        group.MapDelete("/resources/{id}", async (
            string id,
            ICurrentUser currentUser,
            AdminService admin,
            CancellationToken cancellationToken) =>
        {
            await admin.DeleteResourceAsync(id, currentUser, cancellationToken);
            return Results.NoContent();
        });
    }
}
