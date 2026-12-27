using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace ModProfiles
{
    /// <summary>Starting the game without its launcher.</summary>
    partial class MainWindow
    {
        DateTime _started; bool Starting { get { return (DateTime.Now - _started).TotalSeconds < 12; } }

        void Play()
        {
            var exe = _e.GameExe; var wrong = new List<string>(); string words;
            try { var busy = _e.Busy(); if (busy != null) { Dialog.Say(this, busy, "Close it first, then press Play again."); return; } words = _e.StartWords(wrong); } catch (Exception x) { Dialog.Say(this, "The game was not started", x.Message); return; }
            if (exe == null) { Launch(); return; }
            if (wrong.Count > 0)
            {
                var a = Dialog.Choose(this, "Start with this list?", "Something in it doesn't fit together:\n\n" + string.Join("\n", wrong.Take(10)) + (wrong.Count > 10 ? "\nand " + (wrong.Count - 10) + " more" : ""), "Open launcher", "Play anyway", "Cancel"); if (a == 0) Launch(); if (a != 1) return;
            }
            if (_practice) { File.WriteAllText(Path.Combine(_e.Data, "practice_start.txt"), words); Begun(); return; }
            if (_e.NeedsSteam && !Running("steam"))
            {
                if (Dialog.Choose(this, "Start Steam first", "The game needs Steam to be running. Once you are signed in, press Play again.", "Open Steam", "Cancel") == 0) try { Process.Start(new ProcessStartInfo("steam://open/main") { UseShellExecute = true }); } catch (Exception x) { Dialog.Say(this, "Steam could not be opened", x.Message); } return;
            }
            try
            {
                var how = new ProcessStartInfo(exe, words) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false }; // the game looks for its files from its own folder
                try { Process.Start(how); } catch (Win32Exception x) { if (x.NativeErrorCode != 740) throw; how.UseShellExecute = true; Process.Start(how); } // 740: set to run as administrator, so Windows has to ask
                Begun();
            }
            catch (Exception x) { Dialog.Say(this, "The game was not started", x.Message + "\n\nYou can still start it with Open launcher."); }
        }
        async void Begun() { _started = DateTime.Now; Note("Starting the game...", 12); Fill(false); await System.Threading.Tasks.Task.Delay(12300); if (!_busy && !_mods.Dragging) Fill(false); }
        static bool Running(string name) { var l = Process.GetProcessesByName(name); foreach (var p in l) p.Dispose(); return l.Length > 0; }
    }
}
