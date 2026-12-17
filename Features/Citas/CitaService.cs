using System.Globalization;
using System.Text.Json;
using API.Features.Catalogos;
using API.Shared.Enums;

namespace API.Features.Citas;

/// <summary>
/// Orquesta la cotización oficial, creación (única o recurrente), respuestas Ley 1581, cancelación, asignación y cierre de Citas.
/// </summary>
/// <remarks>
/// Flujo: Ciclo de vida central de una Cita.
/// Reglas: Tarifas 100 % servidor, JSON == PrecioTotal, UTC, recurrencia <= 14 días cita por cita y aislamiento Ley 1581.
/// </remarks>
public class CitaService
{
    private const int MaximoDiasRecurrencia = 14;
    private const int MaximoLongitudTextoCampo = 1000;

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
    /// Crea una Cita única o una serie recurrente (máx. 14 días, cita por cita) validando campos dinámicos y Ley 1581.
    /// </summary>
    /// <remarks>
    /// Flujo: Solicitud de servicio desde App Cliente.
    /// Reglas: Genera una fila independiente por sesión enlazada por GrupoRecurrenciaId; exige consentimiento Ley 1581 si existen campos sensibles.
    /// </remarks>
    public async Task<List<Cita>> SolicitarCitaAsync(int usuarioId, SolicitarCitaDto dto)
    {
        var clienteId = await _repository.ObtenerClienteIdPorUsuarioIdAsync(usuarioId);
        if (clienteId == null)
            throw new UnauthorizedAccessException("El usuario no tiene un perfil de cliente válido.");

        if (dto.MedioPagoId.HasValue && !await _repository.ExisteMedioPagoActivoAsync(dto.MedioPagoId.Value))
            throw new ArgumentException("El medio de pago seleccionado no existe o está inactivo.");

        var ahoraUtc = DateTime.UtcNow;
        var fechasOrdenadasUtc = ConstruirYValidarFechasRecurrenciaUtc(dto.FechaProgramada, dto.FechasAdicionales);

        // Validar campos configurables de la etapa Solicitud y consentimiento Ley 1581
        var camposSolicitud = await _repository.ObtenerCamposActivosPorActividadYEtapaAsync(
            dto.ActividadId,
            EtapaFormulario.Solicitud
        );

        bool tieneCamposSensibles = camposSolicitud.Any(c => c.EsDatoSensible);
        if (tieneCamposSensibles && !dto.AceptaTratamientoDatosSensibles)
            throw new ArgumentException("Esta actividad captura datos sensibles y requiere aceptar la autorización de tratamiento de datos (Ley 1581).");

        var respuestasValidadas = ValidarYConstruirRespuestas(camposSolicitud, dto.RespuestasCampos);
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
    /// Retorna las respuestas de formulario de una Cita aplicando aislamiento estricto bajo Ley 1581 (Anti-IDOR).
    /// </summary>
    /// <remarks>
    /// Flujo: Consulta segura de requisitos clínicos/operativos de una Cita.
    /// Reglas: Solo accede el Cliente dueño, el Operador asignado mientras la cita está activa (Asignada/EnCamino) o un Administrador.
    /// </remarks>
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
            var operador = await _repository.ObtenerOperadorConActividadesPorUsuarioIdAsync(usuarioId);
            bool esAsignadoActivo =
                operador != null &&
                cita.OperadorId == operador.Id &&
                (cita.Estado == EstadoCita.Asignada || cita.Estado == EstadoCita.EnCamino);

            // Mínimo privilegio Ley 1581: un operador no asignado o con cita cerrada no puede leer datos sensibles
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
    /// <remarks>
    /// Flujo: Cancelación flexible cita por cita desde App Cliente.
    /// Reglas: Verifica titularidad del cliente y solo cancela citas en estado Pendiente o Asignada.
    /// </remarks>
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
    /// Asigna un operador habilitado a una Cita pendiente validando sus checks KYC y actividades.
    /// </summary>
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

    private static List<DateTime> ConstruirYValidarFechasRecurrenciaUtc(
        DateTime fechaPrincipal,
        List<DateTime>? fechasAdicionales)
    {
        var lista = new List<DateTime> { NormalizarYValidarFechaProgramadaUtc(fechaPrincipal) };

        if (fechasAdicionales != null && fechasAdicionales.Count > 0)
        {
            foreach (var fecha in fechasAdicionales)
                lista.Add(NormalizarYValidarFechaProgramadaUtc(fecha));
        }

        var ordenadas = lista.OrderBy(f => f).ToList();

        // Evita duplicados exactos en la serie recurrente
        if (ordenadas.Distinct().Count() != ordenadas.Count)
            throw new ArgumentException("No se permiten fechas repetidas dentro de una solicitud recurrente.");

        // Regla operativa MVP: recurrencia hasta máximo 2 semanas (14 días) entre primera y última sesión
        if (ordenadas.Count > 1)
        {
            var span = ordenadas[^1] - ordenadas[0];
            if (span > TimeSpan.FromDays(MaximoDiasRecurrencia))
                throw new ArgumentException($"La recurrencia no puede superar un máximo de {MaximoDiasRecurrencia} días (2 semanas).");
        }

        return ordenadas;
    }

    private static List<(int CampoActividadId, string Valor, bool EsDatoSensible)> ValidarYConstruirRespuestas(
        List<CampoActividad> camposActivos,
        List<RespuestaCampoInputDto>? respuestasRecibidas)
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

            ValidarTipoValorCampo(campo, valor);
            resultado.Add((campo.Id, valor, campo.EsDatoSensible));
        }

        return resultado;
    }

    private static void ValidarTipoValorCampo(CampoActividad campo, string valor)
    {
        if (valor.Length > MaximoLongitudTextoCampo)
            throw new ArgumentException($"El campo '{campo.Etiqueta}' excede la longitud máxima permitida.");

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

        // Invariante financiera crítica: el desglose JSON debe cuadrar exactamente con PrecioTotal
        var desgloseOficial = new DesglosePrecioDto(moneda, items, totalCalculado);
        if (desgloseOficial.Items.Sum(i => i.Valor) != desgloseOficial.Total || desgloseOficial.Total <= 0)
            throw new InvalidOperationException("Inconsistencia interna en el cálculo del desglose financiero.");

        string json = JsonSerializer.Serialize(desgloseOficial, OpcionesJson);
        return (ciudad, desgloseOficial, json);
    }
}