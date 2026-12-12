using AccessibleVideoEditor.Core.Commands;

namespace AccessibleVideoEditor.Gtk;

/// <summary>
/// The menu bar and the context menus.
///
/// A menu bar is not decoration here. It is the discoverability floor: every
/// command reachable by keyboard, labelled, with its accelerator spoken by the
/// screen reader when you arrow onto it. Someone who has never read the docs
/// can find "Heal split" by walking the Edit menu, and learn its key on the way
/// past.
///
/// Labels and accelerators come from <see cref="CommandRegistry"/> rather than
/// being typed here, so a menu item cannot drift out of step with the key that
/// actually fires it.
/// </summary>
public static class Menus
{
    /// <summary>File, Edit, View, Timeline, Help.</summary>
    public static Gio.Menu BuildMenuBar()
    {
        var bar = Gio.Menu.New();

        bar.AppendSubmenu("_File", Section(
            [("file.new", "win.file.new"), ("file.open", "win.file.open"), ("file.recent", "win.file.recent")],
            [("file.save", "win.file.save"), ("file.saveAs", "win.file.saveAs"), ("file.revert", "win.file.revert")],
            [("file.importMedia", "win.file.importMedia"), ("file.relink", "win.file.relink"),
             ("file.reloadEdl", "win.file.reloadEdl")],
            [("render.draft", "win.render.draft"), ("render.master", "win.render.master"),
             ("render.presets", "win.render.presets")],
            [("file.exit", "win.file.exit")]));

        bar.AppendSubmenu("_Edit", Section(
            [("edit.undo", "win.edit.undo"), ("edit.redo", "win.edit.redo")],
            [("edit.cut", "win.edit.cut"), ("edit.copy", "win.edit.copy"), ("edit.paste", "win.edit.paste")],
            [("edit.split", "win.edit.split"), ("edit.heal", "win.edit.heal")],
            [("edit.rippleDelete", "win.edit.rippleDelete"), ("edit.lift", "win.edit.lift"),
             ("edit.disable", "win.edit.disable"), ("edit.mute", "win.edit.mute")],
            [("edit.trimHead", "win.edit.trimHead"), ("edit.trimTail", "win.edit.trimTail"),
             ("edit.speed", "win.edit.speed")],
            [("colour.advise", "win.colour.advise"), ("colour.set", "win.colour.set")],
            [("edit.insertHole", "win.edit.insertHole"), ("edit.marker", "win.edit.marker")],
            [("select.segment", "win.select.segment"), ("select.track", "win.select.track"),
             ("select.clear", "win.select.clear")],
            [("edit.group", "win.edit.group"), ("group.list", "win.group.list")],
            [("edit.snap", "win.edit.snap"), ("edit.rippleMode", "win.edit.rippleMode")]));

        bar.AppendSubmenu("_Media", Section(
            [("file.importMedia", "win.file.importMedia"), ("file.relink", "win.file.relink")],
            [("subclip.create", "win.subclip.create"), ("subclip.list", "win.subclip.list")],
            [("multicam.create", "win.multicam.create"), ("multicam.sync", "win.multicam.sync"),
             ("multicam.switch", "win.multicam.switch")],
            [("edit.insert", "win.edit.insert"), ("edit.overwrite", "win.edit.overwrite"),
             ("media.transcribe", "win.media.transcribe")]));

        bar.AppendSubmenu("_Sound", Section(
            [("audio.effects", "win.audio.effects"), ("audio.advise", "win.audio.advise")],
            [("edit.automation", "win.edit.automation")],
            [("track.volume", "win.track.volume"), ("track.pan", "win.track.pan"), ("edit.detachAudio", "win.edit.detachAudio")],
            [("overlay.music", "win.overlay.music"), ("music.duck", "win.music.duck")],
            [("edit.mute", "win.edit.mute")]));

        bar.AppendSubmenu("_Clean_up", Section(
            [("cleanup.fillers", "win.cleanup.fillers"), ("cleanup.silences", "win.cleanup.silences")],
            [("review.quality", "win.review.quality"), ("review.qualityAll", "win.review.qualityAll")],
            [("review.pace", "win.review.pace")]));

        bar.AppendSubmenu("_Mark", Section(
            [("edit.marker", "win.edit.marker"), ("marker.remove", "win.marker.remove"),
             ("marker.list", "win.marker.list")],
            [("review.issues", "win.review.issues"), ("review.describeEdit", "win.review.describeEdit")],
            [("review.describeShots", "win.review.describeShots"), ("review.shotDetail", "win.review.shotDetail"),
             ("cursor.previousShot", "win.cursor.previousShot"), ("cursor.nextShot", "win.cursor.nextShot")],
            [("transcript.find", "win.transcript.find")]));

        bar.AppendSubmenu("_Insert", Section(
            [("track.add", "win.track.add"), ("insert.segment", "win.insert.segment")],
            [("overlay.card", "win.overlay.card"), ("overlay.title", "win.overlay.title"),
             ("overlay.graphic", "win.overlay.graphic"), ("overlay.broll", "win.overlay.broll"),
             ("overlay.music", "win.overlay.music")],
            [("edit.insertHole", "win.edit.insertHole"), ("edit.marker", "win.edit.marker")],
            [("file.importMedia", "win.file.importMedia")]));

        bar.AppendSubmenu("_View", Section(
            [("view.next", "win.view.next"), ("view.previous", "win.view.previous")],
            [("granularity.coarser", "win.granularity.coarser"), ("granularity.finer", "win.granularity.finer")],
            [("cursor.where", "win.cursor.where"), ("speech.verbosity", "win.speech.verbosity")],
            [("capture.output", "win.capture.output")],
            [("palette.open", "win.palette.open"), ("app.preferences", "win.app.preferences")]));

        bar.AppendSubmenu("_Timeline", Section(
            [("cursor.previousSegment", "win.cursor.previousSegment"), ("cursor.nextSegment", "win.cursor.nextSegment")],
            [("cursor.segmentStart", "win.cursor.segmentStart"), ("cursor.segmentEnd", "win.cursor.segmentEnd")],
            [("transition.set", "win.transition.set"), ("transition.audition", "win.transition.audition"),
             ("transition.sound", "win.transition.sound"), ("transition.save", "win.transition.save")],
            [("track.volume", "win.track.volume"), ("track.pan", "win.track.pan")],
            [("track.add", "win.track.add")],
            [("overlay.title", "win.overlay.title"), ("overlay.graphic", "win.overlay.graphic"),
             ("overlay.broll", "win.overlay.broll"), ("overlay.music", "win.overlay.music")]));

        bar.AppendSubmenu("_Stream", Section(
            [("stream.starter", "win.stream.starter"), ("stream.newScene", "win.stream.newScene")],
            [("stream.connectChat", "win.stream.connectChat"),
             ("stream.youtube", "win.stream.youtube"),
             ("stream.facebook", "win.stream.facebook"),
             ("stream.capabilities", "win.stream.capabilities")],
            [("stream.deleteMessage", "win.stream.deleteMessage"), ("stream.timeout", "win.stream.timeout"),
             ("stream.ban", "win.stream.ban"), ("stream.announce", "win.stream.announce")],
            [("stream.music", "win.stream.music"), ("stream.addMusic", "win.stream.addMusic"),
             ("stream.musicNext", "win.stream.musicNext"), ("stream.musicShuffle", "win.stream.musicShuffle"),
             ("stream.musicStop", "win.stream.musicStop")],
            [("stream.key", "win.stream.key"), ("stream.secrets", "win.stream.secrets")],
            [("stream.health", "win.stream.health"), ("stream.meter", "win.stream.meter")],
            [("stream.preflight", "win.stream.preflight"), ("stream.golive", "win.stream.golive")]));

        bar.AppendSubmenu("_Picture", Section(
            [("image.open", "win.image.open"), ("image.describe", "win.image.describe")],
            [("image.fixScan", "win.image.fixScan"), ("image.straighten", "win.image.straighten"),
             ("image.split", "win.image.split")],
            [("image.cropContent", "win.image.cropContent"), ("image.resetCrop", "win.image.resetCrop"),
             ("image.lock", "win.image.lock")],
            [("image.draw", "win.image.draw"), ("image.card", "win.image.card")],
            [("image.correct", "win.image.correct"), ("image.advise", "win.image.advise"),
             ("image.levels", "win.image.levels"), ("image.histogram", "win.image.histogram"),
             ("image.colourLevels", "win.image.colourLevels"), ("image.cast", "win.image.cast")],
            [("image.batch", "win.image.batch")],
            [("image.sweep", "win.image.sweep"), ("image.colours", "win.image.colours"),
             ("image.sample", "win.image.sample")],
            [("image.toProject", "win.image.toProject")],
            [("image.history", "win.image.history")],
            [("image.export", "win.image.export")]));

        bar.AppendSubmenu("_Help", Section(
            [("help.context", "win.help.context"), ("help.keymap", "win.help.keymap")],
            [("help.dependencies", "win.help.dependencies"), ("help.about", "win.help.about")]));

        return bar;
    }

