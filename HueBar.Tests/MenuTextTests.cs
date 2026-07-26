using System.Text;
using HueBar.Core;

namespace HueBar.Tests;

public class MenuTextTests
{
    [Theory]
    [InlineData("Living Room")]
    [InlineData("Mum & Dad's")]           // a bridge-supplied room name with an ampersand
    [InlineData("Refresh rooms & scenes")]
    [InlineData("&")]
    [InlineData("&&")]                    // already doubled: escaping is applied to raw text, once
    [InlineData("R&B & jazz")]
    [InlineData("")]
    public void An_escaped_label_displays_exactly_what_was_written(string label)
    {
        // The contract isn't "doubles ampersands" — it's "survives Windows' mnemonic parsing
        // unchanged". Assert that end to end, against the parsing rule itself.
        Assert.Equal(label, StripMnemonics(MenuText.Escape(label)));
    }

    [Fact]
    public void Labels_without_ampersands_are_left_alone()
    {
        Assert.Equal("Settings…", MenuText.Escape("Settings…"));
    }

    [Fact]
    public void An_unescaped_ampersand_really_would_be_swallowed()
    {
        // Guards the test above from being vacuous: if StripMnemonics were a no-op, everything would
        // "pass". This pins that the parsing rule we're escaping against actually eats ampersands —
        // leaving the two surrounding spaces, which is precisely how the menu used to render it.
        Assert.Equal("Refresh rooms  scenes", StripMnemonics("Refresh rooms & scenes"));
    }

    /// <summary>
    /// How Windows renders a menu label: <c>&amp;&amp;</c> becomes one literal ampersand, a lone
    /// <c>&amp;</c> disappears (it only underlines the letter that follows).
    /// </summary>
    private static string StripMnemonics(string text)
    {
        var displayed = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '&')
            {
                displayed.Append(text[i]);
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == '&')
            {
                displayed.Append('&');
                i++; // consumed the pair
            }
            // else: a lone '&' marks the next character as the mnemonic and isn't drawn.
        }
        return displayed.ToString();
    }
}
