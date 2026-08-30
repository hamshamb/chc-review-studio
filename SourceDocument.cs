using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace CHCReviewStudio
{
    public sealed class SourceParagraph
    {
        public int Number { get; set; }
        public string Text { get; set; }
        public string Style { get; set; }
        public bool IsHeading { get; set; }

        public string Location
        {
            get { return IsHeading ? "Section: " + Text : "Paragraph " + Number; }
        }
    }

    public sealed class SourceDocument
    {
        public string Path { get; private set; }
        public string DisplayName { get; private set; }
        public List<SourceParagraph> Paragraphs { get; private set; }

        private SourceDocument()
        {
            Paragraphs = new List<SourceParagraph>();
        }

        public static SourceDocument Load(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new FileNotFoundException("The source document could not be found.", path);

            SourceDocument document = new SourceDocument();
            document.Path = System.IO.Path.GetFullPath(path);
            document.DisplayName = System.IO.Path.GetFileName(path);
            string extension = System.IO.Path.GetExtension(path).ToLowerInvariant();

            if (extension == ".docx") document.LoadDocx(path);
            else if (extension == ".txt" || extension == ".md" || extension == ".markdown" || extension == ".log") document.LoadPlainText(path);
            else throw new NotSupportedException("Integrated viewing currently supports DOCX, TXT, MD, and LOG files. You can still open this source externally.");

            return document;
        }

        public string FindLocation(string excerpt)
        {
            if (String.IsNullOrWhiteSpace(excerpt)) return "";
            string needle = NormalizeWhitespace(excerpt);
            foreach (SourceParagraph paragraph in Paragraphs)
            {
                if (NormalizeWhitespace(paragraph.Text).IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    needle.IndexOf(NormalizeWhitespace(paragraph.Text), StringComparison.OrdinalIgnoreCase) >= 0)
                    return paragraph.Location;
            }
            return "Source selection";
        }

        private void LoadPlainText(string path)
        {
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            int number = 0;
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd();
                if (String.IsNullOrWhiteSpace(line)) continue;
                number++;
                bool heading = line.StartsWith("#", StringComparison.Ordinal) ||
                    (line.Length < 90 && line.EndsWith(":", StringComparison.Ordinal));
                Paragraphs.Add(new SourceParagraph
                {
                    Number = number,
                    Text = line.TrimStart('#', ' '),
                    Style = heading ? "Heading" : "Normal",
                    IsHeading = heading
                });
            }
        }

        private void LoadDocx(string path)
        {
            XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            using (Package package = Package.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Uri uri = new Uri("/word/document.xml", UriKind.Relative);
                if (!package.PartExists(uri)) throw new InvalidDataException("The DOCX package does not contain its main document part.");
                XDocument xml;
                using (Stream stream = package.GetPart(uri).GetStream(FileMode.Open, FileAccess.Read)) xml = XDocument.Load(stream);
                int number = 0;
                foreach (XElement p in xml.Descendants(w + "p"))
                {
                    StringBuilder value = new StringBuilder();
                    foreach (XElement node in p.Descendants())
                    {
                        if (node.Name == w + "t") value.Append(node.Value);
                        else if (node.Name == w + "tab") value.Append('\t');
                        else if (node.Name == w + "br" || node.Name == w + "cr") value.AppendLine();
                    }
                    string text = value.ToString().Trim();
                    if (String.IsNullOrWhiteSpace(text)) continue;
                    number++;
                    XElement styleNode = p.Descendants(w + "pStyle").FirstOrDefault();
                    string style = styleNode == null ? "Normal" : (string)styleNode.Attribute(w + "val") ?? "Normal";
                    string lowered = style.ToLowerInvariant();
                    bool heading = lowered.StartsWith("heading") || lowered == "title" || lowered == "subtitle";
                    Paragraphs.Add(new SourceParagraph { Number = number, Text = text, Style = style, IsHeading = heading });
                }
            }
        }

        private static string NormalizeWhitespace(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return "";
            return String.Join(" ", value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
