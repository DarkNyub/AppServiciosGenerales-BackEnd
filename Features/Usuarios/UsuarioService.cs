using System.Globalization;
using API.Shared.Enums;
using API.Shared.Security;

namespace API.Features.Usuarios;

/// <summary>
/// Gestiona el registro de usuarios, el perfil KYC del operador, su estado operativo/GPS y sus dispositivos FCM.
/// </summary>
/// <remarks>
/// Flujo: Alta de usuarios, emisión de JWT, control de disponibilidad, verificación KYC y gestión de tokens push.
/// Reglas: Cero hardcode (radio en ParametrosSistema), bloquea Disponible=true sin KYC y aplica Anti-IDOR en tokens FCM.
/// </remarks>
public class UsuarioService
{
    private const string ClaveRadioDefaultKm = "RADIO_COBERTURA_DEFAULT_KM";
    private const string ClaveRadioMinKm = "RADIO_COBERTURA_MIN_KM";
    private const string ClaveRadioMaxKm = "RADIO_COBERTURA_MAX_KM";

    private static readonly HashSet<string> PlataformasPermitidas = new(StringComparer.OrdinalIgnoreCase)
    {
        "ANDROID",
        "IOS",
        "WEB"
    };

    private readonly UsuarioRepository _repository;
    private readonly PasswordHasher _passwordHasher;
    private readonly JwtTokenService _jwtService;

    public UsuarioService(UsuarioRepository repository, PasswordHasher passwordHasher, JwtTokenService jwtService)
    {
        _repository = repository;
        _passwordHasher = passwordHasher;
        _jwtService = jwtService;
    }

    /// <summary>
    /// Registra un nuevo cliente y devuelve su JWT inicial.
    /// </summary>
    public async Task<(string Token, int UsuarioId, int ClienteId)> RegistrarClienteAsync(RegistroClienteDto dto)
    {
        var emailNormalizado = dto.Email.Trim().ToLowerInvariant();
        if (await _repository.ExisteEmailAsync(emailNormalizado))
            throw new InvalidOperationException("Ya existe una cuenta registrada con este correo electrónico.");

        var usuario = new Usuario
        {
            NombreCompleto = dto.NombreCompleto.Trim(),
            Email = emailNormalizado,
            PasswordHash = _passwordHasher.HashPassword(dto.Password),
            Telefono = dto.Telefono.Trim(),
            Rol = RolUsuario.Cliente
        };

        var cliente = new Cliente
        {
            Usuario = usuario,
            DireccionPrincipal = dto.DireccionPrincipal.Trim()
        };

        await _repository.CrearClienteAsync(cliente);

        var token = _jwtService.GenerarToken(usuario);
        return (token, usuario.Id, cliente.Id);
    }

