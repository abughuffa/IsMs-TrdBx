namespace CleanArchitecture.Blazor.Server.UI.Components.Inputs.Autocomplete;

/// <summary>
/// A dropdown with type-to-search over a list that is already loaded: the value is a record's id, the text is its name.
/// </summary>
/// <typeparam name="T">int, where 0 means nothing is selected, or int?.</typeparam>
public class OptionAutocomplete<T> : MudAutocomplete<T>
{
    private IEnumerable<KeyValuePair<int, string>>? _source;
    private Dictionary<int, string> _names = new();

    public OptionAutocomplete()
    {
        SearchFunc = Search;
        ToStringFunc = NameOf;
        MaxItems = null;
        // Opening the list shows every option, not only the selected one.
        Strict = false;
    }

    /// <summary>The names to choose from, by id, in the order they are listed.</summary>
    [Parameter] [EditorRequired] public IEnumerable<KeyValuePair<int, string>> Options { get; set; } = [];

    private Dictionary<int, string> Names
    {
        get
        {
            if (ReferenceEquals(_source, Options)) return _names;
            _source = Options;
            _names = new Dictionary<int, string>();
            foreach (var (id, name) in Options) _names.TryAdd(id, name ?? string.Empty);
            return _names;
        }
    }

    protected override void OnParametersSet()
    {
        // Deleting the text clears a clearable field; in the others the selected name comes back.
        ResetValueOnEmptyText = Clearable;
        base.OnParametersSet();
    }

    protected override bool HasValue(T? value) => value is int and not 0;

    private string NameOf(T? value) => value is int id and not 0 ? Names.GetValueOrDefault(id, $"#{id}") : string.Empty;

    private Task<IEnumerable<T>> Search(string? text, CancellationToken cancellationToken)
    {
        var keyword = text?.Trim() ?? string.Empty;
        return Task.FromResult<IEnumerable<T>>(Names
            .Where(option => option.Value.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .Select(option => (T)(object)option.Key)
            .ToList());
    }
}
