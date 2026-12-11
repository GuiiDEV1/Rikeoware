<div align="center">
  <img src="assets/rikeoware-logo.png" alt="Rikeoware Logo" width="96" />
  <h1>Rikeoware</h1>
  <p>
    <strong>Bootstrapper, gerenciador de FastFlags, navegador de servidores e otimizador de desempenho para Roblox no Windows.</strong>
  </p>
  <p>
    <img src="https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet" alt=".NET 8" />
    <img src="https://img.shields.io/badge/Windows-10%20%2F%2011%20(x64)-0078D6?style=flat-square&logo=windows" alt="Windows" />
    <img src="https://img.shields.io/badge/UI-WebView2%20%2B%20WPF-1f2937?style=flat-square" alt="WebView2" />
    <img src="https://img.shields.io/badge/Idiomas-PT--BR%20%7C%20EN--US%20%7C%20ES--ES-16a34a?style=flat-square" alt="Languages" />
    <img src="https://img.shields.io/badge/Offsets-getvexor.fyi-0ea5e9?style=flat-square" alt="Offsets" />
  </p>
  <p>
    <a href="#recursos">Recursos</a> •
    <a href="#arquitetura">Arquitetura</a> •
    <a href="#modos-de-fastflags">Modos de FastFlags</a> •
    <a href="#pc-fraco-e-ui">PC Fraco &amp; UI</a> •
    <a href="#compilacao-e-testes">Compilação &amp; Testes</a> •
    <a href="#seguranca-e-privacidade">Segurança</a>
  </p>
</div>

---

## Sobre o Projeto

O **Rikeoware** é um cliente desktop para Windows escrito em **C# (.NET 8)** com interface moderna em **WebView2** (HTML/CSS/JS) desacoplada do motor de execução. O foco é resolver dois problemas comuns em bootstrappers tradicionais:

1. **Interface travando durante o jogo**: toda a renderização roda isolada no WebView2 enquanto monitoramento, rede, offsets e escrita de flags rodam assincronamente em serviços dedicados (`RuntimeMonitorService`, `WatchdogService`, `MemoryService`), com opção de suspender a UI enquanto o Roblox estiver aberto.
2. **Desatualização de builds e offsets**: o cliente verifica a versão oficial do `WindowsPlayer`, baixa e instala updates automaticamente quando habilitado, remove versões antigas e sincroniza tabelas de offsets RVA atualizadas via `getvexor.fyi`.

---

## Recursos

| Área | O que oferece |
| :--- | :--- |
| **Dashboard** | Status do cliente em tempo real, compatibilidade de offsets, ações rápidas (**Iniciar Roblox**, **Sincronizar versão**, **Atualizar offsets**, **Aplicar flags**, **Limpar antigas**, **Kill switch**), biblioteca de **Jogos salvos** e **Atividade da sessão**. |
| **Contas** | Gerenciamento de múltiplos perfis com armazenamento criptografado via DPAPI (`ProtectedData`), navegador integrado para login e lançamento direto por conta em cada jogo. |
| **Servidores** | Listagem de instâncias com resolução de datacenter/região (incluindo servidores **São Paulo / BR**), latência estimada e entrada rápida. |
| **FastFlags** | Editor completo (`Bool`, `Int`, `Float`, `String`), importação/exportação JSON, diagnóstico/reparo, filtro por status (`RAM`, `Heap`, `JSON`, `Inexistente`, `Com Atalho`), atalhos de teclado/pulso por flag e botões separados para **Limpar Roblox** e **Limpar Studio**. |
| **Presets** | Perfis prontos de desempenho e qualidade visual aplicáveis em 1 clique, além de criação e compartilhamento de presets pessoais. |
| **Tweaks** | Ajustes rápidos de FPS target, iluminação/texturas, customização local de assets (som clássico `oof`, cursores) e otimizações de processo. |
| **Versões** | Detecção da versão instalada vs. versão oficial da Roblox, sincronização sob demanda, reparo do protocolo `roblox-player:` e limpeza de pastas antigas em `Versions\`. |
| **Integrações** | Discord Rich Presence configurável com preview ao vivo, seleção de atividade, botões customizados e exibição opcional de conta/servidor/tempo. |
| **Logs &amp; Auditoria** | Feed em tempo real de eventos do motor e trilha de auditoria de sessão salva localmente (`logs/sessoes/ultima_sessao.txt`). |
| **Rikeoware AI** | Assistente opcional com fallback 100% local (`NoozyAiLocalEngine`) para sugerir configurações e FastFlags por perfil de uso. |
| **Configurações** | Personalização visual, idioma (`pt-BR`, `en-US`, `es-ES`), seleção de modo de persistência, tema sazonal opcional e migração manual de configurações anteriores. |
| **Acessibilidade** | Escala de interface e texto, alto contraste, filtros de daltonismo (`Protanopia`, `Deuteranopia`, `Tritanopia`, `Grayscale`) e redução de movimento. |

---

## Arquitetura

A camada visual (`src/Rikeoware/WebUi`) comunica-se com os serviços C# por ponte JSON assíncrona (`UiBridgeService`), evitando bloqueios na thread da interface:

```mermaid
flowchart LR
    UI["WebUi (WebView2: index.html / app.js)"] <-->|"IPC JSON (WebMessage)"| Bridge["UiBridgeService"]
    Bridge --> Monitor["RuntimeMonitorService"]
    Bridge --> Deploy["DeploymentService"]
    Bridge --> Roblox["RobloxService"]
    Roblox --> Memory["MemoryService (RVAs / Watchdog / DF-Lock)"]
    Roblox --> FS["ClientAppSettings.json (Player & Studio)"]
    Memory -->|"Sync offsets"| Vexor["getvexor.fyi (fflags.hpp / fflags.json)"]
    Deploy -->|"Versão oficial"| CDN["clientsettingscdn.roblox.com"]
