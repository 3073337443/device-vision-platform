using System.Diagnostics;
using DeviceVision.Api.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DeviceVision.Api.Middleware;

/// <summary>
/// Converts unhandled exceptions into RFC 7807 ProblemDetails responses and writes a structured log entry.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            // Client disconnected; there is no one to write a response to.
            return true;
        }

        var (status, title, detail) = exception switch
        {
            AppException app => (app.StatusCode, TitleFor(app.StatusCode), app.Message),
            BadHttpRequestException bad => (bad.StatusCode, "请求无效", bad.Message),
            DbUpdateException => (StatusCodes.Status409Conflict, "数据冲突", "数据保存失败：可能存在重复的唯一字段或关联数据约束。"),
            _ => (StatusCodes.Status500InternalServerError, "服务器内部错误", "服务器处理请求时发生错误，请稍后重试或联系管理员。")
        };

        if (status >= 500)
        {
            _logger.LogError(exception, "Unhandled exception. TraceId={TraceId}", httpContext.TraceIdentifier);
        }
        else if (exception is AppException)
        {
            _logger.LogWarning(
                "Request failed with {StatusCode}: {Message}. TraceId={TraceId}",
                status, exception.Message, httpContext.TraceIdentifier);
        }
        else
        {
            _logger.LogWarning(exception, "Request failed with {StatusCode}. TraceId={TraceId}", status, httpContext.TraceIdentifier);
        }

        if (httpContext.Response.HasStarted)
        {
            return false;
        }

        httpContext.Response.StatusCode = status;
        httpContext.Response.ContentType = "application/problem+json";

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path,
            Type = $"https://httpstatuses.io/{status}"
        };
        problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }

    private static string TitleFor(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "请求无效",
        StatusCodes.Status403Forbidden => "无权访问",
        StatusCodes.Status404NotFound => "资源不存在",
        StatusCodes.Status409Conflict => "资源冲突",
        _ => "请求失败"
    };
}
