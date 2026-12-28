using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SnapLite
{
    internal sealed partial class PinNote
    {
        struct Run
        {
            public int Start;
            public FontStyle Style;
            public Color Color;
        }

        List<Run> runs;
        static readonly TimeSpan HtmlTimeout = TimeSpan.FromMilliseconds(400);
        const RegexOptions HtmlOptions = RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        internal static PinNote FromHtml(string html, out string address)
        {
            address = "";
            int start = html.IndexOf("<!--StartFragment-->", StringComparison.OrdinalIgnoreCase);
            if (start >= 0) html = html.Substring(start + 20);
            else
            {
                // CF_HTML offsets count UTF-8 bytes, including the header.
                var offsets = Regex.Match(html, @"\AVersion:.*?StartFragment:\s*(\d+).*?EndFragment:\s*(\d+)", HtmlOptions, HtmlTimeout);
                int left, right;
                if (offsets.Success && int.TryParse(offsets.Groups[1].Value, out left) &&
                    int.TryParse(offsets.Groups[2].Value, out right) && right > left)
                {
                    var bytes = Encoding.UTF8.GetBytes(html);
                    if (right <= bytes.Length) html = Encoding.UTF8.GetString(bytes, left, right - left);
                }
                else if (html.StartsWith("Version:", StringComparison.OrdinalIgnoreCase) && html.Contains("<"))
                    html = html.Substring(html.IndexOf('<'));
            }
            int end = html.IndexOf("<!--EndFragment-->", StringComparison.OrdinalIgnoreCase);
            if (end >= 0) html = html.Substring(0, end);
            html = Regex.Replace(html, @"<(script|style|head|template|iframe)\b[^>]*>.*?(?:</\1\s*>|\z)|<!--.*?(?:-->|\z)", "", HtmlOptions, HtmlTimeout);

            var text = new StringBuilder();
            var styles = new List<Run>();
            var stack = new Stack<Run>();
            var run = new Run();
            foreach (Match token in Regex.Matches(html, @"<(/?)([a-z0-9]+)\b((?>[^>""']+|""[^""]*""|'[^']*')*)>|<![^>]*>|[^<]+|<", HtmlOptions, HtmlTimeout))
            {
                string tag = token.Groups[2].Value.ToLowerInvariant();
                if (tag == "")
                {
                    if (token.Value.StartsWith("<!")) continue;
                    string part = WebUtility.HtmlDecode(token.Value).TrimEnd('\0');
                    if (text.Length == 0) part = part.TrimStart();
                    if (part.Length == 0) continue;
                    run.Start = text.Length;
                    if (styles.Count < 4096) styles.Add(run);
                    text.Append(part);
                    continue;
                }
                string attrs = token.Groups[3].Value;
                bool closing = token.Groups[1].Length != 0;
                if (tag == "img" && address == "")
                {
                    foreach (Match attr in Regex.Matches(attrs, @"\s([\w:-]+)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s'""<>]+))", HtmlOptions, HtmlTimeout))
                    {
                        if (!attr.Groups[1].Value.Equals("src", StringComparison.OrdinalIgnoreCase)) continue;
                        address = WebUtility.HtmlDecode(attr.Groups[2].Value + attr.Groups[3].Value + attr.Groups[4].Value).Trim();
                        break;
                    }
                }
                if (tag == "br" || (closing && (tag == "p" || tag == "div" || tag == "tr" || tag == "li"))) text.Append("\r\n");
                if (closing && (tag == "td" || tag == "th")) text.Append('\t');
                if (tag != "strong" && tag != "b" && tag != "i" && tag != "em" && tag != "u" && tag != "s" &&
                    tag != "span" && tag != "font" && tag != "div" && tag != "p" && tag != "a") continue;
                if (closing)
                {
                    if (stack.Count > 0) run = stack.Pop();
                    continue;
                }
                stack.Push(run);
                if (tag == "strong" || tag == "b" || Regex.IsMatch(attrs, @"font-weight\s*:\s*(bold|[6-9]00)", HtmlOptions)) run.Style |= FontStyle.Bold;
                if (tag == "i" || tag == "em" || Regex.IsMatch(attrs, @"font-style\s*:\s*italic", HtmlOptions)) run.Style |= FontStyle.Italic;
                if (tag == "u" || Regex.IsMatch(attrs, @"text-decoration\s*:\s*underline", HtmlOptions)) run.Style |= FontStyle.Underline;
                if (tag == "s") run.Style |= FontStyle.Strikeout;
                var ink = Regex.Match(attrs, @"(?<![-\w])color\s*[:=]\s*[""']?(#[a-f0-9]{3,6}\b|rgb\([^)]*\)|[a-z]+)", HtmlOptions, HtmlTimeout);
                Color color;
                if (ink.Success && TryColor(ink.Groups[1].Value, out color)) run.Color = color;
                else if (ink.Success && (color = Color.FromName(ink.Groups[1].Value)).IsKnownColor) run.Color = color;
            }
            string content = text.ToString().TrimEnd();
            if (content.Length == 0) return null;
            var note = new PinNote(content);
            if (!note.Swatch && styles.Exists(s => s.Style != FontStyle.Regular || !s.Color.IsEmpty)) note.runs = styles;
            return note;
        }

        Size Layout(Graphics g, bool draw)
        {
            int width = 0, x = 0, y = 0, height = Font.Height + 3;
            using (var format = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
                for (int i = 0; i < runs.Count && y < 8192; i++)
                {
                    Run run = runs[i];
                    int start = run.Start;
                    int end = i + 1 < runs.Count ? Math.Min(Content.Length, runs[i + 1].Start) : Content.Length;
                    using (var font = new Font(Font, Font.Style | run.Style))
                    using (var brush = new SolidBrush(run.Color.IsEmpty ? Ink : run.Color))
                    {
                        while (start < end && y < 8192)
                        {
                            if (Content[start] == '\r') { start++; continue; }
                            if (Content[start] == '\n') { x = 0; y += height; start++; continue; }
                            int length = 0;
                            while (length < 128 && start + length < end && Content[start + length] != '\n' && Content[start + length] != '\r') length++;
                            string chunk = Content.Substring(start, length);
                            int fit, lines;
                            g.MeasureString(chunk, font, new SizeF(640 - x, height * 2), format, out fit, out lines);
                            if (fit == 0 && x > 0) { x = 0; y += height; continue; }
                            chunk = chunk.Substring(0, Math.Max(1, fit));
                            if (draw) g.DrawString(chunk, font, brush, 20 + x, 18 + y, format);
                            x += (int)Math.Ceiling(g.MeasureString(chunk, font, int.MaxValue, format).Width);
                            width = Math.Max(x, width);
                            start += chunk.Length;
                            if (x >= 640 || fit < length) { x = 0; y += height; }
                        }
                    }
                }
            }
            return new Size(width, y + height);
        }
    }
}
