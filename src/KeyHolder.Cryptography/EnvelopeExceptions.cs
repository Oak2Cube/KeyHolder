namespace KeyHolder.Cryptography;

/// <summary>
/// An envelope or vault header is malformed: unknown version, bad length, or values outside the allowed bounds.
/// The message never contains key or plain-text material.
/// </summary>
public sealed class CryptoFormatException : Exception
{
    public CryptoFormatException()
        : base("The protected data has an unsupported or damaged format.")
    {
    }

    public CryptoFormatException(string message)
        : base(message)
    {
    }

    public CryptoFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// AES-GCM rejected an envelope: wrong key (for example a wrong master password), wrong context, or changed bytes.
/// No partial plain text is ever returned.
/// </summary>
public sealed class EnvelopeAuthenticationException : Exception
{
    public EnvelopeAuthenticationException()
        : base("The protected data could not be authenticated.")
    {
    }

    public EnvelopeAuthenticationException(string message)
        : base(message)
    {
    }

    public EnvelopeAuthenticationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
