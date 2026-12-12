using AccessibleVideoEditor.Core.Commands;

namespace AccessibleVideoEditor.Core.Tests;

public class KeyMapTests
{
    private static KeyGesture G(string text) => KeyGesture.TryParse(text) ?? throw new ArgumentException(text);

    [Theory]
    [InlineData("Ctrl+Shift+P", "Ctrl+Shift+P")]
    [InlineData("shift+ctrl+p", "Ctrl+Shift+P")]
    [InlineData("Alt+Ctrl+F5", "Ctrl+Alt+F5")]
    [InlineData("F2", "F2")]
    [InlineData("f12", "F12")]
    [InlineData(";", "Semicolon")]
    [InlineData("'", "Apostrophe")]
    [InlineData(":", "Shift+Semicolon")]
    [InlineData("Shift+Comma", "Shift+Comma")]
    [InlineData("Ctrl+Comma", "Ctrl+Comma")]
    [InlineData("Applications", "Applications")]
    [InlineData("Ctrl+Return", "Ctrl+Return")]
    [InlineData("Alt+BracketLeft", "Alt+BracketLeft")]
    [InlineData("m", "M")]
    [InlineData("Ctrl+0", "Ctrl+0")]
    public void Parses_and_prints_in_the_registry_spelling(string text, string expected)
    {
        Assert.Equal(expected, G(text).ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Hyper+P")]
    [InlineData("Ctrl+")]
    [InlineData("1 to 9")]
    [InlineData("Numpad1-9")]
    [InlineData("W while sweeping")]
    [InlineData("Ctrl+NotAKey")]
    public void Refuses_what_is_not_one_gesture(string text)
    {
        Assert.Null(KeyGesture.TryParse(text));
    }

    [Theory]
    // What a toolkit reports, as X keysym names, against what the registry says.
    [InlineData(KeyModifiers.None, "semicolon", "Semicolon")]
    [InlineData(KeyModifiers.Shift, "colon", "Shift+Semicolon")]
    [InlineData(KeyModifiers.None, "colon", "Shift+Semicolon")]
    [InlineData(KeyModifiers.Ctrl, "comma", "Ctrl+Comma")]
    [InlineData(KeyModifiers.Shift, "less", "Shift+Comma")]
    [InlineData(KeyModifiers.None, "KP_7", "Numpad7")]
    [InlineData(KeyModifiers.None, "Menu", "Applications")]
    [InlineData(KeyModifiers.Shift, "ISO_Left_Tab", "Shift+Tab")]
    [InlineData(KeyModifiers.None, "space", "Space")]
    [InlineData(KeyModifiers.Ctrl, "equal", "Ctrl+Equals")]
    [InlineData(KeyModifiers.Ctrl | KeyModifiers.Shift, "P", "Ctrl+Shift+P")]
    [InlineData(KeyModifiers.None, "Page_Down", "PageDown")]
    public void Toolkit_key_names_match_registry_spellings(KeyModifiers modifiers, string keysym, string expected)
    {
        Assert.Equal(G(expected), new KeyGesture(modifiers, keysym));
    }

    [Fact]
    public void Ranges_pairs_and_families_expand()
    {
        Assert.Equal(["1", "2", "3", "4", "5", "6", "7", "8", "9"],
            KeyGesture.ParseBinding("1 to 9").Select(g => g.ToString()));
        Assert.Equal(["Ctrl+1", "Ctrl+2", "Ctrl+3", "Ctrl+4", "Ctrl+5", "Ctrl+6"],
            KeyGesture.ParseBinding("Ctrl+1 to Ctrl+6").Select(g => g.ToString()));
        Assert.Equal(["BracketLeft", "BracketRight"],
            KeyGesture.ParseBinding("[ and ]").Select(g => g.ToString()));
        Assert.Equal(["Alt+Left", "Alt+Right", "Alt+Up", "Alt+Down"],
            KeyGesture.ParseBinding("Alt+Arrows").Select(g => g.ToString()));
        Assert.Equal(9, KeyGesture.ParseBinding("Numpad1-9").Count);
        Assert.Empty(KeyGesture.ParseBinding("Ctrl+1 to Shift+6"));
        Assert.Empty(KeyGesture.ParseBinding("9 to 1"));
    }

    [Fact]
    public void Every_registry_binding_parses_unless_it_describes_a_mode()
    {
        // A typo in a binding would otherwise make a key silently do nothing:
        // it parses to no gesture, so nothing dispatches it. Only these are
        // meant to be words.
        string[] described = ["F8 while the viewfinder is open", "X, then sound", "X, then save", "W while sweeping"];

        var unparsed = CommandRegistry.All
            .SelectMany(c => c.Alternate is null ? [c.DefaultBinding] : new[] { c.DefaultBinding, c.Alternate })
            .Where(b => KeyGesture.ParseBinding(b).Count == 0)
            .Distinct()
            .Order()
            .ToList();

        Assert.Equal(described.Order(), unparsed);
    }

    [Fact]
    public void Every_view_is_checked_for_conflicts()
    {
        Assert.Equal(
            [CommandContext.MediaBin, CommandContext.Tracks, CommandContext.Timeline, CommandContext.Transcript,
             CommandContext.Viewfinder, CommandContext.Stream, CommandContext.Images],
            CommandContextExtensions.Panes());

        // Every flag in Global is a view somebody can be in.
        var all = CommandContextExtensions.Panes().Aggregate(CommandContext.None, (a, p) => a | p);
        Assert.Equal(CommandContext.Global, all);
    }

    [Theory]
    [InlineData("F2", CommandContext.Timeline, "render.master")]
    [InlineData("F2", CommandContext.Stream, "stream.renameScene")]
    [InlineData("Ctrl+Shift+P", CommandContext.Timeline, "palette.open")]
    [InlineData("Ctrl+Shift+P", CommandContext.Stream, "stream.announce")]
    [InlineData("Ctrl+M", CommandContext.Tracks, "render.master")]
    [InlineData("Ctrl+M", CommandContext.Timeline, "marker.list")]
    [InlineData("Space", CommandContext.Stream, "stream.music")]
    [InlineData("I", CommandContext.Images, "image.toProject")]
    [InlineData("I", CommandContext.Timeline, "select.in")]
    [InlineData("M", CommandContext.Tracks, "track.mute")]
    [InlineData("M", CommandContext.Timeline, "edit.marker")]
    [InlineData("Ctrl+S", CommandContext.Images, "file.save")]
    [InlineData("Shift+F10", CommandContext.MediaBin, "menu.context")]
    public void The_focused_views_own_binding_wins(string key, CommandContext pane, string expected)
    {
        Assert.Equal(expected, KeyMap.Default.Resolve(G(key), pane)?.Id);
    }

    [Fact]
    public void A_key_bound_nowhere_resolves_to_nothing()
    {
        Assert.Null(KeyMap.Default.Resolve(G("Ctrl+Alt+Shift+F24"), CommandContext.Timeline));
    }

    [Fact]
    public void Shadowing_is_reported_so_a_window_handler_knows_to_step_aside()
    {
        Assert.True(KeyMap.Default.IsShadowed(G("F2"), CommandContext.Stream));
        Assert.False(KeyMap.Default.IsShadowed(G("F2"), CommandContext.Timeline));

        // Tab is the timeline's own key, but nothing wider claims it.
        Assert.False(KeyMap.Default.IsShadowed(G("Tab"), CommandContext.Timeline));
    }

    [Fact]
    public void Equally_specific_bindings_conflict_and_resolve_to_nothing()
    {
        var map = new KeyMap(
        [
            new CommandDefinition("a.one", "One", "Q", CommandGroup.Editing, KeyOrigin.Invented, Context: CommandContext.Editing),
            new CommandDefinition("a.two", "Two", "Q", CommandGroup.Editing, KeyOrigin.Invented,
                Context: CommandContext.Timeline | CommandContext.Tracks),
            new CommandDefinition("a.three", "Three", "Q", CommandGroup.Editing, KeyOrigin.Invented),
        ]);

        Assert.Null(map.Resolve(G("Q"), CommandContext.Timeline));
        Assert.Equal(["Q in Timeline: a.one, a.two"], map.Conflicts());

        // Outside the overlap the narrower one still wins cleanly.
        Assert.Equal("a.one", map.Resolve(G("Q"), CommandContext.Transcript)?.Id);
        Assert.Equal("a.three", map.Resolve(G("Q"), CommandContext.Images)?.Id);
    }

    [Fact]
    public void Shadows_lists_each_hidden_command_once_per_view()
    {
        var shadows = KeyMap.Default.Shadows()
            .Select(s => $"{s.Gesture} in {s.Pane}: {s.Wins.Id} over {s.Hidden.Id}")
            .ToList();

        Assert.Contains("F2 in Stream: stream.renameScene over render.master", shadows);
        Assert.Contains("Ctrl+Shift+P in Stream: stream.announce over palette.open", shadows);
        Assert.DoesNotContain(shadows, s => s.StartsWith("F2 in Timeline", StringComparison.Ordinal));
        Assert.Equal(shadows.Count, shadows.Distinct().Count());
    }

    [Fact]
    public void Gestures_for_a_command_include_its_alternate()
    {
        Assert.Equal(["F2", "Ctrl+M"], KeyMap.Default.GesturesFor("render.master").Select(g => g.ToString()));
        Assert.Empty(KeyMap.Default.GesturesFor("no.such.command"));
    }

    [Theory]
    [InlineData("A", true)]
    [InlineData("Shift+A", true)]
    [InlineData("Space", true)]
    [InlineData("Shift+Space", true)]
    [InlineData("Return", true)]
    [InlineData("Ctrl+C", true)]
    [InlineData("Ctrl+Shift+Z", true)]
    [InlineData("Ctrl+Left", true)]
    [InlineData("Ctrl+Semicolon", true)]
    [InlineData("F2", false)]
    [InlineData("Shift+F3", false)]
    [InlineData("Ctrl+S", false)]
    [InlineData("Ctrl+Shift+P", false)]
    [InlineData("Ctrl+Up", true)]
    [InlineData("Alt+BracketLeft", true)]
    [InlineData("Alt+Up", true)]
    [InlineData("Ctrl+Alt+V", false)]
    [InlineData("Ctrl+Shift+U", true)]
    [InlineData("Ctrl+U", false)]
    [InlineData("PageDown", true)]
    [InlineData("Ctrl+Comma", false)]
    public void Keys_a_text_field_owns_are_recognised(string key, bool owned)
    {
        Assert.Equal(owned, G(key).BelongsToText);
    }
}
