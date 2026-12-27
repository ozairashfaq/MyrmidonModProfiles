using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ModProfiles
{
    /// <summary>
    /// Windows keeps its own copy of a program's icon by path, so after an update the taskbar and Explorer can go on showing the old one.
    /// Once after each update this tells Windows to read the icon again. It changes no files but its own note of the version.
    /// </summary>
    static class FreshIcon
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern void SHChangeNotify(int what, uint how, string item, IntPtr other);
        const int Updated = 0x2000, Associations = 0x8000000; const uint ByPath = 0x0005, AndWait = 0x1000;

        public static void Show(string data)
        {
            try
            {
                var me = System.Reflection.Assembly.GetExecutingAssembly(); var version = me.GetName().Version.ToString(); var note = Path.Combine(data, "icon_shown_for.txt");
                if (File.Exists(note) && File.ReadAllText(note).Trim() == version) return;
                SHChangeNotify(Updated, ByPath | AndWait, me.Location, IntPtr.Zero);
                var pins = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"); var name = Path.GetFileName(me.Location);
                if (Directory.Exists(pins)) foreach (var l in Directory.GetFiles(pins, "*.lnk"))
                    { var b = File.ReadAllBytes(l); if (Encoding.Unicode.GetString(b).IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 || Encoding.Default.GetString(b).IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) SHChangeNotify(Updated, ByPath | AndWait, l, IntPtr.Zero); }
                SHChangeNotify(Associations, AndWait, null, IntPtr.Zero); // drops the kept icons, as installers do
                File.WriteAllText(note, version);
            }
            catch (Exception) { } // only looks are at stake
        }
    }
}
