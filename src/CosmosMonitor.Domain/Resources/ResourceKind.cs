namespace CosmosMonitor.Domain.Resources;

/// <summary>Tipo de recurso vigilado. Solo sirve para agrupar y mostrar; las reglas salen de sus pruebas.</summary>
public enum ResourceKind
{
    Server = 1,
    Website = 2,
    Database = 3,
}