    /// <summary>
    /// The Applications key on a track header. These are the things you would
    /// otherwise have to remember a letter for.
    /// </summary>
    public static Gio.Menu TrackContextMenu() => Section(
        [("track.rename", "win.track.rename"), ("track.type", "win.track.type")],
        [("track.arm", "win.track.arm"), ("capture.device", "win.capture.device"),
         ("capture.channel", "win.capture.channel"),
         ("capture.record", "win.capture.record"), ("capture.viewfinder", "win.capture.viewfinder"),
         ("capture.monitor", "win.capture.monitor")],
        [("track.mute", "win.track.mute"), ("track.solo", "win.track.solo"),
         ("track.lock", "win.track.lock")],
        [("track.add", "win.track.add"), ("track.remove", "win.track.remove")]);

    /// <summary>The Applications key on a clip, title or image in the timeline.</summary>
    public static Gio.Menu ItemContextMenu() => Section(
        [("edit.split", "win.edit.split"), ("edit.heal", "win.edit.heal")],
        [("edit.rippleDelete", "win.edit.rippleDelete"), ("edit.lift", "win.edit.lift"),
         ("edit.disable", "win.edit.disable"), ("edit.mute", "win.edit.mute")],
        [("edit.trimHead", "win.edit.trimHead"), ("edit.trimTail", "win.edit.trimTail"),
         ("edit.speed", "win.edit.speed")],
        [("edit.cut", "win.edit.cut"), ("edit.copy", "win.edit.copy"), ("edit.paste", "win.edit.paste")],
        [("transition.set", "win.transition.set"), ("edit.fade", "win.edit.fade"),
         ("edit.duration", "win.edit.duration"), ("edit.kenBurns", "win.edit.kenBurns"),
         ("card.edit", "win.card.edit"), ("edit.marker", "win.edit.marker")],
        [("colour.advise", "win.colour.advise"), ("colour.set", "win.colour.set")],
        [("review.describeFrame", "win.review.describeFrame"), ("review.quality", "win.review.quality")]);

