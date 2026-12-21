using SharpCoreAgent.Domain.Index;

namespace SharpCoreAgent.Indexing;

/// <summary>
/// The index file is there and is not usable: its bytes cannot be read as a database.
/// </summary>
/// <remarks>
/// An <see cref="InvalidOperationException"/> so that a caller which only wants to print a sentence and exit still
/// does the right thing, and a type of its own so that a rebuild can tell the one failure it can repair — a damaged
/// index — from the ones it cannot — a full disk, a locked file, a bug. The original exception is always the inner
/// one: this type adds the sentence about which command repairs the file, and keeps the evidence.
/// </remarks>
internal sealed class IndexUnreadableException : InvalidOperationException
{
    /// <summary>Initializes a new instance of the <see cref="IndexUnreadableException"/> class.</summary>
    /// <param name="message">What to tell the person reading the terminal.</param>
    /// <param name="innerException">What the engine actually threw.</param>
    public IndexUnreadableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}