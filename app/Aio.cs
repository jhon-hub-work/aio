// .aio = zip + manifest.json: { "version": 2, "items": [ { "name": "Resume", "files": ["Resume/cv.pdf"] } ] }
// An item is one thing you upload (a resume, a photo, a report) in one or more formats.
// C# 5 on purpose: built with the compiler that ships with Windows (see build.ps1).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

class Item
{
    public string name { get; set; }
    public List<string> files { get; set; }
    public Item() { files = new List<string>(); }
    public Item(string name) : this() { this.name = name; }
}

class Manifest
{
    public int version { get; set; }
    public List<Item> items { get; set; }
    public Dictionary<string, List<string>> slots { get; set; } // version 1 only
}

static class Pack
{
    public static readonly string[] Starters = { "Photo", "Resume", "Portfolio" };

    public static string Ext(string path)
    {
        string e = Path.GetExtension(path).ToLowerInvariant();
        return e == ".jpeg" ? ".jpg" : e == ".htm" ? ".html" : e;
    }

    public static bool IsImage(string path)
    {
        string e = Ext(path);
        return e == ".jpg" || e == ".png" || e == ".bmp" || e == ".gif";
    }

    public static bool Fits(string path) { return Ext(path).Length > 1 && Ext(path) != ".aio"; }

    // A name becomes a folder inside the zip.
    public static string CleanName(string name)
    {
        string clean = Regex.Replace(name ?? "", "[\\\\/:*?\"<>|\\x00-\\x1f]", " ").Trim().Trim('.').Trim();
        return clean.Length > 40 ? clean.Substring(0, 40).Trim() : clean;
    }

    // "Report", "Report 2", "Report 3": names must differ, or the files would mix.
    public static string FreeName(IEnumerable<Item> items, string wanted)
    {
        string clean = CleanName(wanted);
        if (clean.Length == 0) clean = "File";
        string name = clean;
        for (int n = 2; items.Any(i => string.Equals(i.name, name, StringComparison.OrdinalIgnoreCase)); n++) name = clean + " " + n;
        return name;
    }

    // Local files a web page points at; they are not packed, so they would break.
    public static List<string> LooseAssets(string htmlPath)
    {
        var found = new List<string>();
        string html = File.ReadAllText(htmlPath);
        foreach (Match m in Regex.Matches(html, "(?:\\s(?:src|srcset)\\s*=\\s*[\"']|<link[^>]*\\shref\\s*=\\s*[\"']|url\\(\\s*[\"']?|@import\\s+[\"'])([^\"')\\s]+)", RegexOptions.IgnoreCase))
        {
            string url = m.Groups[1].Value;
            if (!Regex.IsMatch(url, "^(https?:|data:|//|#|mailto:)", RegexOptions.IgnoreCase)) found.Add(url);
        }
        return found;
    }

    // Adds the formats that can be made from what is there. Items without files stay out.
    public static List<Item> Complete(IEnumerable<Item> input, string work)
    {
        var result = new List<Item>();
        int n = 0;
        foreach (var item in input.Where(i => i.files.Count > 0))
        {
            var byExt = new Dictionary<string, string>();
            foreach (string f in item.files)
            {
                if (!Fits(f)) throw new Exception("AIO cannot use this file: " + Path.GetFileName(f));
                byExt[Ext(f)] = f; // last one of a type wins
            }
            string dir = Directory.CreateDirectory(Path.Combine(work, (n++).ToString())).FullName;
            string picture = byExt.ContainsKey(".jpg") ? byExt[".jpg"] : byExt.Values.FirstOrDefault(IsImage);
            if (picture != null)
            {
                string stem = Path.GetFileNameWithoutExtension(picture);
                if (!byExt.ContainsKey(".jpg")) byExt[".jpg"] = Convert(picture, Path.Combine(dir, stem + ".jpg"), ImageFormat.Jpeg);
                if (!byExt.ContainsKey(".png")) byExt[".png"] = Convert(picture, Path.Combine(dir, stem + ".png"), ImageFormat.Png);
            }
            if (byExt.ContainsKey(".html") && !byExt.ContainsKey(".pdf"))
                byExt[".pdf"] = Print(byExt[".html"], Path.Combine(dir, Path.GetFileNameWithoutExtension(byExt[".html"]) + ".pdf"), dir);
            result.Add(new Item(item.name) { files = byExt.Values.ToList() });
        }
        if (result.Count == 0) throw new Exception("There is nothing to save. Add a file first.");
        return result;
    }

