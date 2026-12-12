using System.Runtime.InteropServices;
using AccessibleVideoEditor.Core.Commands;
using Gtk_ = Gtk;

namespace AccessibleVideoEditor.Gtk;

/// <summary>
/// A GTK key press as the registry spells it.
///
/// The keyval alone is the wrong question on anything but a US layout: on a
/// Russian layout Control and S arrives as a Cyrillic letter and matches
/// nothing. GTK's own shortcut matching asks gdk_key_event_get_match, which
/// tries the other layout groups for a Latin key and separates the modifiers
/// that chose the character from the ones held as a chord. GirCore does not
/// wrap it, so it is called directly; if the library cannot be found the
/// keyval name is used as before.
/// </summary>
internal static unsafe class KeyEvents
{
    private static readonly delegate* unmanaged<nint, uint*, Gdk.ModifierType*, int> GetMatch = Load();

    /// <summary>The gesture, or null for a chord with Super or Meta, which no command uses.</summary>
    public static KeyGesture? GestureOf(Gtk_.EventControllerKey sender, uint keyval, Gdk.ModifierType state)
    {
        if ((state & (Gdk.ModifierType.SuperMask | Gdk.ModifierType.MetaMask | Gdk.ModifierType.HyperMask)) != 0)
        {
            return null;
        }

        if (GetMatch != null && sender.GetCurrentEvent() is Gdk.KeyEvent key)
        {
            uint matched;
            Gdk.ModifierType modifiers;
            if (GetMatch(key.Handle, &matched, &modifiers) != 0)
            {
                keyval = matched;
                state = modifiers;
            }
        }

        var held = KeyModifiers.None;
        if (state.HasFlag(Gdk.ModifierType.ControlMask)) held |= KeyModifiers.Ctrl;
        if (state.HasFlag(Gdk.ModifierType.ShiftMask)) held |= KeyModifiers.Shift;
        if (state.HasFlag(Gdk.ModifierType.AltMask)) held |= KeyModifiers.Alt;

        return new KeyGesture(held, Gdk.Functions.KeyvalName(keyval) ?? string.Empty);
    }

    private static delegate* unmanaged<nint, uint*, Gdk.ModifierType*, int> Load()
    {
        foreach (var name in new[] { "libgtk-4.so.1", "libgtk-4-1.dll", "libgtk-4.1.dylib" })
        {
            if (NativeLibrary.TryLoad(name, out var library)
                && NativeLibrary.TryGetExport(library, "gdk_key_event_get_match", out var function))
            {
                return (delegate* unmanaged<nint, uint*, Gdk.ModifierType*, int>)function;
            }
        }

        return null;
    }
}
