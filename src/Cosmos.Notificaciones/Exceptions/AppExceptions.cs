namespace Cosmos.Notificaciones.Exceptions;

/// <summary>Excepciones de negocio; ErrorHandlingMiddleware las traduce a códigos HTTP.</summary>
public abstract class AppException(string message, int statusCode) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public class BadRequestException(string message) : AppException(message, StatusCodes.Status400BadRequest);
public class NotFoundException(string message) : AppException(message, StatusCodes.Status404NotFound);
