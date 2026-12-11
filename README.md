# Rikeoware

Bootstrapper e otimizador moderno para Roblox (Windows / .NET 8 + WebView2).

## Estrutura
- `src/Rikeoware` — Cliente principal Windows (WPF + WebView2 UI)
- `src/Rikeoware.Ai.Contracts` — Contratos compartilhados
- `src/Rikeoware.Core` & `src/Rikeoware.Platform.Linux` — Núcleo compartilhado
- `tests/Rikeoware.Tests` — Suíte de testes automatizados (xUnit)
- `installer/Rikeoware.iss` — Script do instalador Inno Setup
- `tools/build_windows_release.py` — Script de build standalone + instalador

## Build e Testes
```powershell
dotnet test tests\Rikeoware.Tests\Rikeoware.Tests.csproj --filter "FullyQualifiedName!~MainWindowLoadTest"
python tools\build_windows_release.py
```
