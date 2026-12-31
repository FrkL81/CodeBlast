namespace CodeBlast.Core.Models;

public enum FileChangeStatus
{
    None,        // Sin línea base aún
    Unchanged,   // Enviado previamente y sin cambios
    Modified,    // Hash distinto al de la línea base
    Added,       // No existe en la línea base
    KnownUnsent  // Conocido como "no enviado" (ej. LICENSE desmarcado) y sin cambios
}
