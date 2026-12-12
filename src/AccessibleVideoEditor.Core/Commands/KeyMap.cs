namespace AccessibleVideoEditor.Core.Commands;

/// <summary>
/// Which command a key runs in the focused view.
///
/// A view's own binding beats a wider one: <c>F2</c> renders the master
/// everywhere except the stream view, where it renames a scene. That is
/// the rule the views were already written to, so it is the rule here;
/// what it rules out is two bindings equally specific to the same view,
/// because nothing could say which one the key meant.
/// </summary>
public sealed class KeyMap
{
    private readonly Dictionary<KeyGesture, List<CommandDefinition>> _byGesture = [];
    private readonly Dictionary<string, List<KeyGesture>> _byId = [];

    public KeyMap(IEnumerable<CommandDefinition> commands)
    {
        foreach (var command in commands)
        {
            var gestures = KeyGesture.ParseBinding(command.DefaultBinding).ToList();
            if (command.Alternate is not null) gestures.AddRange(KeyGesture.ParseBinding(command.Alternate));

            _byId[command.Id] = gestures;

            foreach (var gesture in gestures.Distinct())
            {
                if (!_byGesture.TryGetValue(gesture, out var list)) _byGesture[gesture] = list = [];
                list.Add(command);
            }
        }
    }

    public static KeyMap Default { get; } = new(CommandRegistry.All);

    /// <summary>The command this key runs in this view, or null if none, or if two tie.</summary>
    public CommandDefinition? Resolve(KeyGesture gesture, CommandContext pane)
    {
        var winners = Winners(gesture, pane);
        return winners.Count == 1 ? winners[0] : null;
    }

    /// <summary>
    /// True when this view binds the key to something narrower than a command
    /// that also claims it here, so a handler for the wider command has to
    /// step aside.
    /// </summary>
    public bool IsShadowed(KeyGesture gesture, CommandContext pane)
    {
        var live = Live(gesture, pane).ToList();
        return live.Count > 1 && live.Select(Width).Distinct().Count() > 1;
    }

    public IReadOnlyList<KeyGesture> GesturesFor(string commandId) =>
        _byId.TryGetValue(commandId, out var gestures) ? gestures : [];

    /// <summary>
    /// Two commands equally specific to one view on one key. Exposed rather
    /// than only tested, so a user-supplied keymap can be checked too.
    /// </summary>
    public IEnumerable<string> Conflicts()
    {
        foreach (var pane in CommandContextExtensions.Panes())
        {
            foreach (var gesture in _byGesture.Keys.OrderBy(g => g.ToString(), StringComparer.Ordinal))
            {
                var winners = Winners(gesture, pane);
                if (winners.Count > 1)
                {
                    yield return $"{gesture} in {pane}: {string.Join(", ", winners.Select(c => c.Id))}";
                }
            }
        }
    }

    /// <summary>
    /// Every place a view's own key hides a wider command, for F1 and the
    /// manual: a key that does something else here is worth saying.
    /// </summary>
    public IEnumerable<(KeyGesture Gesture, CommandContext Pane, CommandDefinition Wins, CommandDefinition Hidden)> Shadows()
    {
        foreach (var pane in CommandContextExtensions.Panes())
        {
            foreach (var gesture in _byGesture.Keys.OrderBy(g => g.ToString(), StringComparer.Ordinal))
            {
                if (Resolve(gesture, pane) is not { } wins) continue;

                foreach (var hidden in Live(gesture, pane).Where(c => c != wins))
                {
                    yield return (gesture, pane, wins, hidden);
                }
            }
        }
    }

    private IEnumerable<CommandDefinition> Live(KeyGesture gesture, CommandContext pane) =>
        _byGesture.TryGetValue(gesture, out var commands)
            ? commands.Where(c => c.Context.Includes(pane))
            : [];

    private List<CommandDefinition> Winners(KeyGesture gesture, CommandContext pane)
    {
        var live = Live(gesture, pane).ToList();
        if (live.Count <= 1) return live;

        var narrowest = live.Min(Width);
        return [.. live.Where(c => Width(c) == narrowest)];
    }

    private static int Width(CommandDefinition command) =>
        System.Numerics.BitOperations.PopCount((uint)command.Context);
}
