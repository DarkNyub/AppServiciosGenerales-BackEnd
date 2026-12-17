using System.Globalization;
using System.Text.Json;
using API.Features.Catalogos;
using API.Shared.Enums;

namespace API.Features.Citas;

/// <summary>
/// Orquesta la cotización oficial, creación (única o recurrente), matching geográfico atómico, seguimiento, respuestas Ley 1581, cancelación y cierre de Citas.
/// </summary>
/// <remarks>
/// Flujo: Ciclo de vida central de una Cita.
/// Reglas: Tarifas y umbrales 100 % desde BD (cero hardcode), bloqueo atómico en asignación, JSON == PrecioTotal, UTC y aislamiento Ley 1581.
/// </remarks>
public class CitaService
{
    private const string ClaveHorasAnticipacionMinima = "HORAS_ANTICIPACION_MINIMA";
    private const string ClaveMaximoDiasRecurrencia = "MAXIMO_DIAS_RECURRENCIA";
    private const string ClaveMaximoDiasProgramacion = "MAXIMO_DIAS_PROGRAMACION";
    private const string ClaveMaximoLongitudTextoCampo = "MAXIMO_LONGITUD_TEXTO_CAMPO";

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
    public async Task<CotizacionCitaDto> CotizarCitaAsync(CotizarCitaDto dto)
    {
        var parametros = await _repository.ObtenerParametrosActivosPorClavesAsync(
        [
            ClaveHorasAnticipacionMinima,
            ClaveMaximoDiasProgramacion
        ]);
        int horasAnticipacionMinima = ObtenerEnteroObligatorio(parametros, ClaveHorasAnticipacionMinima);
        int maximoDiasProgramacion = ObtenerEnteroObligatorio(parametros, ClaveMaximoDiasProgramacion);

        var fechaProgramadaUtc = NormalizarYValidarFechaProgramadaUtc(
            dto.FechaProgramada,
            horasAnticipacionMinima,
            maximoDiasProgramacion
        );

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
    /// Crea una Cita única o una serie recurrente validando umbrales en BD, campos dinámicos y Ley 1581.
    /// </summary>
    public async Task<List<Cita>> SolicitarCitaAsync(int usuarioId, SolicitarCitaDto dto)
    {
        var clienteId = await _repository.ObtenerClienteIdPorUsuarioIdAsync(usuarioId);
        if (clienteId == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de cliente válido.");

        if (dto.MedioPagoId.HasValue && !await _repository.ExisteMedioPagoActivoAsync(dto.MedioPagoId.Value))
            throw new ArgumentException("El medio de pago seleccionado no existe o está inactivo.");

        var parametros = await _repository.ObtenerParametrosActivosPorClavesAsync(
        [
            ClaveHorasAnticipacionMinima,
            ClaveMaximoDiasRecurrencia,
            ClaveMaximoDiasProgramacion,
            ClaveMaximoLongitudTextoCampo
        ]);
        int horasAnticipacionMinima = ObtenerEnteroObligatorio(parametros, ClaveHorasAnticipacionMinima);
        int maximoDiasRecurrencia = ObtenerEnteroObligatorio(parametros, ClaveMaximoDiasRecurrencia);
        int maximoDiasProgramacion = ObtenerEnteroObligatorio(parametros, ClaveMaximoDiasProgramacion);
        int maximoLongitudTextoCampo = ObtenerEnteroObligatorio(parametros, ClaveMaximoLongitudTextoCampo);

        var ahoraUtc = DateTime.UtcNow;
        var fechasOrdenadasUtc = ConstruirYValidarFechasRecurrenciaUtc(
            dto.FechaProgramada,
            dto.FechasAdicionales,
            horasAnticipacionMinima,
            maximoDiasProgramacion,
            maximoDiasRecurrencia
        );

        var camposSolicitud = await _repository.ObtenerCamposActivosPorActividadYEtapaAsync(
            dto.ActividadId,
            EtapaFormulario.Solicitud
        );

        bool tieneCamposSensibles = camposSolicitud.Any(c => c.EsDatoSensible);
        if (tieneCamposSensibles && !dto.AceptaTratamientoDatosSensibles)
            throw new ArgumentException("Esta actividad captura datos sensibles y requiere aceptar la autorización de tratamiento de datos (Ley 1581).");

        var respuestasValidadas = ValidarYConstruirRespuestas(
            camposSolicitud,
            dto.RespuestasCampos,
            maximoLongitudTextoCampo
        );
        DateTime? fechaAceptacionLey1581Utc = (tieneCamposSensibles || dto.AceptaTratamientoDatosSensibles)
            ? ahoraUtc
            : null;

        Guid? grupoRecurrenciaId = fechasOrdenadasUtc.Count > 1 ? Guid.NewGuid() : null;
        var citasACrear = new List<Cita>(fechasOrdenadasUtc.Count);

        for (int i = 0; i < fechasOrdenadasUtc.Count; i++)
        {
            var fechaSesionUtc = fechasOrdenadasUtc[i];
            var (ciudad, desgloseOficial, precioServicioJson) = await CalcularDesgloseOficialAsync(
                dto.ActividadId,
                fechaSesionUtc,
                dto.CiudadId
            );

            var cita = new Cita
            {
                ClienteId = clienteId.Value,
                ActividadId = dto.ActividadId,
                CiudadId = ciudad.Id,
                MedioPagoId = dto.MedioPagoId,
                FechaSolicitud = ahoraUtc,
                FechaProgramada = fechaSesionUtc,
                Estado = EstadoCita.Pendiente,
                GrupoRecurrenciaId = grupoRecurrenciaId,
                IndiceRecurrencia = grupoRecurrenciaId.HasValue ? i + 1 : null,
                FechaAceptacionLey1581Utc = fechaAceptacionLey1581Utc,
                DireccionServicio = dto.DireccionServicio.Trim(),
                LatitudServicio = dto.LatitudServicio,
                LongitudServicio = dto.LongitudServicio,
                LatitudSolicitud = dto.LatitudSolicitud,
                LongitudSolicitud = dto.LongitudSolicitud,
                PrecioServicio = precioServicioJson,
                PrecioTotal = desgloseOficial.Total,
                RespuestasCampos = respuestasValidadas.Select(r => new CitaRespuestaCampo
                {
                    CampoActividadId = r.CampoActividadId,
                    Valor = r.Valor,
                    EsDatoSensible = r.EsDatoSensible,
                    FechaRegistroUtc = ahoraUtc
                }).ToList()
            };

            citasACrear.Add(cita);
        }

        await _repository.CrearMultiplesAsync(citasACrear);
        return citasACrear;
    }

    /// <summary>
    /// Lista las Citas pendientes elegibles para el operador autenticado según KYC, ciudad, actividades, movilidad y radio GPS.
    /// </summary>
    /// <remarks>
    /// Flujo: Bandeja "Ofertas disponibles" en App Prestador.
    /// Reglas: Exige KYC aprobado, Disponible=true y GPS activo; filtra con Haversine <= RadioCoberturaKm y omite dirección exacta/Ley 1581.
    /// </remarks>
    public async Task<List<CitaDisponibleDto>> ObtenerCitasDisponiblesOperadorAsync(int usuarioId)
    {
        var operador = await _repository.ObtenerOperadorParaMatchingPorUsuarioIdAsync(usuarioId);
        if (operador == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de operador válido.");

        if (!operador.PuedeOperar)
            throw new InvalidOperationException("Tu cuenta aún tiene validaciones KYC o bancarias pendientes.");

        if (!operador.Disponible)
            throw new InvalidOperationException("Activa tu disponibilidad para consultar ofertas en tu zona.");

        if (!operador.CiudadId.HasValue || !operador.LatitudActual.HasValue || !operador.LongitudActual.HasValue)
            throw new InvalidOperationException("Actualiza tu ubicación GPS y ciudad activa antes de consultar ofertas.");

        var actividadIds = operador.OperadorActividades
            .Where(oa => oa.Activo)
            .Select(oa => oa.ActividadId)
            .Distinct()
            .ToList();

        if (actividadIds.Count == 0)
            return [];

        var candidatas = await _repository.ObtenerCitasPendientesElegiblesAsync(
            operador.CiudadId.Value,
            actividadIds,
            operador.MedioTransporte.PermiteEquipoPesado
        );

        var resultado = new List<CitaDisponibleDto>();
        foreach (var cita in candidatas)
        {
            double distanciaKm = CalcularDistanciaKm(
                operador.LatitudActual.Value,
                operador.LongitudActual.Value,
                cita.LatitudServicio,
                cita.LongitudServicio
            );

            if (distanciaKm <= operador.RadioCoberturaKm)
            {
                string moneda = string.IsNullOrWhiteSpace(cita.Ciudad?.Pais?.Moneda)
                    ? "COP"
                    : cita.Ciudad.Pais.Moneda;

                resultado.Add(new CitaDisponibleDto(
                    CitaId: cita.Id,
                    ActividadId: cita.ActividadId,
                    ActividadNombre: cita.Actividad.Nombre,
                    RequiereEquipo: cita.Actividad.RequiereEquipo,
                    CiudadNombre: cita.Ciudad?.Nombre ?? string.Empty,
                    FechaProgramadaUtc: cita.FechaProgramada,
                    DistanciaKm: distanciaKm,
                    PrecioTotal: cita.PrecioTotal,
                    Moneda: moneda,
                    EsRecurrente: cita.GrupoRecurrenciaId.HasValue
                ));
            }
        }

        return resultado
            .OrderBy(c => c.DistanciaKm)
            .ThenBy(c => c.FechaProgramadaUtc)
            .ToList();
    }

    /// <summary>
    /// Devuelve el listado de Citas propias del Cliente o asignadas al Operador autenticado.
    /// </summary>
    public async Task<List<CitaResumenDto>> ObtenerMisCitasAsync(int usuarioId, string rol)
    {
        if (string.Equals(rol, nameof(RolUsuario.Cliente), StringComparison.OrdinalIgnoreCase))
        {
            var clienteId = await _repository.ObtenerClienteIdPorUsuarioIdAsync(usuarioId);
            if (clienteId == null)
                throw new UnauthorizedAccessException("El usuario no tiene un perfil de cliente válido.");

            var citas = await _repository.ObtenerCitasPorClienteIdAsync(clienteId.Value);
            return citas.Select(MapearResumen).ToList();
        }

        if (string.Equals(rol, nameof(RolUsuario.Operador), StringComparison.OrdinalIgnoreCase))
        {
            var operador = await _repository.ObtenerOperadorParaMatchingPorUsuarioIdAsync(usuarioId);
            if (operador == null)
                throw new UnauthorizedAccessException("El usuario no tiene un perfil de operador válido.");

            var citas = await _repository.ObtenerCitasPorOperadorIdAsync(operador.Id);
            return citas.Select(MapearResumen).ToList();
        }

        throw new UnauthorizedAccessException("Rol no autorizado para consultar mis citas.");
    }

    /// <summary>
    /// Retorna el estado y detalle operativo actual de una Cita validando titularidad (Anti-IDOR).
    /// </summary>
    public async Task<CitaResumenDto> ObtenerDetalleCitaAsync(int citaId, int usuarioId, string rol)
    {
        var cita = await _repository.ObtenerDetallePorIdAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (string.Equals(rol, nameof(RolUsuario.Administrador), StringComparison.OrdinalIgnoreCase))
        {
            return MapearResumen(cita);
        }

        if (string.Equals(rol, nameof(RolUsuario.Cliente), StringComparison.OrdinalIgnoreCase))
        {
            var clienteId = await _repository.ObtenerClienteIdPorUsuarioIdAsync(usuarioId);
            if (clienteId == null || cita.ClienteId != clienteId.Value)
                throw new UnauthorizedAccessException("No tienes permiso para consultar esta cita.");
            return MapearResumen(cita);
        }

        if (string.Equals(rol, nameof(RolUsuario.Operador), StringComparison.OrdinalIgnoreCase))
        {
            var operador = await _repository.ObtenerOperadorParaMatchingPorUsuarioIdAsync(usuarioId);
            if (operador == null || cita.OperadorId != operador.Id)
                throw new UnauthorizedAccessException("Solo el operador asignado puede consultar el detalle completo de esta cita.");
            return MapearResumen(cita);
        }

        throw new UnauthorizedAccessException("Rol no autorizado.");
    }

    /// <summary>
    /// Retorna las respuestas de formulario de una Cita aplicando aislamiento estricto bajo Ley 1581 (Anti-IDOR).
    /// </summary>
    public async Task<List<CitaRespuestaCampoDto>> ObtenerRespuestasCitaAsync(int citaId, int usuarioId, string rol)
    {
        var cita = await _repository.ObtenerConRespuestasPorIdAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (string.Equals(rol, nameof(RolUsuario.Administrador), StringComparison.OrdinalIgnoreCase))
        {
            // Acceso autorizado por rol administrativo
        }
        else if (string.Equals(rol, nameof(RolUsuario.Cliente), StringComparison.OrdinalIgnoreCase))
        {
            var clienteId = await _repository.ObtenerClienteIdPorUsuarioIdAsync(usuarioId);
            if (clienteId == null || cita.ClienteId != clienteId.Value)
                throw new UnauthorizedAccessException("No tienes permiso para consultar los datos de esta cita.");
        }
        else if (string.Equals(rol, nameof(RolUsuario.Operador), StringComparison.OrdinalIgnoreCase))
        {
            var operador = await _repository.ObtenerOperadorParaMatchingPorUsuarioIdAsync(usuarioId);
            bool esAsignadoActivo =
                operador != null &&
                cita.OperadorId == operador.Id &&
                (cita.Estado == EstadoCita.Asignada || cita.Estado == EstadoCita.EnCamino);

            if (!esAsignadoActivo)
                throw new UnauthorizedAccessException("Solo el operador asignado a una cita activa puede consultar sus respuestas.");
        }
        else
        {
            throw new UnauthorizedAccessException("Rol no autorizado para consultar respuestas de cita.");
        }

        return cita.RespuestasCampos
            .OrderBy(r => r.CampoActividad.Etapa)
            .ThenBy(r => r.CampoActividad.Orden)
            .ThenBy(r => r.Id)
            .Select(r => new CitaRespuestaCampoDto(
                r.CampoActividadId,
                r.CampoActividad.Etapa,
                r.CampoActividad.Clave,
                r.CampoActividad.Etiqueta,
                r.CampoActividad.TipoDato,
                r.Valor,
                r.EsDatoSensible,
                r.FechaRegistroUtc
            ))
            .ToList();
    }

    /// <summary>
    /// Cancela una cita puntual del cliente o también las citas subsecuentes del mismo grupo recurrente.
    /// </summary>
    public async Task<List<int>> CancelarCitaClienteAsync(int citaId, int usuarioId, bool cancelarSubsecuentes)
    {
        var clienteId = await _repository.ObtenerClienteIdPorUsuarioIdAsync(usuarioId);
        if (clienteId == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de cliente válido.");

        var cita = await _repository.ObtenerPorIdAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (cita.ClienteId != clienteId.Value)
            throw new UnauthorizedAccessException("No tienes permiso para cancelar una cita que no te pertenece.");

        if (cita.Estado != EstadoCita.Pendiente && cita.Estado != EstadoCita.Asignada)
            throw new InvalidOperationException("Solo puedes cancelar citas que estén pendientes o asignadas.");

        if (cancelarSubsecuentes && cita.GrupoRecurrenciaId.HasValue)
        {
            var citasGrupo = await _repository.ObtenerSubsecuentesCancelablesAsync(
                cita.GrupoRecurrenciaId.Value,
                clienteId.Value,
                cita.FechaProgramada
            );

            foreach (var item in citasGrupo)
                item.Estado = EstadoCita.Cancelada;

            await _repository.GuardarCambiosAsync();
            return citasGrupo.Select(c => c.Id).ToList();
        }

        cita.Estado = EstadoCita.Cancelada;
        await _repository.ActualizarAsync(cita);
        return [cita.Id];
    }

    /// <summary>
    /// Asigna un operador habilitado a una Cita pendiente mediante bloqueo atómico en PostgreSQL.
    /// </summary>
    /// <remarks>
    /// Flujo: Aceptación de oferta desde App Prestador.
    /// Reglas: Valida KYC, Disponible=true, ciudad, movilidad, actividad y ejecuta ExecuteUpdateAsync condicional contra concurrencia.
    /// </remarks>
    public async Task AsignarOperadorAsync(int citaId, int usuarioId)
    {
        var operador = await _repository.ObtenerOperadorParaMatchingPorUsuarioIdAsync(usuarioId);
        if (operador == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de operador válido.");

        if (!operador.PuedeOperar)
            throw new InvalidOperationException("Tu cuenta aún tiene validaciones KYC o bancarias pendientes.");

        if (!operador.Disponible)
            throw new InvalidOperationException("Debes estar conectado (disponible) para aceptar una cita.");

        var cita = await _repository.ObtenerConActividadPorIdAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (cita.Estado != EstadoCita.Pendiente || cita.OperadorId != null)
            throw new InvalidOperationException("Esta cita ya no está disponible.");

        if (cita.CiudadId.HasValue && operador.CiudadId != cita.CiudadId)
            throw new InvalidOperationException("Esta cita corresponde a una ciudad distinta a tu zona de operación.");

        bool tieneActividad = operador.OperadorActividades
            .Any(oa => oa.ActividadId == cita.ActividadId && oa.Activo);
        if (!tieneActividad)
            throw new InvalidOperationException("No estás habilitado para prestar esta actividad.");

        if (cita.Actividad.RequiereEquipo && !operador.MedioTransporte.PermiteEquipoPesado)
            throw new InvalidOperationException("Tu medio de transporte no está habilitado para servicios que requieren equipo.");

        // Bloqueo atómico en BD: garantiza que solo un operador pueda ganar la cita bajo concurrencia simultánea
        int filasAfectadas = await _repository.AsignarOperadorAtomicamenteAsync(citaId, operador.Id);
        if (filasAfectadas == 0)
            throw new InvalidOperationException("Esta cita ya fue tomada por otro operador o dejó de estar disponible.");
    }

    /// <summary>
    /// Cambia el estado de una Cita asignada a EnCamino cuando el operador inicia su desplazamiento.
    /// </summary>
    public async Task MarcarEnCaminoAsync(int citaId, int usuarioId)
    {
        var operador = await _repository.ObtenerOperadorParaMatchingPorUsuarioIdAsync(usuarioId);
        if (operador == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de operador válido.");

        var cita = await _repository.ObtenerPorIdAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (cita.OperadorId != operador.Id)
            throw new UnauthorizedAccessException("No tienes permiso para actualizar una cita asignada a otro operador.");

        if (cita.Estado != EstadoCita.Asignada)
            throw new InvalidOperationException("Solo puedes iniciar traslado sobre una cita en estado Asignada.");

        cita.Estado = EstadoCita.EnCamino;
        await _repository.ActualizarAsync(cita);
    }

    /// <summary>
    /// Marca la Cita como finalizada únicamente si la solicita el operador asignado en estado operativo válido.
    /// </summary>
    public async Task FinalizarCitaAsync(int citaId, int usuarioId)
    {
        var operador = await _repository.ObtenerOperadorParaMatchingPorUsuarioIdAsync(usuarioId);
        if (operador == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de operador válido.");

        var cita = await _repository.ObtenerPorIdAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (cita.OperadorId != operador.Id)
            throw new UnauthorizedAccessException("No tienes permiso para finalizar un servicio asignado a otro operador.");

        if (cita.Estado != EstadoCita.Asignada && cita.Estado != EstadoCita.EnCamino)
            throw new InvalidOperationException("Solo puedes finalizar una cita que esté asignada o en camino.");

        cita.Estado = EstadoCita.Finalizada;
        await _repository.ActualizarAsync(cita);
    }

    private static CitaResumenDto MapearResumen(Cita cita) => new(
        CitaId: cita.Id,
        EstadoId: (int)cita.Estado,
        Estado: cita.Estado.ToString(),
        ActividadId: cita.ActividadId,
        ActividadNombre: cita.Actividad.Nombre,
        CiudadNombre: cita.Ciudad?.Nombre ?? string.Empty,
        FechaSolicitudUtc: cita.FechaSolicitud,
        FechaProgramadaUtc: cita.FechaProgramada,
        DireccionServicio: cita.DireccionServicio,
        LatitudServicio: cita.LatitudServicio,
        LongitudServicio: cita.LongitudServicio,
        PrecioTotal: cita.PrecioTotal,
        DesgloseJson: cita.PrecioServicio,
        MedioPagoNombre: cita.MedioPago?.Nombre,
        GrupoRecurrenciaId: cita.GrupoRecurrenciaId,
        IndiceRecurrencia: cita.IndiceRecurrencia,
        OperadorId: cita.OperadorId,
        OperadorNombre: cita.Operador?.Usuario.NombreCompleto,
        OperadorTelefono: cita.Operador?.Usuario.Telefono,
        ClienteNombre: cita.Cliente.Usuario.NombreCompleto,
        ClienteTelefono: cita.Cliente.Usuario.Telefono
    );

    private static double CalcularDistanciaKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double radioTierraKm = 6371.0;
        double dLat = (lat2 - lat1) * Math.PI / 180.0;
        double dLon = (lon2 - lon1) * Math.PI / 180.0;
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                   Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return Math.Round(radioTierraKm * c, 2);
    }

    private static int ObtenerEnteroObligatorio(Dictionary<string, string> parametros, string clave)
    {
        if (!parametros.TryGetValue(clave, out var raw) ||
            !int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int valor))
        {
            throw new InvalidOperationException($"El parámetro del sistema '{clave}' no está configurado correctamente en base de datos.");
        }

        return valor;
    }

    private static DateTime NormalizarYValidarFechaProgramadaUtc(
        DateTime fechaProgramada,
        int horasAnticipacionMinima,
        int maximoDiasProgramacion)
    {
        var ahoraUtc = DateTime.UtcNow;
        var fechaUtc = fechaProgramada.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(fechaProgramada, DateTimeKind.Utc)
            : fechaProgramada.ToUniversalTime();

        var minimoUtc = ahoraUtc.AddHours(horasAnticipacionMinima).AddMinutes(-1);
        if (fechaUtc < minimoUtc)
            throw new ArgumentException($"La fecha programada debe tener al menos {horasAnticipacionMinima} hora(s) de anticipación.");

        var maximoUtc = ahoraUtc.AddDays(maximoDiasProgramacion).AddMinutes(5);
        if (fechaUtc > maximoUtc)
            throw new ArgumentException($"La fecha programada no puede superar los {maximoDiasProgramacion} días a partir de hoy.");

        return fechaUtc;
    }

    private static List<DateTime> ConstruirYValidarFechasRecurrenciaUtc(
        DateTime fechaPrincipal,
        List<DateTime>? fechasAdicionales,
        int horasAnticipacionMinima,
        int maximoDiasProgramacion,
        int maximoDiasRecurrencia)
    {
        var lista = new List<DateTime>
        {
            NormalizarYValidarFechaProgramadaUtc(fechaPrincipal, horasAnticipacionMinima, maximoDiasProgramacion)
        };

        if (fechasAdicionales != null && fechasAdicionales.Count > 0)
        {
            foreach (var fecha in fechasAdicionales)
            {
                lista.Add(NormalizarYValidarFechaProgramadaUtc(fecha, horasAnticipacionMinima, maximoDiasProgramacion));
            }
        }

        var ordenadas = lista.OrderBy(f => f).ToList();

        if (ordenadas.Distinct().Count() != ordenadas.Count)
            throw new ArgumentException("No se permiten fechas repetidas dentro de una solicitud recurrente.");

        if (ordenadas.Count > 1)
        {
            var span = ordenadas[^1] - ordenadas[0];
            if (span > TimeSpan.FromDays(maximoDiasRecurrencia))
                throw new ArgumentException($"La recurrencia no puede superar un máximo de {maximoDiasRecurrencia} días.");
        }

        return ordenadas;
    }

    private static List<(int CampoActividadId, string Valor, bool EsDatoSensible)> ValidarYConstruirRespuestas(
        List<CampoActividad> camposActivos,
        List<RespuestaCampoInputDto>? respuestasRecibidas,
        int maximoLongitudTextoCampo)
    {
        var recibidas = respuestasRecibidas ?? [];
        var mapaCampos = camposActivos.ToDictionary(c => c.Id);
        var mapaRecibidas = new Dictionary<int, string>();

        foreach (var item in recibidas)
        {
            if (!mapaCampos.ContainsKey(item.CampoActividadId))
                throw new ArgumentException($"El campo configurable Id={item.CampoActividadId} no corresponde a esta actividad o está inactivo.");

            if (!mapaRecibidas.TryAdd(item.CampoActividadId, item.Valor?.Trim() ?? string.Empty))
                throw new ArgumentException($"Se enviaron respuestas duplicadas para el campo Id={item.CampoActividadId}.");
        }

        var resultado = new List<(int CampoActividadId, string Valor, bool EsDatoSensible)>();

        foreach (var campo in camposActivos)
        {
            mapaRecibidas.TryGetValue(campo.Id, out var valor);
            valor ??= string.Empty;

            if (campo.Requerido && string.IsNullOrWhiteSpace(valor))
                throw new ArgumentException($"El campo '{campo.Etiqueta}' es obligatorio.");

            if (string.IsNullOrWhiteSpace(valor))
                continue;

            ValidarTipoValorCampo(campo, valor, maximoLongitudTextoCampo);
            resultado.Add((campo.Id, valor, campo.EsDatoSensible));
        }

        return resultado;
    }

    private static void ValidarTipoValorCampo(CampoActividad campo, string valor, int maximoLongitudTextoCampo)
    {
        if (valor.Length > maximoLongitudTextoCampo)
            throw new ArgumentException($"El campo '{campo.Etiqueta}' excede la longitud máxima permitida ({maximoLongitudTextoCampo} caracteres).");

        switch (campo.TipoDato.ToUpperInvariant())
        {
            case "NUMERO":
                if (!decimal.TryParse(valor, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
                    throw new ArgumentException($"El campo '{campo.Etiqueta}' requiere un valor numérico válido.");
                break;

            case "BOOLEANO":
                if (!string.Equals(valor, "true", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(valor, "false", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException($"El campo '{campo.Etiqueta}' requiere un valor booleano (true/false).");
                break;

            case "FECHA":
                if (!DateTime.TryParse(valor, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
                    throw new ArgumentException($"El campo '{campo.Etiqueta}' requiere una fecha válida.");
                break;

            case "SELECCION":
                var opciones = string.IsNullOrWhiteSpace(campo.OpcionesJson)
                    ? []
                    : JsonSerializer.Deserialize<List<string>>(campo.OpcionesJson) ?? [];
                if (!opciones.Any(o => string.Equals(o, valor, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException($"El valor enviado para '{campo.Etiqueta}' no está dentro de las opciones permitidas.");
                break;
        }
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

        _ = fechaProgramadaUtc;

        int totalCalculado = items.Sum(i => i.Valor);
        string moneda = string.IsNullOrWhiteSpace(ciudad.Pais.Moneda) ? "COP" : ciudad.Pais.Moneda;

        var desgloseOficial = new DesglosePrecioDto(moneda, items, totalCalculado);
        if (desgloseOficial.Items.Sum(i => i.Valor) != desgloseOficial.Total || desgloseOficial.Total <= 0)
            throw new InvalidOperationException("Inconsistencia interna en el cálculo del desglose financiero.");

        string json = JsonSerializer.Serialize(desgloseOficial, OpcionesJson);
        return (ciudad, desgloseOficial, json);
    }
}