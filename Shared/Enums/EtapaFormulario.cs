namespace API.Shared.Enums;

/// <summary>
/// Define en qué momento del ciclo de vida de una Cita se solicita un campo configurable.
/// </summary>
/// <remarks>
/// Flujo: Formularios dinámicos por Actividad (App Cliente en Solicitud; App Prestador en Cierre).
/// Reglas: Permite gobernar formularios multi-vertical (OCP) desde PostgreSQL sin tocar código.
/// </remarks>
public enum EtapaFormulario
{
    Solicitud = 1,
    Cierre = 2
}