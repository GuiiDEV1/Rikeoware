using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;

namespace Rikeoware.Services;

/// <summary>Small, dependency-free UI localization layer for the shell and built-in pages.</summary>
public static class LocalizationService
{
    private static readonly Dictionary<string, string> English = new(StringComparer.OrdinalIgnoreCase)
    {
        ["VISÃO GERAL"] = "OVERVIEW", ["JOGAR"] = "PLAY", ["CONFIGURAR"] = "CONFIGURE", ["FERRAMENTAS"] = "TOOLS", ["SISTEMA"] = "SYSTEM",
["SEUS JOGOS"] = "YOUR GAMES", ["Inicie com 1 clique sem abrir o navegador"] = "Start with one click without opening the browser.", ["+ Adicionar Jogo"] = "+ Add game", ["LINK OU PLACE ID"] = "LINK OR PLACE ID", ["Salvar jogo"] = "Save game", ["Jogar"] = "Play", ["Jogar com Conta Principal"] = "Play with primary account", ["Jogar com outra conta..."] = "Play with another account...", ["Remover dos favoritos"] = "Remove from favorites", ["Nenhum jogo salvo"] = "No games saved", ["Adicione seus jogos favoritos para iniciar pelo Dashboard."] = "Add your favorite games to launch them from the Dashboard.", ["Conta padrão"] = "Default account", ["Conta protegida"] = "Protected account", ["Nenhuma conta cadastrada"] = "No accounts registered",
        ["Priorizar servidores brasileiros (< 85 ms) após duas falhas"] = "Prefer Brazilian servers (< 85 ms) after two failures", ["Limite de ping do Auto-Hop"] = "Auto-Hop ping limit", ["ms · somente servidores livres"] = "ms · free servers only",
        ["Integrações"] = "Integrations", ["Configurações"] = "Settings", ["Pronto"] = "Ready",
        ["Roblox em execução"] = "Roblox running", ["Roblox não detectado"] = "Roblox not detected",
        ["Verificando Roblox…"] = "Checking Roblox…", ["Dashboard"] = "Dashboard", ["FastFlags"] = "FastFlags",
        ["Presets"] = "Presets", ["Tweaks"] = "Tweaks", ["Logs"] = "Logs", ["Noozy AI"] = "Noozy AI", ["Servidores"] = "Servers", ["Versões"] = "Versions", ["Contas"] = "Accounts",
        ["Configurações salvas"] = "Settings saved", ["Salvar configurações"] = "Save settings",
        ["Preferências da aplicação e do mecanismo de FastFlags."] = "Application and FastFlags preferences.",
        ["Troque entre português e inglês sem reiniciar o aplicativo."] = "Switch between Portuguese and English without restarting the app.",
        ["Escolha uma leitura confortável ou um workspace mais compacto."] = "Choose comfortable reading or a more compact workspace.",
        ["Defina qual área será aberta ao iniciar o Rikeoware."] = "Choose which area opens when Rikeoware starts.",
        ["Use uma aurora discreta ou uma imagem local com opacidade controlada."] = "Use a subtle aurora or a local image with controlled opacity.",
        ["Use uma aurora, imagem estática ou wallpaper animado local com opacidade controlada."] = "Use an aurora, static image, or local animated wallpaper with controlled opacity.",
        ["Cria uma entrada somente para o usuário atual no Windows."] = "Creates an entry for the current Windows user only.",
        ["Revise rapidamente os recursos principais do Rikeoware quando quiser."] = "Review the main Rikeoware features whenever you want.",
        ["Verifique Roblox, FastFlags, memória, backups e integrações em um clique."] = "Check Roblox, FastFlags, memory, backups, and integrations in one click.",
        ["Consulte aplicações, limpezas e restaurações feitas no Rikeoware."] = "Review applications, cleanups, and restores made in Rikeoware.",
        ["Procure novas versões e veja o changelog publicado no GitHub."] = "Look for new versions and view the changelog published on GitHub.",
        ["Restaure o backup criado antes da aplicação mais recente de FastFlags."] = "Restore the backup created before the latest FastFlags application.",
        ["Leve tema, idioma, layout e preferências para outro computador."] = "Carry your theme, language, layout, and preferences to another computer.",
        ["O watchdog verifica o Roblox em segundo plano e reaplica as flags ativas."] = "The watchdog checks Roblox in the background and reapplies active flags.",
        ["Inclui as flags de telemetria ao salvar as configurações."] = "Includes telemetry flags when saving settings.",
        ["Guarda uma cópia do ClientAppSettings.json antes de substituir as flags."] = "Keeps a copy of ClientAppSettings.json before replacing flags.",
        ["Desativa a injeção em memória e o DF-Lock; aplica apenas o arquivo oficial do Roblox."] = "Disables memory injection and DF-Lock; only the official Roblox file is applied.",
        ["Exibe o estado da versão compatível do Roblox no Dashboard."] = "Shows the compatible Roblox version status on the Dashboard.",
        ["Mantém os comandos mais usados visíveis na página inicial."] = "Keeps the most-used commands visible on the home page.",
        ["Exibe o feed de eventos da sessão no Dashboard."] = "Shows the session event feed on the Dashboard.",
        ["Desativa transições decorativas para uma interface mais direta."] = "Disables decorative transitions for a more direct interface.",
        ["Exibe confirmações animadas após salvar, aplicar ou importar."] = "Shows animated confirmations after saving, applying, or importing.",
        ["APARÊNCIA"] = "APPEARANCE", ["Tema da aplicação"] = "App theme", ["Escolha o modo escuro, claro ou acompanhe o Windows."] = "Choose dark, light, or follow Windows.",
        ["Cor de destaque"] = "Accent color", ["Personaliza botões, seleção e indicadores sem alterar a lógica."] = "Personalize buttons, selection, and indicators without changing behavior.",
        ["GERAL"] = "GENERAL", ["Aplicar ao iniciar"] = "Apply on startup", ["Grava FastFlags ativos quando o Rikeoware abre."] = "Writes active FastFlags when Rikeoware starts.",
        ["Minimizar para a bandeja"] = "Minimize to tray", ["Mantém serviços de plano de fundo ativos quando a janela é fechada."] = "Keeps background services running when the window is closed.",
        ["Iniciar com o Windows"] = "Start with Windows", ["AJUDA"] = "HELP", ["ROBLOX E FASTFLAGS"] = "ROBLOX & FASTFLAGS",
        ["Reproduzir tutorial"] = "Replay tutorial", ["Executar diagnóstico"] = "Run diagnostics", ["Ver histórico"] = "View history", ["Verificar agora"] = "Check now", ["Restaurar backup"] = "Restore backup",
        ["Reforçar FastFlags ativos"] = "Enforce active FastFlags", ["Bloquear telemetria por FastFlags"] = "Block telemetry with FastFlags", ["Backup automático antes de aplicar"] = "Automatic backup before applying", ["Modo seguro (somente JSON)"] = "Safe mode (JSON only)",
        ["Tema"] = "Theme", ["Sistema"] = "System", ["Escuro"] = "Dark", ["Claro"] = "Light",
        ["Azul"] = "Blue", ["Roxo"] = "Purple", ["Verde"] = "Green", ["Idioma da interface"] = "Interface language", ["Português (Brasil)"] = "Portuguese (Brazil)", ["Inglês (Estados Unidos)"] = "English (United States)",
        ["Densidade da interface"] = "Interface density", ["Confortável"] = "Comfortable", ["Compacta"] = "Compact", ["Página inicial"] = "Startup page", ["Última página"] = "Last page",
        ["Plano de fundo"] = "Background", ["Nenhum"] = "None", ["Aurora sutil"] = "Subtle aurora", ["Imagem personalizada"] = "Custom image", ["Wallpaper animado"] = "Animated wallpaper", ["Escolher imagem"] = "Choose image", ["Escolher arquivo"] = "Choose file", ["Remover imagem"] = "Remove image", ["Remover"] = "Remove",
        ["Mostrar Deployment Sync"] = "Show Deployment Sync", ["Mostrar ações rápidas"] = "Show quick actions", ["Mostrar atividade recente"] = "Show recent activity", ["Reduzir animações"] = "Reduce animations", ["Mostrar feedbacks visuais"] = "Show visual feedback",
        ["Importar perfil"] = "Import profile", ["Exportar perfil"] = "Export profile", ["Perfil de personalização importado."] = "Customization profile imported.", ["Perfil exportado com sucesso."] = "Profile exported successfully.",
        ["AÇÕES RÁPIDAS"] = "QUICK ACTIONS", ["ATIVIDADE RECENTE"] = "RECENT ACTIVITY", ["DEPLOYMENT SYNC"] = "DEPLOYMENT SYNC", ["VISÃO GERAL DA SESSÃO"] = "SESSION OVERVIEW",
        ["Controle rápido para o cliente, FastFlags e sessão atual."] = "Quick control for the client, FastFlags, and the current session.", ["LOCAL WORKSPACE"] = "LOCAL WORKSPACE", ["Cliente em execução"] = "Client running", ["Aguardando processo"] = "Waiting for process", ["Nenhum lugar ativo"] = "No active place", ["Nenhuma região disponível"] = "No region available", ["Watchdog ativo"] = "Watchdog active", ["Watchdog desativado"] = "Watchdog disabled", ["Versão compatível instalada e pronta."] = "Compatible version installed and ready.", ["Comandos usados com mais frequência"] = "Most-used commands", ["CTRL  ·  WORKSPACE"] = "CTRL  ·  WORKSPACE", ["CTRL · WORKSPACE"] = "CTRL · WORKSPACE",
        ["Aplicar FastFlags"] = "Apply FastFlags", ["Salvar alterações"] = "Save changes", ["Kill switch"] = "Kill switch", ["Eventos do Rikeoware nesta sessão"] = "Rikeoware events in this session",
        ["Versão compatível do Roblox"] = "Compatible Roblox version", ["Sincronizar versão"] = "Sync version", ["Instalada"] = "Installed", ["Suportada"] = "Supported", ["JOGO"] = "GAME", ["SERVIDOR"] = "SERVER", ["FASTFLAGS ATIVAS"] = "ACTIVE FASTFLAGS", ["LIVE"] = "LIVE",
        ["Nova FastFlag"] = "New FastFlag", ["NOVA FASTFLAG"] = "NEW FASTFLAG", ["Adicionar"] = "Add", ["Buscar FastFlags"] = "Search FastFlags", ["Selecionar tudo"] = "Select all", ["Remover selecionado"] = "Remove selected", ["Excluir tudo"] = "Delete all"
        , ["Serviços opcionais que usam dados locais e conexões explícitas."] = "Optional services using local data and explicit connections.", ["Detecção de região do servidor"] = "Server region detection", ["Múltiplas instâncias"] = "Multiple instances", ["Mostra o jogo atual e a duração da sessão via IPC local."] = "Shows the current game and session duration through local IPC.", ["Resolve cidade e país aproximados pelo endereço presente nos logs."] = "Resolves the approximate city and country from the address in logs.", ["Mantém a preferência compatível. A disponibilidade depende da versão atual do Roblox."] = "Keeps the compatible preference. Availability depends on the current Roblox version.", ["Discord da comunidade"] = "Community Discord", ["Entrar no servidor atual"] = "Join current server", ["DISCORD RICH PRESENCE"] = "DISCORD RICH PRESENCE", ["Personalize cada linha e veja uma prévia antes de salvar. Use {game}, {placeId} e {jobId} nos textos e URLs."] = "Customize each line and preview it before saving. Use {game}, {placeId}, and {jobId} in text and URLs.", ["Linha principal"] = "Main line", ["Linha de estado"] = "State line", ["Botão 1 · texto"] = "Button 1 · label", ["Botão 1 · URL (vazio = entrar no jogo)"] = "Button 1 · URL (empty = join game)", ["Botão 2 · texto"] = "Button 2 · label", ["Botão 2 · URL"] = "Button 2 · URL", ["Restaurar padrões"] = "Restore defaults", ["As alterações entram no RPC após salvar."] = "Changes are applied to RPC after saving.", ["PREVIEW DO DISCORD"] = "DISCORD PREVIEW",
        ["Aplicar preset selecionado"] = "Apply selected preset", ["PESSOAL"] = "PERSONAL", ["DETALHES"] = "DETAILS", ["Selecione um preset"] = "Select a preset", ["Os FastFlags do preset podem ser ajustados depois na aba FastFlags."] = "Preset FastFlags can be adjusted later in the FastFlags tab.", ["Editar preset selecionado"] = "Edit selected preset", ["CRIAR PRESET"] = "CREATE PRESET", ["Salve as FastFlags ativas como um perfil reutilizável."] = "Save active FastFlags as a reusable profile.", ["Nome"] = "Name", ["Descrição (opcional)"] = "Description (optional)", ["Salvar preset das flags atuais"] = "Save preset from current flags", ["Excluir preset pessoal"] = "Delete personal preset", ["Apenas as flags marcadas como ativas serão incluídas."] = "Only flags marked as active will be included.",
        ["Customizações locais e reversíveis. Um backup é criado antes de qualquer alteração."] = "Local and reversible customizations. A backup is created before every change.", ["Otimizador de texturas do terreno"] = "Terrain texture optimizer", ["Reduz a carga visual; requer reinicializar o Roblox."] = "Reduces visual load; Roblox must be restarted.", ["Cursor Shift Lock"] = "Shift Lock cursor", ["Substitui o cursor por uma imagem PNG; o original pode ser restaurado."] = "Replaces the cursor with a PNG image; the original can be restored.", ["Fonte personalizada"] = "Custom font", ["Aplica uma fonte TTF ou OTF; os arquivos originais são preservados."] = "Applies a TTF or OTF font; original files are preserved.", ["Escolher PNG"] = "Choose PNG", ["Escolher fonte"] = "Choose font", ["Restaurar"] = "Restore", ["Liberar"] = "Unlock", ["Atualiza FramerateCap e protege a configuração contra reversão."] = "Updates FramerateCap and protects the setting from reverting.",
        ["Eventos da sessão atual"] = "Current session events", ["Limpar sessão"] = "Clear session", ["Copiar logs"] = "Copy logs", ["Importar FastFlags"] = "Import FastFlags", ["IMPORTAR FASTFLAGS"] = "IMPORT FASTFLAGS", ["Cole um objeto ou uma lista JSON, ou carregue um arquivo salvo."] = "Paste a JSON object or list, or load a saved file.", ["Selecionar arquivo JSON"] = "Choose JSON file", ["Cancelar"] = "Cancel", ["Importar JSON"] = "Import JSON",
        ["Use um bind principal para alternar valores e outro para desativar a flag."] = "Use a primary bind to cycle values and another to disable the flag.", ["Bind principal"] = "Primary bind", ["Bind para desativar"] = "Disable bind", ["Estados do ciclo (opcional)"] = "Cycle states (optional)", ["Separe os valores por vírgula. Sem ciclo, flags Bool usam true ↔ false."] = "Separate values with commas. Without a cycle, Bool flags use true ↔ false.", ["Pulso automático ao pressionar"] = "Automatic pulse on press", ["Intervalo do pulso (ms)"] = "Pulse interval (ms)", ["O pulso percorre os estados uma vez. Em Bool vazio: true → false → true. O intervalo mínimo é 1 ms; em memória, valores menores que 3 ms usam uma janela curta de entrega para não perder o estado intermediário."] = "The pulse runs through the states once. For an empty Bool cycle: true → false → true. The minimum is 1 ms; in memory mode, values below 3 ms use a short delivery window so the intermediate state is not lost.", ["Salvar atalho"] = "Save shortcut", ["Configurar atalho"] = "Configure shortcut"
    };

    // Newer screens are kept here as a small additive catalog so older saved layouts
    // and the original shell catalog remain backwards compatible.
    private static readonly Dictionary<string, string> EnglishExtra = new(StringComparer.OrdinalIgnoreCase)
    {
        ["IDIOMA"] = "LANGUAGE", ["PERSONALIZAÇÃO"] = "CUSTOMIZATION", ["EXPERIÊNCIA"] = "EXPERIENCE", ["ROBLOX E FASTFLAGS"] = "ROBLOX & FASTFLAGS", ["SUPORTE E MANUTENÇÃO"] = "SUPPORT & MAINTENANCE", ["CONFIGURAÇÕES LOCAIS"] = "LOCAL SETTINGS",
        ["A aparência do Rikeoware, idioma e página inicial."] = "The Rikeoware appearance, language, and startup page.", ["Cores personalizadas"] = "Custom colors", ["Destaque"] = "Accent", ["Texto"] = "Text", ["Texto suave"] = "Muted text", ["Padrões"] = "Defaults", ["Abrir painel de cores"] = "Open color panel", ["Use hexadecimal (#RRGGBB). No tema escuro, prefira textos claros para manter o contraste."] = "Use hexadecimal (#RRGGBB). On dark themes, prefer light text to keep contrast.",
        ["Restaurar layout"] = "Restore layout", ["Restaurar layout da janela"] = "Restore window layout", ["Qualidade do wallpaper"] = "Wallpaper quality", ["Ajuste a carga visual do wallpaper animado sem alterar o arquivo original."] = "Adjust animated wallpaper load without changing the original file.", ["Alta"] = "High", ["Média"] = "Medium", ["Baixa"] = "Low", ["Automática"] = "Automatic",
        ["Ícone do Roblox na taskbar"] = "Roblox taskbar icon", ["Altere o ícone da janela do Roblox para o padrão, o jogo atual ou uma imagem personalizada."] = "Change the Roblox window icon to the default, current game, or a custom image.", ["Jogo atual"] = "Current game", ["Personalizado"] = "Custom", ["Escolher"] = "Choose", ["Limpar"] = "Clear", ["O ícone é aplicado à janela do Roblox enquanto ele estiver aberto; o Rikeoware mantém o próprio ícone."] = "The icon is applied to the Roblox window while it is open; Rikeoware keeps its own icon.",
        ["Aplicar perfil por jogo automaticamente"] = "Apply game profile automatically", ["Ao reconhecer uma experiência, carrega o perfil salvo uma vez por sessão."] = "When an experience is detected, load its saved profile once per session.", ["Permitir múltiplas instâncias"] = "Allow multiple instances", ["Permite abrir e jogar com múltiplas contas do Roblox ao mesmo tempo neste computador."] = "Allows multiple Roblox accounts to be opened and played at the same time on this computer.", ["Gerenciador de contas"] = "Account manager", ["Abrir gerenciador"] = "Open manager", ["Vincule perfis isolados do navegador e abra cada conta sem encerrar as sessões atuais."] = "Link isolated browser profiles and open each account without closing current sessions.",
        ["Animações da interface"] = "Interface animations", ["Escolha se as transições devem ser desligadas, suaves ou mais expressivas."] = "Choose whether transitions are off, smooth, or more expressive.", ["Desligadas"] = "Off", ["Suaves"] = "Smooth", ["Expressivas"] = "Expressive", ["Velocidade das animações"] = "Animation speed", ["Ajuste a duração das transições entre 50% e 200% quando elas estiverem ativadas."] = "Adjust transition duration from 50% to 200% when enabled.", ["Mostrar feedbacks visuais"] = "Show visual feedback", ["Exibe confirmações animadas após salvar, aplicar ou importar."] = "Shows animated confirmations after saving, applying, or importing.",
        ["Modo concentração durante o Roblox"] = "Focus mode while Roblox is running", ["Pausa toasts e avisos de atualização enquanto você estiver jogando."] = "Pauses toasts and update notices while you are playing.", ["Modo streaming"] = "Streaming mode", ["Mascara IDs, IPs e logs visíveis, reduz animações e limita tarefas em segundo plano."] = "Masks visible IDs, IPs, and logs, reduces animations, and limits background tasks.",
        ["COMECE PELO BÁSICO"] = "START WITH THE BASICS", ["Atividade e aparência"] = "Activity and appearance", ["Monte a aparência da atividade sem precisar conhecer a configuração do Discord."] = "Build the activity appearance without knowing Discord configuration.", ["O que o Discord deve mostrar"] = "What Discord should show", ["Atualizar a cada"] = "Update every", ["Jogando"] = "Playing", ["Transmitindo"] = "Streaming", ["Ouvindo"] = "Listening", ["Assistindo"] = "Watching", ["Competindo"] = "Competing", ["Dados da conta"] = "Account data", ["Dados do servidor"] = "Server data", ["Mostrar tempo da sessão"] = "Show session time", ["Imagem principal"] = "Main image", ["Logo do jogo atual"] = "Current game logo", ["Logo do Rikeoware"] = "Rikeoware logo", ["Asset do Developer Portal"] = "Developer Portal asset", ["URL personalizada"] = "Custom URL", ["Texto ao passar o mouse"] = "Hover text", ["Ícone pequeno (canto)"] = "Small icon (corner)", ["Avatar da conta Roblox"] = "Roblox account avatar", ["Nenhuma"] = "None", ["Usa o avatar da conta selecionada automaticamente."] = "Automatically uses the selected account avatar.", ["Textos e botões"] = "Text and buttons", ["Use os exemplos abaixo ou deixe um campo vazio para ocultar aquela informação."] = "Use the examples below or leave a field empty to hide that information.", ["Exemplo com dados fictícios. Salve para aplicar no seu perfil."] = "Example with fictional data. Save to apply it to your profile.", ["Discord Rikeoware"] = "Rikeoware Discord", ["Rikeoware • Jogando agora"] = "Rikeoware · Playing now", ["Testar agora"] = "Test now",
        ["Perfil compartilhável"] = "Shareable profile", ["Exporte tema, preferências e FastFlags sem caminhos ou dados locais do computador."] = "Export theme, preferences, and FastFlags without local paths or computer data.", ["Gerar perfil"] = "Generate profile", ["Tutorial de boas-vindas"] = "Welcome tutorial", ["Ver sessões"] = "View sessions", ["Verificar atualizações"] = "Check for updates", ["Histórico de alterações"] = "Change history", ["Limpeza e armazenamento"] = "Cleanup and storage", ["Ferramentas para entender, recuperar e compartilhar sua configuração."] = "Tools to understand, recover, and share your configuration.",
        ["Espanhol (Espanha)"] = "Spanish (Spain)", ["Troque entre português, inglês e espanhol sem reiniciar o aplicativo."] = "Switch between Portuguese, English, and Spanish without restarting the app.",
        ["Sessão Roblox ativa"] = "Active Roblox session", ["Sessão ativa"] = "Active session", ["Lugar"] = "Place", ["Nenhum jogo ativo"] = "No active game", ["IP oculto"] = "IP hidden", ["Offline"] = "Offline", ["indisponível"] = "unavailable", ["não encontrada"] = "not found", ["Não foi possível consultar a versão suportada agora."] = "Unable to check the supported version right now.", ["Recolher navegação"] = "Collapse navigation", ["Expandir navegação"] = "Expand navigation", ["Baixando manifesto de pacotes…"] = "Downloading package manifest…", ["Baixando"] = "Downloading", ["pacotes"] = "packages", ["Extraindo"] = "Extracting", ["Sincronização concluída."] = "Synchronization complete.", ["Sincronizando versão compatível…"] = "Synchronizing compatible version…", ["Sincronização cancelada."] = "Synchronization canceled.", ["Falha ao sincronizar a versão compatível."] = "Failed to synchronize the compatible version.", ["A logo do jogo atual será usada automaticamente."] = "The current game logo will be used automatically.", ["Abrir limpeza"] = "Open cleanup", ["Analise e remova logs, cache temporário e backups antigos com segurança."] = "Review and safely remove logs, temporary cache, and old backups.", ["Aplicação, segurança e monitoramento das alterações no cliente."] = "Application, security, and monitoring of client changes.", ["Asset key ou URL personalizada"] = "Asset key or custom URL", ["Central de sessões"] = "Session center", ["Comportamento do aplicativo, inicialização e Dashboard."] = "App behavior, startup, and Dashboard.", ["Desfazer última aplicação"] = "Undo last application", ["Diagnóstico do sistema"] = "System diagnostics", ["Entrar no jogo"] = "Join game", ["Escolha o idioma da interface."] = "Choose the interface language.", ["Escolha o tipo de atividade e personalize as duas linhas principais. As opções de imagem mostram campos extras somente quando são necessárias."] = "Choose the activity type and customize the two main lines. Image options show extra fields only when needed.", ["Fish an Anime RNG"] = "Fish an Anime RNG", ["Indigo"] = "Indigo", ["Lembrar posição e tamanho da janela"] = "Remember window position and size", ["Logo do jogo atual · Avatar da conta"] = "Current game logo · Account avatar", ["Personalize a experiência sem perder o controle das configurações importantes."] = "Personalize your experience without losing control of important settings.", ["Reabre o Rikeoware no mesmo monitor e layout da última sessão."] = "Reopens Rikeoware on the same monitor with the last layout.", ["Roblox Performance Suite"] = "Roblox Performance Suite", ["Rose"] = "Rose", ["Veja duração, jogo e servidor das últimas sessões do Roblox."] = "View duration, game, and server for recent Roblox sessions.", ["Volta ao tamanho padrão e centraliza a janela na próxima abertura."] = "Returns to the default size and centers the window next time it opens."
    };

