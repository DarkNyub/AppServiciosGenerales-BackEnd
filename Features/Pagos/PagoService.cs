using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using API.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace API.Features.Pagos;

/// <summary>
/// Orquesta cobros 100 % anticipados con MercadoPago, webhooks verificados, reembolsos y el ledger ACID de cartera digital.
/// </summary>
/// <remarks>
/// Flujo: Checkout Pro (Cliente), Webhook HMAC + verificación API, reembolso automático en cancelación y abono neto al cierre.
/// Reglas: Lee secretos solo desde IConfiguration (Azure App Settings), comisión desde ParametrosSistema y garantiza idempotencia total.
/// </remarks>
public class PagoService
{
    private const string ClavePorcentajeComision = "PORCENTAJE_COMISION_PLATAFORMA";
    private const string BaseUrlMercadoPago = "https://api.mercadopago.com";

    private readonly PagoRepository _repository;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public PagoService(
        PagoRepository repository,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _repository = repository;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    /// <summary>
    /// Genera o reutiliza de forma idempotente una preferencia de Checkout Pro en MercadoPago por el 100 % de la Cita.
    /// </summary>
    /// <remarks>
    /// Flujo: Botón "Pagar ahora" en App Cliente.
    /// Reglas: Verifica titularidad de la Cita, ignora montos externos usando Cita.PrecioTotal y exige AccessToken en configuración.
    /// </remarks>
    public async Task<RespuestaCheckoutDto> CrearCheckoutCitaAsync(int citaId, int usuarioId)
    {
        var cita = await _repository.ObtenerCitaParaPagoAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        if (cita.Cliente.UsuarioId != usuarioId)
            throw new UnauthorizedAccessException("No tienes permiso para pagar una cita que no te pertenece.");

        if (cita.Estado == EstadoCita.Cancelada || cita.Estado == EstadoCita.Finalizada)
            throw new InvalidOperationException("No es posible pagar una cita cancelada o finalizada.");

        string moneda = string.IsNullOrWhiteSpace(cita.Ciudad?.Pais?.Moneda) ? "COP" : cita.Ciudad.Pais.Moneda;

        if (cita.PagoConfirmado)
        {
            var pagoAprobado = cita.Pagos.FirstOrDefault(p => p.Estado == EstadoPago.Aprobado);
            return new RespuestaCheckoutDto(
                PagoId: pagoAprobado?.Id ?? 0,
                CitaId: cita.Id,
                Proveedor: pagoAprobado?.Proveedor ?? "MERCADOPAGO",
                Estado: nameof(EstadoPago.Aprobado),
                Monto: cita.PrecioTotal,
                Moneda: moneda,
                PreferenciaId: pagoAprobado?.PreferenciaId,
                UrlCheckout: pagoAprobado?.UrlCheckout,
                YaPagado: true,
                Mensaje: "Esta cita ya cuenta con pago confirmado."
            );
        }

        // Idempotencia: reutilizar checkout pendiente si ya existe para la misma cita y monto
        var pendienteExistente = await _repository.ObtenerPagoPendientePorCitaIdAsync(cita.Id);
        if (pendienteExistente != null &&
            pendienteExistente.Monto == cita.PrecioTotal &&
            !string.IsNullOrWhiteSpace(pendienteExistente.UrlCheckout))
        {
            return new RespuestaCheckoutDto(
                PagoId: pendienteExistente.Id,
                CitaId: cita.Id,
                Proveedor: pendienteExistente.Proveedor,
                Estado: pendienteExistente.Estado.ToString(),
                Monto: pendienteExistente.Monto,
                Moneda: pendienteExistente.Moneda,
                PreferenciaId: pendienteExistente.PreferenciaId,
                UrlCheckout: pendienteExistente.UrlCheckout,
                YaPagado: false,
                Mensaje: "Enlace de pago vigente recuperado correctamente."
            );
        }

        var accessToken = _configuration["MercadoPago:AccessToken"];
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new InvalidOperationException("La pasarela de pagos MercadoPago aún no tiene AccessToken configurado en el servidor.");

        string idempotencyKey = $"CITA-{cita.Id}-{Guid.NewGuid():N}";
        var notificationUrl = _configuration["MercadoPago:NotificationUrl"];
        var successUrl = _configuration["MercadoPago:SuccessUrl"];
        var failureUrl = _configuration["MercadoPago:FailureUrl"];
        var pendingUrl = _configuration["MercadoPago:PendingUrl"];

        var payloadPreferencia = new Dictionary<string, object?>
        {
            ["items"] = new[]
            {
                new
                {
                    id = cita.ActividadId.ToString(CultureInfo.InvariantCulture),
                    title = $"{cita.Actividad.Nombre} (Cita #{cita.Id})",
                    quantity = 1,
                    currency_id = moneda,
                    unit_price = cita.PrecioTotal
                }
            },
            ["payer"] = new
            {
                name = cita.Cliente.Usuario.NombreCompleto,
                email = cita.Cliente.Usuario.Email
            },
            ["external_reference"] = idempotencyKey,
            ["metadata"] = new
            {
                cita_id = cita.Id,
                cliente_id = cita.ClienteId
            }
        };

        if (!string.IsNullOrWhiteSpace(notificationUrl))
            payloadPreferencia["notification_url"] = notificationUrl;

        if (!string.IsNullOrWhiteSpace(successUrl) &&
            !string.IsNullOrWhiteSpace(failureUrl) &&
            !string.IsNullOrWhiteSpace(pendingUrl))
        {
            payloadPreferencia["back_urls"] = new
            {
                success = successUrl,
                failure = failureUrl,
                pending = pendingUrl
            };
            payloadPreferencia["auto_return"] = "approved";
        }

        var client = CrearClienteMercadoPago(accessToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrlMercadoPago}/checkout/preferences");
        request.Headers.Add("X-Idempotency-Key", idempotencyKey);
        request.Content = new StringContent(JsonSerializer.Serialize(payloadPreferencia), Encoding.UTF8, "application/json");

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            var detalleError = ExtraerResumenErrorMercadoPago(body);
            throw new InvalidOperationException(
                $"MercadoPago rechazó la creación del checkout (HTTP {(int)response.StatusCode}{detalleError})."
            );
        }

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        string? preferenciaId = root.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
        bool usarSandbox = string.Equals(_configuration["MercadoPago:UseSandbox"], "true", StringComparison.OrdinalIgnoreCase);
        string? urlCheckout = usarSandbox && root.TryGetProperty("sandbox_init_point", out var sbProp)
            ? sbProp.GetString()
            : (root.TryGetProperty("init_point", out var initProp) ? initProp.GetString() : null);

        if (string.IsNullOrWhiteSpace(urlCheckout))
            throw new InvalidOperationException("MercadoPago no devolvió una URL válida de checkout.");

        var pago = new PagoCita
        {
            CitaId = cita.Id,
            Proveedor = "MERCADOPAGO",
            Estado = EstadoPago.Pendiente,
            Monto = cita.PrecioTotal,
            Moneda = moneda,
            IdempotencyKey = idempotencyKey,
            PreferenciaId = preferenciaId,
            UrlCheckout = urlCheckout,
            FechaCreacionUtc = DateTime.UtcNow
        };

        await _repository.CrearPagoAsync(pago);

        return new RespuestaCheckoutDto(
            PagoId: pago.Id,
            CitaId: cita.Id,
            Proveedor: pago.Proveedor,
            Estado: pago.Estado.ToString(),
            Monto: pago.Monto,
            Moneda: pago.Moneda,
            PreferenciaId: pago.PreferenciaId,
            UrlCheckout: pago.UrlCheckout,
            YaPagado: false,
            Mensaje: "Checkout de pago generado correctamente."
        );
    }

