using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace DerAgent100.ClaudeChat
{
    /// <summary>The look of the narrow chat window.</summary>
    static class Ui
    {
        public static readonly Color Background = Hex(0x1f2229), Header = Hex(0x272b34), Card = Hex(0x2b303a),
            Own = Hex(0x3a3350), Ask = Hex(0x3b3222), Input = Hex(0x14161b), Control = Hex(0x333946),
            Accent = Hex(0x7c6cd6), Warn = Hex(0xd9a441), Error = Hex(0x4a2a2e), Foreground = Hex(0xe4e6eb), Muted = Hex(0x9aa0ad);

        static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        public static T Box<T>(this T e, Color background, float radius = 10, float padding = 8) where T : VisualElement
        {
            e.style.backgroundColor = background;
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = radius;
            e.style.paddingLeft = e.style.paddingRight = padding;
            e.style.paddingTop = e.style.paddingBottom = padding * 0.6f;
            return e;
        }

        public static Label Text(string text, Color? color = null)
        {
            var label = new Label(text) { enableRichText = false };
            label.selection.isSelectable = true;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.color = color ?? Foreground;
            label.style.marginLeft = label.style.marginRight = 0;
            label.style.paddingLeft = label.style.paddingRight = 0;
            return label;
        }

        public static Button Button(string text, Action click, Color? background = null)
        {
            var button = new Button(click) { text = text }.Box(background ?? Control, 5);
            button.style.color = background == Warn ? Hex(0x2a1f06) : Foreground;
            button.style.borderTopWidth = button.style.borderBottomWidth = button.style.borderLeftWidth = button.style.borderRightWidth = 0;
            return button;
        }

        public static VisualElement Row(params VisualElement[] children)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.alignItems = Align.Center;
            row.style.flexShrink = 0;
            foreach (var child in children) row.Add(child);
            return row;
        }

        public static VisualElement Spacer()
        {
            var space = new VisualElement();
            space.style.flexGrow = 1;
            return space;
        }
    }
}
