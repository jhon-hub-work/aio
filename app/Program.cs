// Start-up and the one-step install (current user only, no administrator rights). C# 5.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

static class Install
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\AIO");
    public static readonly string Exe = Path.Combine(Folder, "Aio.exe");
    static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "AIO.lnk");
    static readonly string[] Helper = { "manifest.json", "core.js", "content.js", "main.js" };
    const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AIO";
    [DllImport("shell32.dll")] static extern void SHChangeNotify(int e, int flags, IntPtr a, IntPtr b);

    static void Set(string key, string name, object value)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(key)) k.SetValue(name, value);
    }

    public static void Run()
    {
        Directory.CreateDirectory(Path.Combine(Folder, "extension"));
        string running = typeof(Install).Assembly.Location;
        if (!string.Equals(running, Exe, StringComparison.OrdinalIgnoreCase)) File.Copy(running, Exe, true);
        // the browser helper travels inside the program, so there is one file to download
        foreach (string name in Helper)
            using (var from = Assembly.GetExecutingAssembly().GetManifestResourceStream("helper." + name))
            using (var to = File.Create(Path.Combine(Folder, "extension", name))) from.CopyTo(to);

        string open = "\"" + Exe + "\" \"%1\"";
        Set(@"Software\Classes\.aio", "", "Aio.File");
        Set(@"Software\Classes\.aio", "Content Type", "application/x-aio");
        Set(@"Software\Classes\.aio\OpenWithProgids", "Aio.File", "");
        Set(@"Software\Classes\Aio.File", "", "AIO file");
        Set(@"Software\Classes\Aio.File\DefaultIcon", "", "\"" + Exe + "\",0");
        Set(@"Software\Classes\Aio.File\shell\open\command", "", open);
        Set(@"Software\AIO\Capabilities", "ApplicationName", "AIO");
        Set(@"Software\AIO\Capabilities", "ApplicationDescription", "All your files in one file");
        Set(@"Software\AIO\Capabilities\FileAssociations", ".aio", "Aio.File");
        Set(@"Software\RegisteredApplications", "AIO", @"Software\AIO\Capabilities");
        Set(Uninstall, "DisplayName", "AIO");
        Set(Uninstall, "DisplayIcon", Exe);
        Set(Uninstall, "DisplayVersion", "2.0");
        Set(Uninstall, "Publisher", "AIO project");
        Set(Uninstall, "InstallLocation", Folder);
        Set(Uninstall, "UninstallString", "\"" + Exe + "\" --uninstall");
        Set(Uninstall, "NoModify", 1);
        Set(Uninstall, "NoRepair", 1);

        var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        var link = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { Shortcut });
        link.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { Exe });
        link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // redraw icons now
    }

    public static void Remove()
    {
        foreach (string key in new[] { @"Software\Classes\.aio", @"Software\Classes\Aio.File", @"Software\AIO", Uninstall })
            Registry.CurrentUser.DeleteSubKeyTree(key, false);
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true))
            if (k != null) k.DeleteValue("AIO", false);
        File.Delete(Shortcut);
        foreach (string name in Helper) File.Delete(Path.Combine(Folder, "extension", name));
        if (Directory.Exists(Path.Combine(Folder, "extension"))) Directory.Delete(Path.Combine(Folder, "extension"));
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        // a program cannot delete itself while it runs: wait, then delete only our own file and empty folder
        Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & del \"" + Exe + "\" & rmdir \"" + Folder + "\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }

    // Asked once when the program runs from a download folder. Returns true if the installed copy now runs.
    public static bool Offer(string[] args)
    {
        if (string.Equals(typeof(Install).Assembly.Location, Exe, StringComparison.OrdinalIgnoreCase)) return false;
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\AIO"))
            if (k != null && k.GetValue("NoInstall") != null) return false;
        var answer = MessageBox.Show("Install AIO on this computer?\n\nYes: AIO goes in the Start menu, and .aio files open with it.\nNo: AIO runs this time only. It does not ask again.", "AIO", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) { Set(@"Software\AIO", "NoInstall", 1); return false; }
        try { Run(); }
        catch (Exception ex) { MessageBox.Show("AIO could not install. Close all AIO windows. Then try again.\n\n" + ex.Message, "AIO"); return false; }
        string helper = Path.Combine(Folder, "extension");
        try { Clipboard.SetText(helper); }
        catch (ExternalException) { }
        MessageBox.Show("AIO is installed.\n\nTo fill upload boxes in Brave or Chrome, add the helper:\n1. Open brave://extensions (or chrome://extensions).\n2. Set \"Developer mode\" to on.\n3. Press \"Load unpacked\".\n4. Paste this folder name and press Enter. It is already copied:\n" + helper, "AIO");
        Process.Start(Exe, args.Length > 0 ? "\"" + args[0] + "\"" : "");
        return true;
    }
}

static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    // Aio.exe [file.aio]                            opens the window
    // Aio.exe --install | --uninstall               no questions
    // Aio.exe --pack out.aio Resume=cv.pdf ...      packs without a window (used by the test)
    // Aio.exe --preview in.pdf out.png              first page as a picture (used by the test)
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--pack")
        {
            string temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "aio-" + Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                var items = args.Skip(2).Select(a => a.Split(new[] { '=' }, 2)).GroupBy(p => p[0])
                    .Select(g => new Item(g.Key) { files = g.Select(p => Path.GetFullPath(p[1])).ToList() });
                Pack.Save(Path.GetFullPath(args[1]), Pack.Complete(items, temp));
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
            finally { Main_.Remove(temp); }
        }
        if (args.Length == 3 && args[0] == "--preview")
        {
            try { Preview.Pages(Path.GetFullPath(args[1]), 240, 1, Path.GetTempPath())[0].Save(args[2]); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex.ToString()); return 1; }
        }
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        if (args.Length == 1 && args[0] == "--install") { Install.Run(); return 0; }
        if (args.Length == 1 && args[0] == "--uninstall") { Install.Remove(); return 0; }
        if (Install.Offer(args)) return 0;
        Application.Run(new Main_(args.Length > 0 ? args[0] : null));
        return 0;
    }
}