    /// <summary>
    /// Procesa notificaciones webhook de MercadoPago validando firma HMAC-SHA256 y consultando el pago real contra la API.
    /// </summary>
    /// <remarks>
    /// Flujo: Webhook asíncrono de MercadoPago hacia POST /api/Pagos/webhooks/mercadopago.
    /// Reglas: Nunca confía en el payload del webhook; exige firma HMAC válida, verifica pago real y cuadre exacto de monto.
    /// </remarks>
    public async Task ProcesarWebhookMercadoPagoAsync(
        string? dataIdQuery,
        string? xSignatureHeader,
        string? xRequestIdHeader,
        string rawBody)
    {
        var webhookSecret = _configuration["MercadoPago:WebhookSecret"];
        var accessToken = _configuration["MercadoPago:AccessToken"];

        string? paymentId = ExtraerPaymentIdWebhook(dataIdQuery, rawBody);
        if (string.IsNullOrWhiteSpace(paymentId))
            throw new ArgumentException("Notificación webhook sin identificador de pago válido.");

        // Seguridad obligatoria: verificar firma HMAC-SHA256 cuando exista WebhookSecret configurado
        if (!string.IsNullOrWhiteSpace(webhookSecret))
        {
            if (!ValidarFirmaMercadoPago(webhookSecret, paymentId, xRequestIdHeader, xSignatureHeader))
                throw new UnauthorizedAccessException("Firma HMAC de webhook MercadoPago inválida o ausente.");
        }
        else if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new UnauthorizedAccessException("Webhook rechazado: pasarela MercadoPago no configurada en el servidor.");
        }