    /// <summary>
    /// Registra un nuevo operador vinculado a actividades activas, ciudad base, radio por BD y datos bancarios.
    /// </summary>
    public async Task<(string Token, int UsuarioId, int OperadorId)> RegistrarOperadorAsync(RegistroOperadorDto dto)
    {
        var emailNormalizado = dto.Email.Trim().ToLowerInvariant();
        if (await _repository.ExisteEmailAsync(emailNormalizado))
            throw new InvalidOperationException("Ya existe una cuenta registrada con este correo electrónico.");

        if (dto.ActividadIds == null || dto.ActividadIds.Count == 0)
            throw new ArgumentException("Debes seleccionar al menos una actividad para operar.");

        if (string.IsNullOrWhiteSpace(dto.NumeroCuentaPago))
            throw new ArgumentException("Debes ingresar el número de cuenta o celular para recibir pagos.");

        if (!await _repository.ExisteMedioTransporteActivoAsync(dto.MedioTransporteId))
            throw new ArgumentException("El medio de transporte seleccionado no existe o está inactivo.");

        if (!await _repository.ExisteMedioPagoActivoAsync(dto.MedioPagoId))
            throw new ArgumentException("El medio de pago seleccionado no existe o está inactivo.");

        var idsUnicos = dto.ActividadIds.Distinct().ToList();
        var idsValidos = await _repository.ObtenerActividadIdsActivasAsync(idsUnicos);
        if (idsValidos.Count != idsUnicos.Count)
            throw new ArgumentException("Una o más actividades seleccionadas no existen o están inactivas.");

        int ciudadIdResuelto;
        if (dto.CiudadId.HasValue)
        {
            if (!await _repository.ExisteCiudadActivaAsync(dto.CiudadId.Value))
                throw new ArgumentException("La ciudad de operación seleccionada no existe o está inactiva.");
            ciudadIdResuelto = dto.CiudadId.Value;
        }
        else
        {
            var ciudadesActivas = await _repository.ObtenerCiudadIdsActivasAsync();
            if (ciudadesActivas.Count != 1)
                throw new ArgumentException("Debes seleccionar una ciudad de operación activa.");
            ciudadIdResuelto = ciudadesActivas[0];
        }

        var parametros = await _repository.ObtenerParametrosActivosPorClavesAsync([ClaveRadioDefaultKm]);
        int radioDefaultKm = ObtenerEnteroObligatorio(parametros, ClaveRadioDefaultKm);

        var ahoraUtc = DateTime.UtcNow;

        var usuario = new Usuario
        {
            NombreCompleto = dto.NombreCompleto.Trim(),
            Email = emailNormalizado,
            PasswordHash = _passwordHasher.HashPassword(dto.Password),
            Telefono = dto.Telefono.Trim(),
            Rol = RolUsuario.Operador
        };

        var operador = new Operador
        {
            Usuario = usuario,
            MedioTransporteId = dto.MedioTransporteId,
            MedioPagoId = dto.MedioPagoId,
            CiudadId = ciudadIdResuelto,
            RadioCoberturaKm = radioDefaultKm,
            NumeroCuentaPago = dto.NumeroCuentaPago.Trim(),
            // Regla crítica: ningún operador inicia disponible ni con KYC aprobado
            Disponible = false,
            KycIdentidadAprobado = false,
            KycAntecedentesAprobado = false,
            CuentaPagoValidada = false,
            OperadorActividades = idsValidos.Select(actividadId => new OperadorActividad
            {
                ActividadId = actividadId,
                Activo = true,
                FechaAsignacionUtc = ahoraUtc
            }).ToList()
        };

        await _repository.CrearOperadorAsync(operador);

        var token = _jwtService.GenerarToken(usuario);
        return (token, usuario.Id, operador.Id);
    }

    /// <summary>
    /// Retorna el perfil operativo y estado de checks KYC del operador autenticado.
    /// </summary>
    public async Task<PerfilOperadorDto> ObtenerPerfilOperadorAsync(int usuarioId)
    {
        var operador = await _repository.ObtenerOperadorCompletoPorUsuarioIdAsync(usuarioId);
        if (operador == null)
            throw new KeyNotFoundException("El usuario no tiene un perfil de operador registrado.");

        return new PerfilOperadorDto(
            OperadorId: operador.Id,
            UsuarioId: operador.UsuarioId,
            NombreCompleto: operador.Usuario.NombreCompleto,
            Email: operador.Usuario.Email,
            Telefono: operador.Usuario.Telefono,
            Disponible: operador.Disponible,
            KycIdentidadAprobado: operador.KycIdentidadAprobado,
            KycAntecedentesAprobado: operador.KycAntecedentesAprobado,
            CuentaPagoValidada: operador.CuentaPagoValidada,
            PuedeOperar: operador.PuedeOperar,
            CiudadId: operador.CiudadId,
            CiudadNombre: operador.Ciudad?.Nombre,
            MedioTransporteId: operador.MedioTransporteId,
            MedioTransporteNombre: operador.MedioTransporte.Nombre,
            MedioPagoId: operador.MedioPagoId,
            MedioPagoNombre: operador.MedioPago?.Nombre,
            NumeroCuentaPago: operador.NumeroCuentaPago,
            RadioCoberturaKm: operador.RadioCoberturaKm,
            LatitudActual: operador.LatitudActual,
            LongitudActual: operador.LongitudActual,
            UltimaUbicacionUtc: operador.UltimaUbicacionUtc,
            Actividades: operador.OperadorActividades
                .Where(oa => oa.Activo && oa.Actividad.Activo)
                .OrderBy(oa => oa.Actividad.Nombre)
                .Select(oa => new ActividadHabilitadaDto(oa.ActividadId, oa.Actividad.Nombre))
                .ToList()
        );
    }

