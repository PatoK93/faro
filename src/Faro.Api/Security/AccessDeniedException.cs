namespace Faro.Api.Security;

/// <summary>The caller is signed in but may not do this (403). The message never says whether the resource exists. / Quien llama tiene sesión pero no puede hacer esto (403). El mensaje nunca dice si el recurso existe.</summary>
internal sealed class AccessDeniedException : Exception
{
    public AccessDeniedException()
        : base("You do not have permission to do this.")
    {
    }

    public AccessDeniedException(string message)
        : base(message)
    {
    }

    public AccessDeniedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