    /// <summary>The Applications key on a source in the media bin.</summary>
    public static Gio.Menu MediaContextMenu() => Section(
        [("edit.insert", "win.edit.insert"), ("edit.overwrite", "win.edit.overwrite"),
         ("media.transcribe", "win.media.transcribe")],
        [("file.importMedia", "win.file.importMedia")],
        [("review.quality", "win.review.quality")]);

    /// <summary>
    /// Each array is one visually separated group. Separators matter to a
    /// screen reader too - Orca announces the boundary, which chunks a long
    /// menu into something memorable.
    /// </summary>
    private static Gio.Menu Section(params (string CommandId, string Action)[][] groups)
    {
        var menu = Gio.Menu.New();

        foreach (var group in groups)
        {
            var section = Gio.Menu.New();

            foreach (var (commandId, action) in group)
            {
                var command = CommandRegistry.ById(commandId);
                if (command is null) continue;

                var item = Gio.MenuItem.New(command.Title, action);

                // Shown, not installed. An application accelerator fires before
                // any view sees the key, which is how F2 in the stream view
                // started a master render instead of renaming a scene. Keys are
                // dispatched by the window through the key map instead.
                if (KeyMap.Default.GesturesFor(commandId) is [var gesture, ..]
                    && ToGtkAccelerator(gesture) is { } accelerator)
                {
                    item.SetAttributeValue("accel", GLib.Variant.NewString(accelerator));
                }

                section.AppendItem(item);
            }

            menu.AppendSection(null, section);
        }

        return menu;
    }

    /// <summary>"Ctrl+Shift+S" becomes "&lt;Control&gt;&lt;Shift&gt;s", in GTK's accelerator syntax.</summary>
    public static string? ToGtkAccelerator(KeyGesture gesture)
    {
        var modifiers = string.Empty;
        if (gesture.Modifiers.HasFlag(KeyModifiers.Ctrl)) modifiers += "<Control>";
        if (gesture.Modifiers.HasFlag(KeyModifiers.Shift)) modifiers += "<Shift>";
        if (gesture.Modifiers.HasFlag(KeyModifiers.Alt)) modifiers += "<Alt>";

        var key = gesture.Key switch
        {
            "Equals" => "equal",
            "PageUp" => "Page_Up",
            "PageDown" => "Page_Down",
            "Applications" => "Menu",
            "Space" or "Comma" or "Period" or "Semicolon" or "Apostrophe" or "Grave" or "Backslash"
                or "Slash" or "Minus" or "BracketLeft" or "BracketRight" => gesture.Key.ToLowerInvariant(),
            var numpad when numpad.StartsWith("Numpad", StringComparison.Ordinal) => $"KP_{numpad[^1]}",
            var letter when letter.Length == 1 => letter.ToLowerInvariant(),
            var other => other,
        };

        return modifiers + key;
    }
}
