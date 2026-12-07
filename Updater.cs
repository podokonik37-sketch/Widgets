using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using Velopack;
using Velopack.Sources;

namespace Widgets;

// Автообновление через GitHub Releases (Velopack). Работает только в установленной версии (через Setup.exe).
sealed class Updater
{
    const string Repo = "https://github.com/podokonik37-sketch/Widgets";

    readonly UpdateManager? _mgr;
    readonly DispatcherTimer _first = new() { Interval = TimeSpan.FromSeconds(30) };
    readonly DispatcherTimer _every = new() { Interval = TimeSpan.FromHours(6) };
    UpdateInfo? _ready;
    bool _busy;

    public event Action<string>? Ready;    // версия скачана и ждёт перезапуска
    public event Action<string>? Message;  // ответ на ручную проверку

    public string? ReadyVersion => _ready?.TargetFullRelease.Version.ToString();

    public Updater()
    {
        try { _mgr = new UpdateManager(new GithubSource(Repo, string.Empty, false)); }
        catch (Exception ex) { Log.Once("Автообновление не запустилось: " + ex.Message); }
    }

    // Первая проверка через 30 секунд после запуска (чтобы не мешать загрузке), потом раз в 6 часов.
    public void Start()
    {
        _first.Tick += (_, _) => { _first.Stop(); _ = CheckAsync(false); };
        _every.Tick += (_, _) => _ = CheckAsync(false);
        _first.Start();
        _every.Start();
    }

    public async Task CheckAsync(bool manual)
    {
        if (_busy) return;
        if (_mgr == null || !_mgr.IsInstalled)
        {
            if (manual) Message?.Invoke("Обновления работают только в установленной версии (через Setup.exe).");
            return;
        }
        _busy = true;
        try
        {
            if (_ready != null)
            {
                if (manual) Ready?.Invoke(ReadyVersion ?? "");
                return;
            }
            var info = await _mgr.CheckForUpdatesAsync();
            if (info == null)
            {
                if (manual) Message?.Invoke("У тебя последняя версия.");
                return;
            }
            if (manual) Message?.Invoke("Нашёл новую версию " + info.TargetFullRelease.Version + ", скачиваю...");
            await _mgr.DownloadUpdatesAsync(info);
            _ready = info;
            Ready?.Invoke(info.TargetFullRelease.Version.ToString());
        }
        catch (Exception ex)
        {
            Log.Once("Проверка обновлений не удалась: " + ex.Message);
            if (manual) Message?.Invoke("Не удалось проверить обновления. Подробности в log.txt.");
        }
        finally { _busy = false; }
    }

    // Закрывает приложение, ставит скачанную версию и запускает снова.
    public void ApplyAndRestart()
    {
        if (_mgr == null || _ready == null) return;
        try { _mgr.ApplyUpdatesAndRestart(_ready.TargetFullRelease); }
        catch (Exception ex) { Log.Once("Не удалось применить обновление: " + ex.Message); }
    }
}
