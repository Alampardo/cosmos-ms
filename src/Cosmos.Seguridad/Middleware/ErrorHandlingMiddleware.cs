using Cosmos.Seguridad.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Seguridad.Middleware;

public class ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (AppException ex)
        {
            await Escribir(context, ex.StatusCode, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error no controlado");
            await Escribir(context, StatusCodes.Status500InternalServerError, "Error interno del servidor.");
        }
    }

    private static Task Escribir(HttpContext context, int status, string detalle)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = status,
            Title = ReasonPhrase(status),
            Detail = detalle
        });
    }

    private static string ReasonPhrase(int status) =>
        Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(status);
}
