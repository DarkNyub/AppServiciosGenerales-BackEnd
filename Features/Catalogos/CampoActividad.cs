using System.ComponentModel.DataAnnotations.Schema;
using API.Shared.Enums;

namespace API.Features.Catalogos;

/// <summary>
/// Define un campo dinámico configurable desde BD para el formulario de una Actividad.
/// </summary>
/// <remarks>
/// Flujo: Parametrización de formularios de solicitud (Cliente) y cierre/prestación (Operador).
/// Reglas: Soporta OCP multi-vertical y marca EsDatoSensible para protección reforzada bajo Ley 1581 / Habeas Data.
/// </remarks>
public class CampoActividad
{
    public int Id { get; set; }

    public int ActividadId { get; set; }
    public Actividad Actividad { get; set; } = null!;

    /// <summary>Etapa del flujo donde se renderiza el campo (Solicitud o Cierre).</summary>
    public EtapaFormulario Etapa { get; set; } = EtapaFormulario.Solicitud;

    /// <summary>Identificador técnico único por Actividad y Etapa (ej: requiere_oxigeno, piso_acceso).</summary>
    public string Clave { get; set; } = string.Empty;

    /// <summary>Texto visible para el usuario en español dentro del formulario móvil.</summary>
    public string Etiqueta { get; set; } = string.Empty;

    /// <summary>Tipo de control a renderizar: TEXTO, NUMERO, BOOLEANO, SELECCION o FECHA.</summary>
    public string TipoDato { get; set; } = "TEXTO";

    /// <summary>Arreglo JSONB con opciones válidas cuando TipoDato es SELECCION (ej: ["Baja","Media","Alta"]).</summary>
    [Column(TypeName = "jsonb")]
    public string? OpcionesJson { get; set; }

    public bool Requerido { get; set; } = false;

    /// <summary>Indica si captura información clínica o personal sensible sujeta a Ley 1581.</summary>
    public bool EsDatoSensible { get; set; } = false;

    public int Orden { get; set; } = 0;
    public bool Activo { get; set; } = true;
}