    public static void Upright(Image image) // phone photos store rotation as a tag
    {
        if (!image.PropertyIdList.Contains(0x112)) return;
        int o = image.GetPropertyItem(0x112).Value[0];
        if (o == 3) image.RotateFlip(RotateFlipType.Rotate180FlipNone);
        if (o == 6) image.RotateFlip(RotateFlipType.Rotate90FlipNone);
        if (o == 8) image.RotateFlip(RotateFlipType.Rotate270FlipNone);
    }

    static string Convert(string source, string target, ImageFormat format)
    {
        using (var image = Image.FromFile(source))
        {
            Upright(image);
            using (var bitmap = new Bitmap(image.Width, image.Height))
            using (var g = Graphics.FromImage(bitmap))
            {
                if (format.Equals(ImageFormat.Jpeg)) g.Clear(Color.White); // JPG has no transparency
                g.DrawImage(image, 0, 0, image.Width, image.Height);
                bitmap.Save(target, format);
            }
        }
        return target;
    }

    public static string Print(string html, string pdf, string work)
    {
        // Edge ships with Windows. (Brave's headless print hangs on some PCs.)
        string browser = new[] { "ProgramFiles(x86)", "ProgramFiles" }.Select(Environment.GetEnvironmentVariable).Where(r => r != null)
            .Select(r => Path.Combine(r, @"Microsoft\Edge\Application\msedge.exe")).FirstOrDefault(File.Exists);
        if (browser == null) throw new Exception("AIO needs Microsoft Edge to make a PDF from a web page. You can also add the PDF yourself.");
        var start = new ProcessStartInfo(browser, "--headless=new --disable-gpu --no-first-run --no-pdf-header-footer --user-data-dir=\"" + Path.Combine(work, "browser") + "\" --print-to-pdf=\"" + pdf + "\" \"" + new Uri(Path.GetFullPath(html)).AbsoluteUri + "\"");
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        using (var p = Process.Start(start))
        {
            if (!p.WaitForExit(60000)) { p.Kill(); throw new Exception("AIO could not make the PDF in time."); }
        }
        if (!File.Exists(pdf)) throw new Exception("AIO could not make a PDF from the web page. Add the PDF yourself.");
        return pdf;
    }

    public static void Save(string aioPath, List<Item> items)
    {
        var stored = new List<Item>();
        string tmp = aioPath + ".tmp"; // a failed save must not destroy the old .aio
        File.Delete(tmp);
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            foreach (var item in items)
            {
                var copy = new Item(FreeName(stored, item.name));
                foreach (string f in item.files)
                {
                    string name = copy.name + "/" + Path.GetFileNameWithoutExtension(f) + Ext(f);
                    zip.CreateEntryFromFile(f, name);
                    copy.files.Add(name);
                }
                stored.Add(copy);
            }
            var json = new JavaScriptSerializer().Serialize(new { version = 2, items = stored });
            using (var w = new StreamWriter(zip.CreateEntry("manifest.json").Open(), new UTF8Encoding(false))) w.Write(json);
        }
        if (File.Exists(aioPath)) File.Replace(tmp, aioPath, null);
        else File.Move(tmp, aioPath);
    }

    public static List<Item> Load(string aioPath, string work)
    {
        var result = new List<Item>();
        using (var zip = ZipFile.OpenRead(aioPath))
        {
            var entry = zip.GetEntry("manifest.json");
            if (entry == null) throw new Exception("This is not an AIO file.");
            Manifest m;
            using (var r = new StreamReader(entry.Open())) m = new JavaScriptSerializer().Deserialize<Manifest>(r.ReadToEnd());
            if (m != null && m.version == 1 && m.slots != null) // the first version had three fixed places
                m.items = Starters.Where(s => m.slots.ContainsKey(s.ToLowerInvariant()))
                    .Select(s => new Item(s) { files = m.slots[s.ToLowerInvariant()] }).ToList();
            else if (m == null || m.version != 2 || m.items == null) throw new Exception("A newer version of AIO made this file.");
            int n = 0;
            foreach (var item in m.items)
            {
                var loaded = new Item(FreeName(result, item.name));
                string dir = Path.Combine(work, (n++).ToString()); // a number: never trust a path from inside the zip
                foreach (string name in item.files ?? new List<string>())
                {
                    var file = zip.GetEntry(name);
                    string leaf = Path.GetFileName(name);
                    if (file == null || !Fits(leaf)) continue;
                    Directory.CreateDirectory(dir);
                    string target = Path.Combine(dir, leaf);
                    // already there from an earlier open: leave it, a browser may be reading it
                    if (!File.Exists(target) || new FileInfo(target).Length != file.Length) file.ExtractToFile(target, true);
                    loaded.files.Add(target);
                }
                result.Add(loaded);
            }
        }
        return result;
    }
}