    /// <summary>
    /// Actualiza disponibilidad, ubicación GPS y radio de cobertura del operador autenticado.
    /// </summary>
    public async Task<RespuestaEstadoOperadorDto> ActualizarEstadoOperadorAsync(
        int usuarioId,
        ActualizarEstadoOperadorDto dto)
    {
        var operador = await _repository.ObtenerOperadorPorUsuarioIdAsync(usuarioId);
        if (operador == null)
            throw new KeyNotFoundException("El usuario no tiene un perfil de operador registrado.");

        if (dto.Latitud.HasValue != dto.Longitud.HasValue)
            throw new ArgumentException("Debes enviar tanto latitud como longitud para actualizar tu ubicación GPS.");

        if (dto.Latitud.HasValue && (dto.Latitud.Value < -90 || dto.Latitud.Value > 90))
            throw new ArgumentException("La latitud enviada está fuera del rango geográfico válido (-90 a 90).");

        if (dto.Longitud.HasValue && (dto.Longitud.Value < -180 || dto.Longitud.Value > 180))
            throw new ArgumentException("La longitud enviada está fuera del rango geográfico válido (-180 a 180).");

        if (dto.RadioCoberturaKm.HasValue)
        {
            var parametros = await _repository.ObtenerParametrosActivosPorClavesAsync(
            [
                ClaveRadioMinKm,
                ClaveRadioMaxKm
            ]);
            int minKm = ObtenerEnteroObligatorio(parametros, ClaveRadioMinKm);
            int maxKm = ObtenerEnteroObligatorio(parametros, ClaveRadioMaxKm);

            if (dto.RadioCoberturaKm.Value < minKm || dto.RadioCoberturaKm.Value > maxKm)
                throw new ArgumentException($"El radio de cobertura debe estar entre {minKm} y {maxKm} km.");

            operador.RadioCoberturaKm = dto.RadioCoberturaKm.Value;
        }

        if (dto.Latitud.HasValue && dto.Longitud.HasValue)
        {
            operador.LatitudActual = dto.Latitud.Value;
            operador.LongitudActual = dto.Longitud.Value;
            operador.UltimaUbicacionUtc = DateTime.UtcNow;
        }

        if (dto.Disponible)
        {
            if (!operador.PuedeOperar)
                throw new InvalidOperationException("No puedes conectarte hasta tener aprobados tus checks de identidad, antecedentes y cuenta bancaria.");

            if (!operador.LatitudActual.HasValue || !operador.LongitudActual.HasValue)
                throw new ArgumentException("Debes compartir tu ubicación GPS actual para conectarte y recibir ofertas.");
        }

        operador.Disponible = dto.Disponible;
        await _repository.ActualizarOperadorAsync(operador);

        var mensaje = operador.Disponible
            ? "Estás conectado y visible para recibir solicitudes en tu zona."
            : "Te has desconectado correctamente.";

        return new RespuestaEstadoOperadorDto(
            Mensaje: mensaje,
            Disponible: operador.Disponible,
            RadioCoberturaKm: operador.RadioCoberturaKm,
            LatitudActual: operador.LatitudActual,
            LongitudActual: operador.LongitudActual,
            UltimaUbicacionUtc: operador.UltimaUbicacionUtc
        );
    }

