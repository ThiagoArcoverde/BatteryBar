using System.Globalization;
using BatteryBar.Core;
using BatteryBar.Core.Hid;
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
    public static string OutlineLabel => T("Number outline", "Contorno do número");
    public static string OutlineHint => T("Black border around the digits", "Borda preta em volta dos números");
    public static string OutlineNone => T("None", "Sem contorno");
    public static string OutlineThin => T("Thin", "Fino");
    public static string OutlineNormal => T("Normal", "Normal");
    public static string OutlineThick => T("Thick", "Grosso");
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
    public static string UpdatedTitle => T("BatteryBar was updated", "O BatteryBar foi atualizado");
    public static string UpdatedText(string version) => T($"You are now on version {version}.", $"Agora você está na versão {version}.");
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
        "Bluetooth devices work out of the box. Some wireless receivers need a profile, a small file that teaches BatteryBar how to read them. We help you get one.",
        "Dispositivos Bluetooth funcionam direto. Alguns receptores sem fio precisam de um perfil, um pequeno arquivo que ensina o BatteryBar a ler a bateria deles. Nós ajudamos você a conseguir um.");
    public static string AddDevice => T("Add device", "Adicionar dispositivo");
    public static string HaveProfile => T("I have a profile", "Já tenho um perfil");
    public static string AddedProfiles => T("Added by you", "Adicionados por você");
    public static string ProfileWriters => T("For profile authors:", "Para quem cria perfis:");
    public static string ExportHid => T("export HID report", "exportar relatório HID");
    public static string OpenProfiles => T("open profiles folder", "abrir pasta de perfis");
    public static string RemoveProfile(string name) => T($"Remove {name}", $"Remover {name}");
    public static string RemoveProfileHint => T("Remove (goes to the Recycle Bin)", "Remover (vai para a Lixeira)");
    public static string ProfileNotRemoved(string name) => T(
        $"Could not remove {name}. Is the file open in another program?",
        $"Não foi possível remover {name}. O arquivo está aberto em outro programa?");

    public static string Status(ProfileStatus status) => status switch
    {
        ProfileStatus.Working => T("Working", "Funcionando"),
        ProfileStatus.NoAnswer => T("No answer yet. Is the device turned on?", "Ainda sem resposta. O dispositivo está ligado?"),
        _ => T("Device not connected", "Dispositivo não conectado"),
    };

    public static string Problem(ProfileProblem problem) => problem.Kind switch
    {
        ProfileProblemKind.Unreadable => T("This file could not be read.", "Não foi possível ler este arquivo."),
        ProfileProblemKind.NotJson => T(
            "This is not a profile, or part of it is missing. Copy or download it again.",
            "Isto não é um perfil, ou falta uma parte dele. Copie ou baixe de novo."),
        ProfileProblemKind.Empty => T("There is no profile in this file.", "Não há nenhum perfil neste arquivo."),
        ProfileProblemKind.Missing => T(
            $"The profile is incomplete: \"{problem.Field}\" is missing. Tell this to whoever sent it to you.",
            $"O perfil está incompleto: falta \"{problem.Field}\". Avise quem enviou para você."),
        _ => T(
            $"The profile has a mistake in \"{problem.Field}\". Tell this to whoever sent it to you.",
            $"O perfil tem um erro em \"{problem.Field}\". Avise quem enviou para você."),
    };

    public static string Back => T("Back", "Voltar");
    public static string Close => T("Close", "Fechar");
    public static string Cancel => T("Cancel", "Cancelar");

    public static string ChooseTitle => T("Which one is yours?", "Qual destes é o seu?");
    public static string ChooseHint => T(
        "Connected to this PC, without a battery reading. Devices that have no battery may show up too.",
        "Conectados a este PC, sem leitura de bateria. Aparelhos sem bateria também podem aparecer.");
    public static string NothingToChoose => T(
        "Every connected device already shows its battery. Plug in the one you want to add.",
        "Todos os dispositivos conectados já mostram a bateria. Conecte o que você quer adicionar.");
    public static string DontKnow => T("I don't know which one", "Não sei qual é");
    public static string DontKnowHint => T("Unplug it and plug it back in to find out", "Tire da USB e coloque de novo para descobrir");
    public static string UnknownKind => T("Receiver or other device", "Receptor ou outro dispositivo");
    public static string KnownNoAnswer => T("Has a profile, but gave no answer", "Já tem perfil, mas não respondeu");

    public static string ReplugTitle => T("Let's find it", "Vamos descobrir");
    public static string ReplugStep => T(
        "Take the receiver or the cable of the device out of the USB port.",
        "Tire da entrada USB o receptor ou o cabo do dispositivo.");
    public static string ReplugUnplugged => T("Got it. Now plug it back in.", "Percebi. Agora coloque de volta.");
    public static string ReplugWorks(string name) => T(
        $"{name} already shows its battery. Is it another one? Unplug that one.",
        $"{name} já mostra a bateria. É outro? Então tire o outro.");

    public static string LevelTitle => T("What is the battery level now?", "Qual é o nível da bateria agora?");
    public static string LevelHint(string name) => T(
        $"Some devices send their level on their own. If you tell BatteryBar what the vendor's software shows for {name}, it can try to find it. BatteryBar only listens and never sends anything to the device.",
        $"Alguns dispositivos enviam o nível sozinhos. Se você informar o que o programa do fabricante mostra para {name}, o BatteryBar pode tentar encontrá-lo. O BatteryBar só escuta e nunca envia nada ao dispositivo.");
    public static string LevelHintAgain(string name, int level) => T(
        $"At {level}% there was more than one possible answer for {name}. With another level, BatteryBar can tell them apart.",
        $"Com {level}% havia mais de uma resposta possível para {name}. Com outro nível, o BatteryBar consegue saber qual é a certa.");
    public static string LevelLabel => T("Level in the vendor's software (%)", "Nível no programa do fabricante (%)");
    public static string LevelInvalid => T("Type a number from 1 to 100.", "Digite um número de 1 a 100.");
    public static string LevelNotChanged(int level) => T(
        $"The level is still {level}%. Use the device and come back when it is another one.",
        $"O nível ainda é {level}%. Use o dispositivo e volte quando for outro.");
    public static string StartDetection => T("Detect", "Detectar");
    public static string DontKnowLevel => T("I don't know it", "Não sei");

    public static string ListenTitle => T("Listening to the device", "Escutando o dispositivo");
    public static string ListenHint => T(
        "Turn the device off and on, then use it a little: this often makes it send its level. Mouse movements and keystrokes are not read.",
        "Desligue e ligue o dispositivo e depois use um pouco: isso costuma fazer com que ele envie o nível. Movimentos do mouse e teclas não são lidos.");
    public static string ListenProgress(TimeSpan left, int reports) => T(
        $"{left:m\\:ss} left · {reports} messages received",
        $"Faltam {left:m\\:ss} · {reports} mensagens recebidas");

    public static string FoundTitle => T("Is this right?", "Está certo?");
    public static string FoundText(string name) => T(
        $"This is the level that {name} sent. Compare it with the vendor's software before you add it.",
        $"Este é o nível que {name} enviou. Compare com o programa do fabricante antes de adicionar.");
    public static string FoundYes => T("Yes, add", "Sim, adicionar");
    public static string FoundNo => T("No, it is another level", "Não, o nível é outro");

    public static string SeveralTitle => T("Almost there", "Quase lá");
    public static string SeveralText(int level) => T(
        $"More than one thing in the device's messages is at {level}. To find out which one is the battery, use the device until its level changes, then choose Add device again. Nothing was added. Keep BatteryBar running until then, or it starts over.",
        $"Mais de um dado nas mensagens do dispositivo está em {level}. Para descobrir qual é a bateria, use o dispositivo até o nível mudar e escolha Adicionar dispositivo de novo. Nada foi adicionado. Deixe o BatteryBar aberto até lá, senão a busca recomeça.");

    public static string BeingTested => T("being tested", "em teste");
    public static string TrialNote(int level) => T(
        $"This profile is being tested, because an equal number can be a coincidence. When the level is no longer {level}%, open Settings and choose Check next to it.",
        $"Este perfil está em teste, porque um número igual pode ser coincidência. Quando o nível não for mais {level}%, abra as Configurações e escolha Conferir ao lado dele.");
    public static string TrialStatus(ProfileStatus status, bool canConfirm) =>
        canConfirm ? T("Being tested · the level changed, check it", "Em teste · o nível mudou, confira")
        : T($"Being tested · {Status(status)}", $"Em teste · {Status(status)}");
    public static string CheckProfile => T("Check", "Conferir");
    public static string CheckProfileLabel(string name) => T($"Check {name}", $"Conferir {name}");
    public static string TrialTitle => T("Does it still match?", "Ainda está certo?");
    public static string TrialReady(string name, int level) => T(
        $"{name} was at {level}% when it was added. Compare the level above with the vendor's software now.",
        $"{name} estava com {level}% quando foi adicionado. Compare o nível acima com o programa do fabricante agora.");
    public static string TrialSameLevel(int level) => T(
        $"The level is still {level}%, the same as when the profile was added. Come back when it is another one.",
        $"O nível ainda é {level}%, o mesmo de quando o perfil foi adicionado. Volte quando for outro.");
    public static string TrialNoReading => T(
        "There is no level from this profile right now. Turn the device on and use it a little. If it never comes back, discard the profile.",
        "Este perfil não está dando nenhum nível agora. Ligue o dispositivo e use um pouco. Se o nível nunca voltar, descarte o perfil.");
    public static string TrialYes => T("Yes, it matches", "Sim, está certo");
    public static string TrialNo => T("No, discard", "Não, descartar");
    public static string TrialNotSaved => T(
        "The profile could not be changed. Is the file open in another program?",
        "Não foi possível alterar o perfil. O arquivo está aberto em outro programa?");
    public static string ConfirmedTitle => T("Profile confirmed", "Perfil confirmado");
    public static string ConfirmedText(string name) => T(
        $"{name} is not being tested any more. If you share the profile, others with the same device can use it too.",
        $"{name} não está mais em teste. Se você compartilhar o perfil, outras pessoas com o mesmo dispositivo também poderão usá-lo.");
    public static string ShareProfile => T("Share profile", "Compartilhar perfil");
    public static string ShareTitle => T("Share the profile", "Compartilhar o perfil");
    public static string ShareHint(string name) => T(
        $"Send the profile of {name}, so that it can be included in BatteryBar.",
        $"Envie o perfil de {name} para que ele possa ser incluído no BatteryBar.");

    public static string AskHintNotDetected(string name) => T(
        $"BatteryBar did not find the level in what {name} sent. Many devices only tell it when asked. Send this request and someone may create a profile for it. There is no guarantee: it depends on the device.",
        $"O BatteryBar não encontrou o nível no que {name} enviou. Muitos dispositivos só informam quando alguém pergunta. Envie este pedido e alguém poderá criar um perfil. Não há garantia: depende do dispositivo.");
    public static string IncludeReports => T("Include what the device sent while listening", "Incluir o que o dispositivo enviou durante a escuta");
    public static string IncludeReportsHint => T(
        "Helps to create a profile. It is raw data from the device, and may include buttons you pressed on it.",
        "Ajuda a criar um perfil. São dados brutos do dispositivo e podem incluir botões que você apertou nele.");

    public static string AskTitle => T("Ask for support", "Pedir suporte");
    public static string AskHint(string name) => T(
        $"BatteryBar can't read {name} yet. Send this request and someone may create a profile for it. There is no guarantee: it depends on the device.",
        $"O BatteryBar ainda não sabe ler {name}. Envie este pedido e alguém poderá criar um perfil. Não há garantia: depende do dispositivo.");
    public static string AskHintKnown(string name) => T(
        $"{name} has a profile, but gave no answer. First, turn the device on and wait a minute. If it still doesn't show up, send this request.",
        $"{name} já tem um perfil, mas não respondeu. Primeiro, ligue o dispositivo e espere um minuto. Se ele continuar sem aparecer, envie este pedido.");
    public static string ModelLabel => T("Brand and model (helps a lot)", "Marca e modelo (ajuda muito)");
    public static string PreviewLabel => T("This is everything that will be sent:", "Isto é tudo o que será enviado:");
    public static string PreviewHint => T(
        "No serial numbers and nothing about your other devices.",
        "Está em inglês para que mais gente possa ajudar. Não tem número de série nem nada sobre os outros dispositivos.");
    public static string AskOnGitHub => T("Ask on GitHub", "Pedir no GitHub");
    public static string CopyRequest => T("Copy request", "Copiar pedido");
    public static string AskAccount => T(
        "GitHub is public and needs a free account. No account? Copy the request and send it through someone who has one.",
        "O GitHub é público e precisa de uma conta gratuita. Não tem conta? Copie o pedido e envie por alguém que tenha.");
    public static string Copied => T("Copied.", "Copiado.");
    public static string NotCopied => T(
        "Could not copy. Select the text above and press Ctrl+C.",
        "Não foi possível copiar. Selecione o texto acima e pressione Ctrl+C.");
    public static string OpenedInBrowser => T(
        "Continue in the browser: check the text and create the issue there. The answer arrives on that page.",
        "Continue no navegador: confira o texto e crie a issue lá. A resposta chega naquela página.");
    public static string BrowserNotOpened => T(
        "The browser did not open. Copy the request instead.",
        "O navegador não abriu. Use Copiar pedido.");
    public static string PasteInBrowser => T(
        "The request is copied. In the browser, paste it into the description and create the issue.",
        "O pedido foi copiado. No navegador, cole na descrição e crie a issue.");

    public static string InstallTitle => T("Add a profile", "Adicionar um perfil");
    public static string InstallHint => T(
        "Use the file you received. If you received text, copy it and choose Paste.",
        "Use o arquivo que você recebeu. Se recebeu um texto, copie-o e escolha Colar.");
    public static string DropHere => T("Drop the file here", "Solte o arquivo aqui");
    public static string ChooseFile => T("Choose file", "Escolher arquivo");
    public static string Paste => T("Paste", "Colar");
    public static string ProfileFiles => T("Profiles", "Perfis");
    public static string AllFiles => T("All files", "Todos os arquivos");
    public static string OneFileAtATime => T("One file at a time, please.", "Um arquivo por vez, por favor.");
    public static string NothingToPaste => T("There is no copied text.", "Não há nenhum texto copiado.");

    public static string ConfirmTitle(string name) => T($"Add {name}?", $"Adicionar {name}?");
    public static string ConfirmDevices(string devices) => T($"For the device {devices}.", $"Para o dispositivo {devices}.");
    public static string ConfirmCommands(string commands) => T(
        $"This profile sends commands to the device ({commands}). A wrong command can change its settings. Only continue if you trust whoever sent it.",
        $"Este perfil envia comandos ao dispositivo ({commands}). Um comando errado pode mudar as configurações dele. Continue só se confia em quem enviou.");
    public static string ConfirmReplaces(string names) => T(
        $"It replaces {names}, which goes to the Recycle Bin.",
        $"Ele substitui {names}, que vai para a Lixeira.");
    public static string ConfirmBuiltIn => T(
        "BatteryBar already has a profile for this device. Yours will be used instead, until you remove it.",
        "O BatteryBar já tem um perfil para este dispositivo. O seu será usado no lugar dele, até você remover.");
    public static string Add => T("Add", "Adicionar");
    public static string NotInstalled => T(
        "The profile could not be saved. Nothing was changed.",
        "Não foi possível salvar o perfil. Nada foi alterado.");

    public static string InstalledTitle => T("Profile added", "Perfil adicionado");
    public static string InstalledWorking(string name) => T(
        $"{name} is working. Compare the level with the vendor's software.",
        $"{name} está funcionando. Compare o nível com o programa do fabricante.");
    public static string InstalledWaiting => T(
        "Waiting for the device. Turn it on and use it a little: some take a minute or two to report.",
        "Esperando o dispositivo. Ligue-o e use um pouco: alguns levam um ou dois minutos para informar.");
    public static string InstalledNotConnected(string devices) => T(
        $"The device ({devices}) is not connected. Plug in its receiver or cable.",
        $"O dispositivo ({devices}) não está conectado. Conecte o receptor ou o cabo dele.");
    public static string TryAgain => T("Check now", "Verificar agora");
    public static string Seconds(int s) => s < 60 ? $"{s} s" : $"{s / 60} min";
}
