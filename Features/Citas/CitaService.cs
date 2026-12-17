using System.Globalization;
using System.Text.Json;
using API.Features.Catalogos;
using API.Features.Pagos;
using API.Features.Usuarios;
using API.Shared.Enums;

namespace API.Features.Citas;

/// <summary>
/// Orquesta el ciclo de vida completo de una Cita: cotización, solicitud, matching atómico, llegada UTC, cierre con abono a cartera y calificación.
/// </summary>
/// <remarks>
/// Flujo: Operación central entre App Cliente, App Prestador y módulo de Pagos/Cartera.
/// Reglas: Cero hardcode (umbrales en ParametrosSistema), timestamps UTC sin timers en memoria, abono ACID idempotente y Ley 1581.
/// </remarks>
public class CitaService
{
    private const string ClaveHorasAnticipacionMinima = "HORAS_ANTICIPACION_MINIMA";
    private const string ClaveMaximoDiasRecurrencia = "MAXIMO_DIAS_RECURRENCIA";
    private const string ClaveMaximoDiasProgramacion = "MAXIMO_DIAS_PROGRAMACION";
    private const string ClaveMaximoLongitudTextoCampo = "MAXIMO_LONGITUD_TEXTO_CAMPO";
    private const string ClaveVentanaConfirmacionMinutos = "VENTANA_CONFIRMACION_MINUTOS";
    private const string ClavePorcentajePenalizacion = "PORCENTAJE_PENALIZACION_CANCELACION";
    private const string ClaveExigirPagoParaMatching = "EXIGIR_PAGO_PARA_MATCHING";
    private readonly CitaRepository _repository;
    private readonly PagoService _pagoService;
    private readonly NotificacionFcmService _fcmService;

    public CitaService(
        CitaRepository repository,
        PagoService pagoService,
        NotificacionFcmService fcmService)
    {
        _repository = repository;
        _pagoService = pagoService;
        _fcmService = fcmService;
    }

    private static readonly JsonSerializerOptions OpcionesJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public CitaService(CitaRepository repository, PagoService pagoService)
    {
        _repository = repository;
        _pagoService = pagoService;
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
                PagoConfirmado = false,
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
        if (citasACrear.Count > 0 &&
            citasACrear[0].CiudadId.HasValue &&
            !await ObtenerExigirPagoParaMatchingAsync())
        {
            await NotificarNuevaOfertaOperadoresCercanosAsync(citasACrear[0]);
        }
        return citasACrear;
    }

    /// <summary>
    /// Lista las Citas pendientes elegibles para el operador autenticado según KYC, ciudad, actividades, movilidad, pago y radio GPS.
    /// </summary>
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

        bool exigirPago = await ObtenerExigirPagoParaMatchingAsync();

