using System;
using System.Collections.Generic;
using System.IO;

namespace Widgets;

// Пишет в %AppData%\Widgets\log.txt каждое сообщение один раз. Помогает искать причину, если что-то не работает.
static class Log
{
    static readonly HashSet<string> Seen = new();
    static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Widgets");

    public static void Once(string msg)
    {
        try
        {
            lock (Seen)
            {
                if (!Seen.Add(msg)) return;
                Directory.CreateDirectory(Dir);
                File.AppendAllText(Path.Combine(Dir, "log.txt"), DateTime.Now.ToString("s") + " " + msg + "\n");
            }
        }
        catch { }
    }
}
