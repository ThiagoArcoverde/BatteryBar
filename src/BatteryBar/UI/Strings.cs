using System.Globalization;
using BatteryBar.Core;
using BatteryBar.Core.Updates;

namespace BatteryBar.UI;

/// <summary>Minimal two-language UI text: Portuguese when Windows is in Portuguese, English otherwise.</summary>
internal static class Strings
{
    private static readonly bool Pt = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt";

    private static string T(string en, string pt) => Pt ? pt : en;

    public static string NoDevices => T("No peripherals with battery found", "Nenhum periférico com bateria encontrado");
    public static string Searching => T("Looking for peripherals...", "Procurando periféricos...");
    public static string RefreshNow => T("Refresh now", "Atualizar agora");
    public static string Settings => T("Settings...", "Configurações...");
    public static string Exit => T("Exit", "Sair");
    public static string LowBatteryTitle => T("Low battery", "Bateria baixa");
    public static string Charging => T("charging", "carregando");
    public static string Updated => T("Updated", "Atualizado");

    public static string LowBatteryText(string device, int percent) =>
        T($"{device} is at {percent}%.", $"{device} está com {percent}%.");

    public static string Alerts => T("Alerts", "Alertas");
    public static string AlertWhenBelow => T("Notify when battery reaches", "Avisar quando a bateria chegar a");
    public static string Appearance => T("Appearance", "Aparência");
    public static string Theme => T("Theme", "Tema");
    public static string ThemeSystem => T("System", "Sistema");
    public static string ThemeLight => T("Light", "Claro");
    public static string ThemeDark => T("Dark", "Escuro");
    public static string PercentageSizeLabel => T("Percentage size", "Tamanho da porcentagem");
    public static string PercentageSizeSmall => T("Small", "Pequeno");
    public static string PercentageSizeLarge => T("Large", "Grande");
    public static string PercentageSizeNumberOnly => T("Number only", "Só o número");
    public static string General => T("General", "Geral");
    public static string RefreshEvery => T("Check every", "Verificar a cada");
    public static string StartWithWindows => T("Start with Windows", "Iniciar com o Windows");
    public static string Devices => T("Peripherals", "Periféricos");
    public static string ShowInTray => T("Show in taskbar", "Mostrar na barra");
    public static string Alert => T("Alert", "Alerta");

    public static string KindLabel => T("Type", "Tipo");
    public static string Limit => T("Limit", "Limite");
    public static string AlertsMaster => T("Low battery alerts", "Alertas de bateria baixa");
    public static string AlertsMasterHint => T("Notify when a peripheral reaches its limit", "Notificar quando um periférico atingir o limite");
    public static string DefaultThresholdLabel => T("Default limit", "Limite padrão");
    public static string DefaultThresholdHint => T("Used by peripherals without their own limit", "Usado pelos periféricos sem limite próprio");
    public static string ThemeHint => T("Colors of this window", "Cores desta janela");
    public static string PercentageSizeHint => T("Digits on the taskbar icons", "Números nos ícones da barra");
    public static string RefreshHint => T("How often batteries are read", "Com que frequência as baterias são lidas");
    public static string StartupHint => T("Open BatteryBar when you sign in", "Abrir o BatteryBar ao entrar no Windows");

    public static string ShowInStartMenu => T("Show in Start menu", "Mostrar no menu Iniciar");
    public static string StartMenuHint => T("Find BatteryBar in Windows search and pin it", "Encontrar o BatteryBar na pesquisa do Windows e fixá-lo");