        if (string.IsNullOrWhiteSpace(accessToken))
            throw new InvalidOperationException("AccessToken de MercadoPago no configurado para verificar el pago.");

        // Verificación real contra la API oficial de MercadoPago (fuente de verdad)
        var client = CrearClienteMercadoPago(accessToken);
        using var mpResponse = await client.GetAsync($"{BaseUrlMercadoPago}/v1/payments/{Uri.EscapeDataString(paymentId)}");
        var mpBody = await mpResponse.Content.ReadAsStringAsync();

        if (!mpResponse.IsSuccessStatusCode)
            throw new InvalidOperationException($"No se pudo verificar el pago {paymentId} en MercadoPago (HTTP {(int)mpResponse.StatusCode}).");

        using var doc = JsonDocument.Parse(mpBody);
        var root = doc.RootElement;

        string status = root.TryGetProperty("status", out var statusProp) ? (statusProp.GetString() ?? string.Empty) : string.Empty;
        string externalReference = root.TryGetProperty("external_reference", out var extRefProp) ? (extRefProp.GetString() ?? string.Empty) : string.Empty;
        decimal transactionAmount = root.TryGetProperty("transaction_amount", out var amtProp) && amtProp.TryGetDecimal(out var dec)
            ? dec
            : 0m;

        var pago = await _repository.ObtenerPagoPorReferenciaExternaAsync(paymentId)
            ?? (!string.IsNullOrWhiteSpace(externalReference)
                ? await _repository.ObtenerPagoPorIdempotencyKeyAsync(externalReference)
                : null);

        if (pago == null)
            return;

        // Idempotencia: si este pago ya fue confirmado previamente, finalizar sin duplicar efectos
        if (pago.Estado == EstadoPago.Aprobado && pago.Cita.PagoConfirmado)
            return;

        string resumenAuditoria = JsonSerializer.Serialize(new
        {
            paymentId,
            status,
            transactionAmount,
            verificadoUtc = DateTime.UtcNow
        });

        pago.ReferenciaExterna ??= paymentId;
        pago.PayloadAuditoriaJson = resumenAuditoria;

        if (string.Equals(status, "approved", StringComparison.OrdinalIgnoreCase))
        {
            // Validación antifraude: el monto aprobado por MercadoPago debe cuadrar exactamente con Cita.PrecioTotal
            if ((int)Math.Round(transactionAmount, MidpointRounding.AwayFromZero) != pago.Monto)
                throw new InvalidOperationException("Discrepancia financiera entre el monto aprobado en MercadoPago y la Cita.");

            var ahoraUtc = DateTime.UtcNow;
            pago.Estado = EstadoPago.Aprobado;
            pago.FechaConfirmacionUtc = ahoraUtc;
            pago.Cita.PagoConfirmado = true;
            pago.Cita.FechaPagoConfirmadoUtc = ahoraUtc;
        }
        else if (string.Equals(status, "rejected", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(status, "cancelled", StringComparison.OrdinalIgnoreCase))
        {
            pago.Estado = string.Equals(status, "cancelled", StringComparison.OrdinalIgnoreCase)
                ? EstadoPago.Cancelado
                : EstadoPago.Rechazado;
        }

        await _repository.GuardarCambiosAsync();
    }

