namespace HueBar.Core;

/// <summary>
/// Prepares a label for display in a Windows menu.
///
/// Windows menus read <c>&amp;</c> as "underline the next letter, and make it the keyboard
/// mnemonic", and a doubled <c>&amp;&amp;</c> as a literal ampersand. Room and scene names come from
/// the bridge, so a room called <c>Mum &amp; Dad's</c> would otherwise show up as
/// <c>Mum Dad's</c> with a stray underline — and our own <c>Refresh rooms &amp; scenes</c> loses its
/// ampersand the same way. Nothing in this menu wants mnemonics, so every label is escaped.
/// </summary>
public static class MenuText
{
    /// <summary>The label as it must be handed to a menu item so it displays exactly as written.</summary>
    public static string Escape(string text) => text.Replace("&", "&&");
}
