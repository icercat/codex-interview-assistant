using System.IO.Compression;
using System.Xml.Linq;
using UglyToad.PdfPig;
namespace InterviewAssistant.Desktop.Platform;
public static class ResumeImporter
{
    public static string Read(string path)
    {
        if (new FileInfo(path).Length > 15_000_000) throw new InvalidOperationException("履歷檔案超過 15 MB，請先縮小檔案或貼上文字。");
        var text = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".txt" => File.ReadAllText(path),
            ".pdf" => ReadPdf(path),
            ".docx" => ReadDocx(path),
            _ => throw new InvalidOperationException("請選擇 TXT、PDF 或 DOCX 履歷。")
        };
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("未讀取到文字；掃描型 PDF 請先轉成文字後貼上。");
        return text[..Math.Min(text.Length, 30000)];
    }
    private static string ReadPdf(string path) { using var document = PdfDocument.Open(path); return string.Join("\n", document.GetPages().Take(30).Select(p => p.Text)); }
    private static string ReadDocx(string path)
    {
        using var zip = ZipFile.OpenRead(path); var entry = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException("DOCX 檔案缺少文字內容。");
        if (entry.Length > 5_000_000) throw new InvalidDataException("DOCX 文字內容過大。");
        using var stream = entry.Open(); var doc = XDocument.Load(stream); XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        return string.Join("\n", doc.Descendants(w + "p").Select(p => string.Concat(p.Descendants(w + "t").Select(t => t.Value))));
    }
}
