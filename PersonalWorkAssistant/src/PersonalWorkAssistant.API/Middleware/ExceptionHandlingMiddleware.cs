using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using PersonalWorkAssistant.Application.Common;

namespace PersonalWorkAssistant.API.Middleware;

/// <summary>Maps exceptions to RFC 7807 problem responses. Never logs request bodies (they may hold personal notes).</summary>
public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await next(ctx);
        }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
        {
            ctx.Response.StatusCode = 499; // client closed request
        }
        catch (Exception ex)
        {
            await WriteAsync(ctx, ex);
        }
    }

    private async Task WriteAsync(HttpContext ctx, Exception ex)
    {
        var (status, title, errors) = ex switch
        {
            ValidationException v => (400, "Validation failed",
                v.Errors.GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray())),
            NotFoundException => (404, "Not found", null),
            BusinessRuleException => (409, "Business rule violation", null),
            AiUnavailableException => (503, "Local AI is unavailable", null),
            PersonalWorkAssistant.Application.AI.AiResponseException => (502, "The local model returned an unusable answer", null),
            TimeoutException => (504, "The operation timed out", null),
            _ => (500, "An unexpected error occurred", (Dictionary<string, string[]>?)null)
        };

        if (status == 500)
            logger.LogError(ex, "Unhandled exception on {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
        else
            logger.LogWarning("{Type} on {Method} {Path}: {Message}",
                ex.GetType().Name, ctx.Request.Method, ctx.Request.Path, ex.Message);

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = status == 500 ? null : ex.Message, // don't leak internals on 500s
            Instance = ctx.Request.Path
        };
        if (errors is not null) problem.Extensions["errors"] = errors;
        problem.Extensions["traceId"] = ctx.TraceIdentifier;

        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
    }
}
