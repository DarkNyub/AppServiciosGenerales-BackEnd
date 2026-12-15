using System.Text.Json;
using API.Shared.Enums;

namespace API.Features.Citas;

/// <summary>
/// Orquesta la creación, cálculo financiero oficial, asignación y cierre de Citas.
/// </summary>
/// <remarks>
/// Flujo: Ciclo de vida central de una Cita.
/// Reglas: Cálculo 100 % en servidor, cuadre exacto JSON == PrecioTotal (COP), timestamps UTC y control KYC.
/// </remarks>
public class CitaService
{
    private static readonly JsonSerializerOptions OpcionesJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly CitaRepository _repository;
    private readonly IConfiguration _configuration;

    public CitaService(CitaRepository repository, IConfiguration configuration)
    {
        _repository = repository;
        _configuration = configuration;
    }

    /// <summary>
    /// Crea una nueva Cita calculando su tarifa oficial y desglose JSONB exclusivamente en servidor.
    /// </summary>
    /// <remarks>
    /// Flujo: Solicitud de servicio desde App Cliente.
    /// Reglas: Ignora montos externos, valida actividad/medio de pago activos, fuerza UTC y verifica Sum(Items) == PrecioTotal.
    /// </remarks>
    public async Task<Cita> SolicitarCitaAsync(int usuarioId, SolicitarCitaDto dto)
    {
        var clienteId = await _repository.ObtenerClienteIdPorUsuarioIdAsync(usuarioId);
        if (clienteId == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de cliente válido.");

        var actividad = await _repository.ObtenerActividadActivaAsync(dto.ActividadId);
        if (actividad == null)
            throw new ArgumentException("Actividad no encontrada o inactiva en el catálogo.");

        if (dto.MedioPagoId.HasValue && !await _repository.ExisteMedioPagoActivoAsync(dto.MedioPagoId.Value))
            throw new ArgumentException("El medio de pago seleccionado no existe o está inactivo.");

        var ahoraUtc = DateTime.UtcNow;
        var fechaProgramadaUtc = dto.FechaProgramada.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(dto.FechaProgramada, DateTimeKind.Utc)
            : dto.FechaProgramada.ToUniversalTime();

        if (fechaProgramadaUtc < ahoraUtc.AddMinutes(-1))
            throw new ArgumentException("La fecha programada no puede estar en el pasado.");

        // Valor temporal parametrizado por configuración hasta migrar a tarifas por ciudad en Fase 2
        int recargoMovilidad = _configuration.GetValue<int?>("Tarifas:RecargoMovilidadDefault") ?? 15000;

        var items = new List<ItemTarifaDto>
        {
            new("TARIFA_BASE", actividad.Nombre, actividad.PrecioBase)
        };

        if (recargoMovilidad > 0)
            items.Add(new("RECARGO_MOVILIDAD", "Recargo de movilidad", recargoMovilidad));

        int totalCalculado = items.Sum(i => i.Valor);

        // Invariante financiera crítica: el desglose JSON debe cuadrar exactamente con PrecioTotal
        var desgloseOficial = new DesglosePrecioDto("COP", items, totalCalculado);
        if (desgloseOficial.Items.Sum(i => i.Valor) != desgloseOficial.Total)
            throw new InvalidOperationException("Inconsistencia interna en el cálculo del desglose financiero.");

        string precioServicioJson = JsonSerializer.Serialize(desgloseOficial, OpcionesJson);

        var cita = new Cita
        {
            ClienteId = clienteId.Value,
            ActividadId = dto.ActividadId,
            MedioPagoId = dto.MedioPagoId,
            FechaSolicitud = ahoraUtc,
            FechaProgramada = fechaProgramadaUtc,
            DireccionServicio = dto.DireccionServicio.Trim(),
            LatitudServicio = dto.LatitudServicio,
            LongitudServicio = dto.LongitudServicio,
            LatitudSolicitud = dto.LatitudSolicitud,
            LongitudSolicitud = dto.LongitudSolicitud,
            Estado = EstadoCita.Pendiente,
            PrecioServicio = precioServicioJson,
            PrecioTotal = totalCalculado
        };

        await _repository.CrearAsync(cita);
        return cita;
    }

    /// <summary>
    /// Asigna un operador habilitado a una Cita pendiente validando sus checks KYC y actividades.
    /// </summary>
    /// <remarks>
    /// Flujo: Aceptación de oferta desde App Prestador (se fortalecerá con bloqueo atómico en Fase 3).
    /// Reglas: Bloquea operadores sin KYC/cuenta aprobados o sin la Actividad vinculada en OperadorActividades.
    /// </remarks>
    public async Task AsignarOperadorAsync(int citaId, int usuarioId)
    {
        var operador = await _repository.ObtenerOperadorConActividadesPorUsuarioIdAsync(usuarioId);
        if (operador == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de operador válido.");

        if (!operador.PuedeOperar)
            throw new InvalidOperationException("Tu cuenta aún tiene validaciones KYC o bancarias pendientes.");

        var cita = await _repository.ObtenerPorIdAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (cita.Estado != EstadoCita.Pendiente)
            throw new InvalidOperationException("Esta cita ya no está disponible.");

        bool tieneActividad = operador.OperadorActividades
            .Any(oa => oa.ActividadId == cita.ActividadId && oa.Activo);
        if (!tieneActividad)
            throw new InvalidOperationException("No estás habilitado para prestar esta actividad.");

        cita.OperadorId = operador.Id;
        cita.Estado = EstadoCita.Asignada;

        await _repository.ActualizarAsync(cita);
    }

    /// <summary>
    /// Marca la Cita como finalizada únicamente si la solicita el operador asignado.
    /// </summary>
    public async Task FinalizarCitaAsync(int citaId, int usuarioId)
    {
        var operador = await _repository.ObtenerOperadorConActividadesPorUsuarioIdAsync(usuarioId);
        if (operador == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de operador válido.");

        var cita = await _repository.ObtenerPorIdAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (cita.OperadorId != operador.Id)
            throw new UnauthorizedAccessException("No tienes permiso para finalizar un servicio asignado a otro operador.");

        cita.Estado = EstadoCita.Finalizada;
        await _repository.ActualizarAsync(cita);
    }
}