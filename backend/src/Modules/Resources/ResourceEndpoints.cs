using System.Text;
using BuildingBlocks.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Resources.Contracts;

namespace Resources;

internal static class ResourceEndpoints
{
    internal static void MapResourceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/resources").RequireAuthorization();

        group.MapPost("", CreateAsync).DisableAntiforgery();
        group.MapGet("", ListAsync);
        group.MapGet("/{id}", GetAsync);
        group.MapGet("/{id}/content", GetContentAsync);
        group.MapDelete("/{id}", DeleteAsync);
    }

    private static async Task<IResult> CreateAsync(
        HttpRequest request,
        ICurrentUser currentUser,
        ResourceService resources,
        CancellationToken cancellationToken)
    {
        var form = await request.ReadFormAsync(cancellationToken);
        var file = form.Files.GetFile("file");
        if (file is null)
        {
            throw new ValidationFailedException("file", "请选择要上传的文件");
        }

        var resource = await resources.CreateAsync(
            file,
            form["name"].ToString(),
            form["description"].ToString(),
            form["tags"].ToArray(),
            currentUser.RequireUserId(),
            cancellationToken);

        return Results.Created($"/api/resources/{resource.Id}", resource);
    }

    private static async Task<IResult> ListAsync(
        ICurrentUser currentUser,
        ResourceService resources,
        CancellationToken cancellationToken)
    {
        var items = await resources.ListAsync(currentUser.RequireUserId(), cancellationToken);
        return Results.Ok(items);
    }

    private static async Task<IResult> GetAsync(
        string id,
        ICurrentUser currentUser,
        ResourceService resources,
        CancellationToken cancellationToken)
    {
        var resource = await resources.GetAsync(
            id,
            currentUser.RequireUserId(),
            cancellationToken)
            ?? throw new NotFoundException("资源不存在");
        return Results.Ok(resource);
    }

    private static async Task<IResult> GetContentAsync(
        string id,
        string? download,
        HttpContext context,
        ICurrentUser currentUser,
        ResourceService resources,
        CancellationToken cancellationToken)
    {
        currentUser.RequireUserId();

        var resource = await resources.GetDocumentAsync(id, cancellationToken)
            ?? throw new NotFoundException("资源不存在");

        var stream = await resources.OpenContentAsync(resource, cancellationToken)
            ?? throw new NotFoundException("资源文件不存在");

        // 只有 PDF 和常见位图允许内联渲染；HTML、SVG 之类一律降级成下载，
        // 否则同源打开等于把我们自己的会话暴露给上传者的脚本。
        var inline = !IsDownload(download) && IsInlineSafe(resource.ContentType);
        var contentType = inline ? resource.ContentType : "application/octet-stream";

        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers.ContentDisposition = BuildContentDisposition(
            inline ? "inline" : "attachment",
            resource.FileName);

        return Results.File(stream, contentType, enableRangeProcessing: true);
    }

    private static bool IsInlineSafe(string contentType) => contentType switch
    {
        "application/pdf" => true,
        "image/png" or "image/jpeg" or "image/webp" or "image/gif" => true,
        _ => false,
    };

    private static bool IsDownload(string? download) =>
        string.Equals(download, "1", StringComparison.Ordinal) ||
        string.Equals(download, "true", StringComparison.OrdinalIgnoreCase);

    private static async Task<IResult> DeleteAsync(
        string id,
        ICurrentUser currentUser,
        ResourceService resources,
        CancellationToken cancellationToken)
    {
        await resources.DeleteAsync(id, currentUser.RequireUserId(), cancellationToken);
        return Results.NoContent();
    }

    private static string BuildContentDisposition(string disposition, string fileName)
    {
        var encoded = Uri.EscapeDataString(fileName);
        var fallback = new StringBuilder(fileName.Length);
        foreach (var ch in fileName)
        {
            if (ch is >= ' ' and <= '~' && ch != '"' && ch != '\\' && ch != ';')
            {
                fallback.Append(ch);
            }
        }

        var ascii = fallback.ToString().Trim();
        if (ascii.Length == 0)
        {
            ascii = "resource";
        }

        return $"{disposition}; filename=\"{ascii}\"; filename*=UTF-8''{encoded}";
    }
}
