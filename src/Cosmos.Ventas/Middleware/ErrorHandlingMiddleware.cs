using Cosmos.Ventas.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Cosmos.Ventas.Middleware;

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
        catch (Exception ex) when (BuscarMySql(ex) is { } my)
        {
            var (status, msg) = my.ErrorCode switch
            {
                // Barrera 2 (índice único) o choque de claves únicas: alguien ganó la carrera.
                MySqlErrorCode.DuplicateKeyEntry => (409, "El asiento o el registro ya fue tomado por otra operación."),
                MySqlErrorCode.LockDeadlock => (409, "Conflicto de concurrencia con otra operación; intente de nuevo."),
                MySqlErrorCode.LockWaitTimeout => (409, "El asiento está siendo procesado por otra operación; intente de nuevo."),
                MySqlErrorCode.RowIsReferenced2 or MySqlErrorCode.RowIsReferenced => (409, "El registro está en uso."),
                _ => (500, "Error interno del servidor.")
            };
            if (status == 500) logger.LogError(ex, "Error de base de datos");
            else logger.LogInformation("Conflicto de concurrencia: {Mensaje}", my.Message);
            await Escribir(context, status, msg);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error no controlado");
            await Escribir(context, StatusCodes.Status500InternalServerError, "Error interno del servidor.");
        }
    }

    /// <summary>EF puede envolver la MySqlException en varios niveles; se recorre toda la cadena.</summary>
    private static MySqlException? BuscarMySql(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
            if (ex is MySqlException my) return my;
        return null;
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
