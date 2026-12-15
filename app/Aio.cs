// .aio = zip + manifest.json: { "version": 1, "slots": { "photo": ["photo/me.jpg", ...] } }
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
using System.Windows.Forms;

class Manifest
{
    public int version { get; set; }
    public Dictionary<string, List<string>> slots { get; set; }
}

static class Pack
{
    public static readonly string[] Slots = { "photo", "resume", "portfolio" };

    public static bool Fits(string slot, string path)
    {
        string e = Path.GetExtension(path).ToLowerInvariant();
        if (slot == "photo") return e == ".jpg" || e == ".jpeg" || e == ".png" || e == ".bmp" || e == ".gif";
        if (slot == "resume") return e == ".pdf" || e == ".docx";
        return e == ".html" || e == ".htm" || e == ".pdf";
    }

    static string Ext(string path)
    {
        string e = Path.GetExtension(path).ToLowerInvariant();
        return e == ".jpeg" ? ".jpg" : e == ".htm" ? ".html" : e;
    }

    // Local files a portfolio page points at; they are not packed, so they would break.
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

    // Returns slot -> files, adding the formats that can be made. Throws with a plain message.
    public static Dictionary<string, List<string>> Complete(Dictionary<string, List<string>> input, string work)
    {
        var result = new Dictionary<string, List<string>>();
        foreach (string slot in Slots)
        {
            if (!input.ContainsKey(slot) || input[slot].Count == 0) continue;
            var byExt = new Dictionary<string, string>();
            foreach (string f in input[slot])
            {
                if (!Fits(slot, f)) throw new Exception(Path.GetFileName(f) + " does not go in " + slot + ".");
                byExt[Ext(f)] = f; // last one of a type wins
            }
            if (slot == "photo")
            {
                string source = byExt.ContainsKey(".jpg") ? byExt[".jpg"] : byExt.Values.First();
                string stem = Path.GetFileNameWithoutExtension(source);
                if (!byExt.ContainsKey(".jpg")) byExt[".jpg"] = Convert(source, Path.Combine(work, stem + ".jpg"), ImageFormat.Jpeg);
                if (!byExt.ContainsKey(".png")) byExt[".png"] = Convert(source, Path.Combine(work, stem + ".png"), ImageFormat.Png);
                byExt.Remove(".bmp");
                byExt.Remove(".gif");
            }
            if (slot == "resume" && !(byExt.ContainsKey(".pdf") && byExt.ContainsKey(".docx")))
                throw new Exception("Resume needs both a PDF and a DOCX.\nIn Google Docs: File > Download > PDF, then again > Word (.docx).");
            if (slot == "portfolio" && byExt.ContainsKey(".html") && !byExt.ContainsKey(".pdf"))
                byExt[".pdf"] = Print(byExt[".html"], Path.Combine(work, Path.GetFileNameWithoutExtension(byExt[".html"]) + ".pdf"), work);
            result[slot] = byExt.Values.ToList();
        }
        if (result.Count == 0) throw new Exception("Nothing to save yet. Drop a file on a box first.");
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
        if (browser == null) throw new Exception("Need Microsoft Edge to make the portfolio PDF. Or drop a PDF on the portfolio box too.");
        var start = new ProcessStartInfo(browser, "--headless=new --disable-gpu --no-first-run --no-pdf-header-footer --user-data-dir=\"" + Path.Combine(work, "browser") + "\" --print-to-pdf=\"" + pdf + "\" \"" + new Uri(Path.GetFullPath(html)).AbsoluteUri + "\"");
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        using (var p = Process.Start(start))
        {
            if (!p.WaitForExit(60000)) { p.Kill(); throw new Exception("Making the portfolio PDF timed out."); }
        }
        if (!File.Exists(pdf)) throw new Exception("Could not make the portfolio PDF. Drop a PDF on the portfolio box too.");
        return pdf;
    }

    public static void Save(string aioPath, Dictionary<string, List<string>> files)
    {
        var manifest = new Manifest { version = 1, slots = new Dictionary<string, List<string>>() };
        string tmp = aioPath + ".tmp"; // a failed save must not destroy the old .aio
        File.Delete(tmp);
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            foreach (var slot in files)
            {
                manifest.slots[slot.Key] = new List<string>();
                foreach (string f in slot.Value)
                {
                    string name = slot.Key + "/" + Path.GetFileNameWithoutExtension(f) + Ext(f);
                    zip.CreateEntryFromFile(f, name);
                    manifest.slots[slot.Key].Add(name);
                }
            }
            using (var w = new StreamWriter(zip.CreateEntry("manifest.json").Open(), new UTF8Encoding(false)))
                w.Write(new JavaScriptSerializer().Serialize(manifest));
        }
        if (File.Exists(aioPath)) File.Replace(tmp, aioPath, null);
        else File.Move(tmp, aioPath);
    }

    public static Dictionary<string, List<string>> Load(string aioPath, string work)
    {
        var result = new Dictionary<string, List<string>>();
        using (var zip = ZipFile.OpenRead(aioPath))
        {
            var entry = zip.GetEntry("manifest.json");
            if (entry == null) throw new Exception("Not an .aio file (no manifest).");
            Manifest m;
            using (var r = new StreamReader(entry.Open())) m = new JavaScriptSerializer().Deserialize<Manifest>(r.ReadToEnd());
            if (m == null || m.slots == null || m.version != 1) throw new Exception("This .aio was made by a different version.");
            foreach (string slot in Slots)
            {
                if (!m.slots.ContainsKey(slot)) continue;
                result[slot] = new List<string>();
                foreach (string name in m.slots[slot])
                {
                    var file = zip.GetEntry(name);
                    string leaf = Path.GetFileName(name); // never trust a path from inside the zip
                    if (file == null || !Fits(slot, leaf)) continue;
                    string dir = Path.Combine(work, slot);
                    Directory.CreateDirectory(dir);
                    string target = Path.Combine(dir, leaf);
                    // already there from an earlier open: leave it, a browser may be reading it
                    if (!File.Exists(target) || new FileInfo(target).Length != file.Length) file.ExtractToFile(target, true);
                    result[slot].Add(target);
                }
            }
        }
        return result;
    }
}
