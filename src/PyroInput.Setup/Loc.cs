using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace PyroInput.Setup;

/// <summary>Setup UI language ("en" / "ru"). XAML binds through <c>{s:Tr Key}</c> and follows changes live.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();
    public static string Current { get; private set; } = Detect();
    public static bool IsRussian => Current == "ru";
    public static event Action? Changed;
    public event PropertyChangedEventHandler? PropertyChanged;

    public string this[string key] => T(key);

    /// <summary>True when the user switched away from the Windows language.</summary>
    public static bool IsOverridden => Current != Detect();

    private static string Detect() => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ? "ru" : "en";

    public static void Set(string lang)
    {
        if (lang == Current) return;
        Current = lang;
        Instance.PropertyChanged?.Invoke(Instance, new PropertyChangedEventArgs("Item[]"));
        Changed?.Invoke();
    }

    public static string T(string key) => Table.TryGetValue(key, out var s) ? (IsRussian ? s.Ru : s.En) : key;
    public static string F(string key, params object?[] args) => string.Format(T(key), args);

    private static readonly Dictionary<string, (string En, string Ru)> Table = new()
    {
        ["LangToggleTip"] = ("Язык: русский", "Language: English"),
        ["Close"] = ("Close", "Закрыть"),
        ["Setup"] = ("Setup", "Установка"),

        // ---------- install page ----------
        ["InstallTitle"] = ("Install PyroInput", "Установка PyroInput"),
        ["InstallIntro"] = (
            "Turns every Steam Controller (cabled, Bluetooth or on a wireless receiver) into its own temporary Xbox controller, with remapping and sensitivity tuning.",
            "Превращает каждый Steam Controller (по кабелю, Bluetooth или через беспроводной приёмник) в отдельный временный контроллер Xbox с переназначением кнопок и настройкой чувствительности."),
        ["InstallLocation"] = ("INSTALL LOCATION", "ПАПКА УСТАНОВКИ"),
        ["Browse"] = ("Browse…", "Обзор…"),
        ["DesktopShortcut"] = ("Desktop shortcut", "Ярлык на рабочем столе"),
        ["StartWithWindows"] = ("Start with Windows", "Запускать вместе с Windows"),
        ["LaunchWhenFinished"] = ("Launch when finished", "Запустить после установки"),
        ["InstallDriver"] = ("Install the ViGEmBus driver", "Установить драйвер ViGEmBus"),
        ["InstallDriverHint"] = ("Needed for Xbox emulation. Windows asks for administrator permission.",
                                 "Нужен для эмуляции Xbox. Windows запросит права администратора."),
        ["Cancel"] = ("Cancel", "Отмена"),
        ["Install"] = ("Install", "Установить"),
        ["ChooseLocation"] = ("Choose where to install PyroInput.", "Выберите, куда установить PyroInput."),
        ["InstallsTo"] = ("Installs to {0}", "Установка в {0}"),
        ["Needs"] = ("  ·  needs {0}", "  ·  нужно {0}"),
        ["FreeOn"] = ("  ·  {0} free on {1}", "  ·  свободно {0} на {1}"),
        ["NotEnoughSpace"] = ("Not enough free space on that drive.", "На этом диске недостаточно места."),
        ["InvalidPath"] = ("That path isn't valid. ", "Недопустимый путь. "),
        ["BrowseTitle"] = ("Choose where to install PyroInput (a PyroInput folder is created inside)",
                           "Выберите, куда установить PyroInput (внутри будет создана папка PyroInput)"),
        ["MB"] = ("MB", "МБ"),
        ["GB"] = ("GB", "ГБ"),
        ["TB"] = ("TB", "ТБ"),
        ["DriveMissing"] = ("That drive doesn't exist.", "Такого диска нет."),
        ["NoWriteAccess"] = (
            "Windows won't let setup write there. Choose a folder you own (for example on another drive), or run setup as administrator.",
            "Windows не даёт установщику писать туда. Выберите свою папку (например, на другом диске) или запустите установку от имени администратора."),

        // ---------- maintenance page ----------
        ["AlreadyInstalled"] = ("PyroInput is already installed", "PyroInput уже установлен"),
        ["InstalledInfo"] = ("Version {0} · {1}", "Версия {0} · {1}"),
        ["Unknown"] = ("unknown", "неизвестна"),
        ["FilesMissing"] = ("  (files missing)", "  (файлы отсутствуют)"),
        ["Repair"] = ("Repair", "Восстановить"),
        ["RepairText"] = (
            "Reinstall the app files in the same folder and fix shortcuts. Your controller profiles and settings are kept.",
            "Переустановить файлы приложения в ту же папку и исправить ярлыки. Профили контроллеров и настройки сохранятся."),
        ["UpdateTo"] = ("Update to {0}", "Обновить до {0}"),
        ["Update"] = ("Update", "Обновить"),
        ["UpdateText"] = (
            "Install the newer version over the current one, in the same folder. Your controller profiles and settings are kept.",
            "Установить новую версию поверх текущей, в ту же папку. Профили контроллеров и настройки сохранятся."),
        ["Uninstall"] = ("Uninstall", "Удалить"),
        ["UninstallText"] = (
            "Remove PyroInput, its shortcuts and its Windows entry. Virtual controllers are unplugged first.",
            "Удалить PyroInput, его ярлыки и запись в Windows. Сначала будут отключены виртуальные контроллеры."),
        ["RemoveData"] = ("Also delete my controller profiles and settings", "Также удалить профили контроллеров и настройки"),
        ["RemoveDriver"] = ("Also uninstall the ViGEmBus driver (other apps may use it too)",
                            "Также удалить драйвер ViGEmBus (им могут пользоваться и другие приложения)"),

        // ---------- progress ----------
        ["Installing"] = ("Installing PyroInput", "Установка PyroInput"),
        ["Updating"] = ("Updating PyroInput", "Обновление PyroInput"),
        ["Repairing"] = ("Repairing PyroInput", "Восстановление PyroInput"),
        ["Uninstalling"] = ("Uninstalling PyroInput", "Удаление PyroInput"),
        ["Preparing"] = ("Preparing…", "Подготовка…"),
        ["PClosingIfRunning"] = ("Closing PyroInput if it's running…", "Закрываем PyroInput, если он запущен…"),
        ["PPreparingFolder"] = ("Preparing the install folder…", "Подготовка папки установки…"),
        ["PCopying"] = ("Copying {0}", "Копирование {0}"),
        ["PKeepingSetup"] = ("Keeping a copy of setup for repair and uninstall…", "Сохраняем копию установщика для восстановления и удаления…"),
        ["PShortcuts"] = ("Creating shortcuts…", "Создание ярлыков…"),
        ["PRegistering"] = ("Registering with Windows…", "Регистрация в Windows…"),
        ["PDone"] = ("Done", "Готово"),
        ["PClosing"] = ("Closing PyroInput…", "Закрываем PyroInput…"),
        ["PRemovingShortcuts"] = ("Removing shortcuts…", "Удаление ярлыков…"),
        ["PRemoving"] = ("Removing {0}", "Удаление {0}"),
        ["PDeletingData"] = ("Deleting profiles and settings…", "Удаление профилей и настроек…"),
        ["PDriver"] = ("Installing the ViGEmBus driver, confirm the Windows prompt…", "Установка драйвера ViGEmBus, подтвердите запрос Windows…"),
        ["PRemovingDriver"] = ("Removing the ViGEmBus driver, confirm the Windows prompt…", "Удаление драйвера ViGEmBus, подтвердите запрос Windows…"),
        ["PUnregistering"] = ("Unregistering…", "Отмена регистрации…"),
        ["NoPayload"] = ("This setup has no app payload. Build it with build.ps1.", "В этом установщике нет файлов приложения. Соберите его через build.ps1."),
        ["ShortcutDescription"] = ("Steam Controller to Xbox controller bridge", "Мост Steam Controller → контроллер Xbox"),

        // ---------- done ----------
        ["UninstallFailed"] = ("Uninstall didn't finish", "Удаление не завершено"),
        ["SetupFailed"] = ("Setup didn't finish", "Установка не завершена"),
        ["Removed"] = ("PyroInput was removed", "PyroInput удалён"),
        ["RemovedWithData"] = ("The app, its shortcuts and your controller profiles are gone. Thanks for trying it.",
                               "Приложение, его ярлыки и профили контроллеров удалены. Спасибо, что попробовали."),
        ["RemovedKeptData"] = ("The app and its shortcuts are gone. Your controller profiles were kept in case you come back.",
                               "Приложение и его ярлыки удалены. Профили контроллеров сохранены на случай, если вы вернётесь."),
        ["UpdatedTo"] = ("Updated to {0}", "Обновлено до {0}"),
        ["Repaired"] = ("PyroInput is repaired", "PyroInput восстановлен"),
        ["RepairedText"] = ("Everything is back in place in {0}.", "Всё снова на месте в {0}."),
        ["Installed"] = ("PyroInput is installed", "PyroInput установлен"),
        ["InstalledTo"] = ("Installed to {0}. Find it in the Start menu.", "Установлено в {0}. Ищите в меню «Пуск»."),
        ["InstalledToDesktop"] = ("Installed to {0}. Find it in the Start menu or on your desktop.",
                                  "Установлено в {0}. Ищите в меню «Пуск» или на рабочем столе."),
        ["InstallDriverNow"] = ("Install ViGEmBus driver", "Установить драйвер ViGEmBus"),
        ["DriverInstalled"] = ("The ViGEmBus driver is installed.", "Драйвер ViGEmBus установлен."),
        ["DriverRestart"] = ("The ViGEmBus driver is installed; restart Windows to finish.", "Драйвер ViGEmBus установлен; перезагрузите Windows, чтобы завершить."),
        ["DriverCancelled"] = ("The ViGEmBus driver wasn't installed. You can install it later here or in PyroInput.",
                               "Драйвер ViGEmBus не установлен. Его можно установить позже здесь или в PyroInput."),
        ["DriverFailed"] = ("The ViGEmBus driver couldn't be installed (code {0}). You can retry here or in PyroInput.",
                            "Не удалось установить драйвер ViGEmBus (код {0}). Можно повторить здесь или в PyroInput."),
        ["DriverSetupMissing"] = ("The ViGEmBus driver setup is missing or damaged. Run Repair, or get it from its website.",
                                  "Установщик драйвера ViGEmBus отсутствует или повреждён. Выполните восстановление или скачайте его с сайта."),
        ["DriverRemoved"] = ("The ViGEmBus driver was removed.", "Драйвер ViGEmBus удалён."),
        ["DriverRemoveRestart"] = ("The ViGEmBus driver was removed; restart Windows to finish.", "Драйвер ViGEmBus удалён; перезагрузите Windows, чтобы завершить."),
        ["DriverKept"] = ("The ViGEmBus driver was kept.", "Драйвер ViGEmBus оставлен."),
        ["DriverRemoveFailed"] = ("The ViGEmBus driver couldn't be removed (code {0}). Remove it from Apps & Features.",
                                  "Не удалось удалить драйвер ViGEmBus (код {0}). Удалите его через «Приложения и возможности»."),
        ["LaunchApp"] = ("Launch PyroInput", "Запустить PyroInput"),
    };
}

/// <summary>Localized text: <c>Text="{s:Tr Key}"</c>.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class Tr(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider sp) =>
        new Binding($"[{Key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay }.ProvideValue(sp);
}