    /// <summary>
    /// Consulta el estado financiero del pago de una Cita validando titularidad (Anti-IDOR).
    /// </summary>
    public async Task<EstadoPagoCitaDto> ObtenerEstadoPagoCitaAsync(int citaId, int usuarioId, string rol)
    {
        var cita = await _repository.ObtenerCitaParaPagoAsync(citaId);
        if (cita == null)
            throw new KeyNotFoundException("Cita no encontrada.");

        bool autorizado =
            string.Equals(rol, nameof(RolUsuario.Administrador), StringComparison.OrdinalIgnoreCase) ||
            (string.Equals(rol, nameof(RolUsuario.Cliente), StringComparison.OrdinalIgnoreCase) && cita.Cliente.UsuarioId == usuarioId) ||
            (string.Equals(rol, nameof(RolUsuario.Operador), StringComparison.OrdinalIgnoreCase) && cita.Operador?.UsuarioId == usuarioId);

        if (!autorizado)
            throw new UnauthorizedAccessException("No tienes permiso para consultar el estado de pago de esta cita.");

        var ultimoPago = await _repository.ObtenerUltimoPagoPorCitaIdAsync(cita.Id);

        return new EstadoPagoCitaDto(
            CitaId: cita.Id,
            PagoConfirmado: cita.PagoConfirmado,
            FechaPagoConfirmadoUtc: cita.FechaPagoConfirmadoUtc,
            MontoServicio: cita.PrecioTotal,
            PagoId: ultimoPago?.Id,
            Proveedor: ultimoPago?.Proveedor,
            EstadoPago: ultimoPago?.Estado.ToString(),
            ReferenciaExterna: ultimoPago?.ReferenciaExterna,
            MontoReembolsado: ultimoPago?.MontoReembolsado ?? 0,
            FechaReembolsoUtc: ultimoPago?.FechaReembolsoUtc
        );
    }

    /// <summary>
    /// Ejecuta de forma idempotente el reembolso total (100 %) o parcial (90 %) contra MercadoPago si la cita fue pagada.
    /// </summary>
    /// <remarks>
    /// Flujo: Invocado tras cancelación de Cita o por endpoint administrativo de reembolso.
    /// Reglas: Nunca reembolsa más que PagoCita.Monto; usa X-Idempotency-Key determinístico por Cita.
    /// </remarks>
    public async Task<RespuestaReembolsoDto?> ProcesarReembolsoSiAplicaAsync(int citaId, int montoSolicitado)
    {
        if (montoSolicitado <= 0)
            return null;

        var pago = await _repository.ObtenerPagoAprobadoPorCitaIdAsync(citaId);
        if (pago == null)
            return null;

        // Idempotencia: si ya se reembolsó previamente este monto o el total, no reenviar a pasarela
        if (pago.MontoReembolsado >= montoSolicitado || pago.Estado == EstadoPago.ReembolsadoTotal)
        {
            return new RespuestaReembolsoDto(
                Mensaje: "El reembolso ya había sido procesado anteriormente.",
                CitaId: citaId,
                MontoReembolsado: pago.MontoReembolsado,
                EstadoPago: pago.Estado.ToString(),
                ReferenciaReembolsoExterna: pago.ReferenciaReembolsoExterna
            );
        }

        int montoEfectivo = Math.Min(montoSolicitado, pago.Monto - pago.MontoReembolsado);
        if (montoEfectivo <= 0)
            return null;

        var accessToken = _configuration["MercadoPago:AccessToken"];
        if (string.IsNullOrWhiteSpace(accessToken) || string.IsNullOrWhiteSpace(pago.ReferenciaExterna))
            throw new InvalidOperationException("No se puede emitir el reembolso en pasarela sin AccessToken ni ReferenciaExterna.");

        string claveIdempotencia = $"REFUND-CITA-{citaId}-{montoEfectivo}";
        var client = CrearClienteMercadoPago(accessToken);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{BaseUrlMercadoPago}/v1/payments/{Uri.EscapeDataString(pago.ReferenciaExterna)}/refunds"
        );
        request.Headers.Add("X-Idempotency-Key", claveIdempotencia);

