<div align="center">
  <img src="assets/rikeoware-logo.png" alt="Rikeoware Logo" width="88" />
  <h1>Rikeoware</h1>
  <p>
    <strong>Bootstrapper, gerenciador de FastFlags e otimizador moderno para Roblox no Windows.</strong>
  </p>
  <p>
    <img src="https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet" alt=".NET 8" />
    <img src="https://img.shields.io/badge/Windows-10%20%2F%2011%20(x64)-0078D6?style=flat-square&logo=windows" alt="Windows" />
    <img src="https://img.shields.io/badge/UI-WebView2%20%2B%20WPF-1f2937?style=flat-square" alt="WebView2" />
    <img src="https://img.shields.io/badge/Idiomas-PT--BR%20%7C%20EN--US%20%7C%20ES--ES-16a34a?style=flat-square" alt="Languages" />
  </p>
</div>

---

## Principais Recursos

- **FastFlags em Tempo Real (RAM + JSON)** — Aplicação via `ClientAppSettings.json` e escrita direta nas RVAs atualizadas (`getvexor.fyi`), com opção de limpeza separada para **Roblox Player** e **Roblox Studio**.
- **Modos de Persistência** — Escolha entre `HeapImmunity` (`0x01`), `Watchdog`, `Hybrid` ou `JsonOnly` (modo seguro sem escrita em memória).
- **Auto-Update do Roblox** — Verifica a versão oficial mais recente, sincroniza automaticamente e remove instalações antigas para economizar espaço.
- **Presets & Biblioteca de Jogos** — Perfis prontos de FPS/desempenho, atalhos rápidos (`Ctrl+K`) e launch direto para suas experiências salvas.
- **Servidores & Multi-Contas** — Filtro por região/latência (incluindo servidores BR) e gerenciamento de múltiplos perfis.
- **Interface Leve & Acessível** — Visual *Liquid Glass* com **Modo PC Fraco (Lite)** para GPUs integradas, suporte a **Português, Inglês e Espanhol** e tutorial interativo guiado por voz na primeira abertura.

---

## Estrutura do Projeto

```text
Rikeoware/
├── assets/                     # Ícone e logos do aplicativo
├── installer/
│   └── Rikeoware.iss           # Script do instalador Inno Setup 6
├── src/
│   ├── Rikeoware/              # Cliente Windows principal (WPF + WebView2 UI)
│   ├── Rikeoware.Core/         # Núcleo compartilhado e modelos
│   ├── Rikeoware.Ai.Contracts/ # Contratos da camada de assistente
│   ├── Rikeoware.Platform.Linux/
│   └── data/                   # Baselines e flags comunitárias embutidas
├── tests/
│   └── Rikeoware.Tests/        # Suíte de testes automatizados (xUnit)
├── tools/
│   └── build_windows_release.py# Build standalone (.exe) + instalador
└── Rikeoware.sln
```

---

## Como Compilar e Testar

### Pré-requisitos
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (Windows x64)
- [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (já incluso no Windows 11)
- *(Opcional)* Python 3.10+ e [Inno Setup 6](https://jrsoftware.org/isinfo.php) para gerar o instalador

### Rodar testes
```powershell
dotnet test tests\Rikeoware.Tests\Rikeoware.Tests.csproj --filter "FullyQualifiedName!~MainWindowLoadTest"
```

### Gerar executável standalone e instalador
```powershell
python tools\build_windows_release.py
```
- Executável standalone: `release/Rikeoware/Rikeoware.exe`
- Instalador Windows: `dist-installer/Rikeoware-Setup-2.0.0.exe`

---

## Transparência e Privacidade

- Nenhuma chave de API ou credencial é embutida no código-fonte ou no executável.
- Backups automáticos de configurações são deduplicados e limitados localmente em `%LocalAppData%\Rikeoware\backups`.
