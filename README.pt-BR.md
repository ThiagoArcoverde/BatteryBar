<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/banner-dark.pt-BR.png">
  <img src="docs/images/banner-light.pt-BR.png" alt="BatteryBar: a bateria dos seus periféricos sem fio, direto na barra de tarefas do Windows" width="100%">
</picture>

[![CI](https://github.com/ThiagoArcoverde/BatteryBar/actions/workflows/ci.yml/badge.svg)](https://github.com/ThiagoArcoverde/BatteryBar/actions/workflows/ci.yml) [![Latest release](https://img.shields.io/github/v/release/ThiagoArcoverde/BatteryBar?color=2FA36B)](https://github.com/ThiagoArcoverde/BatteryBar/releases/latest) [![Downloads](https://img.shields.io/github/downloads/ThiagoArcoverde/BatteryBar/total?color=2FA36B)](https://github.com/ThiagoArcoverde/BatteryBar/releases) [![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)](#instalação) [![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0) [![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

**[Baixar](https://github.com/ThiagoArcoverde/BatteryBar/releases/latest)** · [Dispositivos](#dispositivos-compatíveis) · [Como funciona](#como-funciona) · [Read in English](README.md)

</div>

Mouse, headset, teclado e controle têm cada um a sua bateria e, muitas vezes, um programa próprio só para mostrá-la. O BatteryBar troca isso por **um ícone pequeno por dispositivo ao lado do relógio** e avisa antes de a bateria acabar.

É um único executável pequeno: sem instalador, sem serviço em segundo plano, sem conta e sem telemetria.

## Capturas de tela

| Seus dispositivos | Alertas e configurações |
|:---:|:---:|
| <picture>  <source media="(prefers-color-scheme: dark)" srcset="docs/images/devices-dark.pt-BR.png">  <img src="docs/images/devices-light.pt-BR.png" alt="Janela com um mouse, um headset, um teclado e um controle e seus níveis de bateria" width="400"></picture> | <picture>  <source media="(prefers-color-scheme: dark)" srcset="docs/images/settings-dark.pt-BR.png">  <img src="docs/images/settings-light.pt-BR.png" alt="Configurações de alertas, tema, tamanho da porcentagem, intervalo, inicialização e atualizações" width="400"></picture> |

<sub>O app real com dispositivos de exemplo.</sub>

## Recursos

- **Um ícone por dispositivo**, no estilo dos ícones do sistema, com a porcentagem. Passe o mouse para ver o nome, o nível exato e a hora da última leitura.
- **Cores fáceis de entender:** vermelho é baixa, laranja é média, azul é alta e verde é carregando.
- **Alertas de bateria baixa**, com um limite para todos ou um por dispositivo. Cada descarga avisa uma vez só.
- **Várias fontes:** Bluetooth, HID padrão, protocolos da Logitech e da Razer e perfis JSON para outros dongles 2.4 GHz.
- **Adicione um dispositivo que falta** com [detecção ou um pedido guiado](#adicionar-um-dispositivo), ou ensine um dongle novo com um pequeno [perfil JSON](docs/hid-profiles.md) (em inglês).
- **Leve:** o download principal tem cerca de 0,2 MB e nenhuma dependência de terceiros. Você escolhe o intervalo de leitura, de 30 segundos a 5 minutos.
- **Atualização pelo próprio app**, conferida pelo hash publicado, com volta à versão anterior se a nova não abrir.
- **Temas claro e escuro**, em português e inglês, seguindo o Windows.

Escolha o tamanho da porcentagem:

<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/percentage-size-dark.pt-BR.png">
  <img src="docs/images/percentage-size-light.pt-BR.png" alt="Os três tamanhos da porcentagem: Pequeno, Grande e Somente número" width="100%">
</picture>

</div>

## Instalação

1. **Baixe** o zip na [versão mais recente](https://github.com/ThiagoArcoverde/BatteryBar/releases/latest):

   | Arquivo | Tamanho | Quando usar |
   |---|---|---|
   | `BatteryBar-win-x64.zip` | 0,2 MB | Você tem, ou pode instalar, o .NET 10 Desktop Runtime |
   | `BatteryBar-win-x64-standalone.zip` | 64 MB | Você quer que funcione sem instalar mais nada |
   | `BatteryBar-win-arm64*.zip` | | As mesmas duas opções para PCs ARM64 |

   Para instalar o runtime do download menor:

   ```powershell
   winget install Microsoft.DotNet.DesktopRuntime.10
   ```

2. **Extraia** para uma pasta definitiva, como `%LOCALAPPDATA%\Programs\BatteryBar`.
3. **Abra** o `BatteryBar.exe`. Na primeira vez, a janela de configurações aparece. Ligue ali *Iniciar com o Windows* e *Mostrar no menu Iniciar*, se quiser.
4. **Deixe os ícones visíveis:** o Windows 11 pode escondê-los na seta `^` ao lado do relógio. Arraste-os para a barra de tarefas.

**Atualizar:** em *Geral*, use *Verificar agora* e depois *Instalar*. Versões anteriores à 0.6.0 não têm essa opção: feche o BatteryBar, troque o `BatteryBar.exe` pelo do zip novo e abra de novo. As configurações são mantidas.

**Desinstalar:** desligue *Iniciar com o Windows* e *Mostrar no menu Iniciar*, saia pelo menu do ícone e apague a pasta do app e `%APPDATA%\BatteryBar`.

**Aviso de editor desconhecido:** o executável não tem assinatura digital, então o SmartScreen pode avisar na primeira vez. Você pode conferir o arquivo com o `SHA256SUMS.txt` da versão.

## Dispositivos compatíveis

| Conexão ou marca | Situação |
|---|---|
| **Bluetooth** (qualquer marca) | Funciona se o Windows mostra a bateria do dispositivo |
| **HID padrão** (qualquer marca) | Funciona se o dispositivo informa a bateria pelo padrão HID |
| **MCHOSE**, **DELUX**, **Attack Shark** | Perfil incluído |
| **Ajazz**, **Inphic**, mouse **HyperX** Pulsefire Haste Wireless | Perfil incluído, em testes |
| **Logitech**, **Razer** | Experimental: ainda não testado em hardware |
| **SteelSeries, HyperX, Corsair e outros headsets** | Pelo [HeadsetControl](https://github.com/Sapd/HeadsetControl), se estiver instalado |

Modelos, receptores e limitações estão na [tabela completa](README.md#supported-devices) (em inglês).

**O seu não aparece?** Veja como [adicionar um dispositivo](#adicionar-um-dispositivo).

## Adicionar um dispositivo

Abra *Configurações → Falta algum dispositivo? → Adicionar dispositivo*. Você não precisa escrever arquivos nem conhecer protocolos:

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/add-device-dark.pt-BR.png">
  <img src="docs/images/add-device-light.pt-BR.png" alt="Adicionar dispositivo: escolher o aparelho na lista, conferir e enviar o pedido de suporte e ver o nível da bateria depois de adicionar o perfil" width="100%">
</picture>

1. **Escolha o seu dispositivo.** Não sabe qual é? Tire da USB, coloque de novo, e o BatteryBar descobre.
2. **Tente detectar.** Digite o nível que o programa do fabricante mostra. O BatteryBar escuta o dispositivo por três minutos e procura esse nível. Ele nunca envia nada ao dispositivo. Só funciona com dispositivos que informam o nível sozinhos.
3. **Não encontrou? Peça suporte.** O BatteryBar escreve o pedido e mostra tudo antes de enviar: só o dispositivo escolhido, sem número de série. O que o dispositivo enviou só entra se você quiser. Você envia pelo navegador ou copia. Comentários na issue podem ser em português.
4. **Adicione o perfil que receber.** Solte o arquivo na janela ou cole o texto. Ele funciona na hora. Se o perfil envia comandos ao dispositivo, o BatteryBar pergunta antes.

Um perfil detectado começa *em teste*, porque um número igual pode ser coincidência. Quando o nível mudar, escolha *Conferir* ao lado dele nas configurações: confirme se ainda estiver certo ou descarte. Um perfil confirmado pode ser compartilhado para ajudar outras pessoas.

Alguns dispositivos não informam a bateria de jeito nenhum, então nem todo pedido termina em um perfil.

## Como funciona

O BatteryBar consulta várias fontes, junta as leituras por dispositivo e usa a mais específica. As regras, os protocolos e a leitura HID ficam em um núcleo portátil, sem APIs do Windows, testado também em Linux e macOS. O app só envia comandos a um dispositivo quando conhece o protocolo dele.

Detalhes em inglês: [visão geral](README.md#how-it-works) · [arquitetura](docs/architecture.md) · [atualizações](docs/updates.md) · [compilar](README.md#build-from-source)

## Privacidade

O BatteryBar lê os dispositivos localmente, sem telemetria e sem conta. Ele só acessa a internet para falar com o GitHub quando você clica em *Verificar agora* ou *Instalar*, ou uma vez por dia se você ligar *Buscar atualizações automaticamente* (desligado por padrão).

## Contribuir

Issues e pull requests são bem-vindos, principalmente perfis de dispositivos novos. Veja [como contribuir](README.md#contributing).

**Se o BatteryBar foi útil para você, uma estrela ajuda outras pessoas a encontrá-lo.**

## Licença

[MIT](LICENSE) © 2026 [Thiago Arcoverde](https://github.com/ThiagoArcoverde)