    private static readonly Dictionary<string, string> Spanish = new(StringComparer.OrdinalIgnoreCase)
    {
        ["VISÃO GERAL"] = "VISTA GENERAL", ["JOGAR"] = "JUGAR", ["CONFIGURAR"] = "CONFIGURAR", ["FERRAMENTAS"] = "HERRAMIENTAS", ["SISTEMA"] = "SISTEMA", ["SEUS JOGOS"] = "TUS JUEGOS", ["Inicie com 1 clique sem abrir o navegador"] = "Inicia con 1 clic sin abrir el navegador.", ["+ Adicionar Jogo"] = "+ Añadir juego", ["LINK OU PLACE ID"] = "ENLACE O ID DEL PLACE", ["Salvar jogo"] = "Guardar juego", ["Jogar"] = "Jugar", ["Jogar com Conta Principal"] = "Jugar con la cuenta principal", ["Jogar com outra conta..."] = "Jugar con otra cuenta...", ["Remover dos favoritos"] = "Quitar de favoritos", ["Nenhum jogo salvo"] = "No hay juegos guardados", ["Adicione seus jogos favoritos para iniciar pelo Dashboard."] = "Añade tus juegos favoritos para iniciarlos desde el Dashboard.", ["Conta padrão"] = "Cuenta predeterminada", ["Conta protegida"] = "Cuenta protegida", ["Nenhuma conta cadastrada"] = "No hay cuentas registradas",
        ["Priorizar servidores brasileiros (< 85 ms) após duas falhas"] = "Priorizar servidores brasileños (< 85 ms) después de dos fallos", ["Limite de ping do Auto-Hop"] = "Límite de ping del Auto-Hop", ["ms · somente servidores livres"] = "ms · solo servidores libres", ["Integrações"] = "Integraciones", ["Configurações"] = "Configuración", ["Pronto"] = "Listo", ["Roblox em execução"] = "Roblox en ejecución", ["Roblox não detectado"] = "Roblox no detectado", ["Verificando Roblox…"] = "Comprobando Roblox…", ["Dashboard"] = "Dashboard", ["FastFlags"] = "FastFlags", ["Presets"] = "Presets", ["Tweaks"] = "Ajustes", ["Logs"] = "Registros", ["Noozy AI"] = "Noozy AI", ["Servidores"] = "Servidores", ["Versões"] = "Versiones", ["Contas"] = "Cuentas", ["Configurações salvas"] = "Configuración guardada", ["Salvar configurações"] = "Guardar configuración", ["Preferências da aplicação e do mecanismo de FastFlags."] = "Preferencias de la aplicación y del motor de FastFlags.", ["Escolha uma leitura confortável ou um workspace mais compacto."] = "Elige una lectura cómoda o un espacio de trabajo más compacto.", ["Defina qual área será aberta ao iniciar o Rikeoware."] = "Elige qué área se abrirá al iniciar Rikeoware.", ["Revise rapidamente os recursos principais do Rikeoware quando quiser."] = "Repasa las funciones principales de Rikeoware cuando quieras.", ["Verifique Roblox, FastFlags, memória, backups e integrações em um clique."] = "Comprueba Roblox, FastFlags, memoria, copias de seguridad e integraciones con un clic.", ["Consulte aplicações, limpezas e restaurações feitas no Rikeoware."] = "Consulta las aplicaciones, limpiezas y restauraciones realizadas en Rikeoware.", ["Procure novas versões e veja o changelog publicado no GitHub."] = "Busca nuevas versiones y consulta el registro de cambios publicado en GitHub.", ["Restaure o backup criado antes da aplicação mais recente de FastFlags."] = "Restaura la copia creada antes de la última aplicación de FastFlags.", ["O watchdog verifica o Roblox em segundo plano e reaplica as flags ativas."] = "El watchdog comprueba Roblox en segundo plano y reaplica las flags activas.", ["Inclui as flags de telemetria ao salvar as configurações."] = "Incluye las flags de telemetría al guardar la configuración.", ["Guarda uma cópia do ClientAppSettings.json antes de substituir as flags."] = "Guarda una copia de ClientAppSettings.json antes de reemplazar las flags.", ["Desativa a injeção em memória e o DF-Lock; aplica apenas o arquivo oficial do Roblox."] = "Desactiva la inyección en memoria y DF-Lock; solo aplica el archivo oficial de Roblox.", ["Exibe o estado da versão compatível do Roblox no Dashboard."] = "Muestra el estado de la versión compatible de Roblox en el Dashboard.", ["Mantém os comandos mais usados visíveis na página inicial."] = "Mantiene los comandos más usados visibles en la página principal.", ["Exibe o feed de eventos da sessão no Dashboard."] = "Muestra el registro de eventos de la sesión en el Dashboard.", ["Desativa transições decorativas para uma interface mais direta."] = "Desactiva las transiciones decorativas para una interfaz más directa.", ["Exibe confirmações animadas após salvar, aplicar ou importar."] = "Muestra confirmaciones animadas después de guardar, aplicar o importar.",
        ["APARÊNCIA"] = "APARIENCIA", ["Tema da aplicação"] = "Tema de la aplicación", ["Escolha o modo escuro, claro ou acompanhe o Windows."] = "Elige el modo oscuro, claro o el de Windows.", ["Cor de destaque"] = "Color de acento", ["Personaliza botões, seleção e indicadores sem alterar a lógica."] = "Personaliza botones, selección e indicadores sin cambiar el funcionamiento.", ["GERAL"] = "GENERAL", ["Aplicar ao iniciar"] = "Aplicar al iniciar", ["Grava FastFlags ativos quando o Rikeoware abre."] = "Guarda las FastFlags activas cuando se inicia Rikeoware.", ["Minimizar para a bandeja"] = "Minimizar a la bandeja", ["Mantém serviços de plano de fundo ativos quando a janela é fechada."] = "Mantiene los servicios en segundo plano cuando se cierra la ventana.", ["Iniciar com o Windows"] = "Iniciar con Windows", ["AJUDA"] = "AYUDA", ["ROBLOX E FASTFLAGS"] = "ROBLOX Y FASTFLAGS", ["Reproduzir tutorial"] = "Reproducir tutorial", ["Executar diagnóstico"] = "Ejecutar diagnóstico", ["Ver histórico"] = "Ver historial", ["Verificar agora"] = "Comprobar ahora", ["Restaurar backup"] = "Restaurar copia", ["Reforçar FastFlags ativos"] = "Reforzar FastFlags activas", ["Bloquear telemetria por FastFlags"] = "Bloquear telemetría mediante FastFlags", ["Backup automático antes de aplicar"] = "Copia automática antes de aplicar", ["Modo seguro (somente JSON)"] = "Modo seguro (solo JSON)", ["Tema"] = "Tema", ["Sistema"] = "Sistema", ["Escuro"] = "Oscuro", ["Claro"] = "Claro", ["Azul"] = "Azul", ["Roxo"] = "Morado", ["Verde"] = "Verde", ["Idioma da interface"] = "Idioma de la interfaz", ["Português (Brasil)"] = "Portugués (Brasil)", ["Inglês (Estados Unidos)"] = "Inglés (Estados Unidos)", ["Densidade da interface"] = "Densidad de la interfaz", ["Confortável"] = "Cómoda", ["Compacta"] = "Compacta", ["Página inicial"] = "Página de inicio", ["Última página"] = "Última página", ["Plano de fundo"] = "Fondo", ["Nenhum"] = "Ninguno", ["Aurora sutil"] = "Aurora sutil", ["Imagem personalizada"] = "Imagen personalizada", ["Wallpaper animado"] = "Fondo animado", ["Escolher imagem"] = "Elegir imagen", ["Escolher arquivo"] = "Elegir archivo", ["Remover imagem"] = "Quitar imagen", ["Remover"] = "Quitar", ["Mostrar Deployment Sync"] = "Mostrar Deployment Sync", ["Mostrar ações rápidas"] = "Mostrar acciones rápidas", ["Mostrar atividade recente"] = "Mostrar actividad reciente", ["Reduzir animações"] = "Reducir animaciones", ["Mostrar feedbacks visuais"] = "Mostrar feedback visual", ["Importar perfil"] = "Importar perfil", ["Exportar perfil"] = "Exportar perfil", ["Perfil de personalização importado."] = "Perfil de personalización importado.", ["Perfil exportado com sucesso."] = "Perfil exportado correctamente.",
        ["AÇÕES RÁPIDAS"] = "ACCIONES RÁPIDAS", ["ATIVIDADE RECENTE"] = "ACTIVIDAD RECIENTE", ["DEPLOYMENT SYNC"] = "DEPLOYMENT SYNC", ["VISÃO GERAL DA SESSÃO"] = "RESUMEN DE LA SESIÓN", ["Controle rápido para o cliente, FastFlags e sessão atual."] = "Control rápido del cliente, FastFlags y sesión actual.", ["LOCAL WORKSPACE"] = "ESPACIO DE TRABAJO LOCAL", ["Cliente em execução"] = "Cliente en ejecución", ["Aguardando processo"] = "Esperando proceso", ["Nenhum lugar ativo"] = "Ningún lugar activo", ["Nenhuma região disponível"] = "Ninguna región disponible", ["Watchdog ativo"] = "Watchdog activo", ["Watchdog desativado"] = "Watchdog desactivado", ["Versão compatível instalada e pronta."] = "Versión compatible instalada y lista.", ["Comandos usados com mais frequência"] = "Comandos más usados", ["Aplicar FastFlags"] = "Aplicar FastFlags", ["Salvar alterações"] = "Guardar cambios", ["Kill switch"] = "Interruptor de emergencia", ["Eventos do Rikeoware nesta sessão"] = "Eventos de Rikeoware en esta sesión", ["Versão compatível do Roblox"] = "Versión compatible de Roblox", ["Sincronizar versão"] = "Sincronizar versión", ["Instalada"] = "Instalada", ["Suportada"] = "Compatible", ["JOGO"] = "JUEGO", ["SERVIDOR"] = "SERVIDOR", ["FASTFLAGS ATIVAS"] = "FASTFLAGS ACTIVAS", ["LIVE"] = "EN VIVO", ["Nova FastFlag"] = "Nueva FastFlag", ["NOVA FASTFLAG"] = "NUEVA FASTFLAG", ["Adicionar"] = "Añadir", ["Buscar FastFlags"] = "Buscar FastFlags", ["Selecionar tudo"] = "Seleccionar todo", ["Remover selecionado"] = "Quitar seleccionados", ["Excluir tudo"] = "Eliminar todo",
        ["Serviços opcionais que usam dados locais e conexões explícitas."] = "Servicios opcionales que usan datos locales y conexiones explícitas.", ["Detecção de região do servidor"] = "Detección de región del servidor", ["Múltiplas instâncias"] = "Múltiples instancias", ["Mostra o jogo atual e a duração da sessão via IPC local."] = "Muestra el juego actual y la duración de la sesión mediante IPC local.", ["Resolve cidade e país aproximados pelo endereço presente nos logs."] = "Resuelve la ciudad y el país aproximados a partir de la dirección de los registros.", ["Mantém a preferência compatível. A disponibilidade depende da versão atual do Roblox."] = "Mantiene la preferencia compatible. La disponibilidad depende de la versión actual de Roblox.", ["Discord da comunidade"] = "Discord de la comunidad", ["Entrar no servidor atual"] = "Entrar al servidor actual", ["DISCORD RICH PRESENCE"] = "DISCORD RICH PRESENCE", ["Personalize cada linha e veja uma prévia antes de salvar. Use {game}, {placeId} e {jobId} nos textos e URLs."] = "Personaliza cada línea y previsualízala antes de guardar. Usa {game}, {placeId} y {jobId} en textos y URLs.", ["Linha principal"] = "Línea principal", ["Linha de estado"] = "Línea de estado", ["Botão 1 · texto"] = "Botón 1 · texto", ["Botão 1 · URL (vazio = entrar no jogo)"] = "Botón 1 · URL (vacío = entrar al juego)", ["Botão 2 · texto"] = "Botón 2 · texto", ["Botão 2 · URL"] = "Botón 2 · URL", ["Restaurar padrões"] = "Restaurar valores predeterminados", ["As alterações entram no RPC após salvar."] = "Los cambios se aplican al RPC después de guardar.", ["PREVIEW DO DISCORD"] = "VISTA PREVIA DE DISCORD",
        ["IDIOMA"] = "IDIOMA", ["PERSONALIZAÇÃO"] = "PERSONALIZACIÓN", ["EXPERIÊNCIA"] = "EXPERIENCIA", ["SUPORTE E MANUTENÇÃO"] = "SOPORTE Y MANTENIMIENTO", ["CONFIGURAÇÕES LOCAIS"] = "CONFIGURACIÓN LOCAL", ["A aparência do Rikeoware, idioma e página inicial."] = "La apariencia, el idioma y la página de inicio de Rikeoware.", ["Cores personalizadas"] = "Colores personalizados", ["Destaque"] = "Acento", ["Texto"] = "Texto", ["Texto suave"] = "Texto atenuado", ["Padrões"] = "Predeterminados", ["Abrir painel de cores"] = "Abrir panel de colores", ["Use hexadecimal (#RRGGBB). No tema escuro, prefira textos claros para manter o contraste."] = "Usa hexadecimal (#RRGGBB). En temas oscuros, prefiere textos claros para mantener el contraste.", ["Restaurar layout"] = "Restaurar diseño", ["Restaurar layout da janela"] = "Restaurar diseño de ventana", ["Qualidade do wallpaper"] = "Calidad del fondo animado", ["Ajuste a carga visual do wallpaper animado sem alterar o arquivo original."] = "Ajusta la carga visual del fondo animado sin cambiar el archivo original.", ["Alta"] = "Alta", ["Média"] = "Media", ["Baixa"] = "Baja", ["Automática"] = "Automática", ["Ícone do Roblox na taskbar"] = "Icono de Roblox en la barra de tareas", ["Altere o ícone da janela do Roblox para o padrão, o jogo atual ou uma imagem personalizada."] = "Cambia el icono de la ventana de Roblox por el predeterminado, el juego actual o una imagen personalizada.", ["Jogo atual"] = "Juego actual", ["Personalizado"] = "Personalizado", ["Escolher"] = "Elegir", ["Limpar"] = "Limpiar", ["O ícone é aplicado à janela do Roblox enquanto ele estiver aberto; o Rikeoware mantém o próprio ícone."] = "El icono se aplica a la ventana de Roblox mientras está abierta; Rikeoware conserva su propio icono.", ["Aplicar perfil por jogo automaticamente"] = "Aplicar perfil por juego automáticamente", ["Ao reconhecer uma experiência, carrega o perfil salvo uma vez por sessão."] = "Al reconocer una experiencia, carga el perfil guardado una vez por sesión.", ["Permitir múltiplas instâncias"] = "Permitir varias instancias", ["Permite abrir e jogar com múltiplas contas do Roblox ao mesmo tempo neste computador."] = "Permite abrir y jugar con varias cuentas de Roblox al mismo tiempo en este equipo.", ["Gerenciador de contas"] = "Administrador de cuentas", ["Abrir gerenciador"] = "Abrir administrador", ["Vincule perfis isolados do navegador e abra cada conta sem encerrar as sessões atuais."] = "Vincula perfiles aislados del navegador y abre cada cuenta sin cerrar las sesiones actuales.", ["Animações da interface"] = "Animaciones de la interfaz", ["Escolha se as transições devem ser desligadas, suaves ou mais expressivas."] = "Elige si las transiciones deben estar desactivadas, ser suaves o más expresivas.", ["Desligadas"] = "Desactivadas", ["Suaves"] = "Suaves", ["Expressivas"] = "Expresivas", ["Velocidade das animações"] = "Velocidad de las animaciones", ["Ajuste a duração das transições entre 50% e 200% quando elas estiverem ativadas."] = "Ajusta la duración de las transiciones entre el 50% y el 200% cuando estén activadas.", ["Modo concentração durante o Roblox"] = "Modo concentración durante Roblox", ["Pausa toasts e avisos de atualização enquanto você estiver jogando."] = "Pausa los avisos y notificaciones mientras juegas.", ["Modo streaming"] = "Modo streaming", ["Mascara IDs, IPs e logs visíveis, reduz animações e limita tarefas em segundo plano."] = "Oculta IDs, IPs y registros visibles, reduce animaciones y limita tareas en segundo plano.", ["COMECE PELO BÁSICO"] = "EMPIEZA POR LO BÁSICO", ["Atividade e aparência"] = "Actividad y apariencia", ["Monte a aparência da atividade sem precisar conhecer a configuração do Discord."] = "Configura el aspecto de la actividad sin conocer la configuración de Discord.", ["O que o Discord deve mostrar"] = "Qué debe mostrar Discord", ["Atualizar a cada"] = "Actualizar cada", ["Jogando"] = "Jugando", ["Transmitindo"] = "Transmitiendo", ["Ouvindo"] = "Escuchando", ["Assistindo"] = "Viendo", ["Competindo"] = "Compitiendo", ["Dados da conta"] = "Datos de la cuenta", ["Dados do servidor"] = "Datos del servidor", ["Mostrar tempo da sessão"] = "Mostrar tiempo de sesión", ["Imagem principal"] = "Imagen principal", ["Logo do jogo atual"] = "Logo del juego actual", ["Logo do Rikeoware"] = "Logo de Rikeoware", ["Asset do Developer Portal"] = "Asset del Developer Portal", ["URL personalizada"] = "URL personalizada", ["Texto ao passar o mouse"] = "Texto al pasar el cursor", ["Ícone pequeno (canto)"] = "Icono pequeño (esquina)", ["Avatar da conta Roblox"] = "Avatar de la cuenta de Roblox", ["Nenhuma"] = "Ninguna", ["Usa o avatar da conta selecionada automaticamente."] = "Usa automáticamente el avatar de la cuenta seleccionada.", ["Textos e botões"] = "Textos y botones", ["Use os exemplos abaixo ou deixe um campo vazio para ocultar aquela informação."] = "Usa los ejemplos o deja un campo vacío para ocultar esa información.", ["Exemplo com dados fictícios. Salve para aplicar no seu perfil."] = "Ejemplo con datos ficticios. Guarda para aplicarlo a tu perfil.", ["Discord Rikeoware"] = "Discord de Rikeoware", ["Rikeoware • Jogando agora"] = "Rikeoware · Jugando ahora", ["Testar agora"] = "Probar ahora", ["Perfil compartilhável"] = "Perfil compartible", ["Exporte tema, preferências e FastFlags sem caminhos ou dados locais do computador."] = "Exporta el tema, las preferencias y las FastFlags sin rutas ni datos locales del equipo.", ["Gerar perfil"] = "Generar perfil", ["Tutorial de boas-vindas"] = "Tutorial de bienvenida", ["Ver sessões"] = "Ver sesiones", ["Verificar atualizações"] = "Buscar actualizaciones", ["Histórico de alterações"] = "Historial de cambios", ["Limpeza e armazenamento"] = "Limpieza y almacenamiento", ["Ferramentas para entender, recuperar e compartilhar sua configuração."] = "Herramientas para entender, recuperar y compartir tu configuración.", ["Espanhol (Espanha)"] = "Español (España)", ["Troque entre português, inglês e espanhol sem reiniciar o aplicativo."] = "Cambia entre portugués, inglés y español sin reiniciar la aplicación.", ["Sessão Roblox ativa"] = "Sesión activa de Roblox", ["Sessão ativa"] = "Sesión activa", ["Lugar"] = "Lugar", ["Nenhum jogo ativo"] = "Ningún juego activo", ["IP oculto"] = "IP oculta", ["Offline"] = "Sin conexión", ["indisponível"] = "no disponible", ["não encontrada"] = "no encontrada", ["Não foi possível consultar a versão suportada agora."] = "No se pudo consultar la versión compatible ahora.", ["Recolher navegação"] = "Contraer navegación", ["Expandir navegação"] = "Expandir navegación", ["Baixando manifesto de pacotes…"] = "Descargando el manifiesto de paquetes…", ["Baixando"] = "Descargando", ["pacotes"] = "paquetes", ["Extraindo"] = "Extrayendo", ["Sincronização concluída."] = "Sincronización completada.", ["Sincronizando versão compatível…"] = "Sincronizando la versión compatible…", ["Sincronização cancelada."] = "Sincronización cancelada.", ["Falha ao sincronizar a versão compatível."] = "No se pudo sincronizar la versión compatible."
    };