    public static string CheckForUpdates => T("Check for updates automatically", "Buscar atualizações automaticamente");
    public static string CheckForUpdatesHint => T(
        "Asks GitHub for the latest version once a day, sending only the app name and version",
        "Consulta a versão mais recente no GitHub uma vez por dia, enviando apenas o nome e a versão do app");
    public static string CheckNow => T("Check now", "Verificar agora");
    public static string CheckingForUpdates => T("Checking...", "Verificando...");
    public static string UpToDate => T("BatteryBar is up to date", "O BatteryBar está atualizado");
    public static string UpdateCheckFailed => T("Could not check for updates. Try again later.", "Não foi possível buscar atualizações. Tente mais tarde.");
    public static string UpdateAvailable(string version) => T($"Version {version} is available", $"A versão {version} está disponível");
    public static string Install => T("Install", "Instalar");
    public static string ReleaseNotes => T("Release notes", "Novidades");
    public static string Downloading(double progress) => T($"Downloading... {progress:P0}", $"Baixando... {progress:P0}");
    public static string Installing => T("Restarting BatteryBar...", "Reiniciando o BatteryBar...");

    public static string InstallFailed(UpdateFailure failure) => failure switch
    {
        UpdateFailure.Download => T("Could not download the update. Nothing was changed.", "Não foi possível baixar a atualização. Nada foi alterado."),
        UpdateFailure.Verification => T("The downloaded file is damaged. Nothing was changed.", "O arquivo baixado está corrompido. Nada foi alterado."),
        UpdateFailure.Replace => T("Could not replace the executable. Nothing was changed.", "Não foi possível substituir o executável. Nada foi alterado."),
        UpdateFailure.Start => T("The new version did not start, so this one was kept.", "A nova versão não iniciou, então esta foi mantida."),
        _ => T("Could not put the executable back. Download it again.", "Não foi possível restaurar o executável. Baixe-o novamente."),
    };

    public static string NotesAndDownload => T("Release notes and download", "Novidades e download");

    public static string WelcomeTitle => T("BatteryBar lives next to the clock", "O BatteryBar fica ao lado do relógio");
    public static string WelcomeHint => T(
        "Windows may hide its icons under the ^ arrow. Drag them to the taskbar to keep them visible, or turn them on in the taskbar settings. Open BatteryBar again to come back to this window.",
        "O Windows pode esconder os ícones na seta ^. Arraste-os para a barra de tarefas para mantê-los visíveis, ou ative-os nas configurações da barra. Abra o BatteryBar de novo para voltar a esta janela.");
    public static string TaskbarSettings => T("Open taskbar settings", "Abrir configurações da barra");

    public static string Summary(int devices, DateTime at) => devices switch
    {
        0 => T($"No peripherals · {at:HH:mm}", $"Nenhum periférico · {at:HH:mm}"),
        1 => T($"1 peripheral · updated {at:HH:mm}", $"1 periférico · atualizado às {at:HH:mm}"),
        _ => T($"{devices} peripherals · updated {at:HH:mm}", $"{devices} periféricos · atualizado às {at:HH:mm}"),
    };

    public static string DetectedKind(string kind) => T($"Auto ({kind})", $"Automático ({kind})");

    public static string Kind(DeviceKind kind) => kind switch
    {
        DeviceKind.Mouse => T("Mouse", "Mouse"),
        DeviceKind.Keyboard => T("Keyboard", "Teclado"),
        DeviceKind.Headset => T("Headset", "Fone"),
        DeviceKind.Controller => T("Controller", "Controle"),
        DeviceKind.Speaker => T("Speaker", "Caixa de som"),
        DeviceKind.Pen => T("Pen", "Caneta"),
        DeviceKind.Phone => T("Phone", "Celular"),
        _ => T("Other", "Outro"),
    };
    public static string DefaultThreshold => T("Default", "Padrão");
    public static string MissingDevice => T("Missing a device?", "Falta algum dispositivo?");
    public static string MissingDeviceHint => T(
        "Bluetooth devices work out of the box. 2.4 GHz dongles use vendor protocols: add a profile or open an issue with the HID report.",
        "Dispositivos Bluetooth funcionam direto. Dongles 2.4 GHz usam protocolo do fabricante: adicione um perfil ou abra uma issue com o relatório HID.");
    public static string ExportHid => T("Export HID report", "Exportar relatório HID");
    public static string OpenProfiles => T("Open profiles folder", "Abrir pasta de perfis");
    public static string Seconds(int s) => s < 60 ? $"{s} s" : $"{s / 60} min";
}
