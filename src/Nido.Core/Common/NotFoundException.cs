using Nido.Core.Entities;

namespace Nido.Core.Common;

/// <summary>Se lanza cuando un caso de uso no encuentra la entidad solicitada.</summary>
public sealed class NotFoundException : DomainException
{
    public NotFoundException()
    {
    }

    public NotFoundException(string message)
        : base(message)
    {
    }

    public NotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public static NotFoundException For<T>(Guid id) => new($"No se encontró {typeof(T).Name} con id {id}.");
}