        var candidatas = await _repository.ObtenerCitasPendientesElegiblesAsync(
            operador.CiudadId.Value,
            actividadIds,
            operador.MedioTransporte.PermiteEquipoPesado,
            soloPagadas: exigirPago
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
    /// Devuelve el listado de Citas propias del Cliente o asignadas al Operador, reconciliando vencimientos UTC de llegada.
    /// </summary>
    public async Task<List<CitaResumenDto>> ObtenerMisCitasAsync(int usuarioId, string rol)
    {
        List<Cita> citas;
        if (string.Equals(rol, nameof(RolUsuario.Cliente), StringComparison.OrdinalIgnoreCase))
        {
            var clienteId = await _repository.ObtenerClienteIdPorUsuarioIdAsync(usuarioId);
            if (clienteId == null)
                throw new UnauthorizedAccessException("El usuario no tiene un perfil de cliente válido.");

            citas = await _repository.ObtenerCitasPorClienteIdAsync(clienteId.Value);
        }
        else if (string.Equals(rol, nameof(RolUsuario.Operador), StringComparison.OrdinalIgnoreCase))
        {
            var operador = await _repository.ObtenerOperadorParaMatchingPorUsuarioIdAsync(usuarioId);
            if (operador == null)
                throw new UnauthorizedAccessException("El usuario no tiene un perfil de operador válido.");

            citas = await _repository.ObtenerCitasPorOperadorIdAsync(operador.Id);
        }
        else
        {
            throw new UnauthorizedAccessException("Rol no autorizado para consultar mis citas.");
        }

        var ahoraUtc = DateTime.UtcNow;
        var citasVencidas = citas
            .Where(c => c.Estado == EstadoCita.EnSitio &&
                        c.FechaLimiteConfirmacionUtc.HasValue &&
                        ahoraUtc > c.FechaLimiteConfirmacionUtc.Value)
            .ToList();

        if (citasVencidas.Count > 0)
        {
            int porcentajePenalizacion = await ObtenerPorcentajePenalizacionAsync();
            foreach (var vencida in citasVencidas)
            {
                await AplicarExpiracionVentanaEnMemoriaYBdAsync(vencida, porcentajePenalizacion);
            }
        }

        return citas.Select(c => MapearResumen(c, usuarioId)).ToList();
    }

    /// <summary>
    /// Retorna el estado y detalle operativo actual de una Cita validando titularidad (Anti-IDOR) y vencimiento UTC.
    /// </summary>
    public async Task<CitaResumenDto> ObtenerDetalleCitaAsync(int citaId, int usuarioId, string rol)
    {
        var cita = await _repository.ObtenerDetallePorIdAsync(citaId);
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
                throw new UnauthorizedAccessException("No tienes permiso para consultar esta cita.");
        }
        else if (string.Equals(rol, nameof(RolUsuario.Operador), StringComparison.OrdinalIgnoreCase))
        {
            var operador = await _repository.ObtenerOperadorParaMatchingPorUsuarioIdAsync(usuarioId);
            if (operador == null || cita.OperadorId != operador.Id)
                throw new UnauthorizedAccessException("Solo el operador asignado puede consultar el detalle completo de esta cita.");
        }
        else
        {
            throw new UnauthorizedAccessException("Rol no autorizado.");
        }

        if (cita.Estado == EstadoCita.EnSitio &&
            cita.FechaLimiteConfirmacionUtc.HasValue &&
            DateTime.UtcNow > cita.FechaLimiteConfirmacionUtc.Value)
        {
            int porcentajePenalizacion = await ObtenerPorcentajePenalizacionAsync();
            await AplicarExpiracionVentanaEnMemoriaYBdAsync(cita, porcentajePenalizacion);
        }

        return MapearResumen(cita, usuarioId);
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
                (cita.Estado == EstadoCita.Asignada ||
                 cita.Estado == EstadoCita.EnCamino ||
                 cita.Estado == EstadoCita.EnSitio ||
                 cita.Estado == EstadoCita.EnCurso);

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
    /// Cancela una cita puntual o subsecuentes del cliente y dispara reembolso idempotente si ya estaba pagada.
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
            {
                item.Estado = EstadoCita.Cancelada;
                item.MotivoCancelacion = "CANCELADA_CLIENTE";
                item.MontoPenalizacion = 0;
                item.MontoReembolso = item.PrecioTotal;
            }

            await _repository.GuardarCambiosAsync();

            foreach (var item in citasGrupo.Where(c => c.PagoConfirmado && c.MontoReembolso > 0))
            {
                await IntentarReembolsoAutomaticoSeguroAsync(item.Id, item.MontoReembolso);
            }

            return citasGrupo.Select(c => c.Id).ToList();
        }

        cita.Estado = EstadoCita.Cancelada;
        cita.MotivoCancelacion = "CANCELADA_CLIENTE";
        cita.MontoPenalizacion = 0;
        cita.MontoReembolso = cita.PrecioTotal;
        await _repository.ActualizarAsync(cita);

        if (cita.PagoConfirmado && cita.MontoReembolso > 0)
            await IntentarReembolsoAutomaticoSeguroAsync(cita.Id, cita.MontoReembolso);

