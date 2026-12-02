namespace Cosmos.Seguridad.Exceptions;

/// <summary>Excepciones de negocio; ErrorHandlingMiddleware las traduce a códigos HTTP.</summary>
public abstract class AppException(string message, int statusCode) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public class NotFoundException(string message) : AppException(message, StatusCodes.Status404NotFound);
public class ConflictException(string message) : AppException(message, StatusCodes.Status409Conflict);
public class BadRequestException(string message) : AppException(message, StatusCodes.Status400BadRequest);
public class UnauthorizedException(string message) : AppException(message, StatusCodes.Status401Unauthorized);
/// <summary>423: la cuenta está bloqueada por intentos fallidos.</summary>
public class CuentaBloqueadaException(string message) : AppException(message, StatusCodes.Status423Locked);
