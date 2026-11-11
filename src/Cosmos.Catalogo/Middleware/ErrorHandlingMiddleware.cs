using Cosmos.Catalogo.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Cosmos.Catalogo.Middleware;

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
        // Respaldo: si una regla se escapó de la validación del servicio, la base la frena.
        catch (DbUpdateException ex) when (ex.InnerException is MySqlException my)
        {
            var (status, msg) = my.ErrorCode switch
            {
                MySqlErrorCode.RowIsReferenced2 or MySqlErrorCode.RowIsReferenced =>
                    (409, "El registro está en uso por otros datos y no puede eliminarse."),
                MySqlErrorCode.DuplicateKeyEntry => (409, "Ya existe un registro con esos datos."),
                MySqlErrorCode.NoReferencedRow2 or MySqlErrorCode.NoReferencedRow =>
                    (400, "Se hace referencia a un registro que no existe."),
                _ when my.Number == 4025 || my.Number == 3819 => (400, "Los datos no cumplen una regla del catálogo."),
                _ => (500, "Error interno del servidor.")
            };
            if (status == 500) logger.LogError(ex, "Error de base de datos");
            await Escribir(context, status, msg);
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