        return [cita.Id];
    }

    /// <summary>
    /// Asigna un operador habilitado a una Cita pendiente mediante bloqueo atómico en PostgreSQL.
    /// </summary>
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

        if (await ObtenerExigirPagoParaMatchingAsync() && !cita.PagoConfirmado)
            throw new InvalidOperationException("Esta cita aún no cuenta con el pago anticipado confirmado.");

        if (cita.CiudadId.HasValue && operador.CiudadId != cita.CiudadId)
            throw new InvalidOperationException("Esta cita corresponde a una ciudad distinta a tu zona de operación.");

        bool tieneActividad = operador.OperadorActividades
            .Any(oa => oa.ActividadId == cita.ActividadId && oa.Activo);
        if (!tieneActividad)
            throw new InvalidOperationException("No estás habilitado para prestar esta actividad.");

        if (cita.Actividad.RequiereEquipo && !operador.MedioTransporte.PermiteEquipoPesado)
            throw new InvalidOperationException("Tu medio de transporte no está habilitado para servicios que requieren equipo.");

        int filasAfectadas = await _repository.AsignarOperadorAtomicamenteAsync(citaId, operador.Id);
        if (filasAfectadas == 0)
            throw new InvalidOperationException("Esta cita ya fue tomada por otro operador o dejó de estar disponible.");
        
        await NotificarClienteEventoCitaAsync(
            cita.ClienteId,
            cita.Id,
            "OPERADOR_ASIGNADO",
            "Operador asignado",
            $"Un prestador aceptó tu solicitud de {cita.Actividad.Nombre}."
        );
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
    /// Registra la llegada del operador al destino sellando timestamps UTC y abriendo la ventana parametrizada de confirmación.
    /// </summary>
    public async Task<RespuestaLlegadaDto> ReportarLlegadaOperadorAsync(int citaId, int usuarioId)
    {
        var operador = await _repository.ObtenerOperadorParaMatchingPorUsuarioIdAsync(usuarioId);
        if (operador == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de operador válido.");

        var cita = await _repository.ObtenerPorIdAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (cita.OperadorId != operador.Id)
            throw new UnauthorizedAccessException("No tienes permiso para reportar llegada en una cita asignada a otro operador.");

        if (cita.Estado != EstadoCita.Asignada && cita.Estado != EstadoCita.EnCamino)
            throw new InvalidOperationException("Solo puedes reportar llegada sobre una cita Asignada o EnCamino.");

        var parametros = await _repository.ObtenerParametrosActivosPorClavesAsync([ClaveVentanaConfirmacionMinutos]);
        int ventanaMinutos = ObtenerEnteroObligatorio(parametros, ClaveVentanaConfirmacionMinutos);

        var ahoraUtc = DateTime.UtcNow;
        var limiteUtc = ahoraUtc.AddMinutes(ventanaMinutos);

        cita.Estado = EstadoCita.EnSitio;
        cita.FechaLlegadaOperadorUtc = ahoraUtc;
        cita.FechaLimiteConfirmacionUtc = limiteUtc;

        await _repository.ActualizarAsync(cita);
        
        await NotificarClienteEventoCitaAsync(
            cita.ClienteId,
            cita.Id,
            "OPERADOR_EN_SITIO",
            "Tu prestador llegó al sitio",
            $"Confirma su llegada en la app dentro de los próximos {ventanaMinutos} minuto(s) para iniciar el servicio."
        );

        return new RespuestaLlegadaDto(
            Mensaje: $"Llegada reportada. El cliente tiene {ventanaMinutos} minuto(s) para confirmar el inicio.",
            CitaId: cita.Id,
            FechaLlegadaOperadorUtc: ahoraUtc,
            FechaLimiteConfirmacionUtc: limiteUtc,
            VentanaConfirmacionMinutos: ventanaMinutos
        );
    }

    /// <summary>
    /// Confirma la llegada del operador por parte del cliente o aplica cancelación automática con penalización si venció la ventana UTC.
    /// </summary>
    public async Task<string> ConfirmarLlegadaClienteAsync(int citaId, int usuarioId)
    {
        var clienteId = await _repository.ObtenerClienteIdPorUsuarioIdAsync(usuarioId);
        if (clienteId == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de cliente válido.");

        var cita = await _repository.ObtenerPorIdAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (cita.ClienteId != clienteId.Value)
            throw new UnauthorizedAccessException("No tienes permiso para confirmar la llegada de esta cita.");

        if (cita.Estado != EstadoCita.EnSitio || !cita.FechaLimiteConfirmacionUtc.HasValue)
            throw new InvalidOperationException("Esta cita no está esperando confirmación de llegada.");

        var ahoraUtc = DateTime.UtcNow;
        if (ahoraUtc > cita.FechaLimiteConfirmacionUtc.Value)
        {
            int porcentajePenalizacion = await ObtenerPorcentajePenalizacionAsync();
            await AplicarExpiracionVentanaEnMemoriaYBdAsync(cita, porcentajePenalizacion);

            throw new InvalidOperationException(
                $"El tiempo máximo de confirmación venció. La cita fue cancelada con retención del {porcentajePenalizacion}% ({cita.MontoPenalizacion} COP) y reembolso de {cita.MontoReembolso} COP."
            );
        }

        cita.FechaConfirmacionClienteUtc = ahoraUtc;
        cita.Estado = EstadoCita.EnCurso;

        await _repository.ActualizarAsync(cita);
        return "Llegada confirmada. El servicio se encuentra en curso.";
    }

    /// <summary>
    /// Finaliza una Cita en curso, persiste respuestas de cierre y registra el abono neto idempotente en la cartera del operador.
    /// </summary>
    public async Task FinalizarCitaAsync(int citaId, int usuarioId, FinalizarCitaDto? dto = null)
    {
        var operador = await _repository.ObtenerOperadorParaMatchingPorUsuarioIdAsync(usuarioId);
        if (operador == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de operador válido.");

        var cita = await _repository.ObtenerConMonedaPorIdAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (cita.OperadorId != operador.Id)
            throw new UnauthorizedAccessException("No tienes permiso para finalizar un servicio asignado a otro operador.");

        if (cita.Estado == EstadoCita.EnSitio &&
            cita.FechaLimiteConfirmacionUtc.HasValue &&
            DateTime.UtcNow > cita.FechaLimiteConfirmacionUtc.Value)
        {
            int porcentajePenalizacion = await ObtenerPorcentajePenalizacionAsync();
            await AplicarExpiracionVentanaEnMemoriaYBdAsync(cita, porcentajePenalizacion);
            throw new InvalidOperationException("La ventana de confirmación del cliente venció y la cita fue cancelada automáticamente.");
        }

        if (cita.Estado != EstadoCita.EnCurso)
            throw new InvalidOperationException("Solo puedes finalizar un servicio que esté en curso tras la confirmación del cliente.");

        var camposCierre = await _repository.ObtenerCamposActivosPorActividadYEtapaAsync(
            cita.ActividadId,
            EtapaFormulario.Cierre
        );

        var ahoraUtc = DateTime.UtcNow;
        var respuestasCierre = new List<CitaRespuestaCampo>();

        if (camposCierre.Count > 0 || (dto?.RespuestasCampos != null && dto.RespuestasCampos.Count > 0))
        {
            var parametros = await _repository.ObtenerParametrosActivosPorClavesAsync([ClaveMaximoLongitudTextoCampo]);
            int maxLongitud = ObtenerEnteroObligatorio(parametros, ClaveMaximoLongitudTextoCampo);

            var validadas = ValidarYConstruirRespuestas(camposCierre, dto?.RespuestasCampos, maxLongitud);
            respuestasCierre = validadas.Select(r => new CitaRespuestaCampo
            {
                CitaId = cita.Id,
                CampoActividadId = r.CampoActividadId,
                Valor = r.Valor,
                EsDatoSensible = r.EsDatoSensible,
                FechaRegistroUtc = ahoraUtc
            }).ToList();
        }

        cita.Estado = EstadoCita.Finalizada;
        cita.FechaFinalizacionUtc = ahoraUtc;

        await _repository.FinalizarConRespuestasAsync(cita, respuestasCierre);

        // Liquidación automática e idempotente en el ledger ACID de la cartera digital del prestador
        string moneda = string.IsNullOrWhiteSpace(cita.Ciudad?.Pais?.Moneda) ? "COP" : cita.Ciudad.Pais.Moneda;
        await _pagoService.AbonarServicioFinalizadoAsync(cita.Id, operador.Id, cita.PrecioTotal, moneda);

        await NotificarClienteEventoCitaAsync(
            cita.ClienteId,
            cita.Id,
            "CITA_FINALIZADA",
            "Servicio finalizado",
            "Tu servicio fue completado. Ingresa a la app para ver el resumen y calificar la atención."
        );
    }

    /// <summary>
    /// Registra la calificación y comentario bidireccional (Cliente <-> Operador) sobre una Cita finalizada.
    /// </summary>
    public async Task<CitaCalificacion> CalificarCitaAsync(
        int citaId,
        int usuarioId,
        string rol,
        CalificarCitaDto dto)
    {
        if (dto.Puntaje < 1 || dto.Puntaje > 5)
            throw new ArgumentException("La calificación debe estar entre 1 y 5 estrellas.");

        var cita = await _repository.ObtenerParaCalificacionPorIdAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (cita.Estado != EstadoCita.Finalizada)
            throw new InvalidOperationException("Solo puedes calificar un servicio que ya haya finalizado.");

        if (cita.Operador == null)
            throw new InvalidOperationException("Esta cita no tiene un operador asignado para calificar.");

        RolUsuario rolAutor;
        int evaluadoUsuarioId;

        if (string.Equals(rol, nameof(RolUsuario.Cliente), StringComparison.OrdinalIgnoreCase))
        {
            if (cita.Cliente.UsuarioId != usuarioId)
                throw new UnauthorizedAccessException("No tienes permiso para calificar esta cita.");

            rolAutor = RolUsuario.Cliente;
            evaluadoUsuarioId = cita.Operador.UsuarioId;
        }
        else if (string.Equals(rol, nameof(RolUsuario.Operador), StringComparison.OrdinalIgnoreCase))
        {
            if (cita.Operador.UsuarioId != usuarioId)
                throw new UnauthorizedAccessException("No tienes permiso para calificar esta cita.");

            rolAutor = RolUsuario.Operador;
            evaluadoUsuarioId = cita.Cliente.UsuarioId;
        }
        else
        {
            throw new UnauthorizedAccessException("Rol no autorizado para calificar servicios.");
        }

        if (cita.Calificaciones.Any(c => c.AutorUsuarioId == usuarioId))
            throw new InvalidOperationException("Ya registraste una calificación para este servicio.");

        string? comentarioLimpio = string.IsNullOrWhiteSpace(dto.Comentario) ? null : dto.Comentario.Trim();
        if (comentarioLimpio != null)
        {
            var parametros = await _repository.ObtenerParametrosActivosPorClavesAsync([ClaveMaximoLongitudTextoCampo]);
            int maxLongitud = ObtenerEnteroObligatorio(parametros, ClaveMaximoLongitudTextoCampo);
            if (comentarioLimpio.Length > maxLongitud)
                throw new ArgumentException($"El comentario excede la longitud máxima permitida ({maxLongitud} caracteres).");
        }

        var calificacion = new CitaCalificacion
        {
            CitaId = cita.Id,
            AutorUsuarioId = usuarioId,
            EvaluadoUsuarioId = evaluadoUsuarioId,
            RolAutor = rolAutor,
            Puntaje = dto.Puntaje,
            Comentario = comentarioLimpio,
            FechaCreacionUtc = DateTime.UtcNow
        };

        await _repository.CrearCalificacionAsync(calificacion);
        return calificacion;
    }

    private async Task<bool> ObtenerExigirPagoParaMatchingAsync()
    {
        var parametros = await _repository.ObtenerParametrosActivosPorClavesAsync([ClaveExigirPagoParaMatching]);
        if (!parametros.TryGetValue(ClaveExigirPagoParaMatching, out var raw))
            return false;

        return string.Equals(raw.Trim(), "true", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<int> ObtenerPorcentajePenalizacionAsync()
    {
        var parametros = await _repository.ObtenerParametrosActivosPorClavesAsync([ClavePorcentajePenalizacion]);
        int porcentaje = ObtenerEnteroObligatorio(parametros, ClavePorcentajePenalizacion);
        if (porcentaje < 0 || porcentaje > 100)
            throw new InvalidOperationException($"El parámetro '{ClavePorcentajePenalizacion}' tiene un porcentaje inválido ({porcentaje}).");
        return porcentaje;
    }

    private async Task AplicarExpiracionVentanaEnMemoriaYBdAsync(Cita cita, int porcentajePenalizacion)
    {
        int penalizacion = (int)Math.Round(
            cita.PrecioTotal * (porcentajePenalizacion / 100.0m),
            MidpointRounding.AwayFromZero
        );
        int reembolso = cita.PrecioTotal - penalizacion;

        int filasAfectadas = await _repository.ExpirarConfirmacionLlegadaAtomicamenteAsync(cita.Id, penalizacion, reembolso);

        cita.Estado = EstadoCita.Cancelada;
        cita.MotivoCancelacion = "NO_CONFIRMACION_LLEGADA";
        cita.TieneDiscrepanciaHorario = true;
        cita.MontoPenalizacion = penalizacion;
        cita.MontoReembolso = reembolso;

        // Solo el request que ganó la expiración atómica intenta el reembolso parcial del 90 %
        if (filasAfectadas > 0 && cita.PagoConfirmado && reembolso > 0)
            await IntentarReembolsoAutomaticoSeguroAsync(cita.Id, reembolso);
    }

    private async Task IntentarReembolsoAutomaticoSeguroAsync(int citaId, int montoReembolso)
    {
        try
        {
            await _pagoService.ProcesarReembolsoSiAplicaAsync(citaId, montoReembolso);
        }
        catch
        {
            // Si la pasarela externa falla temporalmente, Citas.MontoReembolso queda persistido para reconciliación administrativa
        }
    }

    private static CitaResumenDto MapearResumen(Cita cita, int usuarioActualId) => new(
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
        ClienteTelefono: cita.Cliente.Usuario.Telefono,
        FechaLlegadaOperadorUtc: cita.FechaLlegadaOperadorUtc,
        FechaLimiteConfirmacionUtc: cita.FechaLimiteConfirmacionUtc,
        FechaConfirmacionClienteUtc: cita.FechaConfirmacionClienteUtc,
        FechaFinalizacionUtc: cita.FechaFinalizacionUtc,
        TieneDiscrepanciaHorario: cita.TieneDiscrepanciaHorario,
        MotivoCancelacion: cita.MotivoCancelacion,
        MontoPenalizacion: cita.MontoPenalizacion,
        MontoReembolso: cita.MontoReembolso,
        YaCalificadaPorUsuario: cita.Calificaciones.Any(c => c.AutorUsuarioId == usuarioActualId),
        PagoConfirmado: cita.PagoConfirmado,
        FechaPagoConfirmadoUtc: cita.FechaPagoConfirmadoUtc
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

    private async Task NotificarNuevaOfertaOperadoresCercanosAsync(Cita cita)
    {
        var actividad = await _repository.ObtenerActividadActivaAsync(cita.ActividadId);
        if (actividad == null || !cita.CiudadId.HasValue)
            return;

        var candidatos = await _repository.ObtenerOperadoresCandidatosParaPushAsync(
            cita.CiudadId.Value,
            cita.ActividadId,
            actividad.RequiereEquipo
        );

        var usuarioIdsElegibles = candidatos
            .Where(o => CalcularDistanciaKm(
                o.LatitudActual!.Value,
                o.LongitudActual!.Value,
                cita.LatitudServicio,
                cita.LongitudServicio) <= o.RadioCoberturaKm)
            .Select(o => o.UsuarioId)
            .Distinct()
            .ToList();

        if (usuarioIdsElegibles.Count == 0)
            return;

        await _fcmService.EnviarNotificacionAUsuariosAsync(
            usuarioIdsElegibles,
            "Nueva oferta disponible",
            $"{actividad.Nombre} disponible cerca de tu zona ({cita.PrecioTotal} COP).",
            new Dictionary<string, string>
            {
                ["evento"] = "NUEVA_OFERTA",
                ["citaId"] = cita.Id.ToString(CultureInfo.InvariantCulture)
            }
        );
    }

    private async Task NotificarClienteEventoCitaAsync(
        int clienteId,
        int citaId,
        string evento,
        string titulo,
        string cuerpo)
    {
        var usuarioId = await _repository.ObtenerUsuarioIdClientePorClienteIdAsync(clienteId);
        if (!usuarioId.HasValue)
            return;

        await _fcmService.EnviarNotificacionAUsuariosAsync(
            [usuarioId.Value],
            titulo,
            cuerpo,
            new Dictionary<string, string>
            {
                ["evento"] = evento,
                ["citaId"] = citaId.ToString(CultureInfo.InvariantCulture)
            }
        );
    }
}