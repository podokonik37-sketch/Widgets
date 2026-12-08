using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Velopack;

namespace Widgets;

static class Autostart
{
    const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "Widgets";

    public static bool IsOn
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(Name) != null;
        }
    }

    public static void Set(bool on)
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath, true);
        if (key == null) return;
        if (on) key.SetValue(Name, "\"" + Environment.ProcessPath + "\"");
        else key.DeleteValue(Name, false);
    }
}

static class Program
{
    // Иконка берётся из ресурса app.ico (размер под системный значок трея). Если не вышло, ставим стандартную и пишем в журнал.
    static System.Drawing.Icon LoadTrayIcon()
    {
        try
        {
            using var st = typeof(Program).Assembly.GetManifestResourceStream("app.ico");
            if (st != null) return new System.Drawing.Icon(st, System.Windows.Forms.SystemInformation.SmallIconSize);
            Log.Once("Иконка app.ico не найдена в ресурсах, использую стандартную");
        }
        catch (Exception ex) { Log.Once("Не удалось загрузить иконку: " + ex.Message); }
        return System.Drawing.SystemIcons.Application;
    }

    [STAThread]
    static void Main()
    {
        // Velopack должен запускаться первым: он обрабатывает установку, обновление и удаление.
        VelopackApp.Build().Run();

        // только один экземпляр приложения
        using var mutex = new Mutex(true, "Widgets.SingleInstance", out bool isNew);
        if (!isNew) return;

        var app = new System.Windows.Application
        {
            ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown
        };

        // Виджеты создаются до app.Run(), а без этого await в них продолжается не в потоке интерфейса:
        // погода и курсы падали с "Вызывающий поток не может получить доступ к данному объекту".
        SynchronizationContext.SetSynchronizationContext(
            new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));

        // Любой сбой пишем в журнал (%AppData%\Widgets\log.txt), чтобы знать причину.
        // Ошибки интерфейса не закрывают приложение: виджеты продолжают работать.
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.Once("Сбой интерфейса: " + e.Exception);
            e.Handled = true;
        };
        Log.Once("запуск Widgets " + typeof(Program).Assembly.GetName().Version?.ToString(3) + ", Windows " + Environment.OSVersion.Version);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Once("Аварийное закрытие: " + e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Once("Сбой в фоне: " + e.Exception);
            e.SetObserved();
        };

        var settings = AppSettings.Load();
        var manager = new WidgetManager(settings);
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category != UserPreferenceCategory.Desktop) return;
            Task.Delay(1000).ContinueWith(t => app.Dispatcher.BeginInvoke(new Action(() =>
            {
                manager.RefreshAll(true);
            })));
        };
        bool firstRun = !settings.FirstRunDone;
        manager.Restore();
        if (firstRun) CatalogWindow.ShowSingle(settings, manager);

        // иконка в трее
        var tray = new System.Windows.Forms.NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Text = "Widgets",
            Visible = true
        };
        tray.DoubleClick += (_, _) => CatalogWindow.ShowSingle(settings, manager);

        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Каталог виджетов", null, (_, _) => CatalogWindow.ShowSingle(settings, manager));
        var auto = new System.Windows.Forms.ToolStripMenuItem("Запускать с Windows")
        {
            Checked = Autostart.IsOn,
            CheckOnClick = true
        };
        auto.CheckedChanged += (_, _) => Autostart.Set(auto.Checked);
        menu.Items.Add(auto);

        var updater = new Updater();
        bool balloonIsUpdate = false;
        void ApplyUpdate()
        {
            settings.Save();
            tray.Visible = false;
            updater.ApplyAndRestart();
        }
        var applyItem = new System.Windows.Forms.ToolStripMenuItem("Установить обновление и перезапустить") { Visible = false };
        applyItem.Click += (_, _) => ApplyUpdate();
        var checkItem = new System.Windows.Forms.ToolStripMenuItem("Проверить обновления");
        checkItem.Click += (_, _) => _ = updater.CheckAsync(true);
        updater.Message += m => { balloonIsUpdate = false; tray.ShowBalloonTip(5000, "Widgets", m, System.Windows.Forms.ToolTipIcon.Info); };
        updater.Ready += v =>
        {
            applyItem.Text = "Установить " + v + " и перезапустить";
            applyItem.Visible = true;
            balloonIsUpdate = true;
            tray.ShowBalloonTip(10000, "Widgets", "Версия " + v + " скачана. Нажми сюда или на пункт в меню трея, чтобы обновиться.", System.Windows.Forms.ToolTipIcon.Info);
        };
        tray.BalloonTipClicked += (_, _) => { if (balloonIsUpdate) ApplyUpdate(); };
        menu.Items.Add(checkItem);
        menu.Items.Add(applyItem);

        var ver = typeof(Program).Assembly.GetName().Version;
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(new System.Windows.Forms.ToolStripMenuItem("Версия " + (ver == null ? "?" : ver.Major + "." + ver.Minor + "." + ver.Build)) { Enabled = false });

        menu.Items.Add("Выход", null, (_, _) =>
        {
            settings.Save();
            tray.Visible = false;
            tray.Dispose();
            app.Shutdown();
        });
        tray.ContextMenuStrip = menu;

        updater.Start();
        app.Run();
    }
}
