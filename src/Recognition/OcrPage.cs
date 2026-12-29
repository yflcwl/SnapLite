using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SnapLite
{
    internal sealed class OcrBox
    {
        public double X, Y, Width, Height;
        public string Text;
        public bool? SpaceBefore {get;set;}
        public OcrBox() { }
        public OcrBox(double x, double y, double width, double height, string text)
        {
            X = x; Y = y; Width = width; Height = height; Text = text;
        }
    }

    internal sealed class OcrPage
    {
        public string Source, Error;
        public List<OcrBox> Words = new List<OcrBox>();

        public string Format(bool table, List<OcrBox> positions=null,List<int> offsets=null)
        {
            if (Words.Count == 0) return "";
            var rows = new List<List<OcrBox>>();
            List<OcrBox> row = null;
            double baseline = 0, rowHeight = 0;
            foreach (var word in Words.OrderBy(w => w.Y + w.Height / 2))
            {
                double middle = word.Y + word.Height / 2;
                if (row == null || middle - baseline > Math.Max(word.Height, rowHeight) * 0.55)
                {
                    rows.Add(row = new List<OcrBox>());
                    baseline = middle;
                    rowHeight = 0;
                }
                rowHeight = Math.Max(rowHeight,word.Height);
                row.Add(word);
            }

            double left = Words.Min(w => w.X);
            double height = Math.Max(1, Words.Select(w => w.Height).OrderBy(v => v).ElementAt(Words.Count / 2));
            var cells = new List<List<OcrBox>>();
            int rowStart=0;
            foreach (var line in rows)
            {
                var fields = new List<OcrBox>();
                cells.Add(fields);
                OcrBox cell = null;
                var text = new StringBuilder();
                foreach (var word in line.OrderBy(w => w.X))
                {
                    double gap = cell == null ? 0 : word.X - (cell.X + cell.Width);
                    if (cell == null || (table && gap > height * 0.85))
                    {
                        if (cell != null) cell.Text = text.ToString();
                        text.Clear();
                        cell = new OcrBox(word.X, word.Y, word.Width, word.Height, "");
                        fields.Add(cell);
                        if (!table && word.X - left > height * 0.8)
                            text.Append(' ', Math.Min(120, (int)Math.Round((word.X - left) / (height * 0.55))));
                    }
                    else
                    {
                        char previous=text[text.Length-1], next=word.Text[0];
                        bool space=gap>height*0.23 || (gap>height*0.07 && (previous<128 || next<128));
                        if(!table)
                        {
                            if("（【《“‘「『".Contains(next) || "）】》”’」』，。；：、！？".Contains(previous) ||
                               "（【《“‘「『([{".Contains(previous) || "）】》”’」』，。；：、！？,.:;!?)]}".Contains(next))
                                space=false;
                            else if(next=='(' && previous>=0x3400 && previous<=0x9fff)
                                space=false;
                            else if(previous<128 && next<128 && char.IsLetter(previous) && char.IsLetter(next))
                                space=gap>height*0.17;
                        }
                        if(word.SpaceBefore ?? space)text.Append(' ');
                    }
                    if(positions!=null){positions.Add(word);offsets.Add(rowStart+text.Length);}
                    text.Append(word.Text);
                    cell.Width = word.X + word.Width - cell.X;
                }
                cell.Text = text.ToString();
                rowStart+=text.Length+2;
            }
            if (!table) return string.Join("\r\n", cells.Select(r => r[0].Text));

            // Use the fullest row as column anchors so a missing value keeps its cell.
            var columns = cells.OrderByDescending(r => r.Count).First();
            var output = new List<string>();
            foreach (var fields in cells)
            {
                var values = new string[columns.Count];
                int next = 0, remaining = fields.Count;
                foreach (var field in fields)
                {
                    int index = next;
                    while (index < columns.Count - remaining &&
                        Math.Abs(field.X - columns[index + 1].X) < Math.Abs(field.X - columns[index].X)) index++;
                    string value = field.Text.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ').Trim();
                    values[index] = Regex.IsMatch(value, @"^(?:[=@]|[+-](?!\d+(?:\.\d+)?$))") ? "'" + value : value;
                    next = index + 1; remaining--;
                }
                output.Add(string.Join("\t", values));
            }
            return string.Join("\r\n", output);
        }
    }
}