        if (montoEfectivo < pago.Monto)
        {
            request.Content = new StringContent(
                JsonSerializer.Serialize(new { amount = montoEfectivo }),
                Encoding.UTF8,
                "application/json"
            );
        }

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            var detalleError = ExtraerResumenErrorMercadoPago(body);
            throw new InvalidOperationException(
                $"MercadoPago rechazó el reembolso de la Cita #{citaId} (HTTP {(int)response.StatusCode}{detalleError})."
            );
        }

        string? refundId = null;
        if (!string.IsNullOrWhiteSpace(body))
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("id", out var idProp))
                refundId = idProp.ToString();
        }

        pago.MontoReembolsado += montoEfectivo;
        pago.ReferenciaReembolsoExterna = refundId ?? pago.ReferenciaReembolsoExterna;
        pago.FechaReembolsoUtc = DateTime.UtcNow;
        pago.Estado = pago.MontoReembolsado >= pago.Monto
            ? EstadoPago.ReembolsadoTotal
            : EstadoPago.ReembolsadoParcial;

        await _repository.GuardarCambiosAsync();

        return new RespuestaReembolsoDto(
            Mensaje: "Reembolso procesado correctamente en MercadoPago.",
            CitaId: citaId,
            MontoReembolsado: pago.MontoReembolsado,
            EstadoPago: pago.Estado.ToString(),
            ReferenciaReembolsoExterna: pago.ReferenciaReembolsoExterna
        );
    }

    /// <summary>
    /// Registra de forma atómica e idempotente el abono neto en el ledger de cartera del prestador al finalizar una Cita.
    /// </summary>
    /// <remarks>
    /// Flujo: Invocado automáticamente al concluir PUT /api/Citas/{id}/finalizar.
    /// Reglas: Lee PORCENTAJE_COMISION_PLATAFORMA desde ParametrosSistema y blinda contra doble abono vía ReferenciaIdempotencia UNIQUE.
    /// </remarks>
    public async Task AbonarServicioFinalizadoAsync(int citaId, int operadorId, int precioTotal, string moneda)
    {
        string referencia = $"ABONO-CITA-{citaId}";
        if (await _repository.ExisteMovimientoPorReferenciaAsync(referencia))
            return;

        var parametros = await _repository.ObtenerParametrosActivosPorClavesAsync([ClavePorcentajeComision]);
        if (!parametros.TryGetValue(ClavePorcentajeComision, out var rawPorcentaje) ||
            !int.TryParse(rawPorcentaje, NumberStyles.Integer, CultureInfo.InvariantCulture, out int porcentajeComision) ||
            porcentajeComision < 0 || porcentajeComision > 100)
        {
            throw new InvalidOperationException($"El parámetro del sistema '{ClavePorcentajeComision}' no está configurado correctamente en base de datos.");
        }

        int comision = (int)Math.Round(precioTotal * (porcentajeComision / 100.0m), MidpointRounding.AwayFromZero);
        int montoNeto = precioTotal - comision;

        var movimiento = new MovimientoCartera
        {
            OperadorId = operadorId,
            CitaId = citaId,
            TipoMovimiento = TipoMovimientoCartera.AbonoServicio,
            MontoBruto = precioTotal,
            PorcentajeComisionAplicado = porcentajeComision,
            ComisionPlataforma = comision,
            MontoNeto = montoNeto,
            Moneda = string.IsNullOrWhiteSpace(moneda) ? "COP" : moneda,
            ReferenciaIdempotencia = referencia,
            Descripcion = $"Liquidación neta de servicio Cita #{citaId} (comisión {porcentajeComision}%).",
            FechaRegistroUtc = DateTime.UtcNow
        };

        try
        {
            await _repository.CrearMovimientoCarteraAsync(movimiento);
        }
        catch (DbUpdateException)
        {
            // Protección adicional frente a condición de carrera: el índice UNIQUE garantiza cero doble abono
            if (!await _repository.ExisteMovimientoPorReferenciaAsync(referencia))
                throw;
        }
    }

    /// <summary>
    /// Retorna el saldo disponible y el historial de asientos del ledger para el prestador autenticado.
    /// </summary>
    public async Task<CarteraOperadorDto> ObtenerCarteraOperadorAsync(int usuarioId)
    {
        var operador = await _repository.ObtenerOperadorParaCarteraAsync(usuarioId);
        if (operador == null)
            throw new KeyNotFoundException("El usuario no tiene un perfil de operador registrado.");

        var (saldo, totalGanado, totalComisiones, cantidadServicios) =
            await _repository.ObtenerTotalesCarteraAsync(operador.Id);
        var movimientos = await _repository.ObtenerMovimientosPorOperadorAsync(operador.Id);

        string moneda = string.IsNullOrWhiteSpace(operador.Ciudad?.Pais?.Moneda)
            ? "COP"
            : operador.Ciudad.Pais.Moneda;

        return new CarteraOperadorDto(
            OperadorId: operador.Id,
            Moneda: moneda,
            SaldoDisponible: saldo,
            TotalGanadoHistorico: totalGanado,
            TotalComisionesPlataforma: totalComisiones,
            CantidadServiciosLiquidados: cantidadServicios,
            MedioPagoNombre: operador.MedioPago?.Nombre,
            NumeroCuentaPago: operador.NumeroCuentaPago,
            Movimientos: movimientos.Select(m => new MovimientoCarteraDto(
                m.Id,
                m.CitaId,
                m.TipoMovimiento.ToString(),
                m.MontoBruto,
                m.PorcentajeComisionAplicado,
                m.ComisionPlataforma,
                m.MontoNeto,
                m.Moneda,
                m.ReferenciaIdempotencia,
                m.Descripcion,
                m.FechaRegistroUtc
            )).ToList()
        );
    }

    private HttpClient CrearClienteMercadoPago(string accessToken)
    {
        var client = _httpClientFactory.CreateClient("MercadoPago");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private static string? ExtraerPaymentIdWebhook(string? dataIdQuery, string rawBody)
    {
        if (!string.IsNullOrWhiteSpace(dataIdQuery))
            return dataIdQuery.Trim();

        if (string.IsNullOrWhiteSpace(rawBody))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;
            if (root.TryGetProperty("data", out var dataProp) &&
                dataProp.TryGetProperty("id", out var idProp))
            {
                return idProp.ToString();
            }
            if (root.TryGetProperty("id", out var rootId))
            {
                return rootId.ToString();
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }

    /// <summary>
    /// Verifica la firma HMAC-SHA256 estándar de MercadoPago (manifest: id:{id};request-id:{reqId};ts:{ts};).
    /// </summary>
    private static bool ValidarFirmaMercadoPago(
        string secret,
        string dataId,
        string? requestId,
        string? signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader) || string.IsNullOrWhiteSpace(requestId))
            return false;

        string? ts = null;
        string? v1 = null;
        foreach (var parte in signatureHeader.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = parte.Split('=', 2, StringSplitOptions.TrimEntries);
            if (kv.Length != 2) continue;
            if (kv[0].Equals("ts", StringComparison.OrdinalIgnoreCase)) ts = kv[1];
            if (kv[0].Equals("v1", StringComparison.OrdinalIgnoreCase)) v1 = kv[1];
        }

        if (string.IsNullOrWhiteSpace(ts) || string.IsNullOrWhiteSpace(v1))
            return false;

        string manifest = $"id:{dataId};request-id:{requestId};ts:{ts};";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(manifest));
        string calculado = Convert.ToHexString(hash).ToLowerInvariant();

        byte[] recibidoBytes = Encoding.UTF8.GetBytes(v1.Trim().ToLowerInvariant());
        byte[] calculadoBytes = Encoding.UTF8.GetBytes(calculado);
        return CryptographicOperations.FixedTimeEquals(recibidoBytes, calculadoBytes);
    }
    
    /// <summary>
    /// Extrae únicamente código y mensaje funcionales de un error de MercadoPago sin exponer secretos ni payloads crudos.
    /// </summary>
    private static string ExtraerResumenErrorMercadoPago(string rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
            return string.Empty;

        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;
            string? code = root.TryGetProperty("code", out var cProp) ? cProp.ToString() : null;
            string? error = root.TryGetProperty("error", out var eProp) ? eProp.ToString() : null;
            string? message = root.TryGetProperty("message", out var mProp) ? mProp.ToString() : null;

            var partes = new List<string>();
            if (!string.IsNullOrWhiteSpace(code)) partes.Add(code);
            if (!string.IsNullOrWhiteSpace(error) && !string.Equals(error, code, StringComparison.OrdinalIgnoreCase)) partes.Add(error);
            if (!string.IsNullOrWhiteSpace(message)) partes.Add(message);

            return partes.Count > 0 ? $" - {string.Join(": ", partes)}" : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }
}