```

### Principais componentes em `src/Rikeoware`
- **`Services/MemoryService.cs`**: carrega offsets RVA (`getvexor.fyi/fflags.hpp`, `fflags.json` e fallbacks), codifica `Bool`, `Int`, `Float` e `String` (SSO e alocação remota para strings > 15 bytes) e aplica patches em lote com coalescência por página.
- **`Services/WatchdogService.cs`**: monitora instâncias `RobloxPlayerBeta.exe`, aplica flags pós-boot respeitando o modo escolhido e evita varreduras AOB pesadas quando a tabela oficial de RVAs já está carregada.
- **`Services/DeploymentService.cs`**: consulta a versão oficial com timeout curto (4s), sincroniza builds faltantes e limpa pastas obsoletas mantendo a instalação enxuta.
- **`Services/BackupService.cs`**: cria backups antes de sobrescrever `ClientAppSettings.json`, deduplica arquivos idênticos (comparação de bytes) e mantém no máximo **10** backups JSON e **10** backups `.pre-*`.
- **`Services/AppPaths.cs`**: isola todos os dados do usuário em `%LocalAppData%\Rikeoware`, sem importar configurações antigas automaticamente na inicialização (a migração é opcional e manual via Configurações).

---

## Modos de FastFlags

Em builds recentes do Roblox, muitas flags definidas apenas em `ClientAppSettings.json` são ignoradas pelo cliente. O Rikeoware oferece **4 modos de persistência** configuráveis em **Configurações → Desempenho e FastFlags**:

| Modo | Como funciona | Quando usar |
| :--- | :--- | :--- |
| **`HeapImmunity`** *(Padrão)* | Escreve na RVA da memória e tenta travar descritores dinâmicos no Heap (`0x01` patch). | Uso geral com flags dinâmicas e estáticas combinadas. |
| **`Watchdog`** | Escreve diretamente na RVA e reescreve caso o cliente altere o valor, **sem** aplicar patch `0x01` no Heap. | Recomendado se notar conflito em alguma flag específica com `0x01`. |
| **`Hybrid`** | Combina travamento no Heap (`0x01`) com monitoramento contínuo do `Watchdog`. | Cenários em que o jogo força reset frequente de flags dinâmicas. |
| **`JsonOnly`** | Grava apenas `ClientAppSettings.json` em disco, **sem** `WriteProcessMemory`. | Modo conservador para quem não deseja nenhuma escrita em memória. |

> **Separação Player vs. Studio:** na aba **FastFlags**, os botões **Limpar Roblox** e **Limpar Studio** removem `ClientAppSettings.json` de forma independente (Player + RAM vs. apenas pastas do Roblox Studio), preservando sua lista salva no aplicativo.

---

## PC Fraco e UI

- **Modo PC Fraco (`Lite`)**: acessível em 1 clique na barra superior (`Glass` / `Lite`), desativa `backdrop-filter`, filtros SVG de refração, partículas de neve e animações contínuas para rodar liso em GPUs integradas.
- **Suspensão em jogo (`SuspendWebUiOnPlay`)**: reduz consumo de WebView2 enquanto a janela do aplicativo está minimizada/inativa durante partidas.
- **Multi-idioma (`pt-BR`, `en-US`, `es-ES`)**: tela de boas-vindas na primeira execução para seleção do idioma principal, tradução instantânea da UI e tour guiado interativo com áudio offline embarcado (`WebUi/audio/`).
- **Atalhos rápidos**: `Ctrl+K` abre a paleta de comandos para navegar entre abas, aplicar flags, sincronizar offsets, alternar Sidebar/Dock ou rever o tutorial.

---

## Estrutura do Repositório

```text
Rikeoware/
├── assets/                          # Ícone (.ico) e logos oficiais
├── installer/
│   └── Rikeoware.iss                # Script Inno Setup 6 (gera Rikeoware-Setup-2.0.0.exe)
├── src/
│   ├── Rikeoware/                   # Aplicação principal Windows (WPF + WebView2)
│   │   ├── Controls/                # Controles WPF reutilizáveis
│   │   ├── Models/                  # Modelos de configuração, contas, jogos e flags
│   │   ├── Resources/               # Temas, cores, sons e cursores
│   │   ├── Services/                # Motor de memória, watchdog, deploy, backups e IPC
│   │   ├── Views/                   # Janelas hospedeiras (WebShellWindow, Splash, etc.)
│   │   └── WebUi/                   # Interface web, estilos, i18n e áudios do tour
│   ├── Rikeoware.Core/              # Núcleo compartilhado e abstrações
│   ├── Rikeoware.Ai.Contracts/      # Contratos de mensagens e catálogo da IA
│   ├── Rikeoware.Platform.Linux/    # Camada de compatibilidade Linux
│   └── data/                        # Baselines e flags comunitárias embutidas
├── tests/
│   └── Rikeoware.Tests/             # Suíte xUnit (493 testes de unidade/contrato)
├── tools/
│   └── build_windows_release.py     # Publicação single-file + compilação do instalador
└── Rikeoware.sln
```

---

## Compilação e Testes

### Pré-requisitos
- **[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)** (Windows x64)
- **[WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)** (pré-instalado no Windows 11 e na maioria dos Windows 10)
- **Python 3.10+** e **[Inno Setup 6](https://jrsoftware.org/isinfo.php)** *(necessários apenas para empacotar o instalador)*

### 1. Clonar e restaurar
```powershell
git clone https://github.com/GuiiDEV1/Rikeoware.git
cd Rikeoware
dotnet restore Rikeoware.sln
```

### 2. Executar a suíte de testes
```powershell
dotnet test tests\Rikeoware.Tests\Rikeoware.Tests.csproj --filter "FullyQualifiedName!~MainWindowLoadTest"
```
> *Nota:* `MainWindowLoadTest` instancia janelas WPF/WebView2 completas e requer sessão gráfica interativa dedicada.

### 3. Gerar executável standalone e instalador
```powershell
python tools\build_windows_release.py
```
Saídas geradas:
- **Executável standalone (sem instalação)**: `release\Rikeoware\Rikeoware.exe`
- **Instalador Windows**: `dist-installer\Rikeoware-Setup-2.0.0.exe`

Parâmetros suportados pelo executável:
- `--portable`: inicia sem depender de instalação no sistema.
- `--installed`: usado pelo instalador na primeira abertura pós-instalação.

---

## Segurança e Privacidade

- **Sem segredos no repositório**: nenhuma chave de API, token ou credencial é armazenada no código-fonte ou no executável.
- **Credenciais opcionais de IA**: resolvidas somente em tempo de execução via variável `NOOZY_AI_API_KEY`, arquivo local `secrets.json` do usuário ou campo opcional nas configurações.
- **Aviso transparente sobre memória externa**: qualquer alteração direta via `WriteProcessMemory` atua externamente sobre o processo do Roblox; usuários que preferirem zero intervenção em RAM devem selecionar o modo **`JsonOnly`**.
