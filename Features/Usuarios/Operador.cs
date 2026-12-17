using System.ComponentModel.DataAnnotations.Schema;
using API.Features.Catalogos;

namespace API.Features.Usuarios;

/// <summary>
/// Perfil operativo del prestador de servicios con checks KYC delegados, datos bancarios y zona GPS activa.
/// </summary>
/// <remarks>
/// Flujo: Registro, validación KYC/bancaria, disponibilidad en vivo y emparejamiento geográfico de Citas.
/// Reglas: No almacena archivos KYC; exige checks obligatorios aprobados antes de operar (Disponible = true) y guarda tiempos en UTC.
/// </remarks>
public class Operador
{
    public int Id { get; set; }

    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;

    /// <summary>Indica si el prestador está conectado para recibir ofertas; nace en false hasta aprobar checks.</summary>
    public bool Disponible { get; set; } = false;

    // --- MOVILIDAD ---
    public int MedioTransporteId { get; set; }
    public MedioTransporte MedioTransporte { get; set; } = null!;

    // --- COBERTURA GEOGRÁFICA Y RADIO GPS DINÁMICO (MATCHING) ---
    public int? CiudadId { get; set; }
    public Ciudad? Ciudad { get; set; }
    public double? LatitudActual { get; set; }
    public double? LongitudActual { get; set; }
    public int RadioCoberturaKm { get; set; }
    public DateTime? UltimaUbicacionUtc { get; set; }

    // --- DATOS BANCARIOS PARA DISPERSIÓN (CAPTURADOS EN APP PRESTADOR) ---
    public int? MedioPagoId { get; set; }
    public MedioPago? MedioPago { get; set; }
    public string NumeroCuentaPago { get; set; } = string.Empty;

    // --- CHECKS KYC DELEGADOS A TERCERO Y VALIDACIÓN BANCARIA (SIN ARCHIVOS EN BD) ---
    public bool KycIdentidadAprobado { get; set; } = false;
    public bool KycAntecedentesAprobado { get; set; } = false;
    public bool CuentaPagoValidada { get; set; } = false;
    public string? KycProveedorReferencia { get; set; }
    public DateTime? FechaAprobacionKycUtc { get; set; }

    /// <summary>Evalúa si el operador cumple todos los checks obligatorios para activarse y recibir ofertas.</summary>
    [NotMapped]
    public bool PuedeOperar => KycIdentidadAprobado && KycAntecedentesAprobado && CuentaPagoValidada;

    // --- RELACIÓN M:N CON ACTIVIDADES HABILITADAS ---
    public ICollection<OperadorActividad> OperadorActividades { get; set; } = new List<OperadorActividad>();
}