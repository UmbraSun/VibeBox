namespace Application.Common.Exceptions;

/// <summary>
/// Thrown when saving a message whose client message id the sender already used: a retry of a send
/// that was in fact committed. Handlers return the existing message instead.
/// </summary>
public sealed class DuplicateClientMessageException : Exception
{
    public DuplicateClientMessageException(Exception innerException)
        : base("A message with this client message id already exists.", innerException)
    {
    }
}