    private static readonly Dictionary<string, string> SpanishExtra = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A logo do jogo atual será usada automaticamente."] = "El logo del juego actual se usará automáticamente.", ["Abrir limpeza"] = "Abrir limpieza", ["Analise e remova logs, cache temporário e backups antigos com segurança."] = "Analiza y elimina de forma segura registros, caché temporal y copias antiguas.", ["Aplicação, segurança e monitoramento das alterações no cliente."] = "Aplicación, seguridad y supervisión de los cambios del cliente.", ["Asset key ou URL personalizada"] = "Clave de asset o URL personalizada", ["Central de sessões"] = "Centro de sesiones", ["Comportamento do aplicativo, inicialização e Dashboard."] = "Comportamiento de la aplicación, inicio y Dashboard.", ["Desfazer última aplicação"] = "Deshacer última aplicación", ["Diagnóstico do sistema"] = "Diagnóstico del sistema", ["Entrar no jogo"] = "Entrar al juego", ["Escolha o idioma da interface."] = "Elige el idioma de la interfaz.", ["Escolha o tipo de atividade e personalize as duas linhas principais. As opções de imagem mostram campos extras somente quando são necessárias."] = "Elige el tipo de actividad y personaliza las dos líneas principales. Las opciones de imagen muestran campos adicionales solo cuando son necesarios.", ["Fish an Anime RNG"] = "Fish an Anime RNG", ["Indigo"] = "Índigo", ["Lembrar posição e tamanho da janela"] = "Recordar posición y tamaño de la ventana", ["Logo do jogo atual · Avatar da conta"] = "Logo del juego actual · Avatar de la cuenta", ["Personalize a experiência sem perder o controle das configurações importantes."] = "Personaliza la experiencia sin perder el control de la configuración importante.", ["Reabre o Rikeoware no mesmo monitor e layout da última sessão."] = "Reabre Rikeoware en el mismo monitor y con el diseño de la última sesión.", ["Roblox Performance Suite"] = "Roblox Performance Suite", ["Rose"] = "Rosa", ["Veja duração, jogo e servidor das últimas sessões do Roblox."] = "Consulta la duración, el juego y el servidor de las últimas sesiones de Roblox.", ["Volta ao tamanho padrão e centraliza a janela na próxima abertura."] = "Vuelve al tamaño predeterminado y centra la ventana la próxima vez que se abra."
    };

    private static readonly Dictionary<string, string> EnglishLegacy = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A operação foi concluída."] = "The operation completed.", ["A página oficial será aberta no navegador para você revisar e baixar a versão com segurança."] = "The official page will open in your browser so you can review and safely download the version.", ["Abrir página oficial"] = "Open official page", ["Acesse qualquer área do app sem interromper o seu fluxo."] = "Open any area of the app without interrupting your flow.", ["AÇÕES"] = "ACTIONS", ["Adicionar Conta - Login Roblox"] = "Add account - Roblox login", ["Adicionar Conta Roblox"] = "Add Roblox account", ["ADICIONAR NOVA CONTA"] = "ADD NEW ACCOUNT", ["Adicione contas com navegador Chromium integrado estilo RAM. As sessões são validadas automaticamente e os jogos iniciam diretamente no Roblox Player via tickets oficiais."] = "Add accounts with an integrated RAM-style Chromium browser. Sessions are validated automatically and games start directly in Roblox Player through official tickets.", ["Adicione uma entrada acima ou importe um JSON para começar."] = "Add an entry above or import JSON to get started.", ["Agora não"] = "Not now", ["Aguardando login no formulário abaixo..."] = "Waiting for login in the form below...", ["Ainda não há alterações"] = "There are no changes yet", ["Ainda não há sessões registradas"] = "There are no sessions yet", ["Ajuste o comportamento do cliente com flags organizadas e fáceis de aplicar."] = "Adjust client behavior with organized, easy-to-apply flags.", ["Alto"] = "High", ["América do Norte"] = "North America", ["América do Sul"] = "South America", ["Analisando…"] = "Analyzing…", ["Analisar novamente"] = "Analyze again", ["Aplicações, limpezas e restaurações registradas neste computador."] = "Applications, cleanups, and restores recorded on this computer.", ["Aplicar"] = "Apply", ["Aplicar no Roblox"] = "Apply to Roblox", ["Aplicar perfil"] = "Apply profile", ["Aplicar preset"] = "Apply preset", ["Aplicar recomendações"] = "Apply recommendations", ["As opções são gravadas nas configurações do Rikeoware e aplicadas com backup. O Roblox pode ignorar flags não permitidas na versão atual."] = "Options are saved in Rikeoware settings and applied with a backup. Roblox may ignore flags not allowed by the current version.", ["As próximas aplicações aparecerão aqui."] = "Future applications will appear here.", ["Ásia/Oceania"] = "Asia/Oceania", ["Assistente local para entender desempenho, gráficos e ajustes seguros do Rikeoware."] = "Local assistant for understanding Rikeoware performance, graphics, and safe adjustments.", ["Atalho avançado"] = "Advanced shortcut", ["ATALHOS DE FLAG"] = "FLAG SHORTCUTS", ["Atividade antiga do aplicativo"] = "Old app activity", ["ATIVIDADE DO WORKSPACE"] = "WORKSPACE ACTIVITY", ["Atualiza o FramerateCap sem bloquear as configurações do Roblox."] = "Updates FramerateCap without blocking Roblox settings.", ["Atualização disponível"] = "Update available", ["Atualizar"] = "Update", ["AUTO-RECOVERY"] = "AUTO-RECOVERY", ["Auto-Rejoin automático ao cair ou crashar"] = "Automatic auto-rejoin after disconnect or crash", ["Automático"] = "Automatic", ["Backups antigos"] = "Old backups", ["Baixo"] = "Low", ["Bind para desativar (opcional)"] = "Disable bind (optional)", ["Bool"] = "Bool", ["Branco suave"] = "Soft white", ["Cache temporário"] = "Temporary cache", ["Capturar"] = "Capture", ["Carregar mais"] = "Load more", ["Chromium Interno"] = "Internal Chromium", ["Cinza suave"] = "Soft gray", ["Clique em 'Adicionar Conta (Chromium)' para fazer login seguro pelo navegador interno ou importe um cookie .ROBLOSECURITY."] = "Click 'Add account (Chromium)' to log in securely through the internal browser or import a .ROBLOSECURITY cookie.", ["COLE O SEU COOKIE .ROBLOSECURITY ABAIXO:"] = "PASTE YOUR .ROBLOSECURITY COOKIE BELOW:", ["Comece por um preset"] = "Start with a preset", ["Como tirar sombras e grama pesada?"] = "How do I remove shadows and heavy grass?", ["Como turbinar meu FPS ao máximo?"] = "How do I maximize my FPS?", ["Compartilhar preset"] = "Share preset", ["Confirmar cores"] = "Confirm colors", ["Conheça o seu workspace"] = "Get to know your workspace", ["Consultando a Noozy AI…"] = "Querying Noozy AI…", ["Consultando versão compatível…"] = "Checking compatible version…", ["CONTAS CONECTADAS"] = "CONNECTED ACCOUNTS", ["Copiar relatório"] = "Copy report", ["Cópias antigas de ClientAppSettings"] = "Old ClientAppSettings copies", ["Criar com flags atuais"] = "Create from current flags", ["Crie uma entrada personalizada para o ClientAppSettings."] = "Create a custom ClientAppSettings entry.", ["Crie, edite, favorite, importe ou exporte seus próprios presets sem perder o controle das configurações."] = "Create, edit, favorite, import, or export your own presets without losing control of your settings.", ["Deixe o Rikeoware com a sua cara e escolha como os serviços devem funcionar."] = "Make Rikeoware yours and choose how its services should work.", ["Descartar"] = "Discard", ["Desempenho"] = "Performance", ["Desligado"] = "Off", ["DETALHES DO PERFIL"] = "PROFILE DETAILS", ["Diagnóstico do Rikeoware"] = "Rikeoware diagnostics", ["DirectX 11"] = "DirectX 11", ["Downloads temporários do cliente"] = "Temporary client downloads", ["Editar cor"] = "Edit color", ["Entrar"] = "Sign in", ["Entre em um jogo e ele aparecerá aqui automaticamente."] = "Join a game and it will appear here automatically.", ["Entre em um jogo para explorar seus servidores."] = "Join a game to explore its servers.", ["Entre em uma experiência para criar um perfil."] = "Join an experience to create a profile.", ["Enviar"] = "Send", ["Equilibrado"] = "Balanced", ["ESC"] = "ESC", ["Escolha a instalação preferida e repare a versão oficial compatível sem baixar versões arbitrárias."] = "Choose the preferred installation and repair the official compatible version without downloading arbitrary versions.", ["Escolha onde jogar"] = "Choose where to play", ["Escolha uma amostra ou digite o hexadecimal. A prévia muda antes de confirmar."] = "Choose a sample or enter a hexadecimal value. The preview changes before confirmation.", ["Europa"] = "Europe", ["Excluir perfil"] = "Delete profile", ["Executar novamente"] = "Run again", ["Exportar"] = "Export", ["Exportar relatório"] = "Export report", ["Faça login com sua conta no navegador interno. O Rikeoware detecta automaticamente o token de segurança, baixa seu avatar e armazena com criptografia DPAPI."] = "Sign in with your account in the internal browser. Rikeoware automatically detects the security token, downloads your avatar, and stores it with DPAPI encryption.", ["False → True (ms)"] = "False → True (ms)", ["FASTFLAGS SALVAS"] = "SAVED FASTFLAGS", ["Fechar"] = "Close", ["Float"] = "Float", ["FPS alvo"] = "Target FPS", ["FPS Unlocker"] = "FPS Unlocker", ["GAME PROFILES"] = "GAME PROFILES", ["GRÁFICOS E DESEMPENHO"] = "GRAPHICS & PERFORMANCE", ["Gray sky (experimental)"] = "Gray sky (experimental)", ["GUIA RÁPIDO"] = "QUICK GUIDE", ["Hexadecimal"] = "Hexadecimal", ["Importar"] = "Import", ["Inicializando componentes do aplicativo"] = "Initializing app components", ["Iniciar modo seguro"] = "Start safe mode", ["Instalada  "] = "Installed  ", ["Int"] = "Int", ["Jogar novamente"] = "Play again", ["Limpar histórico"] = "Clear history", ["Limpar selecionados"] = "Clear selected", ["Login detectado! Validando sessão e buscando avatar..."] = "Login detected! Validating session and fetching avatar...", ["Logs do Rikeoware"] = "Rikeoware logs", ["Logs do Roblox"] = "Roblox logs", ["MAINTENANCE"] = "MAINTENANCE", ["Mais jogadores (Cheios)"] = "More players (Full)", ["Mantém o jogo ativo 24/7. Reconecta automaticamente no mesmo servidor (JobId) caso caia ou ocorra kick por inatividade, previne kicks com pulso virtual invisível e economiza CPU/RAM ao minimizar."] = "Keeps the game active 24/7. Automatically reconnects to the same server (JobId) after a disconnect or inactivity kick, prevents kicks with an invisible virtual pulse, and saves CPU/RAM when minimized.", ["Manter arquivos dos últimos"] = "Keep files from the last", ["Médio"] = "Medium", ["Melhores FastFlags para PC Fraco (Modo Batata)"] = "Best FastFlags for a low-end PC (Potato Mode)", ["Menor Ping (Mais rápido)"] = "Lowest ping (Fastest)", ["Menos jogadores (Vazios)"] = "Fewer players (Empty)", ["Meshes"] = "Meshes", ["Modo Fazenda &amp; Anti-AFK"] = "Farm Mode &amp; Anti-AFK", ["Motor gráfico"] = "Graphics engine", ["MSAA"] = "MSAA", ["Não confirmada"] = "Unconfirmed", ["Navegue pelos servidores com latência real e detecção de região geográfica (Brasil/América do Sul, EUA, Europa, Ásia) via comunidade e ping."] = "Browse servers with real latency and geographic region detection (Brazil/South America, US, Europe, Asia) through community data and ping.", ["Nenhum jogo detectado"] = "No game detected", ["Nenhum servidor encontrado"] = "No server found", ["Nenhuma ação encontrada"] = "No action found", ["Nenhuma conta adicionada"] = "No account added", ["Nenhuma FastFlag ainda"] = "No FastFlags yet", ["Nenhuma versão instalada"] = "No version installed", ["NOME  ·  VALOR  ·  TIPO"] = "NAME  ·  VALUE  ·  TYPE", ["Nome da flag"] = "Flag name", ["RIKEOWARE  /  APARÊNCIA"] = "RIKEOWARE  /  APPEARANCE", ["RIKEOWARE  /  UPDATE"] = "RIKEOWARE  /  UPDATE", ["RIKEOWARE  /  WORKSPACE"] = "RIKEOWARE  /  WORKSPACE", ["Rikeoware WPF • .NET 8"] = "Rikeoware WPF · .NET 8", ["NOVIDADES"] = "WHAT'S NEW", ["NOVO PERFIL"] = "NEW PROFILE", ["O login é feito diretamente nos servidores oficiais da Roblox Corporation. A conta é salva criptografada com DPAPI."] = "Login is performed directly on Roblox Corporation's official servers. The account is stored encrypted with DPAPI.", ["O Rikeoware está salvando a conta e fechando esta janela automaticamente."] = "Rikeoware is saving the account and closing this window automatically.", ["O Rikeoware vigiará sua sessão e reabrirá o Roblox automaticamente sem você precisar de Remote Desktop."] = "Rikeoware will monitor your session and reopen Roblox automatically without requiring Remote Desktop.", ["O que é o NoozyEngine e os offsets?"] = "What are NoozyEngine and offsets?", ["O Roblox fechou logo após uma aplicação de FastFlags."] = "Roblox closed right after applying FastFlags.", ["Online · 20 msgs/dia"] = "Online · 20 msgs/day", ["OpenGL"] = "OpenGL", ["Ordem"] = "Order", ["PALETA RÁPIDA"] = "QUICK PALETTE", ["PASSO 1 DE 4"] = "STEP 1 OF 4", ["Perfis por jogo"] = "Game profiles", ["Permite abrir e jogar com múltiplas contas do Roblox ao mesmo tempo."] = "Allows multiple Roblox accounts to be opened and played at the same time.", ["Personalizar cores"] = "Customize colors", ["PREFERIDA"] = "PREFERRED", ["Preparando ambiente…"] = "Preparing environment…", ["Preservar qualidade com DPI"] = "Preserve quality with DPI", ["Preset de engine"] = "Engine preset", ["Presets de renderização baseados em opções conhecidas do Roblox. As opções experimentais ficam desligadas por padrão."] = "Rendering presets based on known Roblox options. Experimental options are off by default.", ["Pressione Ctrl + K, pesquise uma ação e confirme com Enter. Esc fecha a paleta a qualquer momento."] = "Press Ctrl + K, search for an action, and confirm with Enter. Esc closes the palette at any time.", ["Prevenção Anti-AFK (evita kick de 20 min sem roubar foco)"] = "Anti-AFK prevention (avoids a 20-minute kick without stealing focus)", ["Priorizar servidores brasileiros (&lt; 85 ms) após duas falhas"] = "Prefer Brazilian servers (&lt; 85 ms) after two failures", ["Privado · somente este PC"] = "Private · this PC only", ["Privado nunca sai deste PC. Presets públicos são enviados ao compartilhar (limite de 1 a cada 10 min)."] = "Private never leaves this PC. Public presets are uploaded when shared (limit of 1 every 10 min).", ["Pronto para abrir a página oficial"] = "Ready to open the official page", ["Próximo"] = "Next", ["Público · gerar link"] = "Public · generate link", ["Pular tutorial"] = "Skip tutorial", ["Qualidade"] = "Quality", ["RECOMENDAÇÕES PRONTAS"] = "READY RECOMMENDATIONS", ["Reconectar no MESMO servidor (JobId)"] = "Reconnect to the SAME server (JobId)", ["Reconexões: 0"] = "Reconnects: 0", ["RECUPERAÇÃO SEGURA"] = "SAFE RECOVERY", ["Reduzir pós-processamento"] = "Reduce post-processing", ["Região"] = "Region", ["Reparar configurações"] = "Repair settings", ["Reparar oficial"] = "Repair official version", ["Restaure o backup ou analise o erro com a Noozy AI para diagnosticar a causa."] = "Restore the backup or analyze the error with Noozy AI to diagnose the cause.", ["ROBLOX ACCOUNT MANAGER"] = "ROBLOX ACCOUNT MANAGER", ["ROBLOX ACCOUNTS"] = "ROBLOX ACCOUNTS", ["ROBLOX VERSIONS"] = "ROBLOX VERSIONS", ["Salvar"] = "Save", ["Salvar estado atual"] = "Save current state", ["Salve combinações de flags para alternar entre perfis em poucos cliques."] = "Save flag combinations to switch between profiles in a few clicks.", ["Salve FastFlags diferentes para cada experiência e reaplique quando voltar."] = "Save different FastFlags for each experience and reapply them when you return.", ["SAÚDE DO APLICATIVO"] = "APP HEALTH", ["Selecione um perfil"] = "Select a profile", ["SERVER BROWSER"] = "SERVER BROWSER", ["Servidor público"] = "Public server", ["Sessão atual: região não confirmada"] = "Current session: region unconfirmed", ["SESSION CENTER"] = "SESSION CENTER", ["Sessões antigas e diagnósticos"] = "Older sessions and diagnostics", ["Seus jogos recentes, duração e servidor em um só lugar."] = "Your recent games, duration, and server in one place.", ["Sincronize a versão oficial pelo Dashboard ou pelo botão de reparo."] = "Sync the official version from the Dashboard or the repair button.", ["Smart Throttling (libera RAM e baixa prioridade de CPU em background)"] = "Smart Throttling (frees RAM and lowers background CPU priority)", ["STATUS"] = "STATUS", ["STATUS DA VERSÃO OFICIAL"] = "OFFICIAL VERSION STATUS", ["String"] = "String", ["Tema, accent, inicialização, backup, modo seguro e comportamento da bandeja ficam sempre disponíveis nas preferências."] = "Theme, accent, startup, backup, safe mode, and tray behavior are always available in preferences.", ["Tempo: 00:00:00"] = "Time: 00:00:00", ["Tente buscar por uma página, preset ou função."] = "Try searching for a page, preset, or function.", ["Testar reconexão manual"] = "Test manual reconnection", ["Texto principal"] = "Primary text", ["Texto secundário"] = "Secondary text", ["Texturas"] = "Textures", ["Tipo"] = "Type", ["Todas"] = "All", ["Todos"] = "All", ["True → False (ms)"] = "True → False (ms)", ["Tudo certo"] = "Everything is ready", ["Uma experiência mais rápida para o Roblox"] = "A faster Roblox experience", ["Uma nova versão do Rikeoware está pronta."] = "A new Rikeoware version is ready.", ["Uma nova versão está pronta"] = "A new version is ready", ["Usar esta"] = "Use this", ["Use #RRGGBB ou #AARRGGBB"] = "Use #RRGGBB or #AARRGGBB", ["Use uma tecla ou combinação (ex.: Ctrl+Shift+F). O bind para desativar é opcional."] = "Use a key or combination (e.g. Ctrl+Shift+F). The disable bind is optional.", ["Validar e Adicionar"] = "Validate and add", ["Valor"] = "Value", ["Veja o que ocupa espaço e remova somente arquivos antigos."] = "See what is using space and remove only old files.", ["Ver no GitHub"] = "View on GitHub", ["Verificando componentes…"] = "Checking components…", ["Verificando versão suportada…"] = "Checking supported version…", ["Verificar"] = "Check", ["Versões instaladas"] = "Installed versions", ["Visibilidade"] = "Visibility", ["Você pode pesquisar, editar valores, importar JSON e aplicar tudo ao Roblox quando estiver pronto."] = "You can search, edit values, import JSON, and apply everything to Roblox when ready.", ["Voltar"] = "Back", ["Vulkan"] = "Vulkan", ["Zerar contadores"] = "Reset counters"
    };

    private static readonly Dictionary<string, string> SpanishLegacy = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A operação foi concluída."] = "La operación se completó.", ["A página oficial será aberta no navegador para você revisar e baixar a versão com segurança."] = "La página oficial se abrirá en el navegador para que revises y descargues la versión de forma segura.", ["Abrir página oficial"] = "Abrir página oficial", ["Acesse qualquer área do app sem interromper o seu fluxo."] = "Accede a cualquier área de la aplicación sin interrumpir tu flujo.", ["AÇÕES"] = "ACCIONES", ["Adicionar Conta - Login Roblox"] = "Añadir cuenta - inicio de sesión de Roblox", ["Adicionar Conta Roblox"] = "Añadir cuenta de Roblox", ["ADICIONAR NOVA CONTA"] = "AÑADIR NUEVA CUENTA", ["Adicione contas com navegador Chromium integrado estilo RAM. As sessões são validadas automaticamente e os jogos iniciam diretamente no Roblox Player via tickets oficiais."] = "Añade cuentas con un navegador Chromium integrado estilo RAM. Las sesiones se validan automáticamente y los juegos se inician directamente en Roblox Player mediante tickets oficiales.", ["Adicione uma entrada acima ou importe um JSON para começar."] = "Añade una entrada arriba o importa un JSON para empezar.", ["Agora não"] = "Ahora no", ["Aguardando login no formulário abaixo..."] = "Esperando el inicio de sesión en el formulario de abajo...", ["Ainda não há alterações"] = "Todavía no hay cambios", ["Ainda não há sessões registradas"] = "Todavía no hay sesiones registradas", ["Ajuste o comportamento do cliente com flags organizadas e fáceis de aplicar."] = "Ajusta el comportamiento del cliente con flags organizadas y fáciles de aplicar.", ["Alto"] = "Alto", ["América do Norte"] = "Norteamérica", ["América do Sul"] = "Sudamérica", ["Analisando…"] = "Analizando…", ["Analisar novamente"] = "Analizar de nuevo", ["Aplicações, limpezas e restaurações registradas neste computador."] = "Aplicaciones, limpiezas y restauraciones registradas en este equipo.", ["Aplicar"] = "Aplicar", ["Aplicar no Roblox"] = "Aplicar en Roblox", ["Aplicar perfil"] = "Aplicar perfil", ["Aplicar preset"] = "Aplicar preset", ["Aplicar recomendações"] = "Aplicar recomendaciones", ["As opções são gravadas nas configurações do Rikeoware e aplicadas com backup. O Roblox pode ignorar flags não permitidas na versão atual."] = "Las opciones se guardan en la configuración de Rikeoware y se aplican con una copia de seguridad. Roblox puede ignorar flags no permitidas por la versión actual.", ["As próximas aplicações aparecerão aqui."] = "Las próximas aplicaciones aparecerán aquí.", ["Ásia/Oceania"] = "Asia/Oceanía", ["Assistente local para entender desempenho, gráficos e ajustes seguros do Rikeoware."] = "Asistente local para entender el rendimiento, los gráficos y los ajustes seguros de Rikeoware.", ["Atalho avançado"] = "Acceso directo avanzado", ["ATALHOS DE FLAG"] = "ATAJOS DE FLAGS", ["Atividade antiga do aplicativo"] = "Actividad antigua de la aplicación", ["ATIVIDADE DO WORKSPACE"] = "ACTIVIDAD DEL ESPACIO DE TRABAJO", ["Atualiza o FramerateCap sem bloquear as configurações do Roblox."] = "Actualiza FramerateCap sin bloquear la configuración de Roblox.", ["Atualização disponível"] = "Actualización disponible", ["Atualizar"] = "Actualizar", ["AUTO-RECOVERY"] = "RECUPERACIÓN AUTOMÁTICA", ["Auto-Rejoin automático ao cair ou crashar"] = "Auto-Rejoin al desconectarse o cerrarse", ["Automático"] = "Automático", ["Backups antigos"] = "Copias antiguas", ["Baixo"] = "Bajo", ["Bind para desativar (opcional)"] = "Atajo para desactivar (opcional)", ["Bool"] = "Bool", ["Branco suave"] = "Blanco suave", ["Cache temporário"] = "Caché temporal", ["Capturar"] = "Capturar", ["Carregar mais"] = "Cargar más", ["Chromium Interno"] = "Chromium interno", ["Cinza suave"] = "Gris suave", ["Clique em 'Adicionar Conta (Chromium)' para fazer login seguro pelo navegador interno ou importe um cookie .ROBLOSECURITY."] = "Haz clic en 'Añadir cuenta (Chromium)' para iniciar sesión de forma segura con el navegador interno o importa una cookie .ROBLOSECURITY.", ["COLE O SEU COOKIE .ROBLOSECURITY ABAIXO:"] = "PEGA TU COOKIE .ROBLOSECURITY ABAJO:", ["Comece por um preset"] = "Empieza con un preset", ["Como tirar sombras e grama pesada?"] = "¿Cómo quito las sombras y la hierba pesada?", ["Como turbinar meu FPS ao máximo?"] = "¿Cómo maximizo mis FPS?", ["Compartilhar preset"] = "Compartir preset", ["Confirmar cores"] = "Confirmar colores", ["Conheça o seu workspace"] = "Conoce tu espacio de trabajo", ["Consultando a Noozy AI…"] = "Consultando Noozy AI…", ["Consultando versão compatível…"] = "Consultando la versión compatible…", ["CONTAS CONECTADAS"] = "CUENTAS CONECTADAS", ["Copiar relatório"] = "Copiar informe", ["Cópias antigas de ClientAppSettings"] = "Copias antiguas de ClientAppSettings", ["Criar com flags atuais"] = "Crear con las flags actuales", ["Crie uma entrada personalizada para o ClientAppSettings."] = "Crea una entrada personalizada para ClientAppSettings.", ["Crie, edite, favorite, importe ou exporte seus próprios presets sem perder o controle das configurações."] = "Crea, edita, marca, importa o exporta tus propios presets sin perder el control de la configuración.", ["Deixe o Rikeoware com a sua cara e escolha como os serviços devem funcionar."] = "Haz que Rikeoware sea tuyo y elige cómo deben funcionar sus servicios.", ["Descartar"] = "Descartar", ["Desempenho"] = "Rendimiento", ["Desligado"] = "Desactivado", ["DETALHES DO PERFIL"] = "DETALLES DEL PERFIL", ["Diagnóstico do Rikeoware"] = "Diagnóstico de Rikeoware", ["DirectX 11"] = "DirectX 11", ["Downloads temporários do cliente"] = "Descargas temporales del cliente", ["Editar cor"] = "Editar color", ["Entrar"] = "Iniciar sesión", ["Entre em um jogo e ele aparecerá aqui automaticamente."] = "Entra en un juego y aparecerá aquí automáticamente.", ["Entre em um jogo para explorar seus servidores."] = "Entra en un juego para explorar sus servidores.", ["Entre em uma experiência para criar um perfil."] = "Entra en una experiencia para crear un perfil.", ["Enviar"] = "Enviar", ["Equilibrado"] = "Equilibrado", ["ESC"] = "ESC", ["Escolha a instalação preferida e repare a versão oficial compatível sem baixar versões arbitrárias."] = "Elige la instalación preferida y repara la versión oficial compatible sin descargar versiones arbitrarias.", ["Escolha onde jogar"] = "Elige dónde jugar", ["Escolha uma amostra ou digite o hexadecimal. A prévia muda antes de confirmar."] = "Elige una muestra o escribe el hexadecimal. La vista previa cambia antes de confirmar.", ["Europa"] = "Europa", ["Excluir perfil"] = "Eliminar perfil", ["Executar novamente"] = "Ejecutar de nuevo", ["Exportar"] = "Exportar", ["Exportar relatório"] = "Exportar informe", ["Faça login com sua conta no navegador interno. O Rikeoware detecta automaticamente o token de segurança, baixa seu avatar e armazena com criptografia DPAPI."] = "Inicia sesión con tu cuenta en el navegador interno. Rikeoware detecta automáticamente el token de seguridad, descarga tu avatar y lo guarda con cifrado DPAPI.", ["False → True (ms)"] = "False → True (ms)", ["FASTFLAGS SALVAS"] = "FASTFLAGS GUARDADAS", ["Fechar"] = "Cerrar", ["Float"] = "Float", ["FPS alvo"] = "FPS objetivo", ["FPS Unlocker"] = "FPS Unlocker", ["GAME PROFILES"] = "PERFILES DE JUEGO", ["GRÁFICOS E DESEMPENHO"] = "GRÁFICOS Y RENDIMIENTO", ["Gray sky (experimental)"] = "Cielo gris (experimental)", ["GUIA RÁPIDO"] = "GUÍA RÁPIDA", ["Hexadecimal"] = "Hexadecimal", ["Importar"] = "Importar", ["Inicializando componentes do aplicativo"] = "Inicializando componentes de la aplicación", ["Iniciar modo seguro"] = "Iniciar modo seguro", ["Instalada  "] = "Instalada  ", ["Int"] = "Int", ["Jogar novamente"] = "Jugar de nuevo", ["Limpar histórico"] = "Borrar historial", ["Limpar selecionados"] = "Borrar seleccionados", ["Login detectado! Validando sessão e buscando avatar..."] = "¡Inicio de sesión detectado! Validando sesión y buscando avatar...", ["Logs do Rikeoware"] = "Registros de Rikeoware", ["Logs do Roblox"] = "Registros de Roblox", ["MAINTENANCE"] = "MANTENIMIENTO", ["Mais jogadores (Cheios)"] = "Más jugadores (Llenos)", ["Mantém o jogo ativo 24/7. Reconecta automaticamente no mesmo servidor (JobId) caso caia ou ocorra kick por inatividade, previne kicks com pulso virtual invisível e economiza CPU/RAM ao minimizar."] = "Mantiene el juego activo 24/7. Se reconecta automáticamente al mismo servidor (JobId) tras una desconexión o expulsión por inactividad, evita expulsiones con un pulso virtual invisible y ahorra CPU/RAM al minimizar.", ["Manter arquivos dos últimos"] = "Conservar archivos de los últimos", ["Médio"] = "Medio", ["Melhores FastFlags para PC Fraco (Modo Batata)"] = "Mejores FastFlags para PC de gama baja (Modo Patata)", ["Menor Ping (Mais rápido)"] = "Menor ping (Más rápido)", ["Menos jogadores (Vazios)"] = "Menos jugadores (Vacíos)", ["Meshes"] = "Meshes", ["Modo Fazenda &amp; Anti-AFK"] = "Modo granja &amp; Anti-AFK", ["Motor gráfico"] = "Motor gráfico", ["MSAA"] = "MSAA", ["Não confirmada"] = "No confirmada", ["Navegue pelos servidores com latência real e detecção de região geográfica (Brasil/América do Sul, EUA, Europa, Ásia) via comunidade e ping."] = "Explora servidores con latencia real y detección geográfica de región (Brasil/Sudamérica, EE. UU., Europa, Asia) mediante la comunidad y el ping.", ["Nenhum jogo detectado"] = "No se detectó ningún juego", ["Nenhum servidor encontrado"] = "No se encontró ningún servidor", ["Nenhuma ação encontrada"] = "No se encontró ninguna acción", ["Nenhuma conta adicionada"] = "No se añadió ninguna cuenta", ["Nenhuma FastFlag ainda"] = "Todavía no hay FastFlags", ["Nenhuma versão instalada"] = "No hay ninguna versión instalada", ["NOME  ·  VALOR  ·  TIPO"] = "NOMBRE  ·  VALOR  ·  TIPO", ["Nome da flag"] = "Nombre de la flag", ["RIKEOWARE  /  APARÊNCIA"] = "RIKEOWARE  /  APARIENCIA", ["RIKEOWARE  /  UPDATE"] = "RIKEOWARE  /  ACTUALIZACIÓN", ["RIKEOWARE  /  WORKSPACE"] = "RIKEOWARE  /  ESPACIO DE TRABAJO", ["Rikeoware WPF • .NET 8"] = "Rikeoware WPF · .NET 8", ["NOVIDADES"] = "NOVEDADES", ["NOVO PERFIL"] = "NUEVO PERFIL", ["O login é feito diretamente nos servidores oficiais da Roblox Corporation. A conta é salva criptografada com DPAPI."] = "El inicio de sesión se realiza directamente en los servidores oficiales de Roblox Corporation. La cuenta se guarda cifrada con DPAPI.", ["O Rikeoware está salvando a conta e fechando esta janela automaticamente."] = "Rikeoware está guardando la cuenta y cerrando esta ventana automáticamente.", ["O Rikeoware vigiará sua sessão e reabrirá o Roblox automaticamente sem você precisar de Remote Desktop."] = "Rikeoware supervisará tu sesión y volverá a abrir Roblox automáticamente sin que necesites Remote Desktop.", ["O que é o NoozyEngine e os offsets?"] = "¿Qué son NoozyEngine y los offsets?", ["O Roblox fechou logo após uma aplicação de FastFlags."] = "Roblox se cerró justo después de aplicar FastFlags.", ["Online · 20 msgs/dia"] = "En línea · 20 mensajes/día", ["OpenGL"] = "OpenGL", ["Ordem"] = "Orden", ["PALETA RÁPIDA"] = "PALETA RÁPIDA", ["PASSO 1 DE 4"] = "PASO 1 DE 4", ["Perfis por jogo"] = "Perfiles por juego", ["Permite abrir e jogar com múltiplas contas do Roblox ao mesmo tempo."] = "Permite abrir y jugar con varias cuentas de Roblox al mismo tiempo.", ["Personalizar cores"] = "Personalizar colores", ["PREFERIDA"] = "PREFERIDA", ["Preparando ambiente…"] = "Preparando el entorno…", ["Preservar qualidade com DPI"] = "Conservar calidad con DPI", ["Preset de engine"] = "Preset del motor", ["Presets de renderização baseados em opções conhecidas do Roblox. As opções experimentais ficam desligadas por padrão."] = "Presets de renderizado basados en opciones conocidas de Roblox. Las opciones experimentales están desactivadas por defecto.", ["Pressione Ctrl + K, pesquise uma ação e confirme com Enter. Esc fecha a paleta a qualquer momento."] = "Pulsa Ctrl + K, busca una acción y confirma con Enter. Esc cierra la paleta en cualquier momento.", ["Prevenção Anti-AFK (evita kick de 20 min sem roubar foco)"] = "Prevención Anti-AFK (evita una expulsión de 20 min sin robar el foco)", ["Priorizar servidores brasileiros (&lt; 85 ms) após duas falhas"] = "Priorizar servidores brasileños (&lt; 85 ms) después de dos fallos", ["Privado · somente este PC"] = "Privado · solo este equipo", ["Privado nunca sai deste PC. Presets públicos são enviados ao compartilhar (limite de 1 a cada 10 min)."] = "Lo privado nunca sale de este equipo. Los presets públicos se suben al compartirlos (límite de 1 cada 10 min).", ["Pronto para abrir a página oficial"] = "Listo para abrir la página oficial", ["Próximo"] = "Siguiente", ["Público · gerar link"] = "Público · generar enlace", ["Pular tutorial"] = "Saltar tutorial", ["Qualidade"] = "Calidad", ["RECOMENDAÇÕES PRONTAS"] = "RECOMENDACIONES LISTAS", ["Reconectar no MESMO servidor (JobId)"] = "Reconectar al MISMO servidor (JobId)", ["Reconexões: 0"] = "Reconexiones: 0", ["RECUPERAÇÃO SEGURA"] = "RECUPERACIÓN SEGURA", ["Reduzir pós-processamento"] = "Reducir posprocesado", ["Região"] = "Región", ["Reparar configurações"] = "Reparar configuración", ["Reparar oficial"] = "Reparar versión oficial", ["Restaure o backup ou analise o erro com a Noozy AI para diagnosticar a causa."] = "Restaura la copia o analiza el error con Noozy AI para diagnosticar la causa.", ["ROBLOX ACCOUNT MANAGER"] = "ADMINISTRADOR DE CUENTAS DE ROBLOX", ["ROBLOX ACCOUNTS"] = "CUENTAS DE ROBLOX", ["ROBLOX VERSIONS"] = "VERSIONES DE ROBLOX", ["Salvar"] = "Guardar", ["Salvar estado atual"] = "Guardar estado actual", ["Salve combinações de flags para alternar entre perfis em poucos cliques."] = "Guarda combinaciones de flags para cambiar entre perfiles con unos pocos clics.", ["Salve FastFlags diferentes para cada experiência e reaplique quando voltar."] = "Guarda FastFlags diferentes para cada experiencia y vuelve a aplicarlas cuando regreses.", ["SAÚDE DO APLICATIVO"] = "SALUD DE LA APLICACIÓN", ["Selecione um perfil"] = "Selecciona un perfil", ["SERVER BROWSER"] = "NAVEGADOR DE SERVIDORES", ["Servidor público"] = "Servidor público", ["Sessão atual: região não confirmada"] = "Sesión actual: región no confirmada", ["SESSION CENTER"] = "CENTRO DE SESIONES", ["Sessões antigas e diagnósticos"] = "Sesiones antiguas y diagnósticos", ["Seus jogos recentes, duração e servidor em um só lugar."] = "Tus juegos recientes, duración y servidor en un solo lugar.", ["Sincronize a versão oficial pelo Dashboard ou pelo botão de reparo."] = "Sincroniza la versión oficial desde el Dashboard o el botón de reparación.", ["Smart Throttling (libera RAM e baixa prioridade de CPU em background)"] = "Smart Throttling (libera RAM y reduce la prioridad de CPU en segundo plano)", ["STATUS"] = "ESTADO", ["STATUS DA VERSÃO OFICIAL"] = "ESTADO DE LA VERSIÓN OFICIAL", ["String"] = "String", ["Tema, accent, inicialização, backup, modo seguro e comportamento da bandeja ficam sempre disponíveis nas preferências."] = "El tema, el acento, el inicio, las copias, el modo seguro y el comportamiento de la bandeja siempre están disponibles en preferencias.", ["Tempo: 00:00:00"] = "Tiempo: 00:00:00", ["Tente buscar por uma página, preset ou função."] = "Intenta buscar una página, preset o función.", ["Testar reconexão manual"] = "Probar reconexión manual", ["Texto principal"] = "Texto principal", ["Texto secundário"] = "Texto secundario", ["Texturas"] = "Texturas", ["Tipo"] = "Tipo", ["Todas"] = "Todas", ["Todos"] = "Todos", ["True → False (ms)"] = "True → False (ms)", ["Tudo certo"] = "Todo listo", ["Uma experiência mais rápida para o Roblox"] = "Una experiencia más rápida para Roblox", ["Uma nova versão do Rikeoware está pronta."] = "Una nueva versión de Rikeoware está lista.", ["Uma nova versão está pronta"] = "Hay una nueva versión disponible", ["Usar esta"] = "Usar esta", ["Use #RRGGBB ou #AARRGGBB"] = "Usa #RRGGBB o #AARRGGBB", ["Use uma tecla ou combinação (ex.: Ctrl+Shift+F). O bind para desativar é opcional."] = "Usa una tecla o combinación (ej.: Ctrl+Shift+F). El atajo para desactivar es opcional.", ["Validar e Adicionar"] = "Validar y añadir", ["Valor"] = "Valor", ["Veja o que ocupa espaço e remova somente arquivos antigos."] = "Consulta qué ocupa espacio y elimina solo archivos antiguos.", ["Ver no GitHub"] = "Ver en GitHub", ["Verificando componentes…"] = "Comprobando componentes…", ["Verificando versão suportada…"] = "Comprobando versión compatible…", ["Verificar"] = "Comprobar", ["Versões instaladas"] = "Versiones instaladas", ["Visibilidade"] = "Visibilidad", ["Você pode pesquisar, editar valores, importar JSON e aplicar tudo ao Roblox quando estiver pronto."] = "Puedes buscar, editar valores, importar JSON y aplicarlo todo a Roblox cuando estés listo.", ["Voltar"] = "Volver", ["Vulkan"] = "Vulkan", ["Zerar contadores"] = "Restablecer contadores"
    };

    private static readonly Dictionary<string, string> EnglishLast = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Diagnosticar com IA"] = "Diagnose with AI", ["Suportada  "] = "Supported  ", ["Jogar"] = "Play", ["Aguardando ativação do Modo Fazenda"] = "Waiting for Farm Mode activation", ["Auto-Tune (Calibrar meu PC)"] = "Auto-Tune (Tune my PC)", ["Auto-Tune IA"] = "AI Auto-Tune", ["Adicionar Conta (Chromium)"] = "Add account (Chromium)", ["Importar Cookie"] = "Import cookie", ["Recarregar"] = "Reload", ["Validar"] = "Validate", ["Colar Cookie"] = "Paste cookie", ["Remover"] = "Remove", ["Limpar antigas"] = "Clean old files", ["Encerrar"] = "Stop"
    };

    private static readonly Dictionary<string, string> SpanishLast = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Diagnosticar com IA"] = "Diagnosticar con IA", ["Suportada  "] = "Compatible  ", ["Jogar"] = "Jugar", ["Aguardando ativação do Modo Fazenda"] = "Esperando la activación del modo granja", ["Auto-Tune (Calibrar meu PC)"] = "Auto-Tune (Calibrar mi PC)", ["Auto-Tune IA"] = "Auto-Tune con IA", ["Adicionar Conta (Chromium)"] = "Añadir cuenta (Chromium)", ["Importar Cookie"] = "Importar cookie", ["Recarregar"] = "Recargar", ["Validar"] = "Validar", ["Colar Cookie"] = "Pegar cookie", ["Remover"] = "Quitar", ["Limpar antigas"] = "Limpiar antiguas", ["Encerrar"] = "Cerrar"
    };

    private static readonly Dictionary<string, string> EnglishAccessibility = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Acessibilidade"] = "Accessibility",
        
        ["Recursos de acessibilidade"] = "Accessibility features",
        ["Abrir Acessibilidade"] = "Open Accessibility",
        ["Recursos de acessibilidade, zoom da interface, proporções e clareza visual."] = "Accessibility features, interface zoom, scaling and visual clarity.",
        ["Aumente textos e a janela sem distorcer o layout de botões ou controles."] = "Enlarge text and window without distorting buttons or control layout.",
        ["ZOOM E ESCALA DA INTERFACE"] = "UI ZOOM AND SCALING",
        ["Amplie a interface e os textos mantendo tudo alinhado e legível."] = "Scale the interface and text while keeping everything aligned and readable.",
        ["Escala da interface (Zoom)"] = "Interface scale (Zoom)",
        ["Amplia todos os elementos do aplicativo de forma proporcional, mantendo botões, caixas e textos perfeitamente alinhados."] = "Proportionally scales all app elements, keeping buttons, boxes, and text perfectly aligned.",
        ["100% (Padrão)"] = "100% (Default)",
        ["110% (Ampliado)"] = "110% (Enlarged)",
        ["125% (Médio)"] = "125% (Medium)",
        ["150% (Grande)"] = "150% (Large)",
        ["175% (Muito grande)"] = "175% (Very large)",
        ["200% (Máximo)"] = "200% (Maximum)",
        ["Tamanho do texto"] = "Text size",
        ["Aumenta os textos dos títulos, opções e descrições sem distorcer o layout."] = "Increases titles, options, and descriptions text without distorting the layout.",
        ["100% (Normal)"] = "100% (Normal)",
        ["110% (Médio)"] = "110% (Medium)",
        ["120% (Grande)"] = "120% (Large)",
        ["130% (Muito grande)"] = "130% (Very large)",
        ["140% (Máximo)"] = "140% (Maximum)",
        ["Amostra visual de texto"] = "Visual text sample",
        ["O Rikeoware mantém compatibilidade e legibilidade em qualquer resolução."] = "Rikeoware maintains compatibility and readability at any resolution.",
        ["Botão de exemplo"] = "Sample button",
        ["Exibição estável sem clipping"] = "Stable rendering without clipping",
        ["DIMENSÕES DA JANELA"] = "WINDOW DIMENSIONS",
        ["Ajuste a janela para resoluções maiores ou telas de alta densidade."] = "Adjust window for higher resolutions or high-density displays.",
        ["Ajustar janela ao zoom da interface"] = "Auto-adjust window size to UI zoom",
        ["Redimensiona a janela automaticamente ao aumentar ou diminuir o zoom, respeitando o limite do seu monitor."] = "Automatically resizes the window when zooming in or out, respecting your monitor limits.",
        ["Predefinição de tamanho da janela"] = "Window size preset",
        ["Altera as dimensões da janela para tamanhos ideais em monitores Full HD, Quad HD ou 4K."] = "Changes window dimensions for ideal sizing on Full HD, Quad HD, or 4K monitors.",
        ["Padrão (1200 x 760)"] = "Default (1200 x 760)",
        ["Confortável (1360 x 840)"] = "Comfortable (1360 x 840)",
        ["Grande (1500 x 920)"] = "Large (1500 x 920)",
        ["Ampla (1680 x 1000)"] = "Wide (1680 x 1000)",
        ["Muito Grande (1920 x 1080)"] = "Very Large (1920 x 1080)",
        ["Ações rápidas de janela"] = "Quick window actions",
        ["Aplique a predefinição escolhida, centralize a janela ou restaure as dimensões iniciais."] = "Apply the chosen preset, center the window, or restore default dimensions.",
        ["Aplicar predefinição"] = "Apply preset",
        ["Centralizar janela"] = "Center window",
        ["Restaurar dimensões padrão"] = "Restore default dimensions",
        ["VISÃO E CONTRASTE"] = "VISION AND CONTRAST",
        ["Melhorias de clareza visual, modo alto contraste e filtros de daltonismo."] = "Visual clarity improvements, high contrast mode, and color blind filters.",
        ["Modo Alto Contraste"] = "High Contrast Mode",
        ["Aplica fundo escuro puro, bordas sólidas de alta visibilidade e cores de alto contraste (> 10:1) para facilitar a leitura."] = "Applies pure dark background, solid high-visibility borders, and high contrast colors (> 10:1) for easy reading.",
        ["Filtro de cores (Daltonismo)"] = "Color filter (Color blindness)",
        ["Adapta as cores de destaque e indicadores de status para diferentes tipos de percepção visual."] = "Adapts accent colors and status indicators for different visual perceptions.",
        ["Desativado"] = "Disabled",
        ["Protanopia (dificuldade com vermelho)"] = "Protanopia (red difficulty)",
        ["Deuteranopia (dificuldade com verde)"] = "Deuteranopia (green difficulty)",
        ["Tritanopia (dificuldade com azul/amarelo)"] = "Tritanopia (blue/yellow difficulty)",
        ["Escala de cinza (monocromático)"] = "Grayscale (monochromatic)",
        ["Indicador de foco aprimorado"] = "Enhanced focus indicator",
        ["Destaca controles focados pelo teclado (tecla Tab) com borda visível e nítida."] = "Highlights keyboard-focused controls (Tab key) with a clear, visible outline.",
        ["MOVIMENTO E ANIMAÇÕES"] = "MOTION AND ANIMATIONS",
        ["Controle de transições e animações da interface."] = "Control of interface transitions and animations.",
        ["Reduzir movimento e transições"] = "Reduce motion and transitions",
        ["Desativa animações de abertura de abas, transições de páginas e efeitos visuais contínuos."] = "Disables tab opening animations, page transitions, and continuous visual effects.",
        ["Estilo de animações"] = "Animation style",
        ["Permite escolher transições instantâneas ou suaves conforme sua sensibilidade a movimento."] = "Choose instant or smooth transitions according to your motion sensitivity.",
        ["LEITURA E ASSISTÊNCIA"] = "READING AND ASSISTANCE",
        ["Recursos de leitura e suporte a ferramentas de assistência."] = "Reading features and assistive tool support.",
        ["Dicas de ferramentas detalhadas"] = "Detailed tooltips",
        ["Exibe explicações completas ao posicionar o mouse ou o foco sobre botões e seleções."] = "Displays comprehensive explanations when hovering or focusing on buttons and selections.",
        ["Anunciar alterações para leitor de tela"] = "Screen reader announcements",
        ["Habilita suporte a notificações de acessibilidade para narradores e leitores de tela compatíveis."] = "Enables accessibility notification support for compatible screen readers and narrators.",
        ["Salvar preferências de acessibilidade"] = "Save accessibility preferences",
        ["Restaurar padrões de acessibilidade"] = "Restore accessibility defaults",
        ["Preferências de acessibilidade salvas com sucesso!"] = "Accessibility preferences saved successfully!",
        ["Padrões de acessibilidade restaurados."] = "Accessibility defaults restored."
    };

    private static readonly Dictionary<string, string> SpanishAccessibility = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Acessibilidade"] = "Accesibilidad",
        
        ["Recursos de acessibilidade"] = "Funciones de accesibilidad",
        ["Abrir Acessibilidade"] = "Abrir Accesibilidad",
        ["Recursos de acessibilidade, zoom da interface, proporções e clareza visual."] = "Funciones de accesibilidad, zoom de la interfaz, proporciones y claridad visual.",
        ["Aumente textos e a janela sem distorcer o layout de botões ou controles."] = "Aumenta los textos y la ventana sin distorsionar el diseño de botones ni controles.",
        ["ZOOM E ESCALA DA INTERFACE"] = "ZOOM Y ESCALA DE LA INTERFAZ",
        ["Amplie a interface e os textos mantendo tudo alinhado e legível."] = "Amplía la interfaz y los textos manteniendo todo alineado y legible.",
        ["Escala da interface (Zoom)"] = "Escala de la interfaz (Zoom)",
        ["Amplia todos os elementos do aplicativo de forma proporcional, mantendo botões, caixas e textos perfeitamente alinhados."] = "Amplía proporcionalmente todos los elementos de la aplicación, manteniendo botones, casillas y textos perfectamente alineados.",
        ["100% (Padrão)"] = "100% (Predeterminado)",
        ["110% (Ampliado)"] = "110% (Ampliado)",
        ["125% (Médio)"] = "125% (Medio)",
        ["150% (Grande)"] = "150% (Grande)",
        ["175% (Muito grande)"] = "175% (Muy grande)",
        ["200% (Máximo)"] = "200% (Máximo)",
        ["Tamanho do texto"] = "Tamaño del texto",
        ["Aumenta os textos dos títulos, opções e descrições sem distorcer o layout."] = "Aumenta los textos de títulos, opciones y descripciones sin distorsionar el diseño.",
        ["100% (Normal)"] = "100% (Normal)",
        ["110% (Médio)"] = "110% (Medio)",
        ["120% (Grande)"] = "120% (Grande)",
        ["130% (Muito grande)"] = "130% (Muy grande)",
        ["140% (Máximo)"] = "140% (Máximo)",
        ["Amostra visual de texto"] = "Muestra visual de texto",
        ["O Rikeoware mantém compatibilidade e legibilidade em qualquer resolução."] = "Rikeoware mantiene compatibilidad y legibilidad en cualquier resolución.",
        ["Botão de exemplo"] = "Botón de ejemplo",
        ["Exibição estável sem clipping"] = "Visualización estable sin recortes",
        ["DIMENSÕES DA JANELA"] = "DIMENSIONES DE LA VENTANA",
        ["Ajuste a janela para resoluções maiores ou telas de alta densidade."] = "Ajusta la ventana para resoluciones mayores o pantallas de alta densidad.",
        ["Ajustar janela ao zoom da interface"] = "Ajustar ventana al zoom de la interfaz",
        ["Redimensiona a janela automaticamente ao aumentar ou diminuir o zoom, respeitando o limite do seu monitor."] = "Redimensiona la ventana automáticamente al cambiar el zoom, respetando el límite de tu monitor.",
        ["Predefinição de tamanho da janela"] = "Preajuste de tamaño de la ventana",
        ["Altera as dimensões da janela para tamanhos ideais em monitores Full HD, Quad HD ou 4K."] = "Modifica las dimensiones de la ventana para monitores Full HD, Quad HD o 4K.",
        ["Padrão (1200 x 760)"] = "Predeterminado (1200 x 760)",
        ["Confortável (1360 x 840)"] = "Cómodo (1360 x 840)",
        ["Grande (1500 x 920)"] = "Grande (1500 x 920)",
        ["Ampla (1680 x 1000)"] = "Amplio (1680 x 1000)",
        ["Muito Grande (1920 x 1080)"] = "Muy grande (1920 x 1080)",
        ["Ações rápidas de janela"] = "Acciones rápidas de ventana",
        ["Aplique a predefinição escolhida, centralize a janela ou restaure as dimensões iniciais."] = "Aplica el preajuste elegido, centra la ventana o restaura las dimensiones iniciales.",
        ["Aplicar predefinição"] = "Aplicar preajuste",
        ["Centralizar janela"] = "Centrar ventana",
        ["Restaurar dimensões padrão"] = "Restaurar dimensiones predeterminadas",
        ["VISÃO E CONTRASTE"] = "VISIÓN Y CONTRASTE",
        ["Melhorias de clareza visual, modo alto contraste e filtros de daltonismo."] = "Mejoras de claridad visual, modo alto contraste y filtros de daltonismo.",
        ["Modo Alto Contraste"] = "Modo Alto Contraste",
        ["Aplica fundo escuro puro, bordas sólidas de alta visibilidade e cores de alto contraste (> 10:1) para facilitar a leitura."] = "Aplica fondo oscuro puro, bordes sólidos de alta visibilidad y colores de alto contraste (> 10:1) para facilitar la lectura.",
        ["Filtro de cores (Daltonismo)"] = "Filtro de colores (Daltonismo)",
        ["Adapta as cores de destaque e indicadores de status para diferentes tipos de percepção visual."] = "Adapta los colores de acento e indicadores de estado para diferentes tipos de percepción visual.",
        ["Desativado"] = "Desactivado",
        ["Protanopia (dificuldade com vermelho)"] = "Protanopía (dificultad con rojo)",
        ["Deuteranopia (dificuldade com verde)"] = "Deuteranopía (dificultad con verde)",
        ["Tritanopia (dificuldade com azul/amarelo)"] = "Tritanopía (dificultad con azul/amarillo)",
        ["Escala de cinza (monocromático)"] = "Escala de grises (monocromático)",
        ["Indicador de foco aprimorado"] = "Indicador de foco mejorado",
        ["Destaca controles focados pelo teclado (tecla Tab) com borda visível e nítida."] = "Destaca los controles enfocados con el teclado (tecla Tab) con un borde nítido y visible.",
        ["MOVIMENTO E ANIMAÇÕES"] = "MOVIMIENTO Y ANIMACIONES",
        ["Controle de transições e animações da interface."] = "Control de transiciones y animaciones de la interfaz.",
        ["Reduzir movimento e transições"] = "Reducir movimiento y transiciones",
        ["Desativa animações de abertura de abas, transições de páginas e efeitos visuais contínuos."] = "Desactiva animaciones de apertura de pestañas, transiciones de páginas y efectos continuos.",
        ["Estilo de animações"] = "Estilo de animaciones",
        ["Permite escolher transições instantâneas ou suaves conforme sua sensibilidade a movimento."] = "Permite elegir transiciones instantáneas o suaves según tu sensibilidad al movimiento.",
        ["LEITURA E ASSISTÊNCIA"] = "LECTURA Y ASISTENCIA",
        ["Recursos de leitura e suporte a ferramentas de assistência."] = "Funciones de lectura y soporte para herramientas de asistencia.",
        ["Dicas de ferramentas detalhadas"] = "Información detallada de herramientas",
        ["Exibe explicações completas ao posicionar o mouse ou o foco sobre botões e seleções."] = "Muestra explicaciones completas al colocar el ratón o enfocar botones y selecciones.",
        ["Anunciar alterações para leitor de tela"] = "Anunciar cambios para lector de pantalla",
        ["Habilita suporte a notificações de acessibilidade para narradores e leitores de tela compatíveis."] = "Habilita soporte para avisos de accesibilidad para narradores y lectores de pantalla compatibles.",
        ["Salvar preferências de acessibilidade"] = "Guardar preferencias de accesibilidad",
        ["Restaurar padrões de acessibilidade"] = "Restaurar valores de accesibilidad",
        ["Preferências de acessibilidade salvas com sucesso!"] = "Preferencias de accesibilidad guardadas con éxito.",
        ["Padrões de acessibilidade restaurados."] = "Valores de accesibilidad restaurados."
    };

    private static readonly Dictionary<string, string> EnglishNew = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DESEMPENHO E FASTFLAGS"] = "PERFORMANCE & FASTFLAGS",
        ["Ajustes de resposta, fluidez e aplicação automática das suas configurações no Roblox."] = "Responsiveness, fluidity, and automatic application of your settings in Roblox.",
        ["COMO AS CONFIGURAÇÕES FICAM NO JOGO"] = "HOW SETTINGS PERSIST IN-GAME",
        ["Modo de aplicação e proteção"] = "Application and protection mode",
        ["Escolha como o Rikeoware garante que o Roblox não reverta suas flags durante a partida."] = "Choose how Rikeoware ensures Roblox does not revert your flags during gameplay.",
        ["Proteção Máxima (Automático e Recomendado)"] = "Maximum Protection (Automatic & Recommended)",
        ["Vigilante Silencioso (Checagem periódica)"] = "Silent Watchdog (Periodic check)",
        ["Modo Combinado (Proteção Máxima + Vigilante)"] = "Combined Mode (Maximum Protection + Watchdog)",
        ["Somente no Arquivo (Modo Básico / Sem Injeção)"] = "File Only (Basic Mode / No Injection)",
        ["Frequência do vigilante"] = "Watchdog frequency",
        ["Tempo de espera entre checagens silenciosas do vigilante na memória."] = "Wait time between silent watchdog checks in memory.",
        ["1 segundo"] = "1 second",
        ["2 segundos"] = "2 seconds",
        ["4 segundos"] = "4 seconds",
        ["5 segundos"] = "5 seconds",
        ["6 segundos"] = "6 seconds",
        ["10 segundos"] = "10 seconds",
        ["15 segundos"] = "15 seconds",
        ["30 segundos"] = "30 seconds",
        ["60 segundos"] = "60 seconds",
        ["FLUIDEZ E RESPOSTA RÁPIDA"] = "FLUIDITY & QUICK RESPONSE",
        ["Resposta rápida do mouse e teclado"] = "Fast mouse and keyboard response",
        ["Reduz o atraso dos comandos para 0.5ms (1000/2000 Hz), deixando os controles mais rápidos e a mira mais estável."] = "Reduces input delay to 0.5ms (1000/2000 Hz), making controls faster and aim more stable.",
        ["Prioridade máxima de processamento"] = "Maximum process priority",
        ["Faz o Windows focar a força do computador no Roblox, evitando quedas de FPS causadas por outros aplicativos abertos."] = "Makes Windows focus computer power on Roblox, preventing FPS drops caused by other open applications.",
        ["Foco nos núcleos de alto desempenho (P-Cores)"] = "Focus on high-performance cores (P-Cores)",
        ["Em processadores modernos (Intel 12ª-14ª ger / Core Ultra), direciona o jogo para os núcleos mais rápidos da CPU."] = "On modern CPUs (Intel 12th-14th gen / Core Ultra), directs the game to the fastest CPU cores.",
        ["ESTABILIDADE E CONVENIÊNCIA"] = "STABILITY & CONVENIENCE",
        ["Bloquear telemetria e rastreamento"] = "Block telemetry and tracking",
        ["Desativa o envio de dados e relatórios de uso desnecessários para os servidores do Roblox."] = "Disables sending unnecessary usage data and reports to Roblox servers.",
        ["Fazer backup automático das configurações"] = "Automatic settings backup",
        ["Guarda uma cópia de segurança antes de aplicar para você poder restaurar o original quando quiser."] = "Saves a backup before applying so you can restore the original whenever you want.",
        ["Backup completo (.noozybackup)"] = "Full backup (.noozybackup)",
        ["Exporte ou restaure todas as configurações, FastFlags ativas, perfis de jogos e contas em um único arquivo portátil."] = "Export or restore all settings, active FastFlags, game profiles, and accounts in a single portable file.",
        ["Restaurar .noozybackup"] = "Restore .noozybackup",
        ["Exportar .noozybackup"] = "Export .noozybackup",
        ["Comportamento do aplicativo, inicialização e sessões."] = "App behavior, startup, and sessions.",
        ["Opacidade do plano de fundo"] = "Background opacity",
        ["Arquivo de ícone selecionado"] = "Selected icon file",
        ["Preencha somente para Asset ou URL personalizada"] = "Fill in only for Asset or custom URL",

        ["Estilo de Cursores e Miras"] = "Cursor & Crosshair Style",
        ["Altere os cursores do Roblox para versões clássicas (2006, 2013), miras competitivas ou arquivo personalizado."] = "Change Roblox cursors to classic versions (2006, 2013), competitive crosshairs, or a custom file.",
        ["Aplicar cursor"] = "Apply cursor",
        ["Restaurar originais"] = "Restore originals",
        ["Modelo"] = "Model",
        ["Clássico 2013 (Angular)"] = "Classic 2013 (Angular)",
        ["Clássico 2006 (Cartoony)"] = "Classic 2006 (Cartoony)",
        ["Mira Ponto (Clean Dot)"] = "Clean Dot Crosshair",
        ["Mira Cruzada (Clean Crosshair)"] = "Clean Crosshair",
        ["Personalizado (Arquivo PNG)"] = "Custom (PNG file)",
        ["Aplicar em"] = "Apply to",
        ["Cursor e Shift Lock"] = "Cursor and Shift Lock",
        ["Apenas Cursor (Mouse)"] = "Cursor Only (Mouse)",
        ["Apenas Shift Lock"] = "Shift Lock Only",
        ["Escolher PNG..."] = "Choose PNG...",
        ["Som de Morte (Death Sound)"] = "Death Sound",
        ["Substitua o som de morte padrão do Roblox pelo clássico 'OOF' (2006-2022) ou áudio personalizado (.ogg, .wav, .mp3)."] = "Replace Roblox's default death sound with the classic 'OOF' (2006-2022) or custom audio (.ogg, .wav, .mp3).",
        ["Ouvir prévia"] = "Play preview",
        ["Aplicar som"] = "Apply sound",
        ["Restaurar original"] = "Restore original",
        ["Opção de som"] = "Sound option",
        ["Clássico 'OOF' (2006-2022)"] = "Classic 'OOF' (2006-2022)",
        ["Personalizado (Arquivo de áudio)"] = "Custom (Audio file)",
        ["Escolher áudio..."] = "Choose audio...",
        ["2x"] = "2x",
        ["4x"] = "4x",
        ["8x"] = "8x",

        ["80% (Compacto)"] = "80% (Compact)",
        ["90% (Reduzido)"] = "90% (Reduced)",
        ["150% (Ultra)"] = "150% (Ultra)",
        ["Altera a escala proporcional da interface inteira"] = "Changes the proportional scale of the entire interface",
        ["Aumenta o tamanho da fonte em todos os textos"] = "Increases the font size across all text",
        ["Aplicar predefinição de janela"] = "Apply window preset",
        ["Amplia todos os elementos do aplicativo de forma proporcional, mantendo botões, caixas e textos perfeitamente alinhados."] = "Proportionally scales all app elements, keeping buttons, boxes, and text perfectly aligned.",

        ["Ativo"] = "Active",
        ["Origem"] = "Source",
        ["Atalho"] = "Shortcut",

        ["▶ Jogar"] = "▶ Play",
        ["JOGO ATUAL"] = "CURRENT GAME",
        ["Entrar"] = "Join",
        ["Em execução"] = "Running",
        ["Não detectado"] = "Not detected",
        ["00:24 em sessão"] = "00:24 in session",
        ["Pergunte sobre desempenho, FastFlags ou configurações seguras."] = "Ask about performance, FastFlags, or safe settings.",
        ["Enter envia · Shift+Enter quebra linha"] = "Enter sends · Shift+Enter new line",
        ["Você à direita · Noozy AI à esquerda"] = "You on the right · Noozy AI on the left",
        ["CONVERSA"] = "CONVERSATION",
        ["7 dias"] = "7 days",
        ["30 dias"] = "30 days",
        ["90 dias"] = "90 days",
        ["verificações concluídas"] = "checks completed",
        ["problema(s) encontrado(s)"] = "problem(s) found",
        ["Nenhum problema crítico encontrado"] = "No critical issues found",
        ["sessões registradas"] = "sessions recorded",
        ["arquivos antigos encontrados"] = "old files found",
        ["arquivos removidos"] = "files removed",
        ["Não foi possível concluir"] = "Could not complete",
        ["Nenhuma atualização disponível"] = "No updates available",
        ["Servidor conectado"] = "Server connected",
        ["Configurações salvas com sucesso!"] = "Settings saved successfully!",
        ["Preset salvo com sucesso!"] = "Preset saved successfully!",
        ["Importação concluída"] = "Import completed",
        ["Exportação concluída"] = "Export completed",
        ["Diagnóstico concluído"] = "Diagnostics completed",
        ["Backup restaurado"] = "Backup restored",
        ["Histórico atualizado"] = "History updated",
        ["Atualizações verificadas"] = "Updates checked",
        ["Alterações aplicadas"] = "Changes applied",
        ["Remoção concluída"] = "Removal completed",
        ["Concluído"] = "Completed",
        ["Monitorando ativamente o jogo atual. Em caso de queda ou crash, o Rikeoware entrará de volta automaticamente."] = "Actively monitoring current game. On disconnect or crash, Rikeoware will automatically rejoin.",
        ["O Modo Fazenda está pronto. Abra um jogo no Roblox para iniciar o monitoramento 24/7."] = "Farm Mode is ready. Open a game in Roblox to start 24/7 monitoring.",
        ["Abrir pasta de sessões"] = "Open session logs folder",
        ["Copiar última auditoria"] = "Copy latest audit",
        ["Auditoria da sessão copiada para a área de transferência!"] = "Session audit copied to clipboard!",
        ["Nenhuma auditoria de sessão encontrada."] = "No session audit found.",
        ["Diagnosticar com IA"] = "Diagnose with AI"
    };

    private static readonly Dictionary<string, string> SpanishNew = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DESEMPENHO E FASTFLAGS"] = "RENDIMIENTO Y FASTFLAGS",
        ["Ajustes de resposta, fluidez e aplicação automática das suas configurações no Roblox."] = "Ajustes de respuesta, fluidez y aplicación automática de tu configuración en Roblox.",
        ["COMO AS CONFIGURAÇÕES FICAM NO JOGO"] = "CÓMO SE MANTIENE LA CONFIGURACIÓN EN EL JUEGO",
        ["Modo de aplicação e proteção"] = "Modo de aplicación y protección",
        ["Escolha como o Rikeoware garante que o Roblox não reverta suas flags durante a partida."] = "Elige cómo Rikeoware garantiza que Roblox no revierta tus flags durante la partida.",
        ["Proteção Máxima (Automático e Recomendado)"] = "Protección Máxima (Automático y Recomendado)",
        ["Vigilante Silencioso (Checagem periódica)"] = "Vigilante Silencioso (Comprobación periódica)",
        ["Modo Combinado (Proteção Máxima + Vigilante)"] = "Modo Combinado (Protección Máxima + Vigilante)",
        ["Somente no Arquivo (Modo Básico / Sem Injeção)"] = "Solo en Archivo (Modo Básico / Sin Inyección)",
        ["Frequência do vigilante"] = "Frecuencia del vigilante",
        ["Tempo de espera entre checagens silenciosas do vigilante na memória."] = "Tiempo de espera entre comprobaciones silenciosas del vigilante en memoria.",
        ["1 segundo"] = "1 segundo",
        ["2 segundos"] = "2 segundos",
        ["4 segundos"] = "4 segundos",
        ["5 segundos"] = "5 segundos",
        ["6 segundos"] = "6 segundos",
        ["10 segundos"] = "10 segundos",
        ["15 segundos"] = "15 segundos",
        ["30 segundos"] = "30 segundos",
        ["60 segundos"] = "60 segundos",
        ["FLUIDEZ E RESPOSTA RÁPIDA"] = "FLUIDEZ Y RESPUESTA RÁPIDA",
        ["Resposta rápida do mouse e teclado"] = "Respuesta rápida de ratón y teclado",
        ["Reduz o atraso dos comandos para 0.5ms (1000/2000 Hz), deixando os controles mais rápidos e a mira mais estável."] = "Reduce el retardo de comandos a 0.5ms (1000/2000 Hz), haciendo los controles más rápidos y la mira más estable.",
        ["Prioridade máxima de processamento"] = "Prioridad máxima de procesamiento",
        ["Faz o Windows focar a força do computador no Roblox, evitando quedas de FPS causadas por outros aplicativos abertos."] = "Hace que Windows concentre la potencia del equipo en Roblox, evitando caídas de FPS causadas por otras aplicaciones abiertas.",
        ["Foco nos núcleos de alto desempenho (P-Cores)"] = "Enfoque en núcleos de alto rendimiento (P-Cores)",
        ["Em processadores modernos (Intel 12ª-14ª ger / Core Ultra), direciona o jogo para os núcleos mais rápidos da CPU."] = "En procesadores modernos (Intel 12ª-14ª gen / Core Ultra), dirige el juego a los núcleos más rápidos de la CPU.",
        ["ESTABILIDADE E CONVENIÊNCIA"] = "ESTABILIDAD Y CONVENIENCIA",
        ["Bloquear telemetria e rastreamento"] = "Bloquear telemetría y rastreo",
        ["Desativa o envio de dados e relatórios de uso desnecessários para os servidores do Roblox."] = "Desactiva el envío de datos e informes de uso innecesarios a los servidores de Roblox.",
        ["Fazer backup automático das configurações"] = "Copia de seguridad automática de ajustes",
        ["Guarda uma cópia de segurança antes de aplicar para você poder restaurar o original quando quiser."] = "Guarda una copia de seguridad antes de aplicar para que puedas restaurar el original cuando quieras.",
        ["Backup completo (.noozybackup)"] = "Copia de seguridad completa (.noozybackup)",
        ["Exporte ou restaure todas as configurações, FastFlags ativas, perfis de jogos e contas em um único arquivo portátil."] = "Exporta o restaura toda la configuración, FastFlags activas, perfiles de juego y cuentas en un solo archivo portátil.",
        ["Restaurar .noozybackup"] = "Restaurar .noozybackup",
        ["Exportar .noozybackup"] = "Exportar .noozybackup",
        ["Comportamento do aplicativo, inicialização e sessões."] = "Comportamiento de la aplicación, inicio y sesiones.",
        ["Opacidade do plano de fundo"] = "Opacidad del fondo",
        ["Arquivo de ícone selecionado"] = "Archivo de icono seleccionado",
        ["Preencha somente para Asset ou URL personalizada"] = "Rellenar solo para Asset o URL personalizada",

        ["Estilo de Cursores e Miras"] = "Estilo de Cursores y Miras",
        ["Altere os cursores do Roblox para versões clássicas (2006, 2013), miras competitivas ou arquivo personalizado."] = "Cambia los cursores de Roblox a versiones clásicas (2006, 2013), miras competitivas o archivo personalizado.",
        ["Aplicar cursor"] = "Aplicar cursor",
        ["Restaurar originais"] = "Restaurar originales",
        ["Modelo"] = "Modelo",
        ["Clássico 2013 (Angular)"] = "Clásico 2013 (Angular)",
        ["Clássico 2006 (Cartoony)"] = "Clásico 2006 (Cartoony)",
        ["Mira Ponto (Clean Dot)"] = "Mira Punto (Clean Dot)",
        ["Mira Cruzada (Clean Crosshair)"] = "Mira Cruzada (Clean Crosshair)",
        ["Personalizado (Arquivo PNG)"] = "Personalizado (Archivo PNG)",
        ["Aplicar em"] = "Aplicar en",
        ["Cursor e Shift Lock"] = "Cursor y Shift Lock",
        ["Apenas Cursor (Mouse)"] = "Solo Cursor (Ratón)",
        ["Apenas Shift Lock"] = "Solo Shift Lock",
        ["Escolher PNG..."] = "Elegir PNG...",
        ["Som de Morte (Death Sound)"] = "Sonido de Muerte (Death Sound)",
        ["Substitua o som de morte padrão do Roblox pelo clássico 'OOF' (2006-2022) ou áudio personalizado (.ogg, .wav, .mp3)."] = "Reemplaza el sonido de muerte por defecto de Roblox con el clásico 'OOF' (2006-2022) o audio personalizado (.ogg, .wav, .mp3).",
        ["Ouvir prévia"] = "Escuchar vista previa",
        ["Aplicar som"] = "Aplicar sonido",
        ["Restaurar original"] = "Restaurar original",
        ["Opção de som"] = "Opción de sonido",
        ["Clássico 'OOF' (2006-2022)"] = "Clásico 'OOF' (2006-2022)",
        ["Personalizado (Arquivo de áudio)"] = "Personalizado (Archivo de audio)",
        ["Escolher áudio..."] = "Elegir audio...",
        ["2x"] = "2x",
        ["4x"] = "4x",
        ["8x"] = "8x",

        ["80% (Compacto)"] = "80% (Compacto)",
        ["90% (Reduzido)"] = "90% (Reducido)",
        ["150% (Ultra)"] = "150% (Ultra)",
        ["Altera a escala proporcional da interface inteira"] = "Cambia la escala proporcional de toda la interfaz",
        ["Aumenta o tamanho da fonte em todos os textos"] = "Aumenta el tamaño de fuente en todos los textos",
        ["Aplicar predefinição de janela"] = "Aplicar preajuste de ventana",
        ["Amplia todos os elementos do aplicativo de forma proporcional, mantendo botões, caixas e textos perfeitamente alinhados."] = "Amplía proporcionalmente todos los elementos de la aplicación, manteniendo botones, casillas y textos perfectamente alineados.",

        ["Ativo"] = "Activo",
        ["Origem"] = "Origen",
        ["Atalho"] = "Atajo",

        ["▶ Jogar"] = "▶ Jugar",
        ["JOGO ATUAL"] = "JUEGO ACTUAL",
        ["Entrar"] = "Unirse",
        ["Em execução"] = "En ejecución",
        ["Não detectado"] = "No detectado",
        ["00:24 em sessão"] = "00:24 en sesión",
        ["Pergunte sobre desempenho, FastFlags ou configurações seguras."] = "Pregunta sobre rendimiento, FastFlags o configuración segura.",
        ["Enter envia · Shift+Enter quebra linha"] = "Enter envía · Shift+Enter salto de línea",
        ["Você à direita · Noozy AI à esquerda"] = "Tú a la derecha · Noozy AI a la izquierda",
        ["CONVERSA"] = "CONVERSACIÓN",
        ["7 dias"] = "7 días",
        ["30 dias"] = "30 días",
        ["90 dias"] = "90 días",
        ["verificações concluídas"] = "comprobaciones completadas",
        ["problema(s) encontrado(s)"] = "problema(s) encontrado(s)",
        ["Nenhum problema crítico encontrado"] = "Ningún problema crítico encontrado",
        ["sessões registradas"] = "sesiones registradas",
        ["arquivos antigos encontrados"] = "archivos antiguos encontrados",
        ["arquivos removidos"] = "archivos eliminados",
        ["Não foi possível concluir"] = "No se pudo completar",
        ["Nenhuma atualização disponível"] = "No hay actualizaciones disponibles",
        ["Servidor conectado"] = "Servidor conectado",
        ["Configurações salvas com sucesso!"] = "¡Configuración guardada con éxito!",
        ["Preset salvo com sucesso!"] = "¡Preset guardado con éxito!",
        ["Importação concluída"] = "Importación completada",
        ["Exportação concluída"] = "Exportación completada",
        ["Diagnóstico concluído"] = "Diagnóstico completado",
        ["Backup restaurado"] = "Copia de seguridad restaurada",
        ["Histórico atualizado"] = "Historial actualizado",
        ["Atualizações verificadas"] = "Actualizaciones comprobadas",
        ["Alterações aplicadas"] = "Cambios aplicados",
        ["Remoção concluída"] = "Eliminación completada",
        ["Concluído"] = "Completado",
        ["Monitorando ativamente o jogo atual. Em caso de queda ou crash, o Rikeoware entrará de volta automaticamente."] = "Supervisando activamente el juego actual. En caso de caída o crash, Rikeoware volverá a unirse automáticamente.",
        ["O Modo Fazenda está pronto. Abra um jogo no Roblox para iniciar o monitoramento 24/7."] = "El Modo Granja está listo. Abre un juego en Roblox para iniciar la supervisión 24/7.",

        ["Troque entre português e inglês sem reiniciar o aplicativo."] = "Cambia entre portugués e inglés sin reiniciar la aplicación.",
        ["Use uma aurora discreta ou uma imagem local com opacidade controlada."] = "Usa una aurora tenue o una imagen local con opacidad controlada.",
        ["Use uma aurora, imagem estática ou wallpaper animado local com opacidade controlada."] = "Usa una aurora, imagen estática o fondo animado local con opacidad controlada.",
        ["Cria uma entrada somente para o usuário atual no Windows."] = "Crea una entrada solo para el usuario actual en Windows.",
        ["Leve tema, idioma, layout e preferências para outro computador."] = "Lleva tema, idioma, diseño y preferencias a otro equipo.",
        ["CTRL  ·  WORKSPACE"] = "CTRL  ·  WORKSPACE",
        ["CTRL · WORKSPACE"] = "CTRL · WORKSPACE",
        ["Aplicar preset selecionado"] = "Aplicar preset seleccionado",
        ["PESSOAL"] = "PERSONAL",
        ["DETALHES"] = "DETALLES",
        ["Selecione um preset"] = "Selecciona un preset",
        ["Os FastFlags do preset podem ser ajustados depois na aba FastFlags."] = "Las FastFlags del preset se pueden ajustar luego en la pestaña FastFlags.",
        ["Editar preset selecionado"] = "Editar preset seleccionado",
        ["CRIAR PRESET"] = "CREAR PRESET",
        ["Salve as FastFlags ativas como um perfil reutilizável."] = "Guarda las FastFlags activas como un perfil reutilizable.",
        ["Nome"] = "Nombre",
        ["Descrição (opcional)"] = "Descripción (opcional)",
        ["Salvar preset das flags atuais"] = "Guardar preset de las flags actuales",
        ["Excluir preset pessoal"] = "Eliminar preset personal",
        ["Apenas as flags marcadas como ativas serão incluídas."] = "Solo se incluirán las flags marcadas como activas.",
        ["Customizações locais e reversíveis. Um backup é criado antes de qualquer alteração."] = "Personalizaciones locales y reversibles. Se crea una copia de seguridad antes de cualquier cambio.",
        ["Otimizador de texturas do terreno"] = "Optimizador de texturas del terreno",
        ["Reduz a carga visual; requer reinicializar o Roblox."] = "Reduce la carga visual; requiere reiniciar Roblox.",
        ["Cursor Shift Lock"] = "Cursor Shift Lock",
        ["Substitui o cursor por uma imagem PNG; o original pode ser restaurado."] = "Reemplaza el cursor por una imagen PNG; el original se puede restaurar.",
        ["Fonte personalizada"] = "Fuente personalizada",
        ["Aplica uma fonte TTF ou OTF; os arquivos originais são preservados."] = "Aplica una fuente TTF u OTF; los archivos originales se conservan.",
        ["Escolher PNG"] = "Elegir PNG",
        ["Escolher fonte"] = "Elegir fuente",
        ["Restaurar"] = "Restaurar",
        ["Liberar"] = "Desbloquear",
        ["Atualiza FramerateCap e protege a configuração contra reversão."] = "Actualiza FramerateCap y protege la configuración contra reversiones.",
        ["Eventos da sessão atual"] = "Eventos de la sesión actual",
        ["Limpar sessão"] = "Limpiar sesión",
        ["Copiar logs"] = "Copiar registros",
        ["Importar FastFlags"] = "Importar FastFlags",
        ["Cole um objeto ou uma lista JSON, ou carregue um arquivo salvo."] = "Pega un objeto o una lista JSON, o carga un archivo guardado.",
        ["Selecionar arquivo JSON"] = "Seleccionar archivo JSON",
        ["Cancelar"] = "Cancelar",
        ["Importar JSON"] = "Importar JSON",
        ["Use um bind principal para alternar valores e outro para desativar a flag."] = "Usa un atajo principal para alternar valores y otro para desactivar la flag.",
        ["Bind principal"] = "Atajo principal",
        ["Bind para desativar"] = "Atajo para desactivar",
        ["Estados do ciclo (opcional)"] = "Estados del ciclo (opcional)",
        ["Separe os valores por vírgula. Sem ciclo, flags Bool usam true ↔ false."] = "Separa los valores por comas. Sin ciclo, las flags Bool usan true ↔ false.",
        ["Pulso automático ao pressionar"] = "Pulso automático al presionar",
        ["Intervalo do pulso (ms)"] = "Intervalo del pulso (ms)",
        ["O pulso percorre os estados uma vez. Em Bool vazio: true → false → true. O intervalo mínimo é 1 ms; em memória, valores menores que 3 ms usam uma janela curta de entrega para não perder o estado intermediário."] = "El pulso recorre los estados una vez. En Bool vacío: true → false → true. El intervalo mínimo es 1 ms; en memoria, valores menores a 3 ms usan una ventana corta de entrega para no perder el estado intermedio.",
        ["Salvar atalho"] = "Guardar atajo",
        ["Configurar atalho"] = "Configurar atajo",
        ["Abrir pasta de sessões"] = "Abrir carpeta de sesiones",
        ["Copiar última auditoria"] = "Copiar última auditoría",
        ["Auditoria da sessão copiada para a área de transferência!"] = "¡Auditoría de sesión copiada al portapapeles!",
        ["Nenhuma auditoria de sessão encontrada."] = "No se encontró ninguna auditoría de sesión.",
        ["Diagnosticar com IA"] = "Diagnosticar con IA"
    };

    private static readonly Dictionary<string, string> EnglishUiLatest = new(StringComparer.OrdinalIgnoreCase)
    {
        ["○ Aguardando ativação do Modo Fazenda"] = "○ Waiting for Farm Mode activation",
        ["Abrir pasta"] = "Open folder",
        ["Barra superior"] = "Top bar",
        ["Como você quer navegar?"] = "How do you want to navigate?",
        ["CUSTOM"] = "CUSTOM",
        ["Escanear Offsets (Day-0)"] = "Scan Offsets (Day-0)",
        ["Escolha entre a sidebar clássica ou a nova barra de vidro flutuante. Você pode trocar quando quiser."] = "Choose between the classic sidebar or the new floating glass bar. You can switch anytime.",
        ["Mais"] = "More",
        ["Modo de navegação"] = "Navigation mode",
        ["Navegação lateral"] = "Side navigation",
        ["NOVA NAVEGAÇÃO"] = "NEW NAVIGATION",
        ["RAM: dump da versão"] = "RAM: version dump",
        ["RAM: precisa escanear"] = "RAM: needs scan",
        ["RAM: Baseline"] = "RAM: Baseline",
        ["RAM: Nuvem"] = "RAM: Cloud",
        ["RAM: Erro"] = "RAM: Error",
        ["ROBLOX VERSIONS"] = "ROBLOX VERSIONS",
        ["Versões instaladas"] = "Installed versions",
        ["Escolha a instalação preferida e repare a versão oficial compatível sem baixar versões arbitrárias."] = "Choose your preferred installation and repair the official compatible version without downloading arbitrary versions.",
        ["STATUS DA VERSÃO OFICIAL"] = "OFFICIAL VERSION STATUS",
        ["PREFERIDA"] = "PREFERRED",
        ["Usar esta"] = "Use this",
        ["Nenhuma versão instalada"] = "No versions installed",
        ["Sincronize a versão oficial pelo Dashboard ou pelo botão de reparo."] = "Sync the official version from the Dashboard or with the repair button.",
        ["Gerenciador de Contas"] = "Account Manager",
        ["Modo Fazenda & Anti-AFK"] = "Farm Mode & Anti-AFK",
        ["1  ·  FastFlags"] = "1  ·  FastFlags",
        ["2  ·  Configurações"] = "2  ·  Settings",
        ["3  ·  Presets"] = "3  ·  Presets",
        ["4  ·  Command Palette"] = "4  ·  Command Palette",
        ["Executável não encontrado"] = "Executable not found",
        ["versão desconhecida"] = "unknown version",
        ["arquivo"] = "file",
        ["atualizado em"] = "updated at",
        ["Versão compatível indisponível"] = "Compatible version unavailable",
        ["Não foi possível consultar as versões agora."] = "Unable to check versions right now.",
        ["Compatível:"] = "Compatible:"
    };

    private static readonly Dictionary<string, string> SpanishUiLatest = new(StringComparer.OrdinalIgnoreCase)
    {
        ["○ Aguardando ativação do Modo Fazenda"] = "○ Esperando activación del Modo Granja",
        ["Abrir pasta"] = "Abrir carpeta",
        ["Barra superior"] = "Barra superior",
        ["Como você quer navegar?"] = "¿Cómo quieres navegar?",
        ["CUSTOM"] = "PERSONALIZADO",
        ["Escanear Offsets (Day-0)"] = "Escanear Offsets (Day-0)",
        ["Escolha entre a sidebar clássica ou a nova barra de vidro flutuante. Você pode trocar quando quiser."] = "Elige entre la barra lateral clásica o la nueva barra de cristal flotante. Puedes cambiar en cualquier momento.",
        ["Mais"] = "Más",
        ["Modo de navegação"] = "Modo de navegación",
        ["Navegação lateral"] = "Navegación lateral",
        ["NOVA NAVEGAÇÃO"] = "NUEVA NAVEGACIÓN",
        ["RAM: dump da versão"] = "RAM: volcado de versión",
        ["RAM: precisa escanear"] = "RAM: requiere escaneo",
        ["RAM: Baseline"] = "RAM: Base",
        ["RAM: Nuvem"] = "RAM: Nube",
        ["RAM: Erro"] = "RAM: Error",
        ["ROBLOX VERSIONS"] = "VERSIONES DE ROBLOX",
        ["Versões instaladas"] = "Versiones instaladas",
        ["Escolha a instalação preferida e repare a versão oficial compatível sem baixar versões arbitrárias."] = "Elige la instalación preferida y repara la versión oficial compatible sin descargar versiones arbitrarias.",
        ["STATUS DA VERSÃO OFICIAL"] = "ESTADO DE LA VERSIÓN OFICIAL",
        ["PREFERIDA"] = "PREFERIDA",
        ["Usar esta"] = "Usar esta",
        ["Nenhuma versão instalada"] = "Ninguna versión instalada",
        ["Sincronize a versão oficial pelo Dashboard ou pelo botão de reparo."] = "Sincroniza la versión oficial desde el Dashboard o con el botón de reparación.",
        ["Gerenciador de Contas"] = "Administrador de Cuentas",
        ["Modo Fazenda & Anti-AFK"] = "Modo Granja y Anti-AFK",
        ["1  ·  FastFlags"] = "1  ·  FastFlags",
        ["2  ·  Configurações"] = "2  ·  Configuración",
        ["3  ·  Presets"] = "3  ·  Presets",
        ["4  ·  Command Palette"] = "4  ·  Command Palette",
        ["Executável não encontrado"] = "Ejecutable no encontrado",
        ["versão desconhecida"] = "versión desconocida",
        ["arquivo"] = "archivo",
        ["atualizado em"] = "actualizado el",
        ["Versão compatível indisponível"] = "Versión compatible no disponible",
        ["Não foi possível consultar as versões agora."] = "No se pudieron consultar las versiones ahora.",
        ["Compatível:"] = "Compatible:"
    };

    private static readonly Dictionary<string, string> CatalogEnglish = Merge(English, EnglishExtra, EnglishLegacy, EnglishLast, EnglishAccessibility, EnglishNew, EnglishUiLatest);
    private static readonly Dictionary<string, string> CatalogSpanish = Merge(Spanish, SpanishExtra, SpanishLegacy, SpanishLast, SpanishAccessibility, SpanishNew, SpanishUiLatest);
    private static readonly Dictionary<string, string> EnglishMap = BuildMap(CatalogEnglish, CatalogEnglish, CatalogSpanish);
    private static readonly Dictionary<string, string> SpanishMap = BuildMap(CatalogEnglish, CatalogSpanish, CatalogSpanish);
    private static readonly Dictionary<string, string> PortugueseMap = BuildMap(CatalogEnglish, null, CatalogSpanish);

    public static IReadOnlyDictionary<string, string> GetCatalogEnglish() => CatalogEnglish;
    public static IReadOnlyDictionary<string, string> GetCatalogSpanish() => CatalogSpanish;

    private static Dictionary<string, string> Merge(params Dictionary<string, string>[] dictionaries)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dict in dictionaries)
        {
            foreach (var pair in dict)
            {
                result[pair.Key] = pair.Value;
            }
        }
        return result;
    }

    private static Dictionary<string, string> BuildMap(IReadOnlyDictionary<string, string> catalog, IReadOnlyDictionary<string, string>? target, IReadOnlyDictionary<string, string> spanish)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in catalog)
        {
            var localized = target is not null && target.TryGetValue(pair.Key, out var value) ? value : pair.Key;
            map[pair.Key] = localized;
            map[pair.Value] = localized;
        }
        foreach (var pair in spanish)
        {
            if (catalog.TryGetValue(pair.Key, out var english))
                map[pair.Value] = target is not null && target.TryGetValue(pair.Key, out var localized) ? localized : pair.Key;
        }
        return map;
    }

    public static bool IsEnglish(string? language) => language?.StartsWith("en", StringComparison.OrdinalIgnoreCase) == true;
    public static bool IsSpanish(string? language) => language?.StartsWith("es", StringComparison.OrdinalIgnoreCase) == true;

    public static string Text(string portuguese, string? language)
    {
        var map = IsEnglish(language) ? EnglishMap : IsSpanish(language) ? SpanishMap : PortugueseMap;
        return map.TryGetValue(portuguese, out var translated) ? translated : portuguese;
    }

    public static void Apply(DependencyObject root, string? language)
    {
        if (root is null) return;
        var map = IsEnglish(language) ? EnglishMap : IsSpanish(language) ? SpanishMap : PortugueseMap;
        Visit(root, map);
    }

    private static void Visit(DependencyObject node, IReadOnlyDictionary<string, string> map)
    {
        switch (node)
        {
            case TextBlock text when !string.IsNullOrWhiteSpace(text.Text) && map.TryGetValue(text.Text, out var translated):
                text.Text = translated;
                break;
            case Button button when button.Content is string buttonContent && map.TryGetValue(buttonContent, out var buttonText):
                button.Content = buttonText;
                break;
            case CheckBox check when check.Content is string checkText && map.TryGetValue(checkText, out var checkContent):
                check.Content = checkContent;
                break;
            case ComboBoxItem item when item.Content is string itemText && map.TryGetValue(itemText, out var itemContent):
                item.Content = itemContent;
                break;
            case ComboBox combo:
                foreach (var comboItem in combo.Items.OfType<ComboBoxItem>())
                    if (comboItem.Content is string comboText && map.TryGetValue(comboText, out var comboContent))
                        comboItem.Content = comboContent;
                break;
            case ListBoxItem listItem:
                var automationName = AutomationProperties.GetName(listItem);
                if (!string.IsNullOrWhiteSpace(automationName) && map.TryGetValue(automationName, out var localizedAutomationName))
                    AutomationProperties.SetName(listItem, localizedAutomationName);
                break;
            case Window window when map.TryGetValue(window.Title, out var title):
                window.Title = title;
                break;
        }

        if (node is Rikeoware.Controls.SettingRow settingRow)
        {
            if (!string.IsNullOrWhiteSpace(settingRow.Title) && map.TryGetValue(settingRow.Title, out var rowTitle))
                settingRow.Title = rowTitle;
            if (!string.IsNullOrWhiteSpace(settingRow.Description) && map.TryGetValue(settingRow.Description, out var rowDesc))
                settingRow.Description = rowDesc;
            if (settingRow.ControlContent is DependencyObject settingContent)
                Visit(settingContent, map);
        }

        if (node is Rikeoware.Controls.StatusCard statusCard)
        {
            if (!string.IsNullOrWhiteSpace(statusCard.Title) && map.TryGetValue(statusCard.Title, out var cardTitle))
                statusCard.Title = cardTitle;
            if (!string.IsNullOrWhiteSpace(statusCard.Value) && map.TryGetValue(statusCard.Value, out var cardVal))
                statusCard.Value = cardVal;
            if (!string.IsNullOrWhiteSpace(statusCard.Description) && map.TryGetValue(statusCard.Description, out var cardDesc))
                statusCard.Description = cardDesc;
        }

        if (node is DataGrid dataGrid)
        {
            foreach (var col in dataGrid.Columns)
            {
                if (col.Header is string header && map.TryGetValue(header, out var localizedHeader))
                    col.Header = localizedHeader;
            }
        }

        if (node is HeaderedContentControl headered)
        {
            if (headered.Header is string headerStr && map.TryGetValue(headerStr, out var localizedHeader))
                headered.Header = localizedHeader;
            else if (headered.Header is DependencyObject headerDep)
                Visit(headerDep, map);
        }

        if (node is MenuItem menuItem)
        {
            if (menuItem.Header is string menuHeader && map.TryGetValue(menuHeader, out var localizedMenu))
                menuItem.Header = localizedMenu;
            foreach (var sub in menuItem.Items.OfType<DependencyObject>())
                Visit(sub, map);
        }

        if (node is ContextMenu contextMenu)
        {
            foreach (var item in contextMenu.Items.OfType<DependencyObject>())
                Visit(item, map);
        }

        if (node is FrameworkElement fe)
        {
            if (fe.ToolTip is string tip && map.TryGetValue(tip, out var localizedTip))
                fe.ToolTip = localizedTip;
            if (fe.ContextMenu != null)
                Visit(fe.ContextMenu, map);
            var autoName = AutomationProperties.GetName(fe);
            if (!string.IsNullOrWhiteSpace(autoName) && map.TryGetValue(autoName, out var localizedAutoName))
                AutomationProperties.SetName(fe, localizedAutoName);
            var autoHelp = AutomationProperties.GetHelpText(fe);
            if (!string.IsNullOrWhiteSpace(autoHelp) && map.TryGetValue(autoHelp, out var localizedAutoHelp))
                AutomationProperties.SetHelpText(fe, localizedAutoHelp);
        }

        foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
            Visit(child, map);
        if (node is ContentControl contentControl && contentControl.Content is DependencyObject childContent)
            Visit(childContent, map);
    }

    public static string CurrentLanguage { get; set; } = "pt-BR";

    public static string TranslateLevel(string level, string? language = null)
    {
        var lang = language ?? CurrentLanguage;
        if (IsEnglish(lang))
        {
            return level switch
            {
                "ERRO" => "ERROR",
                _ => level
            };
        }
        if (IsSpanish(lang))
        {
            return level switch
            {
                "ERRO" => "ERROR",
                "WARN" => "AVISO",
                _ => level
            };
        }
        return level;
    }

    public static string TranslateLog(string message, string? language = null)
    {
        if (string.IsNullOrEmpty(message)) return message;

        var lang = language ?? CurrentLanguage;
        if (!IsEnglish(lang) && !IsSpanish(lang))
            return message;

        try
        {
            if (IsEnglish(lang))
            {
                if (LogPhrasesEnglish.TryGetValue(message, out var direct)) return direct;
                foreach (var pattern in LogPatterns)
                {
                    var match = pattern.Regex.Match(message);
                    if (match.Success)
                    {
                        return pattern.English(match);
                    }
                }
            }
            else if (IsSpanish(lang))
            {
                if (LogPhrasesSpanish.TryGetValue(message, out var direct)) return direct;
                foreach (var pattern in LogPatterns)
                {
                    var match = pattern.Regex.Match(message);
                    if (match.Success)
                    {
                        return pattern.Spanish(match);
                    }
                }
            }
        }
        catch
        {
            // Logging must never crash the application
        }

        return message;
    }

    private sealed record LogPattern(Regex Regex, Func<Match, string> English, Func<Match, string> Spanish);

    private static readonly Dictionary<string, string> LogPhrasesEnglish = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Rikeoware WPF iniciado com suporte a Memória e DF-Lock."] = "Rikeoware WPF started with Memory and DF-Lock support.",
        ["Injeção Memória: 0 flags ativas (marque a coluna 'Ativo' na lista para injetar)."] = "Memory Injection: 0 active flags (check the 'Active' column in the list to inject).",
        ["Modo seguro: aplicação limitada ao ClientAppSettings.json; injeção em memória desativada."] = "Safe mode: application limited to ClientAppSettings.json; memory injection disabled.",
        ["Discord Rich Presence conectado."] = "Discord Rich Presence connected.",
        ["Modo Fazenda ativado pelo usuário."] = "Farm Mode enabled by user.",
        ["Modo Fazenda desativado."] = "Farm Mode disabled.",
        ["Modo Fazenda: Roblox desconectou e ficou preso no modal de erro. Finalizando processo congelado..."] = "Farm Mode: Roblox disconnected and remained stuck on error modal. Terminating frozen process...",
        ["Deployment cancelado pelo usuário."] = "Deployment canceled by user.",
        ["[DF-Lock] 100% das flags restantes foram imunizadas no cluster localizado."] = "[DF-Lock] 100% of remaining flags were immunized in the located cluster.",
        ["Kill Switch: Travas de memória (DF-Lock) liberadas."] = "Kill Switch: Memory locks (DF-Lock) released.",
        ["[DF-Lock] Alerta: Nenhum ponteiro encontrado no Heap após tentativas. Ativando Watchdog contínuo como contingência."] = "[DF-Lock] Warning: No pointers found in Heap after attempts. Enabling continuous Watchdog as contingency.",
        ["[DF-Lock] Flags imunizadas com sucesso no Heap. Watchdog de contingência desativado."] = "[DF-Lock] Flags successfully immunized in Heap. Contingency Watchdog disabled.",
        ["Múltiplas instâncias: ROBLOX_singletonMutex mantido ativo."] = "Multiple instances: ROBLOX_singletonMutex kept active.",
        ["Múltiplas instâncias: ROBLOX_singletonMutex liberado."] = "Multiple instances: ROBLOX_singletonMutex released.",
        ["Logs copiados com sucesso para a área de transferência!"] = "Logs successfully copied to clipboard!",
        ["Logs copiados para a área de transferência!"] = "Logs copied to clipboard!",
        ["Auditoria da sessao copiada para a area de transferencia!"] = "Session audit copied to clipboard!",
        ["Nenhuma auditoria de sessao encontrada."] = "No session audit found.",
        ["Discord RPC estado: sem sessão ativa"] = "Discord RPC status: no active session"
    };

    private static readonly Dictionary<string, string> LogPhrasesSpanish = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Rikeoware WPF iniciado com suporte a Memória e DF-Lock."] = "Rikeoware WPF iniciado con soporte para Memoria y DF-Lock.",
        ["Injeção Memória: 0 flags ativas (marque a coluna 'Ativo' na lista para injetar)."] = "Inyección en Memoria: 0 flags activas (marca la columna 'Activa' en la lista para inyectar).",
        ["Modo seguro: aplicação limitada ao ClientAppSettings.json; injeção em memória desativada."] = "Modo seguro: aplicación limitada a ClientAppSettings.json; inyección en memoria desactivada.",
        ["Discord Rich Presence conectado."] = "Discord Rich Presence conectado.",
        ["Modo Fazenda ativado pelo usuário."] = "Modo Granja activado por el usuario.",
        ["Modo Fazenda desativado."] = "Modo Granja desactivado.",
        ["Modo Fazenda: Roblox desconectou e ficou preso no modal de erro. Finalizando processo congelado..."] = "Modo Granja: Roblox se desconectó y quedó atrapado en el modal de error. Finalizando proceso congelado...",
        ["Deployment cancelado pelo usuário."] = "Deployment cancelado por el usuario.",
        ["[DF-Lock] 100% das flags restantes foram imunizadas no cluster localizado."] = "[DF-Lock] El 100% de las flags restantes fueron inmunizadas en el clúster localizado.",
        ["Kill Switch: Travas de memória (DF-Lock) liberadas."] = "Interruptor de emergencia: Bloqueos de memoria (DF-Lock) liberados.",
        ["[DF-Lock] Alerta: Nenhum ponteiro encontrado no Heap após tentativas. Ativando Watchdog contínuo como contingência."] = "[DF-Lock] Advertencia: No se encontraron punteros en el Heap tras intentos. Activando Watchdog continuo como contingencia.",
        ["[DF-Lock] Flags imunizadas com sucesso no Heap. Watchdog de contingência desativado."] = "[DF-Lock] Flags inmunizadas con éxito en el Heap. Watchdog de contingencia desactivado.",
        ["Múltiplas instâncias: ROBLOX_singletonMutex mantido ativo."] = "Múltiples instancias: ROBLOX_singletonMutex mantenido activo.",
        ["Múltiplas instâncias: ROBLOX_singletonMutex liberado."] = "Múltiples instancias: ROBLOX_singletonMutex liberado.",
        ["Logs copiados com sucesso para a área de transferência!"] = "¡Registros copiados con éxito al portapapeles!",
        ["Logs copiados para a área de transferência!"] = "¡Registros copiados al portapapeles!",
        ["Auditoria da sessao copiada para a area de transferencia!"] = "¡Auditoría de sesión copiada al portapapeles!",
        ["Nenhuma auditoria de sessao encontrada."] = "No se encontró ninguna auditoría de sesión.",
        ["Discord RPC estado: sem sessão ativa"] = "Discord RPC estado: sin sesión activa"
    };

    private static string TranslateMemDetail(string suffix, string lang)
    {
        if (string.IsNullOrEmpty(suffix)) return suffix;
        if (lang == "en")
        {
            return suffix
                .Replace("em 1 processo", "in 1 process")
                .Replace("em ", "in ")
                .Replace(" processos", " processes")
                .Replace(" (imunizadas no Heap)", " (immunized in Heap)");
        }
        return suffix
            .Replace("em 1 processo", "en 1 proceso")
            .Replace("em ", "en ")
            .Replace(" processos", " procesos")
            .Replace(" (imunizadas no Heap)", " (inmunizadas en Heap)");
    }

    private static string TranslateFarmTarget(string target, string lang)
    {
        if (string.IsNullOrEmpty(target)) return target;
        if (lang == "en")
            return target.Replace("Servidor padrão", "Default server");
        return target.Replace("Servidor padrão", "Servidor predeterminado");
    }

    private static string TranslateHotkeyMode(string mode, string lang)
    {
        if (string.IsNullOrEmpty(mode)) return mode;
        if (lang == "en")
            return mode.Replace("memória", "memory");
        return mode.Replace("memória", "memoria");
    }

    private static readonly LogPattern[] LogPatterns = new LogPattern[]
    {
        // Memória / Roblox connection
        new(
            new Regex(@"^Memória: Conectado ao Roblox \(PID (\d+), Base: (0x[0-9A-Fa-f]+), Versão: (.+)\)$", RegexOptions.Compiled),
            m => $"Memory: Connected to Roblox (PID {m.Groups[1].Value}, Base: {m.Groups[2].Value}, Version: {m.Groups[3].Value})",
            m => $"Memoria: Conectado a Roblox (PID {m.Groups[1].Value}, Base: {m.Groups[2].Value}, Versión: {m.Groups[3].Value})"
        ),
        new(
            new Regex(@"^Memória: Conectado ao PID (\d+), mas o endereço Base não pôde ser resolvido\.$", RegexOptions.Compiled),
            m => $"Memory: Connected to PID {m.Groups[1].Value}, but Base address could not be resolved.",
            m => $"Memoria: Conectado al PID {m.Groups[1].Value}, pero la dirección Base no se pudo resolver."
        ),
        new(
            new Regex(@"^Memória: (\d+) RVAs carregados do cache local para (.+?) \(0ms\)\.$", RegexOptions.Compiled),
            m => $"Memory: {m.Groups[1].Value} RVAs loaded from local cache for {m.Groups[2].Value} (0ms).",
            m => $"Memoria: {m.Groups[1].Value} RVAs cargados de la caché local para {m.Groups[2].Value} (0ms)."
        ),
        new(
            new Regex(@"^Memória: (\d+) RVAs obtidos da nuvem para (.+?)\.$", RegexOptions.Compiled),
            m => $"Memory: {m.Groups[1].Value} RVAs fetched from cloud for {m.Groups[2].Value}.",
            m => $"Memoria: {m.Groups[1].Value} RVAs obtenidos de la nube para {m.Groups[2].Value}."
        ),
        new(
            new Regex(@"^Memória: Nova versão do Roblox detectada \((.+?)\)\. Executando AOB Scanner local\.\.\.$", RegexOptions.Compiled),
            m => $"Memory: New Roblox version detected ({m.Groups[1].Value}). Running local AOB Scanner...",
            m => $"Memoria: Nueva versión de Roblox detectada ({m.Groups[1].Value}). Ejecutando AOB Scanner local..."
        ),
        new(
            new Regex(@"^Memória: (\d+) RVAs resolvidos com sucesso via AOB Scanner para (.+?) em (.+?)ms\.$", RegexOptions.Compiled),
            m => $"Memory: {m.Groups[1].Value} RVAs successfully resolved via AOB Scanner for {m.Groups[2].Value} in {m.Groups[3].Value}ms.",
            m => $"Memoria: {m.Groups[1].Value} RVAs resueltos con éxito mediante AOB Scanner para {m.Groups[2].Value} en {m.Groups[3].Value}ms."
        ),
        new(
            new Regex(@"^Memória: (\d+) RVAs carregados da baseline embutida \(Versão: (.+?)\)\.$", RegexOptions.Compiled),
            m => $"Memory: {m.Groups[1].Value} RVAs loaded from built-in baseline (Version: {m.Groups[2].Value}).",
            m => $"Memoria: {m.Groups[1].Value} RVAs cargados de la base incorporada (Versión: {m.Groups[2].Value})."
        ),
        new(
            new Regex(@"^Memória: (\d+) RVAs carregados do cache local \(Versão: (.+?)\)\.$", RegexOptions.Compiled),
            m => $"Memory: {m.Groups[1].Value} RVAs loaded from local cache (Version: {m.Groups[2].Value}).",
            m => $"Memoria: {m.Groups[1].Value} RVAs cargados de la caché local (Versión: {m.Groups[2].Value})."
        ),
        new(
            new Regex(@"^Memória: (\d+) RVAs carregados do baseline embutido \(Versão: (.+?)\)\.$", RegexOptions.Compiled),
            m => $"Memory: {m.Groups[1].Value} RVAs loaded from built-in baseline (Version: {m.Groups[2].Value}).",
            m => $"Memoria: {m.Groups[1].Value} RVAs cargados de la base incorporada (Versión: {m.Groups[2].Value})."
        ),
        new(
            new Regex(@"^Memória: (\d+) offsets RVA sincronizados de (.+?) \(Versão: (.+?)\)\.$", RegexOptions.Compiled),
            m => $"Memory: {m.Groups[1].Value} RVA offsets synchronized from {m.Groups[2].Value} (Version: {m.Groups[3].Value}).",
            m => $"Memoria: {m.Groups[1].Value} desplazamientos RVA sincronizados desde {m.Groups[2].Value} (Versión: {m.Groups[3].Value})."
        ),
        new(
            new Regex(@"^Injecao Memoria bloqueada por seguranca: Versao do Roblox em execucao \((.+?)\) nao coincide com a versao dos offsets \((.+?)\)\. As flags permanecem ativas via ClientAppSettings\.json\.$", RegexOptions.Compiled),
            m => $"Memory injection blocked for safety: Running Roblox version ({m.Groups[1].Value}) does not match offsets version ({m.Groups[2].Value}). Flags remain active via ClientAppSettings.json.",
            m => $"Inyección en memoria bloqueada por seguridad: La versión de Roblox en ejecución ({m.Groups[1].Value}) no coincide con la de los offsets ({m.Groups[2].Value}). Las flags siguen activas vía ClientAppSettings.json."
        ),
        new(
            new Regex(@"^Memória \(PID (\d+)\): (\d+) flag\(s\) restauradas para os valores padrão na RAM\.$", RegexOptions.Compiled),
            m => $"Memory (PID {m.Groups[1].Value}): {m.Groups[2].Value} flag(s) restored to default values in RAM.",
            m => $"Memoria (PID {m.Groups[1].Value}): {m.Groups[2].Value} flag(s) restauradas a valores predeterminados en RAM."
        ),

        // AOB Scanner
        new(
            new Regex(@"^AOB Scanner Manual acionado para PID (\d+) \(Versão: (.+?)\)\. Iniciando varredura profunda\.\.\.$", RegexOptions.Compiled),
            m => $"Manual AOB Scanner triggered for PID {m.Groups[1].Value} (Version: {m.Groups[2].Value}). Starting deep scan...",
            m => $"AOB Scanner Manual activado para PID {m.Groups[1].Value} (Versión: {m.Groups[2].Value}). Iniciando escaneo profundo..."
        ),
        new(
            new Regex(@"^AOB Scanner Manual concluído: (\d+) RVAs resolvidos para (.+?) em (.+?)ms\.$", RegexOptions.Compiled),
            m => $"Manual AOB Scanner completed: {m.Groups[1].Value} RVAs resolved for {m.Groups[2].Value} in {m.Groups[3].Value}ms.",
            m => $"AOB Scanner Manual completado: {m.Groups[1].Value} RVAs resueltos para {m.Groups[2].Value} en {m.Groups[3].Value}ms."
        ),
        new(
            new Regex(@"^\[AOB Scanner\] Sucesso: (\d+) RVAs extraidos em (.+?)ms \(FFlagList RVA: (0x[0-9A-Fa-f]+), ToValue: (0x[0-9A-Fa-f]+)\)\.$", RegexOptions.Compiled),
            m => $"[AOB Scanner] Success: {m.Groups[1].Value} RVAs extracted in {m.Groups[2].Value}ms (FFlagList RVA: {m.Groups[3].Value}, ToValue: {m.Groups[4].Value}).",
            m => $"[AOB Scanner] Éxito: {m.Groups[1].Value} RVAs extraídos en {m.Groups[2].Value}ms (FFlagList RVA: {m.Groups[3].Value}, ToValue: {m.Groups[4].Value})."
        ),
        new(
            new Regex(@"^\[AOB Scanner\] Concluido com apenas (\d+) flags identificadas \(abaixo do limiar esperado\)\.$", RegexOptions.Compiled),
            m => $"[AOB Scanner] Completed with only {m.Groups[1].Value} flags identified (below expected threshold).",
            m => $"[AOB Scanner] Completado con solo {m.Groups[1].Value} flags identificadas (por debajo del umbral esperado)."
        ),

        // DF-Lock
        new(
            new Regex(@"^\[DF-Lock\] (\d+) flags ativas imunizadas no Heap em (\d+)ms(?:\s*\(cluster localizado:\s*([\d\.]+)%\))? \(0x01 Patch\)\.$", RegexOptions.Compiled),
            m => $"[DF-Lock] {m.Groups[1].Value} active flags immunized in Heap in {m.Groups[2].Value}ms{(m.Groups[3].Success ? $" (cluster located: {m.Groups[3].Value}%)" : "")} (0x01 Patch).",
            m => $"[DF-Lock] {m.Groups[1].Value} flags activas inmunizadas en Heap en {m.Groups[2].Value}ms{(m.Groups[3].Success ? $" (clúster localizado: {m.Groups[3].Value}%)" : "")} (0x01 Patch)."
        ),
        new(
            new Regex(@"^\[DF-Lock\] Quick Probe: (\d+) flags re-imunizadas instantaneamente no Heap em (\d+)ms \(0x01 Patch\)\.$", RegexOptions.Compiled),
            m => $"[DF-Lock] Quick Probe: {m.Groups[1].Value} flags instantly re-immunized in Heap in {m.Groups[2].Value}ms (0x01 Patch).",
            m => $"[DF-Lock] Quick Probe: {m.Groups[1].Value} flags re-inmunizadas instantáneamente en Heap en {m.Groups[2].Value}ms (0x01 Patch)."
        ),
        new(
            new Regex(@"^\[DF-Lock\] Primeiro ponteiro localizado em (0x[0-9A-Fa-f]+)\. Executando busca focada em cluster \(janela de 4MB: (0x[0-9A-Fa-f]+) - (0x[0-9A-Fa-f]+)\)\.\.\.$", RegexOptions.Compiled),
            m => $"[DF-Lock] First pointer located at {m.Groups[1].Value}. Executing cluster-focused search (4MB window: {m.Groups[2].Value} - {m.Groups[3].Value})...",
            m => $"[DF-Lock] Primer puntero ubicado en {m.Groups[1].Value}. Ejecutando búsqueda enfocada en clúster (ventana de 4MB: {m.Groups[2].Value} - {m.Groups[3].Value})..."
        ),
        new(
            new Regex(@"^\[DF-Lock\] (\d+) flag\(s\) restantes nao encontradas no cluster; continuando varredura completa de heap \(fallback\)\.\.\.$", RegexOptions.Compiled),
            m => $"[DF-Lock] {m.Groups[1].Value} remaining flag(s) not found in cluster; continuing full heap scan (fallback)...",
            m => $"[DF-Lock] {m.Groups[1].Value} flag(s) restantes no encontradas en el clúster; continuando escaneo completo de heap (fallback)..."
        ),
        new(
            new Regex(@"^\[DF-Lock\] (\d+) flag\(s\) des-imunizadas \(restauradas para o estado original no Heap\)\.$", RegexOptions.Compiled),
            m => $"[DF-Lock] {m.Groups[1].Value} flag(s) de-immunized (restored to original state in Heap).",
            m => $"[DF-Lock] {m.Groups[1].Value} flag(s) des-inmunizadas (restauradas a su estado original en Heap)."
        ),
        new(
            new Regex(@"^DF-Lock \(PID (\d+)\): (\d+) flag\(s\) re-travadas apos reset da engine\.$", RegexOptions.Compiled),
            m => $"DF-Lock (PID {m.Groups[1].Value}): {m.Groups[2].Value} flag(s) re-locked after engine reset.",
            m => $"DF-Lock (PID {m.Groups[1].Value}): {m.Groups[2].Value} flag(s) re-bloqueadas tras reinicio del motor."
        ),

        // Watchdog
        new(
            new Regex(@"^\[Watchdog\] (\d+) flag\(s\) divergente\(s\) reaplicadas na RAM \((\d+) re-imunizadas no Heap\)\.$", RegexOptions.Compiled),
            m => $"[Watchdog] {m.Groups[1].Value} diverging flag(s) reapplied in RAM ({m.Groups[2].Value} re-immunized in Heap).",
            m => $"[Watchdog] {m.Groups[1].Value} flag(s) divergente(s) reaplicadas en RAM ({m.Groups[2].Value} re-inmunizadas en Heap)."
        ),

        // Memory injection
        new(
            new Regex(@"^Injeção Memória: (\d+) aplicadas na RAM(.*)\.$", RegexOptions.Compiled),
            m => $"Memory Injection: {m.Groups[1].Value} applied to RAM{TranslateMemDetail(m.Groups[2].Value, "en")}.",
            m => $"Inyección en Memoria: {m.Groups[1].Value} aplicadas en RAM{TranslateMemDetail(m.Groups[2].Value, "es")}."
        ),

        // FastFlags JSON file
        new(
            new Regex(@"^FastFlags ativas via ClientAppSettings\.json \((\d+) versão\(ões\)\)\. Prontas para jogar com carregamento nativo\.$", RegexOptions.Compiled),
            m => $"Active FastFlags via ClientAppSettings.json ({m.Groups[1].Value} version(s)). Ready to play with native loading.",
            m => $"FastFlags activas mediante ClientAppSettings.json ({m.Groups[1].Value} versión(es)). Listas para jugar con carga nativa."
        ),

        // Roblox service events
        new(
            new Regex(@"^Roblox: versão preferida definida para (.+?)\.$", RegexOptions.Compiled),
            m => $"Roblox: preferred version set to {m.Groups[1].Value}.",
            m => $"Roblox: versión preferida establecida en {m.Groups[1].Value}."
        ),
        new(
            new Regex(@"^Roblox: Janela e fila de mensagens prontas em (\d+)ms \(PID (\d+)\)\.$", RegexOptions.Compiled),
            m => $"Roblox: Window and message queue ready in {m.Groups[1].Value}ms (PID {m.Groups[2].Value}).",
            m => $"Roblox: Ventana y cola de mensajes listas en {m.Groups[1].Value}ms (PID {m.Groups[2].Value})."
        ),
        new(
            new Regex(@"^Roblox: Timeout de seguranca \((\d+)ms\) acionado para PID (\d+); prosseguindo com injecao\.$", RegexOptions.Compiled),
            m => $"Roblox: Safety timeout ({m.Groups[1].Value}ms) triggered for PID {m.Groups[2].Value}; proceeding with injection.",
            m => $"Roblox: Tiempo de espera de seguridad ({m.Groups[1].Value}ms) activado para PID {m.Groups[2].Value}; continuando con la inyección."
        ),
        new(
            new Regex(@"^Roblox: registro roblox-player ausente ou desatualizado; usando (.+?) diretamente\.$", RegexOptions.Compiled),
            m => $"Roblox: roblox-player registry entry missing or outdated; using {m.Groups[1].Value} directly.",
            m => $"Roblox: registro roblox-player ausente o desactualizado; usando {m.Groups[1].Value} directamente."
        ),

        // Accounts
        new(
            new Regex(@"^Conta (.+?): navegador isolado iniciado\.$", RegexOptions.Compiled),
            m => $"Account {m.Groups[1].Value}: isolated browser started.",
            m => $"Cuenta {m.Groups[1].Value}: navegador aislado iniciado."
        ),
        new(
            new Regex(@"^Conta (.+?): Roblox iniciado no processo (\d+)\.$", RegexOptions.Compiled),
            m => $"Account {m.Groups[1].Value}: Roblox started in process {m.Groups[2].Value}.",
            m => $"Cuenta {m.Groups[1].Value}: Roblox iniciado en proceso {m.Groups[2].Value}."
        ),
        new(
            new Regex(@"^Conta (.+?): gerando ticket de autenticação\.\.\.$", RegexOptions.Compiled),
            m => $"Account {m.Groups[1].Value}: generating authentication ticket...",
            m => $"Cuenta {m.Groups[1].Value}: generando ticket de autenticación..."
        ),
        new(
            new Regex(@"^Conta (.+?): preparando inicialização do Roblox\.\.\.$", RegexOptions.Compiled),
            m => $"Account {m.Groups[1].Value}: preparing Roblox startup...",
            m => $"Cuenta {m.Groups[1].Value}: preparando inicio de Roblox..."
        ),
        new(
            new Regex(@"^Conta (.+?): iniciando Roblox via protocolo roblox-player\.\.\.$", RegexOptions.Compiled),
            m => $"Account {m.Groups[1].Value}: launching Roblox via roblox-player protocol...",
            m => $"Cuenta {m.Groups[1].Value}: iniciando Roblox vía protocolo roblox-player..."
        ),
        new(
            new Regex(@"^Conta adicionada com sucesso: @(.+?) \(ID (\d+)\) via Chromium\.$", RegexOptions.Compiled),
            m => $"Account added successfully: @{m.Groups[1].Value} (ID {m.Groups[2].Value}) via Chromium.",
            m => $"Cuenta añadida con éxito: @{m.Groups[1].Value} (ID {m.Groups[2].Value}) mediante Chromium."
        ),

        // Backups
        new(
            new Regex(@"^Backup automático criado antes da aplicação \((.+?)\)\.$", RegexOptions.Compiled),
            m => $"Automatic backup created before applying ({m.Groups[1].Value}).",
            m => $"Copia de seguridad automática creada antes de aplicar ({m.Groups[1].Value})."
        ),
        new(
            new Regex(@"^Backup completo exportado para (.+?) \((\d+) arquivos incluídos\)\.$", RegexOptions.Compiled),
            m => $"Full backup exported to {m.Groups[1].Value} ({m.Groups[2].Value} files included).",
            m => $"Copia de seguridad completa exportada a {m.Groups[1].Value} ({m.Groups[2].Value} archivos incluidos)."
        ),
        new(
            new Regex(@"^Backup completo importado com sucesso de (.+?) \((\d+) arquivos restaurados\)\.$", RegexOptions.Compiled),
            m => $"Full backup successfully imported from {m.Groups[1].Value} ({m.Groups[2].Value} files restored).",
            m => $"Copia de seguridad completa importada con éxito de {m.Groups[1].Value} ({m.Groups[2].Value} archivos restaurados)."
        ),

        // Farm Mode
        new(
            new Regex(@"^Modo Fazenda: Servidor original fechou\. Auto-Hop executado para servidor BR \((\d+)ms\)\.$", RegexOptions.Compiled),
            m => $"Farm Mode: Original server closed. Auto-Hop executed to BR server ({m.Groups[1].Value}ms).",
            m => $"Modo Granja: Servidor original cerrado. Auto-Hop ejecutado a servidor BR ({m.Groups[1].Value}ms)."
        ),
        new(
            new Regex(@"^Modo Fazenda: nenhum servidor BR disponível abaixo de (\d+)ms\.$", RegexOptions.Compiled),
            m => $"Farm Mode: no BR server available below {m.Groups[1].Value}ms.",
            m => $"Modo Granja: ningún servidor BR disponible por debajo de {m.Groups[1].Value}ms."
        ),
        new(
            new Regex(@"^Modo Fazenda: Pulso Anti-AFK enviado com sucesso para (\d+) janela\(s\) do Roblox\.$", RegexOptions.Compiled),
            m => $"Farm Mode: Anti-AFK pulse successfully sent to {m.Groups[1].Value} Roblox window(s).",
            m => $"Modo Granja: Pulso Anti-AFK enviado con éxito a {m.Groups[1].Value} ventana(s) de Roblox."
        ),
        new(
            new Regex(@"^Modo Fazenda: Executando auto-rejoin para Place (\d+)(?: \((.+?)\))?$", RegexOptions.Compiled),
            m => $"Farm Mode: Executing auto-rejoin for Place {m.Groups[1].Value}{(m.Groups[2].Success ? $" ({TranslateFarmTarget(m.Groups[2].Value, "en")})" : "")}",
            m => $"Modo Granja: Ejecutando auto-rejoin para Place {m.Groups[1].Value}{(m.Groups[2].Success ? $" ({TranslateFarmTarget(m.Groups[2].Value, "es")})" : "")}"
        ),

        // Session audit
        new(
            new Regex(@"^\[AUDIT\] Nova sessao iniciada \(PID (\d+), Arquivo: (.+?)\)\.$", RegexOptions.Compiled),
            m => $"[AUDIT] New session started (PID {m.Groups[1].Value}, File: {m.Groups[2].Value}).",
            m => $"[AUDIT] Nueva sesión iniciada (PID {m.Groups[1].Value}, Archivo: {m.Groups[2].Value})."
        ),
        new(
            new Regex(@"^\[AUDIT\] Sessao finalizada \((.+?)\)\. Auditoria salva em (.+?) \(SHA-256: (.+?)\)\.$", RegexOptions.Compiled),
            m => $"[AUDIT] Session finished ({m.Groups[1].Value}). Audit saved to {m.Groups[2].Value} (SHA-256: {m.Groups[3].Value}).",
            m => $"[AUDIT] Sesión finalizada ({m.Groups[1].Value}). Auditoría guardada en {m.Groups[2].Value} (SHA-256: {m.Groups[3].Value})."
        ),
        new(
            new Regex(@"^Sessões: relatório exportado para (.+?)\.$", RegexOptions.Compiled),
            m => $"Sessions: report exported to {m.Groups[1].Value}.",
            m => $"Sesiones: informe exportado a {m.Groups[1].Value}."
        ),

        // Hardware & Deployment
        new(
            new Regex(@"^Hardware detectado: (.+?) \[Classificação: (.+?)\]$", RegexOptions.Compiled),
            m => $"Hardware detected: {m.Groups[1].Value} [Tier: {m.Groups[2].Value}]",
            m => $"Hardware detectado: {m.Groups[1].Value} [Clasificación: {m.Groups[2].Value}]"
        ),
        new(
            new Regex(@"^Deployment: versão compatível (.+?) sincronizada com sucesso\.$", RegexOptions.Compiled),
            m => $"Deployment: compatible version {m.Groups[1].Value} successfully synchronized.",
            m => $"Deployment: versión compatible {m.Groups[1].Value} sincronizada con éxito."
        ),
        new(
            new Regex(@"^Otimizador de texturas: (\d+) versão\(ões\) modificada\(s\)\. Backup criado\.$", RegexOptions.Compiled),
            m => $"Texture optimizer: {m.Groups[1].Value} version(s) modified. Backup created.",
            m => $"Optimizador de texturas: {m.Groups[1].Value} versión(es) modificada(s). Copia de seguridad creada."
        ),
        new(
            new Regex(@"^Configurações recuperadas automaticamente a partir de (.+?)\.$", RegexOptions.Compiled),
            m => $"Settings automatically recovered from {m.Groups[1].Value}.",
            m => $"Configuración recuperada automáticamente a partir de {m.Groups[1].Value}."
        ),
        new(
            new Regex(@"^Configurações migradas para o schema (.+?); backup salvo em (.+?)\.$", RegexOptions.Compiled),
            m => $"Settings migrated to schema {m.Groups[1].Value}; backup saved to {m.Groups[2].Value}.",
            m => $"Configuración migrada al esquema {m.Groups[1].Value}; copia guardada en {m.Groups[2].Value}."
        ),

        // Hotkeys
        new(
            new Regex(@"^\[HOTKEY\] Pulso (.+?) → (.+?)( \((?:memória|JSON)\))\.$", RegexOptions.Compiled),
            m => $"[HOTKEY] Pulse {m.Groups[1].Value} → {m.Groups[2].Value}{TranslateHotkeyMode(m.Groups[3].Value, "en")}.",
            m => $"[HOTKEY] Pulso {m.Groups[1].Value} → {m.Groups[2].Value}{TranslateHotkeyMode(m.Groups[3].Value, "es")}."
        ),
        new(
            new Regex(@"^\[HOTKEY\] Pulso (.+?) concluído\.(.*)$", RegexOptions.Compiled),
            m => $"[HOTKEY] Pulse {m.Groups[1].Value} completed.{m.Groups[2].Value}",
            m => $"[HOTKEY] Pulso {m.Groups[1].Value} completado.{m.Groups[2].Value}"
        ),

        // Discord RPC
        new(
            new Regex(@"^Discord RPC estado: jogando \(Place (\d+)\)$", RegexOptions.Compiled),
            m => $"Discord RPC status: playing (Place {m.Groups[1].Value})",
            m => $"Discord RPC estado: jugando (Place {m.Groups[1].Value})"
        ),

        // Common errors / warnings
        new(
            new Regex(@"^Falha ao mesclar FastFlags em (.+?): (.+)$", RegexOptions.Compiled),
            m => $"Failed to merge FastFlags in {m.Groups[1].Value}: {m.Groups[2].Value}",
            m => $"Error al combinar FastFlags en {m.Groups[1].Value}: {m.Groups[2].Value}"
        ),
        new(
            new Regex(@"^Falha ao gravar FastFlags em (.+?): (.+)$", RegexOptions.Compiled),
            m => $"Failed to write FastFlags to {m.Groups[1].Value}: {m.Groups[2].Value}",
            m => $"Error al guardar FastFlags en {m.Groups[1].Value}: {m.Groups[2].Value}"
        ),
        new(
            new Regex(@"^Falha ao restaurar FastFlags em (.+?): (.+)$", RegexOptions.Compiled),
            m => $"Failed to restore FastFlags in {m.Groups[1].Value}: {m.Groups[2].Value}",
            m => $"Error al restaurar FastFlags en {m.Groups[1].Value}: {m.Groups[2].Value}"
        ),
        new(
            new Regex(@"^Falha ao limpar FastFlags: (.+)$", RegexOptions.Compiled),
            m => $"Failed to clear FastFlags: {m.Groups[1].Value}",
            m => $"Error al limpiar FastFlags: {m.Groups[1].Value}"
        ),
        new(
            new Regex(@"^Não foi possível ler settings\.json: (.+)$", RegexOptions.Compiled),
            m => $"Unable to read settings.json: {m.Groups[1].Value}",
            m => $"No se pudo leer settings.json: {m.Groups[1].Value}"
        ),
        new(
            new Regex(@"^Não foi possível importar o perfil: (.+)$", RegexOptions.Compiled),
            m => $"Unable to import profile: {m.Groups[1].Value}",
            m => $"No se pudo importar el perfil: {m.Groups[1].Value}"
        ),
        new(
            new Regex(@"^Não foi possível ler FastFlags: (.+)$", RegexOptions.Compiled),
            m => $"Unable to read FastFlags: {m.Groups[1].Value}",
            m => $"No se pudo leer FastFlags: {m.Groups[1].Value}"
        ),
        new(
            new Regex(@"^Game Hub: falha ao adicionar jogo \((.+?)\)\.$", RegexOptions.Compiled),
            m => $"Game Hub: failed to add game ({m.Groups[1].Value}).",
            m => $"Game Hub: error al añadir juego ({m.Groups[1].Value})."
        ),
        new(
            new Regex(@"^Game Hub: falha ao iniciar (.+?) \((.+?)\)\.$", RegexOptions.Compiled),
            m => $"Game Hub: failed to launch {m.Groups[1].Value} ({m.Groups[2].Value}).",
            m => $"Game Hub: error al iniciar {m.Groups[1].Value} ({m.Groups[2].Value})."
        ),
        new(
            new Regex(@"^Versions: reparo falhou \((.+?)\)\.$", RegexOptions.Compiled),
            m => $"Versions: repair failed ({m.Groups[1].Value}).",
            m => $"Versiones: error en la reparación ({m.Groups[1].Value})."
        ),
        new(
            new Regex(@"^Versions: falha ao abrir pasta \((.+?)\)\.$", RegexOptions.Compiled),
            m => $"Versions: failed to open folder ({m.Groups[1].Value}).",
            m => $"Versiones: error al abrir carpeta ({m.Groups[1].Value})."
        ),
        new(
            new Regex(@"^Versions: falha ao gravar FastFlags ao alternar versão \((.+?)\)\.$", RegexOptions.Compiled),
            m => $"Versions: failed to write FastFlags when switching versions ({m.Groups[1].Value}).",
            m => $"Versiones: error al guardar FastFlags al cambiar de versión ({m.Groups[1].Value})."
        ),
        new(
            new Regex(@"^Versions: consulta falhou \((.+?)\)\.$", RegexOptions.Compiled),
            m => $"Versions: check failed ({m.Groups[1].Value}).",
            m => $"Versiones: error en la consulta ({m.Groups[1].Value})."
        ),
        new(
            new Regex(@"^Falha ao abrir pasta de sessoes: (.+)$", RegexOptions.Compiled),
            m => $"Failed to open sessions folder: {m.Groups[1].Value}",
            m => $"Error al abrir la carpeta de sesiones: {m.Groups[1].Value}"
        ),
        new(
            new Regex(@"^Erro ao acessar a área de transferência do Windows: (.+)$", RegexOptions.Compiled),
            m => $"Error accessing Windows clipboard: {m.Groups[1].Value}",
            m => $"Error al acceder al portapapeles de Windows: {m.Groups[1].Value}"
        ),
        new(
            new Regex(@"^Erro ao copiar auditoria de sessao: (.+)$", RegexOptions.Compiled),
            m => $"Error copying session audit: {m.Groups[1].Value}",
            m => $"Error al copiar la auditoría de sesión: {m.Groups[1].Value}"
        ),
        new(
            new Regex(@"^Discord RPC: (.+)$", RegexOptions.Compiled),
            m => $"Discord RPC: {m.Groups[1].Value}",
            m => $"Discord RPC: {m.Groups[1].Value}"
        ),
        new(
            new Regex(@"^Inicialização: (.+)$", RegexOptions.Compiled),
            m => $"Startup: {m.Groups[1].Value}",
            m => $"Inicio: {m.Groups[1].Value}"
        )
    };
}
