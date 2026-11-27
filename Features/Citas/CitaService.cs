using System.Text.Json;
using API.Shared.Enums;

namespace API.Features.Citas;

public class CitaService
{
    private readonly CitaRepository _repository;

    public CitaService(CitaRepository repository)
    {
        _repository = repository;
    }

    public async Task<Cita> SolicitarCitaAsync(int usuarioId, SolicitarCitaDto dto)
    {
        var clienteId = await _repository.ObtenerClienteIdPorUsuarioIdAsync(usuarioId);
        if (clienteId == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de cliente válido.");

        var precioBase = await _repository.ObtenerPrecioActividadAsync(dto.ActividadId);
        if (precioBase == 0)
            throw new ArgumentException("Actividad no encontrada en el catálogo.");

        // Regla de negocio actual: Transporte fijo MVP (COP)
        int recargoTransporte = 15000;
        var recargosAdicionales = new List<RecargoAdicionalDto>();

        // Si en el futuro aplicas recargos desde el backend (ej. tarifa nocturna), los agregas aquí:
        // if (dto.FechaProgramada.Hour >= 19) recargosAdicionales.Add(new("Tarifa Nocturna", 10000));

        int totalCalculado = precioBase + recargoTransporte + recargosAdicionales.Sum(r => r.Valor);

        // Construimos el JSON oficial de auditoría (si el cliente no envió uno o para garantizar integridad)
        var desgloseOficial = new DesglosePrecioDto(
            PrecioServicio: precioBase,
            RecargoTransporte: recargoTransporte,
            RecargosAdicionales: recargosAdicionales,
            Total: totalCalculado
        );

        var opcionesJson = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        string precioServicioJson = JsonSerializer.Serialize(desgloseOficial, opcionesJson);

        var cita = new Cita
        {
            ClienteId = clienteId.Value,
            ActividadId = dto.ActividadId,
            MedioPagoId = dto.MedioPagoId,
            FechaProgramada = dto.FechaProgramada,
            DireccionServicio = dto.DireccionServicio,
            LatitudServicio = dto.LatitudServicio,
            LongitudServicio = dto.LongitudServicio,
            LatitudSolicitud = dto.LatitudSolicitud,
            LongitudSolicitud = dto.LongitudSolicitud,
            Estado = EstadoCita.Pendiente,
            PrecioServicio = precioServicioJson,
            RecargoTransporte = recargoTransporte,
            PrecioTotal = totalCalculado
        };

        await _repository.CrearAsync(cita);
        return cita;
    }
    public async Task AsignarOperadorAsync(int citaId, int usuarioId)
    {
        // 1. Traducir el UsuarioId del token al OperadorId
        var operadorId = await _repository.ObtenerOperadorIdPorUsuarioIdAsync(usuarioId);
        if (operadorId == null) throw new UnauthorizedAccessException("El usuario no tiene un perfil de operador válido.");

        var cita = await _repository.ObtenerPorIdAsync(citaId);
        if (cita == null) throw new KeyNotFoundException("Cita no encontrada");
        if (cita.Estado != EstadoCita.Pendiente) throw new InvalidOperationException("Esta cita ya no está disponible");

        cita.OperadorId = operadorId.Value;
        cita.Estado = EstadoCita.Asignada;
        
        await _repository.ActualizarAsync(cita);
    }

    public async Task FinalizarCitaAsync(int citaId, int usuarioId)
    {
        var operadorId = await _repository.ObtenerOperadorIdPorUsuarioIdAsync(usuarioId);
        if (operadorId == null) throw new UnauthorizedAccessException("El usuario no tiene un perfil de operador válido.");

        var cita = await _repository.ObtenerPorIdAsync(citaId);
        if (cita == null) throw new KeyNotFoundException("Cita no encontrada");
        
        // 2. Seguridad extrema: Solo el operador asignado puede finalizarla
        if (cita.OperadorId != operadorId.Value) 
            throw new UnauthorizedAccessException("No tienes permiso para finalizar un servicio asignado a otro operador.");

        cita.Estado = EstadoCita.Finalizada;
        
        await _repository.ActualizarAsync(cita);
    }
}