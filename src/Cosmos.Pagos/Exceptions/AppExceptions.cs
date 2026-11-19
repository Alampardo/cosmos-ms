namespace Cosmos.Pagos.Exceptions;

/// <summary>Excepciones de negocio; ErrorHandlingMiddleware las traduce a códigos HTTP.</summary>
public abstract class AppException(string message, int statusCode) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public class NotFoundException(string message) : AppException(message, StatusCodes.Status404NotFound);
public class ConflictException(string message) : AppException(message, StatusCodes.Status409Conflict);
public class BadRequestException(string message) : AppException(message, StatusCodes.Status400BadRequest);
public class ForbiddenException(string message) : AppException(message, StatusCodes.Status403Forbidden);

/// <summary>Falla o rechazo de otro microservicio (Ventas, pasarela).</summary>
public class ServicioExternoException(string message) : AppException(message, StatusCodes.Status503ServiceUnavailable);
