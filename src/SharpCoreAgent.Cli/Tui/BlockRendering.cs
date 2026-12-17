using SharpCoreAgent.Application.Transcript;

namespace SharpCoreAgent.Cli.Tui;

/// <summary>
/// What a block renderer is given: the width it may use and the palette it paints with.
/// </summary>
/// <param name="Width">The available cells, already inside the region's margins.</param>
/// <param name="Theme">The resolved palette.</param>
/// <param name="Glyphs">The glyph set the terminal can render.</param>
public sealed record BlockContext(int Width, Theme Theme, Glyphs Glyphs);

/// <summary>
/// Renders one kind of transcript item.
/// </summary>
/// <remarks>
/// The one-type-per-renderer rule is what makes a new block an addition instead of an edit: the registry maps
/// <see cref="TranscriptItem"/> types to renderers, so no host contains a <c>switch</c> over block kinds. A
/// renderer that wants a new colour reads it from the theme; a renderer that wants a new glyph reads it from
/// <see cref="Glyphs"/>.
/// </remarks>
public interface IBlockRenderer
{
    /// <summary>Gets the item type this renderer handles.</summary>
    Type ItemType { get; }

    /// <summary>
    /// Renders an item.
    /// </summary>
    /// <param name="item">The item; always assignable to <see cref="ItemType"/>.</param>
    /// <param name="context">The width, palette and glyphs.</param>
    /// <returns>The lines, in order; an empty list means the block draws nothing.</returns>
    IReadOnlyList<StyledLine> Render(TranscriptItem item, BlockContext context);
}

/// <summary>
/// A renderer for one item type, with the cast done once.
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
public abstract class BlockRenderer<T> : IBlockRenderer
    where T : TranscriptItem
{
    /// <inheritdoc />
    public Type ItemType => typeof(T);

    /// <inheritdoc />
    public IReadOnlyList<StyledLine> Render(TranscriptItem item, BlockContext context)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Render((T)item, context);
    }

    /// <summary>
    /// Renders the item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="context">The width, palette and glyphs.</param>
    /// <returns>The lines.</returns>
    protected abstract IReadOnlyList<StyledLine> Render(T item, BlockContext context);
}

/// <summary>
/// The renderer table: one renderer per transcript item type, validated at construction.
/// </summary>
public sealed class BlockRendererRegistry
{
    private readonly Dictionary<Type, IBlockRenderer> _renderers;

    /// <summary>
    /// Creates a registry.
    /// </summary>
    /// <param name="renderers">The renderers; a duplicate or a non-item type is a programming error.</param>
    /// <exception cref="ArgumentException">A renderer's type is not a transcript item, or two claim one type.</exception>
    public BlockRendererRegistry(IEnumerable<IBlockRenderer> renderers)
    {
        ArgumentNullException.ThrowIfNull(renderers);
        _renderers = [];

        foreach (var renderer in renderers)
        {
            ArgumentNullException.ThrowIfNull(renderer);
            if (!typeof(TranscriptItem).IsAssignableFrom(renderer.ItemType))
            {
                throw new ArgumentException(
                    $"{renderer.GetType().Name} claims '{renderer.ItemType.Name}', which is not a transcript item.",
                    nameof(renderers));
            }

            if (!_renderers.TryAdd(renderer.ItemType, renderer))
            {
                throw new ArgumentException(
                    $"{renderer.GetType().Name} claims '{renderer.ItemType.Name}', which {_renderers[renderer.ItemType].GetType().Name} already renders.",
                    nameof(renderers));
            }
        }
    }

    /// <summary>Gets the registered renderers by item type.</summary>
    public IReadOnlyDictionary<Type, IBlockRenderer> Renderers => _renderers;

    /// <summary>
    /// Renders an item, or a visible placeholder when no renderer claims it.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="context">The width, palette and glyphs.</param>
    /// <returns>The lines.</returns>
    /// <remarks>
    /// The fallback is a line that names the type rather than an empty string: a block that renders nothing is
    /// indistinguishable from a bug, and the developer reading the transcript is the person who can report it.
    /// </remarks>
    public IReadOnlyList<StyledLine> Render(TranscriptItem item, BlockContext context)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);

        return _renderers.TryGetValue(item.GetType(), out var renderer)
            ? renderer.Render(item, context)
            : [StyledLine.Of($"[{item.GetType().Name}]", context.Theme.Accents.Warning)];
    }

    /// <summary>
    /// Fails when an item type has no renderer, naming every one of them.
    /// </summary>
    /// <param name="itemTypes">The item types that must be renderable.</param>
    /// <exception cref="InvalidOperationException">One or more types have no renderer.</exception>
    public void Validate(IEnumerable<Type> itemTypes)
    {
        ArgumentNullException.ThrowIfNull(itemTypes);
        var missing = itemTypes
            .Where(type => !_renderers.ContainsKey(type))
            .Select(type => type.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        if (missing.Length > 0)
        {
            throw new InvalidOperationException(
                $"No renderer for: {string.Join(", ", missing)}. A transcript item without a renderer would render as a placeholder.");
        }
    }
}
