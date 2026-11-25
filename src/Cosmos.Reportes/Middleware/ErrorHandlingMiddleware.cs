using Cosmos.Reportes.Exceptions;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace Cosmos.Reportes.Middleware;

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
        catch (Exception ex) when (ex is MongoException or TimeoutException)
        {
            logger.LogError(ex, "MongoDB no disponible");
            await Escribir(context, StatusCodes.Status503ServiceUnavailable, "La base de reportes no está disponible en este momento.");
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
            Title = Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(status),
            Detail = detalle
        });
    }
}
