using System.Text.Json;
using API.Features.Catalogos;
using API.Shared.Enums;

namespace API.Features.Citas;

/// <summary>
/// Orquesta la cotización oficial, creación, asignación y cierre de Citas 100 % en servidor.
/// </summary>
/// <remarks>
/// Flujo: Ciclo de vida central de una Cita.
/// Reglas: Tarifas gobernadas por BD (TarifasActividadCiudad), cuadre JSON == PrecioTotal (COP), UTC servidor y control KYC.
/// </remarks>
public class CitaService
{
    private static readonly JsonSerializerOptions OpcionesJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly CitaRepository _repository;

    public CitaService(CitaRepository repository)
    {
        _repository = repository;
    }

    /// <summary>
    /// Calcula la cotización oficial de una actividad en una ciudad activa sin persistir la Cita.
    /// </summary>
    /// <remarks>
    /// Flujo: Previsualización de tarifa en App Cliente antes de confirmar.
    /// Reglas: Comparte exactamente el mismo motor de cálculo que SolicitarCitaAsync para evitar desfases.
    /// </remarks>
    public async Task<CotizacionCitaDto> CotizarCitaAsync(CotizarCitaDto dto)
    {
        var fechaProgramadaUtc = NormalizarYValidarFechaProgramadaUtc(dto.FechaProgramada);
        var (ciudad, desglose, desgloseJson) = await CalcularDesgloseOficialAsync(
            dto.ActividadId,
            fechaProgramadaUtc,
            dto.CiudadId
        );

        return new CotizacionCitaDto(
            ActividadId: dto.ActividadId,
            CiudadId: ciudad.Id,
            CiudadNombre: ciudad.Nombre,
            Moneda: desglose.Moneda,
            Items: desglose.Items,
            PrecioTotal: desglose.Total,
            DesgloseJson: desgloseJson
        );
    }

    /// <summary>
    /// Crea una nueva Cita calculando su tarifa oficial y desglose JSONB exclusivamente desde PostgreSQL.
    /// </summary>
    /// <remarks>
    /// Flujo: Solicitud de servicio desde App Cliente.
    /// Reglas: Ignora montos externos, valida actividad/ciudad/tarifa/medio de pago activos, fuerza UTC y verifica Sum(Items) == PrecioTotal.
    /// </remarks>
    public async Task<Cita> SolicitarCitaAsync(int usuarioId, SolicitarCitaDto dto)
    {
        var clienteId = await _repository.ObtenerClienteIdPorUsuarioIdAsync(usuarioId);
        if (clienteId == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de cliente válido.");

        if (dto.MedioPagoId.HasValue && !await _repository.ExisteMedioPagoActivoAsync(dto.MedioPagoId.Value))
            throw new ArgumentException("El medio de pago seleccionado no existe o está inactivo.");

        var ahoraUtc = DateTime.UtcNow;
        var fechaProgramadaUtc = NormalizarYValidarFechaProgramadaUtc(dto.FechaProgramada);

        var (ciudad, desgloseOficial, precioServicioJson) = await CalcularDesgloseOficialAsync(
            dto.ActividadId,
            fechaProgramadaUtc,
            dto.CiudadId
        );

        var cita = new Cita
        {
            ClienteId = clienteId.Value,
            ActividadId = dto.ActividadId,
            CiudadId = ciudad.Id,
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
            PrecioTotal = desgloseOficial.Total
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

    private static DateTime NormalizarYValidarFechaProgramadaUtc(DateTime fechaProgramada)
    {
        var ahoraUtc = DateTime.UtcNow;
        var fechaUtc = fechaProgramada.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(fechaProgramada, DateTimeKind.Utc)
            : fechaProgramada.ToUniversalTime();

        if (fechaUtc < ahoraUtc.AddMinutes(-1))
            throw new ArgumentException("La fecha programada no puede estar en el pasado.");

        return fechaUtc;
    }

    private async Task<(Ciudad Ciudad, DesglosePrecioDto Desglose, string Json)> CalcularDesgloseOficialAsync(
        int actividadId,
        DateTime fechaProgramadaUtc,
        int? ciudadIdSolicitada)
    {
        var actividad = await _repository.ObtenerActividadActivaAsync(actividadId);
        if (actividad == null)
            throw new ArgumentException("Actividad no encontrada o inactiva en el catálogo.");

        Ciudad? ciudad;
        if (ciudadIdSolicitada.HasValue)
        {
            ciudad = await _repository.ObtenerCiudadActivaPorIdAsync(ciudadIdSolicitada.Value);
            if (ciudad == null)
                throw new ArgumentException("La ciudad seleccionada no existe o no tiene cobertura activa.");
        }
        else
        {
            var ciudadesActivas = await _repository.ObtenerCiudadesActivasAsync();
            if (ciudadesActivas.Count != 1)
                throw new ArgumentException("Debes seleccionar una ciudad con cobertura activa.");
            ciudad = ciudadesActivas[0];
        }

        var tarifa = await _repository.ObtenerTarifaActivaAsync(actividad.Id, ciudad.Id);
        if (tarifa == null)
            throw new ArgumentException($"La actividad '{actividad.Nombre}' no tiene tarifa habilitada en {ciudad.Nombre}.");

        var items = new List<ItemTarifaDto>
        {
            new("TARIFA_BASE", actividad.Nombre, tarifa.PrecioBase)
        };

        var recargosConfigurados = JsonSerializer.Deserialize<List<ItemTarifaDto>>(tarifa.RecargosJson, OpcionesJson) ?? [];
        foreach (var recargo in recargosConfigurados)
        {
            if (recargo.Valor != 0)
            {
                items.Add(new ItemTarifaDto(
                    string.IsNullOrWhiteSpace(recargo.Codigo) ? "RECARGO" : recargo.Codigo.Trim().ToUpperInvariant(),
                    string.IsNullOrWhiteSpace(recargo.Concepto) ? "Recargo operativo" : recargo.Concepto.Trim(),
                    recargo.Valor
                ));
            }
        }

        // Reservado para reglas horarias/festivas dinámicas desde BD en futuras iteraciones usando fechaProgramadaUtc
        _ = fechaProgramadaUtc;

        int totalCalculado = items.Sum(i => i.Valor);
        string moneda = string.IsNullOrWhiteSpace(ciudad.Pais.Moneda) ? "COP" : ciudad.Pais.Moneda;

        // Invariante financiera crítica: el desglose JSON debe cuadrar exactamente con PrecioTotal
        var desgloseOficial = new DesglosePrecioDto(moneda, items, totalCalculado);
        if (desgloseOficial.Items.Sum(i => i.Valor) != desgloseOficial.Total || desgloseOficial.Total <= 0)
            throw new InvalidOperationException("Inconsistencia interna en el cálculo del desglose financiero.");

        string json = JsonSerializer.Serialize(desgloseOficial, OpcionesJson);
        return (ciudad, desgloseOficial, json);
    }
}