using System.ComponentModel.DataAnnotations.Schema;

namespace API.Features.Catalogos;

/// <summary>
/// Catálogo parametrizable de medios de pago disponibles en la plataforma.
/// </summary>
/// <remarks>
/// Flujo: Selección de pago en App Cliente y dispersión bancaria en App Prestador.
/// Reglas: Permite habilitar/deshabilitar pasarelas e íconos (ImagenUrl) desde BD sin recompilar; ConfiguracionJson nunca se expone al cliente.
/// </remarks>
public class MedioPago
{
    public int Id { get; set; }

    /// <summary>Nombre visible para el cliente (Ej: Nequi, PSE, MercadoPago).</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Código interno único para lógica de integración (Ej: NEQUI, PSE, MERCADOPAGO).</summary>
    public string Codigo { get; set; } = string.Empty;

    /// <summary>Indica si procesa cobros automáticamente mediante API externa.</summary>
    public bool EsPorApi { get; set; }

    /// <summary>Define el tipo de integración (Ej: PasarelaAPI, BilleteraDigital, TransferenciaManual).</summary>
    public string TipoIntegracion { get; set; } = string.Empty;

    /// <summary>Indica si soporta múltiples divisas además de la moneda local.</summary>
    public bool AceptaMultiplesMonedas { get; set; } = false;

    /// <summary>Moneda principal de operación (Por defecto COP para Colombia).</summary>
    public string MonedaPorDefecto { get; set; } = "COP";

    /// <summary>URL pública del ícono o logo oficial del medio de pago (AppServiciosGenerales-Images).</summary>
    public string? ImagenUrl { get; set; }

    /// <summary>
    /// Metadatos técnicos de integración en JSON (ej. endpoints, entorno sandbox/prod).
    /// NUNCA se expone en el DTO público hacia el cliente.
    /// </summary>
    [Column(TypeName = "jsonb")]
    public string? ConfiguracionJson { get; set; }

    /// <summary>Control maestro: si es false, el backend lo oculta automáticamente del frontend.</summary>
    public bool Activo { get; set; } = true;
}