    /// <summary>
    /// Actualiza los checks KYC y validación bancaria de un operador (uso exclusivo de Administrador).
    /// </summary>
    public async Task<bool> ActualizarVerificacionOperadorAsync(
        int operadorId,
        ActualizarVerificacionOperadorDto dto)
    {
        var operador = await _repository.ObtenerOperadorPorIdAsync(operadorId);
        if (operador == null) return false;

        operador.KycIdentidadAprobado = dto.KycIdentidadAprobado;
        operador.KycAntecedentesAprobado = dto.KycAntecedentesAprobado;
        operador.CuentaPagoValidada = dto.CuentaPagoValidada;
        if (!string.IsNullOrWhiteSpace(dto.KycProveedorReferencia))
            operador.KycProveedorReferencia = dto.KycProveedorReferencia.Trim();

        if (operador.PuedeOperar)
        {
            operador.FechaAprobacionKycUtc ??= DateTime.UtcNow;
        }
        else
        {
            operador.Disponible = false;
        }

        await _repository.ActualizarOperadorAsync(operador);
        return true;
    }

    /// <summary>
    /// Registra o actualiza de forma idempotente el token FCM del dispositivo para el usuario autenticado.
    /// </summary>
    /// <remarks>
    /// Flujo: Registro de push tras autenticación en App Cliente o App Prestador.
    /// Reglas: Reasigna el dispositivo si cambia de sesión para prevenir envío de alertas a usuarios previos.
    /// </remarks>
    public async Task<RespuestaDispositivoFcmDto> RegistrarDispositivoFcmAsync(
        int usuarioId,
        RegistrarDispositivoFcmDto dto)
    {
        var tokenLimpio = dto.TokenFcm?.Trim() ?? string.Empty;
        if (tokenLimpio.Length < 10 || tokenLimpio.Length > 512)
            throw new ArgumentException("El token FCM enviado no tiene un formato o longitud válida.");

        var plataforma = string.IsNullOrWhiteSpace(dto.Plataforma)
            ? "ANDROID"
            : dto.Plataforma.Trim().ToUpperInvariant();

        if (!PlataformasPermitidas.Contains(plataforma))
            throw new ArgumentException("La plataforma del dispositivo debe ser ANDROID, IOS o WEB.");

        var ahoraUtc = DateTime.UtcNow;
        var existente = await _repository.ObtenerDispositivoPorTokenAsync(tokenLimpio);

        if (existente != null)
        {
            existente.UsuarioId = usuarioId;
            existente.Plataforma = plataforma;
            existente.Activo = true;
            existente.UltimaActualizacionUtc = ahoraUtc;
            await _repository.ActualizarDispositivoAsync(existente);

            return new RespuestaDispositivoFcmDto(
                Mensaje: "Dispositivo FCM actualizado correctamente.",
                DispositivoId: existente.Id,
                Plataforma: existente.Plataforma,
                Activo: existente.Activo,
                UltimaActualizacionUtc: existente.UltimaActualizacionUtc
            );
        }

        var nuevo = new DispositivoUsuario
        {
            UsuarioId = usuarioId,
            TokenFcm = tokenLimpio,
            Plataforma = plataforma,
            Activo = true,
            FechaCreacionUtc = ahoraUtc,
            UltimaActualizacionUtc = ahoraUtc
        };

        await _repository.CrearDispositivoAsync(nuevo);

        return new RespuestaDispositivoFcmDto(
            Mensaje: "Dispositivo FCM registrado correctamente.",
            DispositivoId: nuevo.Id,
            Plataforma: nuevo.Plataforma,
            Activo: nuevo.Activo,
            UltimaActualizacionUtc: nuevo.UltimaActualizacionUtc
        );
    }

    /// <summary>
    /// Desactiva un token FCM al cerrar sesión validando titularidad estricta (Anti-IDOR).
    /// </summary>
    public async Task DesactivarDispositivoFcmAsync(int usuarioId, DesactivarDispositivoFcmDto dto)
    {
        var tokenLimpio = dto.TokenFcm?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(tokenLimpio))
            throw new ArgumentException("Debes enviar el token FCM a desactivar.");

        var existente = await _repository.ObtenerDispositivoPorTokenAsync(tokenLimpio);
        if (existente == null)
            return;

        if (existente.UsuarioId != usuarioId)
            throw new UnauthorizedAccessException("No tienes permiso para desactivar un dispositivo vinculado a otra cuenta.");

        existente.Activo = false;
        existente.UltimaActualizacionUtc = DateTime.UtcNow;
        await _repository.ActualizarDispositivoAsync(existente);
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
}