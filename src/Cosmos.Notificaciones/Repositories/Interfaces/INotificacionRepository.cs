using Cosmos.Notificaciones.DTOs;
using Cosmos.Notificaciones.Models;

namespace Cosmos.Notificaciones.Repositories.Interfaces;

public interface INotificacionRepository
{
    /// <summary>
    /// Registra la notificación. false si ya había una con el mismo IdEvento (evento repetido): la
    /// restricción UNIQUE de la base decide, así dos entregas simultáneas tampoco duplican.
    /// </summary>
    Task<bool> AgregarSiEsNuevaAsync(Notificacion n);
    /// <summary>Pendientes cuyo reintento ya venció, las más antiguas primero.</summary>
    Task<List<Notificacion>> PendientesAsync(DateTime ahora, int maximo);
    Task<Notificacion?> ObtenerAsync(int id);
    Task<(List<Notificacion> Items, int Total)> ListarAsync(FiltroNotificaciones f, Paginacion p);
    Task GuardarCambiosAsync();
}
