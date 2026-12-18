(() => {
  const PAGE_TITLES_I18N = {
    "pt-BR": { dashboard: "Dashboard", accounts: "Contas", servers: "Servidores", fastflags: "FastFlags", presets: "Presets", tweaks: "Tweaks", versions: "Versões", integrations: "Integrações", logs: "Logs", settings: "Configurações", accessibility: "Acessibilidade" },
    "en-US": { dashboard: "Dashboard", accounts: "Accounts", servers: "Servers", fastflags: "FastFlags", presets: "Presets", tweaks: "Tweaks", versions: "Versions", integrations: "Integrations", logs: "Logs", settings: "Settings", accessibility: "Accessibility" },
    "es-ES": { dashboard: "Dashboard", accounts: "Cuentas", servers: "Servidores", fastflags: "FastFlags", presets: "Presets", tweaks: "Tweaks", versions: "Versiones", integrations: "Integraciones", logs: "Registros", settings: "Configuración", accessibility: "Accesibilidad" }
  };
  const PAGE_TITLES = PAGE_TITLES_I18N["pt-BR"];

  const UI_I18N = {
    "en-US": {
      "Menu": "Menu", "Visão geral": "Overview", "Jogar": "Play", "Contas": "Accounts", "Servidores": "Servers",
      "Configurar": "Configure", "Versões": "Versions", "Ferramentas": "Tools", "Integrações": "Integrations",
      "Sistema": "System", "Configurações": "Settings", "Acessibilidade": "Accessibility",
      "Motor": "Engine", "Sincronizando motor…": "Syncing engine…", "Roblox em execução": "Roblox running",
      "Roblox não detectado": "Roblox not detected", "Offsets sincronizadas": "Offsets synced", "Cache local": "Local cache",
      "Desativar Natal": "Disable Christmas", "Buscar comandos, flags ou abas…": "Search commands, flags or tabs…",
      "Pronto para iniciar": "Ready to launch", "Verificando ambiente…": "Checking environment…",
      "Verificando compatibilidade…": "Checking compatibility…", "Iniciar Roblox": "Launch Roblox",
      "Sincronizar versão": "Sync version", "Atualizar offsets": "Update offsets", "Aplicar flags": "Apply flags",
      "Limpar antigas": "Clean old builds", "Kill switch": "Kill switch", "Cliente": "Client",
      "Fechado": "Closed", "Em execução": "Running", "Aguardando processo": "Waiting for process",
      "Experiência": "Experience", "Nenhum lugar ativo": "No active place", "Servidor": "Server",
      "Nenhuma região disponível": "No region available", "FastFlags ativas": "Active FastFlags",
      "Jogos salvos": "Saved games", "Inicie direto nas suas experiências favoritas": "Launch directly into your favorite experiences",
      "+ Adicionar": "+ Add", "Comandos rápidos": "Quick commands", "Auto-Tune IA": "AI Auto-Tune",
      "Servidor SP": "SP Server", "Atividade da sessão": "Session activity", "Últimos eventos do motor": "Latest engine events",
      "Aguardando eventos da sessão…": "Waiting for session events…", "Em jogo": "In game", "Standby": "Standby",
      "Personalização": "Personalization", "Aparência do Rikeoware, idioma, cores e navegação": "Rikeoware look, language, colors and navigation",
      "Idioma da interface": "Interface language", "Português, inglês ou espanhol": "Portuguese, English or Spanish",
      "Tema da aplicação": "App theme", "Modo escuro ou claro": "Dark or light mode",
      "Escuro": "Dark", "Claro": "Light", "Sistema": "System",
      "Tema Especial de Natal": "Special Christmas Theme",
      "Temporário: ativa guirlanda, neve e enfeites (desative aqui ou no topo)": "Temporary: enables garland, snow and ornaments (toggle here or top bar)",
      "Cor de destaque": "Accent color", "Monocromático ou sutil": "Monochrome or subtle",
      "Cor personalizada (Hex)": "Custom color (Hex)", "Padrão": "Default",
      "Densidade da interface": "UI density", "Confortável ou compacta": "Comfortable or compact",
      "Confortável": "Comfortable", "Compacta": "Compact",
      "Modo de navegação": "Navigation mode", "Alterne entre sidebar clássica e dock flutuante": "Switch between classic sidebar and floating dock",
      "Navegação lateral": "Sidebar navigation", "Dock flutuante (macOS)": "Floating dock (macOS)",
      "Lembrar posição e tamanho da janela": "Remember window position and size",
      "Reabre no mesmo monitor e layout": "Reopens on the same monitor and layout",
      "Página inicial": "Start page", "Qual tela abre ao iniciar": "Which screen opens on startup",
      "Plano de fundo": "Background", "Aurora líquida, nenhum ou imagem local": "Liquid aurora, none or local image",
      "Vidro Líquido Animado": "Animated Liquid Glass", "Nenhum": "None", "Imagem personalizada": "Custom image", "Escolher": "Choose",
      "Experiência e otimização de PC": "PC experience & optimization",
      "Desempenho e FastFlags": "Performance & FastFlags",
      "Suporte e manutenção": "Support & maintenance", "Diagnóstico, histórico, sessões, limpeza e backup completo": "Diagnostics, history, sessions, cleanup and full backup",
      "Tutorial guiado com voz": "Voice-guided tutorial", "Tour interativo pelas principais abas do Rikeoware": "Interactive tour across Rikeoware tabs",
      "Rever tutorial": "Replay tutorial", "Migrar configurações do Rikeoware": "Migrate Rikeoware settings",
      "Importa suas flags, presets, contas e preferências antigas para o Rikeoware": "Imports your legacy flags, presets, accounts and settings into Rikeoware",
      "Migrar agora": "Migrate now", "Diagnóstico do sistema": "System diagnostics",
      "Verifica Roblox, FastFlags, memória e integrações": "Checks Roblox, FastFlags, memory and integrations",
      "Executar diagnóstico": "Run diagnostics",
      "Preferências da aplicação e do mecanismo de FastFlags.": "Application and FastFlags engine preferences.",
      "Roblox e offsets pareados.": "Roblox and offsets matched.",
      "Roblox desatualizado — clique em Sincronizar versão.": "Roblox outdated — click Sync version.",
      "Offsets em fallback local (JSON + AOB).": "Local fallback offsets active (JSON + AOB).",
      "Pronto para iniciar.": "Ready to launch.",
      "Versão compatível instalada e pronta.": "Compatible version installed and ready.",
      "Limpar Roblox": "Clean Roblox",
      "Limpar Studio": "Clean Studio"
    },
    "es-ES": {
      "Menu": "Menú", "Visão geral": "Resumen", "Jogar": "Jugar", "Contas": "Cuentas", "Servidores": "Servidores",
      "Configurar": "Configurar", "Versões": "Versiones", "Ferramentas": "Herramientas", "Integrações": "Integraciones",
      "Sistema": "Sistema", "Configurações": "Configuración", "Acessibilidade": "Accesibilidad",
      "Motor": "Motor", "Sincronizando motor…": "Sincronizando motor…", "Roblox em execução": "Roblox en ejecución",
      "Roblox não detectado": "Roblox no detectado", "Offsets sincronizadas": "Offsets sincronizados", "Cache local": "Caché local",
      "Desativar Natal": "Desactivar Navidad", "Buscar comandos, flags ou abas…": "Buscar comandos, flags o pestañas…",
      "Pronto para iniciar": "Listo para iniciar", "Verificando ambiente…": "Verificando entorno…",
      "Verificando compatibilidade…": "Verificando compatibilidad…", "Iniciar Roblox": "Iniciar Roblox",
      "Sincronizar versão": "Sincronizar versión", "Atualizar offsets": "Actualizar offsets", "Aplicar flags": "Aplicar flags",
      "Limpar antigas": "Limpiar antiguas", "Kill switch": "Kill switch", "Cliente": "Cliente",
      "Fechado": "Cerrado", "Em execução": "En ejecución", "Aguardando processo": "Esperando proceso",
      "Experiência": "Experiencia", "Nenhum lugar ativo": "Ningún lugar activo", "Servidor": "Servidor",
      "Nenhuma região disponível": "Ninguna región disponible", "FastFlags ativas": "FastFlags activas",
      "Jogos salvos": "Juegos guardados", "Inicie direto nas suas experiências favoritas": "Inicia directo en tus experiencias favoritas",
      "+ Adicionar": "+ Añadir", "Comandos rápidos": "Comandos rápidos", "Auto-Tune IA": "Auto-Tune IA",
      "Servidor SP": "Servidor SP", "Atividade da sessão": "Actividad de sesión", "Últimos eventos do motor": "Últimos eventos del motor",
      "Aguardando eventos da sessão…": "Esperando eventos de sesión…", "Em jogo": "En juego", "Standby": "En espera",
      "Personalização": "Personalización", "Aparência do Rikeoware, idioma, cores e navegação": "Apariencia de Rikeoware, idioma, colores y navegación",
      "Idioma da interface": "Idioma de la interfaz", "Português, inglês ou espanhol": "Portugués, inglés o español",
      "Tema da aplicação": "Tema de la aplicación", "Modo escuro ou claro": "Modo oscuro o claro",
      "Escuro": "Oscuro", "Claro": "Claro", "Sistema": "Sistema",
      "Tema Especial de Natal": "Tema Especial de Navidad",
      "Temporário: ativa guirlanda, neve e enfeites (desative aqui ou no topo)": "Temporal: activa guirnalda, nieve y adornos (desactiva aquí o arriba)",
      "Cor de destaque": "Color de acento", "Monocromático ou sutil": "Monocromático o sutil",
      "Cor personalizada (Hex)": "Color personalizado (Hex)", "Padrão": "Predeterminado",
      "Densidade da interface": "Densidad de interfaz", "Confortável ou compacta": "Cómoda o compacta",
      "Confortável": "Cómoda", "Compacta": "Compacta",
      "Modo de navegação": "Modo de navegación", "Alterne entre sidebar clássica e dock flutuante": "Alterna entre barra lateral y dock flotante",
      "Navegação lateral": "Barra lateral", "Dock flutuante (macOS)": "Dock flotante (macOS)",
      "Lembrar posição e tamanho da janela": "Recordar posición y tamaño de ventana",
      "Reabre no mesmo monitor y layout": "Reabre en el mismo monitor y diseño",
      "Página inicial": "Página de inicio", "Qual tela abre ao iniciar": "Qué pantalla abre al iniciar",
      "Plano de fundo": "Fondo", "Aurora líquida, nenhum ou imagem local": "Aurora líquida, ninguno o imagen local",
      "Vidro Líquido Animado": "Vidrio Líquido Animado", "Nenhum": "Ninguno", "Imagem personalizada": "Imagen personalizada", "Escolher": "Elegir",
      "Experiência e otimização de PC": "Experiencia y optimización de PC",
      "Desempenho e FastFlags": "Rendimiento y FastFlags",
      "Suporte e manutenção": "Soporte y mantenimiento", "Diagnóstico, histórico, sessões, limpeza e backup completo": "Diagnóstico, historial, sesiones, limpieza y respaldo",
      "Tutorial guiado com voz": "Tutorial guiado por voz", "Tour interativo pelas principais abas do Rikeoware": "Recorrido interactivo por las pestañas de Rikeoware",
      "Rever tutorial": "Ver tutorial", "Migrar configurações do Rikeoware": "Migrar configuración de Rikeoware",
      "Importa suas flags, presets, contas e preferências antigas para o Rikeoware": "Importa tus flags, presets, cuentas y preferencias antiguas a Rikeoware",
      "Migrar agora": "Migrar ahora", "Diagnóstico do sistema": "Diagnóstico del sistema",
      "Verifica Roblox, FastFlags, memória e integrações": "Verifica Roblox, FastFlags, memoria e integraciones",
      "Executar diagnóstico": "Ejecutar diagnóstico",
      "Preferências da aplicação e do mecanismo de FastFlags.": "Preferencias de la aplicación y del motor de FastFlags.",
      "Roblox e offsets pareados.": "Roblox y offsets emparejados.",
      "Roblox desatualizado — clique em Sincronizar versão.": "Roblox desactualizado — pulsa Sincronizar versión.",
      "Offsets em fallback local (JSON + AOB).": "Offsets en respaldo local (JSON + AOB).",
      "Pronto para iniciar.": "Listo para iniciar.",
      "Versão compatível instalada e pronta.": "Versión compatible instalada y lista.",
      "Limpar Roblox": "Limpiar Roblox",
      "Limpar Studio": "Limpiar Studio"
    }
  };

  function tr(ptText) {
    const lang = currentSettings?.language || "pt-BR";
    const map = UI_I18N[lang];
    return (map && map[ptText]) || ptText;
  }

  function applyUiLanguage(lang) {
    const targetLang = UI_I18N[lang] ? lang : "pt-BR";
    const map = UI_I18N[targetLang] || {};
    const sel = ".sidebar-kicker, .nav-section, .nav-txt, .card-kicker, .section-label, .hero-h2, .setting-row strong, .setting-row small, .expander-head strong, .expander-head small, .btn, .seg-btn span:not(.pill-dot):not(.xmas-dot), .live-badge, .status-card-head > span:first-child, .card-desc, .muted-sm, #page-settings > .card-header-flex > .subtitle, option";
    document.querySelectorAll(sel).forEach((el) => {
      if (el.children.length > 0 && !el.matches("button, option")) return;
      if (el.matches("button") && el.querySelector("svg, span")) return;
      if (!el.dataset.i18nPt) el.dataset.i18nPt = el.textContent.trim();
      const key = el.dataset.i18nPt;
      if (key && (map[key] || targetLang === "pt-BR")) {
        el.textContent = targetLang === "pt-BR" ? key : (map[key] || key);
      }
    });
    const searchSpan = document.querySelector("#btnCmdPalette span");
    if (searchSpan) {
      if (!searchSpan.dataset.i18nPt) searchSpan.dataset.i18nPt = searchSpan.textContent.trim();
      searchSpan.textContent = targetLang === "pt-BR" ? searchSpan.dataset.i18nPt : (map[searchSpan.dataset.i18nPt] || searchSpan.dataset.i18nPt);
    }
    const activePage = document.querySelector(".nav-link.active")?.dataset.page || "dashboard";
    const titleMap = PAGE_TITLES_I18N[targetLang] || PAGE_TITLES_I18N["pt-BR"];
    const pageTitleEl = document.getElementById("pageTitle");
    if (pageTitleEl) pageTitleEl.textContent = titleMap[activePage] || activePage;
  }

  const ACCENTS = {
    Indigo: ["#e8edf5", "232, 237, 245"],
    Blue: ["#cfe3ff", "207, 227, 255"],
    Purple: ["#d4d0e8", "212, 208, 232"],
    Green: ["#bfead9", "191, 234, 217"],
    Rose: ["#f5cdd5", "245, 205, 213"]
  };

  const pending = new Map();
  let seq = 1;
  let currentSettings = {};
  let currentStatus = {};
  let allFlags = [];
  let allPresets = [];
  let selectedPreset = null;
  let allGames = [];
  let allAccounts = [];
  let allLogs = [];
  let allServers = [];
  let visibleFlagsLimit = 80;
  let flagStatusFilter = "ALL";
  let cmdSelectedIndex = 0;
  let cmdFilteredItems = [];

  function invoke(action, payload = {}) {
    return new Promise((resolve, reject) => {
      if (!window.chrome || !window.chrome.webview) {
        reject(new Error("WebView2 bridge indisponível."));
        return;
      }
      const id = String(seq++);
      pending.set(id, { resolve, reject });
      window.chrome.webview.postMessage({ id, action, payload });
    });
  }

  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.addEventListener("message", (event) => {
      const msg = event.data;
      if (!msg) return;
      if (msg.type === "response" && msg.id && pending.has(msg.id)) {
        const { resolve, reject } = pending.get(msg.id);
        pending.delete(msg.id);
        if (msg.ok) resolve(msg.data);
        else reject(new Error(msg.error || "Erro desconhecido"));
      } else if (msg.type === "event") {
        handleEvent(msg.event, msg.data);
      }
    });
  }

  function handleEvent(name, data) {
    if (name === "statusChanged") renderStatus(data);
    else if (name === "logAdded") {
      allLogs.push(data);
      if (allLogs.length > 350) allLogs.shift();
      renderLogs();
    } else if (name === "farmChanged") renderFarm(data);
    else if (name === "launchStage") {
      const banner = document.getElementById("launchStageBanner");
      const txt = document.getElementById("launchStageText");
      if (banner && txt) {
        banner.classList.toggle("hidden", !data?.active);
        txt.textContent = data?.stage || "";
      }
    } else if (name === "deploymentProgress") renderDeploymentProgress(data);
    else if (name === "navigate") switchPage(data);
    else if (name === "toast") showToast(data?.message, data?.type);
  }

  function escapeHtml(text) {
    return String(text ?? "")
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function showToast(message, type = "info") {
    if (!message || currentSettings.toastsEnabled === false) return;
    const box = document.getElementById("toastContainer");
    const el = document.createElement("div");
    el.className = `toast ${type}`;
    el.textContent = message;
    box.appendChild(el);
    setTimeout(() => el.remove(), 3500);
  }

  function switchPage(page) {
    if (!PAGE_TITLES[page]) page = "dashboard";
    document.getElementById("pageTitle").textContent = (PAGE_TITLES_I18N[currentSettings?.language || "pt-BR"] || PAGE_TITLES)[page];
    document.querySelectorAll(".nav-link, .dock-btn[data-page]").forEach((btn) => {
      btn.classList.toggle("active", btn.dataset.page === page);
    });
    document.querySelectorAll(".page").forEach((sec) => {
      sec.classList.toggle("active", sec.id === `page-${page}`);
    });

    if (page === "dashboard") loadDeploymentDashboard();
    if (page === "accounts") loadAccounts();
    if (page === "servers" && allServers.length === 0) loadServers();
    if (page === "fastflags") { loadFlags(); loadProfiles(); }
    if (page === "presets" && allPresets.length === 0) loadPresets();
    if (page === "versions") loadVersions();
    if (page === "integrations") loadIntegrations();
    if (page === "logs") renderLogs();

    requestAnimationFrame(updateSidebarActivePill);
  }

  function updateSidebarActivePill() {
    const nav = document.getElementById("sidebarNav");
    const pill = document.getElementById("sidebarActivePill");
    const active = nav?.querySelector(".nav-link.active");
    if (!nav || !pill || !active) {
      pill?.classList.remove("visible");
      return;
    }
    pill.style.transform = `translateY(${active.offsetTop}px)`;
    pill.style.height = `${active.offsetHeight}px`;
    pill.classList.add("visible");
  }

  function applyVisualSettings(s) {
    currentSettings = s || {};
    const body = document.body;
    body.classList.toggle("mode-lite", !!s.lowEndModeEnabled);
    body.classList.toggle("reduce-motion", !!s.reduceMotion || !!s.lowEndModeEnabled);
    body.classList.toggle("theme-light", s.theme === "Light");
    body.classList.toggle("high-contrast", !!s.highContrastMode);
    body.classList.toggle("density-compact", s.density === "Compact");
    body.classList.toggle("bg-none", s.backgroundMode === "None");
    body.classList.toggle("theme-christmas", !!s.christmasThemeEnabled);
    updateChristmasSnow(!!s.christmasThemeEnabled && !s.lowEndModeEnabled && !s.reduceMotion);

    body.classList.remove("cb-Protanopia", "cb-Deuteranopia", "cb-Tritanopia", "cb-Grayscale");
    if (s.colorFilterMode && s.colorFilterMode !== "None") {
      body.classList.add(`cb-${s.colorFilterMode}`);
    }

    // Accent
    let hex = (ACCENTS[s.accent] && ACCENTS[s.accent][0]) || "#e8edf5";
    let rgb = (ACCENTS[s.accent] && ACCENTS[s.accent][1]) || "232, 237, 245";
    if (s.customAccentColor && /^#[0-9a-fA-F]{6}$/.test(s.customAccentColor.trim())) {
      hex = s.customAccentColor.trim();
      const n = parseInt(hex.slice(1), 16);
      rgb = `${(n >> 16) & 255}, ${(n >> 8) & 255}, ${n & 255}`;
    }
    document.documentElement.style.setProperty("--accent", hex);
    document.documentElement.style.setProperty("--accent-rgb", rgb);
    document.documentElement.style.setProperty("--font-scale", String((s.textScalePercent || 100) / 100));
    const uiScale = Math.max(0.8, Math.min(1.5, (s.uiScalePercent || 100) / 100));
    document.getElementById("windowFrame").style.setProperty("--ui-scale", String(uiScale));

    // Navigation Mode (Sidebar vs macOS Floating Dock)
    const isDock = s.navigationMode === "Top";
    const shellBody = document.getElementById("shellBody");
    shellBody.classList.toggle("dock-mode", isDock);
    shellBody.classList.toggle("sidebar-collapsed", !isDock && !!s.sidebarCollapsed);
    document.getElementById("floatingDockWrap").classList.toggle("hidden", !isDock);
    document.getElementById("sidebarHost").classList.toggle("solid-surface", s.sidebarSurfaceMode === "Solid");
    const navLbl = document.getElementById("topNavSwitchLabel");
    if (navLbl) navLbl.textContent = isDock ? "Dock" : "Sidebar";

    // Quick Lite Mode pill & temporary Christmas quick-off pill
    const liteLabel = document.getElementById("liteModeLabel");
    if (liteLabel) liteLabel.textContent = s.lowEndModeEnabled ? "Lite" : "Glass";
    document.getElementById("btnDisableXmasQuick")?.classList.toggle("hidden", !s.christmasThemeEnabled);
    applyUiLanguage(s.language || "pt-BR");
    requestAnimationFrame(updateSidebarActivePill);

    // Sync inputs
    document.querySelectorAll("[data-setting]").forEach((el) => {
      const key = el.dataset.setting;
      if (!(key in s)) return;
      if (el.type === "checkbox") {
        el.checked = !!s[key];
      } else if (el.tagName === "SELECT") {
        let val = s[key] ?? "";
        if (key === "backgroundMode" && val === "Animated") val = "Aurora";
        const hasOption = Array.from(el.options).some((opt) => opt.value === String(val));
        el.value = hasOption ? String(val) : (el.options[0]?.value ?? "");
      } else {
        el.value = s[key] ?? "";
      }
    });
    if (s.targetFps) document.getElementById("twFpsInput").value = s.targetFps;

    // Update Discord RPC preview
    document.getElementById("rpcPreviewDetails").textContent = (s.discordRpcDetails || "{game}").replace("{game}", "Fish an Anime RNG");
    document.getElementById("rpcPreviewState").textContent = (s.discordRpcState || "Rikeoware • Jogando agora").replace("{placeId}", "123456");
    document.getElementById("rpcPreviewBtn1").textContent = s.discordRpcButton1Label || "Entrar no jogo";
    document.getElementById("rpcPreviewBtn2").textContent = s.discordRpcButton2Label || "Discord";
  }

  function renderStatus(s) {
    if (!s) return;
    currentStatus = s;
    const running = !!s.robloxRunning;
    document.getElementById("sidebarStatusDot").classList.toggle("online", running);
    document.getElementById("sidebarStatusText").textContent = tr(running ? "Roblox em execução" : "Roblox não detectado");
    const offsetsEl = document.getElementById("sidebarOffsetsLabel");
    offsetsEl.textContent = tr(s.offsetsVersion ? "Offsets sincronizadas" : "Cache local");
    offsetsEl.title = s.offsetsVersion ? `Offsets: ${s.offsetsVersion}` : tr("Cache local");
    const flagsBadge = document.getElementById("wsFlagsBadge");
    if (flagsBadge) flagsBadge.textContent = `${s.activeFlagsCount ?? 0} flags`;

    document.getElementById("dashRobloxVal").textContent = tr(running ? "Em execução" : "Fechado");
    document.getElementById("dashRobloxDesc").textContent = running ? `PID ${s.processId}` : tr("Aguardando processo");
    document.getElementById("dashGameVal").textContent = running ? (s.gameName || "Menu") : "Menu";
    document.getElementById("dashGameDesc").textContent = s.placeId ? `Place ${s.placeId}` : tr("Nenhum lugar ativo");
    document.getElementById("dashServerVal").textContent = s.serverDisplay || "Offline";
    document.getElementById("dashServerDesc").textContent = s.serverIp || tr("Nenhuma região disponível");
    document.getElementById("dashFlagsVal").textContent = String(s.activeFlagsCount ?? 0);
    document.getElementById("dashFlagsDesc").textContent = `${s.lockedFlagsCount ?? 0} travadas • ${s.fallbackWatchdogActive ? "Watchdog" : "DF-Lock"}`;
    const dashOffEl = document.getElementById("dashOffsetsVer");
    if (dashOffEl) dashOffEl.textContent = s.offsetsVersion || "—";
    const heroTitle = document.getElementById("dashHeroTitle");
    if (heroTitle) heroTitle.textContent = running ? (s.gameName ? `${tr("Jogar")} ${s.gameName}` : tr("Roblox em execução")) : tr("Pronto para iniciar");
    const sessBadge = document.getElementById("dashSessionBadge");
    if (sessBadge) sessBadge.textContent = tr(running ? "Em jogo" : "Standby");

    const liveThumb = document.getElementById("dashLiveThumb");
    if (liveThumb) {
      const savedMatch = s.placeId ? allGames.find((g) => String(g.placeId) === String(s.placeId)) : null;
      const thumbUrl = running ? (s.gameIconUrl || savedMatch?.thumbnailUrl || "") : "";
      if (thumbUrl) {
        liveThumb.style.backgroundImage = `url('${escapeHtml(thumbUrl)}')`;
        liveThumb.classList.remove("hidden");
      } else {
        liveThumb.style.backgroundImage = "";
        liveThumb.classList.add("hidden");
      }
    }
  }

  function renderGameHub() {
    const grid = document.getElementById("gameHubGrid");
    const empty = document.getElementById("gameHubEmpty");
    if (!allGames || allGames.length === 0) {
      grid.innerHTML = "";
      empty.classList.remove("hidden");
      return;
    }
    empty.classList.add("hidden");
    grid.innerHTML = allGames.map((g) => `
      <div class="game-card" data-place="${escapeHtml(g.placeId)}">
        <div class="game-thumb" style="${g.thumbnailUrl ? `background-image:url('${escapeHtml(g.thumbnailUrl)}')` : ""}">
          <div class="game-thumb-actions">
            <button class="btn btn-sm btn-primary game-play">&#9654; Jogar</button>
          </div>
        </div>
        <strong style="font-size:13px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;">${escapeHtml(g.name)}</strong>
        <div class="game-controls-bar">
          <select class="game-acc-select" title="Conta preferida para este jogo">
            <option value="">Conta padrão</option>
            ${allAccounts.map((a) => `<option value="${escapeHtml(a.id)}" ${g.preferredAccountId === a.id ? "selected" : ""}>@${escapeHtml(a.username || a.label)}</option>`).join("")}
          </select>
          <div class="game-acc-actions">
            <button class="btn btn-sm btn-glass game-hop" title="Pular p/ Servidor SP">SP</button>
            <button class="btn btn-sm btn-ghost game-del" title="Remover">&#10005;</button>
          </div>
        </div>
      </div>
    `).join("");
  }

  async function loadDeploymentDashboard() {
    try {
      const d = await invoke("deployment.status");
      const instEl = document.getElementById("dashInstalledVer");
      const supEl = document.getElementById("dashSupportedVer");
      const offEl = document.getElementById("dashOffsetsVer");
      if (instEl) instEl.textContent = d.installedVersion || "—";
      if (supEl) supEl.textContent = d.latestOfficialVersion || d.supportedVersion || "—";
      if (offEl) offEl.textContent = d.offsetsVersion || "—";
      document.getElementById("dashDeployStatus").textContent = d.message || "";

      const dot = document.getElementById("compatDot");
      const txt = document.getElementById("compatText");
      const strip = document.getElementById("compatStrip");
      if (dot && txt) {
        const installed = (d.installedVersion || "").trim();
        const official = (d.latestOfficialVersion || d.supportedVersion || "").trim();
        const offsets = (d.offsetsVersion || "").trim();
        if (strip) strip.title = `Instalada: ${installed || "—"} | Oficial: ${official || "—"} | Offsets: ${offsets || "—"}`;
        dot.classList.remove("online", "warn");
        if (installed && official && installed.toLowerCase() === official.toLowerCase() && offsets.toLowerCase() === installed.toLowerCase()) {
          dot.classList.add("online");
          txt.textContent = tr("Roblox e offsets pareados.");
        } else if (installed && official && installed.toLowerCase() !== official.toLowerCase()) {
          dot.classList.add("warn");
          txt.textContent = tr("Roblox desatualizado — clique em Sincronizar versão.");
        } else if (offsets && installed && offsets.toLowerCase() !== installed.toLowerCase()) {
          dot.classList.add("warn");
          txt.textContent = tr("Offsets em fallback local (JSON + AOB).");
        } else {
          dot.classList.add("online");
          txt.textContent = tr("Pronto para iniciar.");
        }
      }
    } catch { }
  }

  function renderDeploymentProgress(p) {
    if (!p) return;
    const pct = Math.round((p.fraction || 0) * 100);
    const label = `${p.stage || "Sincronizando"}${p.packageName ? ` (${p.packageName})` : ""}`;
    for (const prefix of ["dashDeploy", "verDeploy"]) {
      const wrap = document.getElementById(`${prefix}Wrap`);
      if (!wrap) continue;
      wrap.classList.remove("hidden");
      document.getElementById(`${prefix}Label`).textContent = label;
      document.getElementById(`${prefix}Pct`).textContent = `${pct}%`;
      document.getElementById(`${prefix}Fill`).style.width = `${pct}%`;
      if (p.stage === "complete") setTimeout(() => wrap.classList.add("hidden"), 2500);
    }
  }

  // --- FASTFLAGS ---
  async function loadFlags() {
    allFlags = await invoke("flags.list");
    renderFlags();
  }

  function renderFlags() {
    const q = (document.getElementById("ffSearchInput").value || "").toLowerCase().trim();
    const typeFilter = document.getElementById("ffTypeFilter").value;
    const filtered = allFlags.filter((f) => {
      const okType = typeFilter === "All" || f.type.toLowerCase() === typeFilter.toLowerCase();
      const okStatus = flagStatusFilter === "ALL" ||
        (flagStatusFilter === "BIND" ? !!f.bind : (f.statusLabel || "").toLowerCase() === flagStatusFilter.toLowerCase());
      const okSearch = !q || f.name.toLowerCase().includes(q) || String(f.value).toLowerCase().includes(q);
      return okType && okStatus && okSearch;
    });

    document.getElementById("ffCountLabel").textContent = `FASTFLAGS SALVAS (${filtered.length})`;
    const slice = filtered.slice(0, visibleFlagsLimit);
    document.getElementById("flagsList").innerHTML = slice.map((f) => {
      const statusCls = f.isMissing ? "missing" : (f.statusLabel === "RAM" ? "ram" : "");
      return `
        <div class="ff-row" data-flag="${escapeHtml(f.name)}" data-type="${escapeHtml(f.type)}">
          <input type="checkbox" class="switch ff-toggle" ${f.enabled ? "checked" : ""} />
          <div class="ff-name" title="${escapeHtml(f.name)}">${escapeHtml(f.name)}</div>
          <span class="ff-status ${statusCls}">${escapeHtml(f.statusLabel || "JSON")}</span>
          <input type="text" class="input ff-val-input" value="${escapeHtml(f.value)}" />
          <span class="muted-xs">${escapeHtml(f.type)}</span>
          <button class="btn btn-sm btn-ghost ff-bind-btn">${escapeHtml(f.bind || "+ Atalho")}</button>
          <button class="btn btn-sm btn-danger-soft ff-remove">Excluir</button>
        </div>
      `;
    }).join("") || `<div class="empty-inline"><strong>Nenhuma FastFlag encontrada</strong><span>Adicione uma flag acima ou escolha um preset rápido.</span></div>`;

    document.getElementById("flagsMoreWrap").classList.toggle("hidden", filtered.length <= visibleFlagsLimit);
  }

  async function loadProfiles() {
    const res = await invoke("profiles.list");
    const sel = document.getElementById("profileSelector");
    const items = res.items || [];
    sel.innerHTML = `<option value="">Configuração Global (Padrão)</option>` + items.map((p) =>
      `<option value="${escapeHtml(p.id)}" ${p.id === res.activeId ? "selected" : ""}>${escapeHtml(p.name)} (${p.flagCount} flags)</option>`
    ).join("");
    document.getElementById("btnDeleteProfile").classList.toggle("hidden", !sel.value);
  }

  // --- PRESETS ---
  async function loadPresets() {
    allPresets = await invoke("presets.list");
    renderPresets();
  }

  function renderPresets() {
    const q = (document.getElementById("presetSearchInput").value || "").toLowerCase().trim();
    const filtered = q ? allPresets.filter((p) => p.name.toLowerCase().includes(q) || (p.description || "").toLowerCase().includes(q)) : allPresets;
    document.getElementById("presetsList").innerHTML = filtered.map((p) => `
      <div class="list-row preset-row ${selectedPreset?.id === p.id ? "selected" : ""}" data-preset="${escapeHtml(p.id)}">
        <div>
          <strong>${escapeHtml(p.name)} ${p.isCustom ? '<span class="tag-badge">PESSOAL</span>' : ""}</strong>
          <div class="muted-sm">${escapeHtml(p.description || "Preset otimizado")}</div>
        </div>
        <button class="btn btn-sm btn-ghost preset-fav" style="opacity:${p.isFavorite ? 1 : 0.3};">&#9733;</button>
      </div>
    `).join("");
  }

  function selectPreset(p) {
    selectedPreset = p;
    renderPresets();
    document.getElementById("presetDetailTitle").textContent = p ? p.name : "Selecione um preset";
    document.getElementById("presetDetailDesc").textContent = p ? (p.description || "") : "";
    document.getElementById("presetDetailCount").textContent = p ? `${p.flagCount} FastFlag(s) incluídas` : "";
    const flagsBox = document.getElementById("presetDetailFlags");
    if (flagsBox) {
      const entries = p && p.flags ? Object.entries(p.flags) : [];
      flagsBox.innerHTML = entries.map(([k, v]) => `
        <div class="list-row" style="padding:6px 10px;">
          <span class="mono" style="font-size:12px;">${escapeHtml(k)}</span>
          <code style="font-size:12px;">${escapeHtml(String(v))}</code>
        </div>
      `).join("");
    }
    document.getElementById("btnApplySelectedPreset").disabled = !p;
    document.getElementById("btnExportSelectedPreset").disabled = !p;
    document.getElementById("btnShareSelectedPreset").disabled = !p;
    document.getElementById("btnDeleteSelectedPreset").classList.toggle("hidden", !(p && p.isCustom));
  }

  // --- VERSIONS ---
  async function loadVersions() {
    const v = await invoke("deployment.status");
    document.getElementById("verSupportedTitle").textContent = v.isInstalled
      ? `Versão compatível pronta (${v.supportedVersion})`
      : (v.supportedVersion ? `Disponível: ${v.supportedVersion}` : "Verificação pendente");
    document.getElementById("verStatusDetail").textContent = v.message || "";
    document.getElementById("verInstalled").textContent = v.installedVersion || "—";
    document.getElementById("verOfficial").textContent = v.latestOfficialVersion || v.supportedVersion || "—";
    document.getElementById("verOffsets").textContent = v.offsetsVersion ? `${v.offsetsVersion} (${v.offsetsCount})` : "Não carregado";
    document.getElementById("verPinned").textContent = v.pinnedVersion || "Nenhuma";
    document.getElementById("btnVerUnpin").classList.toggle("hidden", !v.pinnedVersion);
    document.getElementById("verStudioStatus").textContent = v.studioInstalled ? `Encontrado em: ${v.studioPath}` : "Roblox Studio não encontrado.";
    document.getElementById("btnOpenStudio").disabled = !v.studioInstalled;

    document.getElementById("versionsInstalledList").innerHTML = (v.installedList || []).map((item) => `
      <div class="list-row">
        <div>
          <strong class="mono">${escapeHtml(item.guid)} ${item.isPinned ? '<span class="tag-badge">FIXADA</span>' : ""}</strong>
          <div class="muted-xs">${escapeHtml(item.path)} • ${escapeHtml(item.modified)}</div>
        </div>
        <div class="btn-row">
          <button class="btn btn-sm btn-glass ver-open-folder" data-path="${escapeHtml(item.path)}">Abrir pasta</button>
          <button class="btn btn-sm btn-primary ver-pin" data-guid="${escapeHtml(item.guid)}">Fixar</button>
          <button class="btn btn-sm btn-danger-soft ver-delete" data-guid="${escapeHtml(item.guid)}">Remover</button>
        </div>
      </div>
    `).join("") || `<div class="empty-inline"><strong>Nenhuma versão instalada encontrada</strong></div>`;
  }

  // --- ACCOUNTS & SERVERS ---
  async function loadAccounts() {
    const accs = await invoke("accounts.list");
    document.getElementById("accountsList").innerHTML = (accs || []).map((a) => `
      <div class="list-row" data-acc="${escapeHtml(a.id)}">
        <div>
          <strong>${escapeHtml(a.displayName || a.username || a.label)}</strong>
          <span class="tag-badge">@${escapeHtml(a.username || "conta")}</span>
          <div class="muted-xs">ID: ${escapeHtml(a.userId || "—")}</div>
        </div>
        <div class="btn-row">
          <button class="btn btn-sm btn-primary acc-launch">&#9654; Jogar</button>
          <button class="btn btn-sm btn-glass acc-validate">Validar</button>
          <button class="btn btn-sm btn-ghost acc-remove">Remover</button>
        </div>
      </div>
    `).join("") || `<div class="empty-inline"><strong>Nenhuma conta adicionada</strong><span>Clique em "Adicionar Conta (Chromium)" ou importe um cookie.</span></div>`;
  }

  async function loadServers() {
    const placeId = document.getElementById("serverPlaceInput").value.trim();
    const sortVal = document.getElementById("serverSortFilter").value;
    const sortOrder = sortVal === "PlayersDesc" ? "Desc" : "Asc";
    const box = document.getElementById("serversList");
    box.innerHTML = `<div class="empty-inline"><span>Buscando servidores…</span></div>`;
    try {
      const res = await invoke("servers.list", { placeId, sortOrder });
      if (!document.getElementById("serverPlaceInput").value.trim() && res.placeId) {
        document.getElementById("serverPlaceInput").value = res.placeId;
      }
      allServers = res.items || [];
      renderServers();
    } catch (err) {
      box.innerHTML = `<div class="empty-inline"><strong>${escapeHtml(err.message)}</strong></div>`;
    }
  }

  function renderServers() {
    const regionFilter = document.getElementById("serverRegionFilter").value;
    const sortVal = document.getElementById("serverSortFilter").value;
    let items = allServers.filter((s) => regionFilter === "Todas" || (s.region || "").includes(regionFilter));
    if (sortVal === "LowPlayers") {
      items = items.filter((s) => s.playing >= 1 && s.playing <= 3).sort((a, b) => a.playing - b.playing || (a.ping || 9999) - (b.ping || 9999));
    } else if (sortVal === "PingAsc") items = [...items].sort((a, b) => (a.ping || 9999) - (b.ping || 9999));
    else if (sortVal === "PlayersAsc") items = [...items].sort((a, b) => a.playing - b.playing);
    else if (sortVal === "PlayersDesc") items = [...items].sort((a, b) => b.playing - a.playing);

    document.getElementById("serversList").innerHTML = items.map((s) => `
      <div class="list-row">
        <div>
          <strong>${escapeHtml(s.regionLabel || s.region)}</strong>
          <div class="muted-xs">${s.playing}/${s.maxPlayers} jogadores • ${escapeHtml(s.qualityLabel)} • ${escapeHtml(s.stabilityLabel)}</div>
        </div>
        <div class="btn-row">
          <button class="btn btn-sm btn-glass srv-copy" data-job="${escapeHtml(s.id)}">Copiar JobId</button>
          <button class="btn btn-sm btn-primary srv-join" data-job="${escapeHtml(s.id)}">Entrar</button>
        </div>
      </div>
    `).join("") || `<div class="empty-inline"><strong>Nenhum servidor encontrado neste filtro</strong></div>`;
  }

  // --- INTEGRATIONS ---
  function renderFarm(f) {
    if (!f) return;
    document.getElementById("farmEnabledToggle").checked = !!f.enabled;
    document.getElementById("farmStatusText").textContent = f.status || "○ Aguardando ativação do Modo Fazenda";
    document.getElementById("farmUptimeBadge").textContent = `Tempo: ${f.duration || "00:00:00"}`;
    document.getElementById("farmRejoinsBadge").textContent = `Reconexões: ${f.reconnects ?? 0}`;
  }

  async function loadIntegrations() {
    const st = await invoke("integrations.status");
    renderFarm(st.farm);
    document.getElementById("interceptToggle").checked = !!st.interceptOwned;
    document.getElementById("intDiscordStatus").textContent = st.discordConnected ? "Discord conectado via IPC local." : "Aguardando Discord aberto.";
    document.getElementById("intRegionStatus").textContent = `Última região detectada: ${st.region || "Indisponível"}`;
  }

  // --- LOGS ---
  function renderLogs() {
    const level = document.getElementById("logLevelFilter").value;
    const mod = (document.getElementById("logModuleFilter")?.value || "ALL");
    const q = (document.getElementById("logSearchInput").value || "").toLowerCase().trim();
    const warnCount = allLogs.filter((l) => l.level === "WARN" || l.level === "ERRO").length;
    const warnBadge = document.getElementById("logWarnBadge");
    if (warnBadge) warnBadge.textContent = `${warnCount} aviso(s)`;
    const filtered = allLogs.filter((l) =>
      (level === "ALL" || l.level === level) &&
      (mod === "ALL" || (l.message || "").toLowerCase().includes(mod.toLowerCase())) &&
      (!q || (l.message || "").toLowerCase().includes(q)));

    const lineHtml = (l) => `<div class="log-line log-${escapeHtml(l.level)}">[${escapeHtml(l.time)}] [${escapeHtml(l.level)}] ${escapeHtml(l.message)}</div>`;
    const logsBox = document.getElementById("logsBox");
    if (logsBox) {
      logsBox.innerHTML = filtered.slice(-220).map(lineHtml).join("");
      logsBox.scrollTop = logsBox.scrollHeight;
    }
    const summary = document.getElementById("dashActivitySummary");
    if (summary) {
      const recentItems = allLogs.slice(-6).reverse();
      summary.innerHTML = recentItems.length
        ? recentItems.map((l) => `
          <div class="activity-item">
            <div class="activity-left">
              <span class="activity-dot ${escapeHtml(l.level)}"></span>
              <span class="activity-msg">${escapeHtml(l.message)}</span>
            </div>
            <span class="activity-time">${escapeHtml((l.time || "").slice(0, 5))}</span>
          </div>
        `).join("")
        : `<div class="empty-inline"><span>Nenhum evento registrado ainda nesta sessão.</span></div>`;
    }
  }

  // --- TOOL MODAL ---
  function openToolModal(title, html) {
    document.getElementById("toolModalTitle").textContent = title;
    document.getElementById("toolModalBody").innerHTML = html;
    document.getElementById("toolModalOverlay").classList.remove("hidden");
  }
  function closeToolModal() {
    document.getElementById("toolModalOverlay").classList.add("hidden");
  }

  async function openCatalogModal() {
    openToolModal("Catálogo de FastFlags", `<input id="catSearch" class="input" placeholder="Pesquisar no catálogo…" /><div id="catList" class="stack-list" style="margin-top:10px;max-height:360px;overflow:auto;"></div>`);
    const renderCat = async (q = "") => {
      const res = await invoke("flags.catalogSearch", { query: q });
      document.getElementById("catList").innerHTML = (res.items || []).map((item) => `
        <div class="list-row">
          <div><strong class="mono">${escapeHtml(item.name)}</strong><div class="muted-xs">${escapeHtml(item.type)}</div></div>
          <button class="btn btn-sm btn-primary cat-pick" data-name="${escapeHtml(item.name)}" data-type="${escapeHtml(item.type)}">Selecionar</button>
        </div>
      `).join("") || `<p class="muted-sm">Nenhuma flag encontrada.</p>`;
    };
    await renderCat();
    document.getElementById("catSearch").addEventListener("input", (e) => renderCat(e.target.value));
    document.getElementById("catList").addEventListener("click", (e) => {
      const btn = e.target.closest(".cat-pick");
      if (!btn) return;
      document.getElementById("ffNameInput").value = btn.dataset.name;
      document.getElementById("ffTypeInput").value = btn.dataset.type;
      closeToolModal();
    });
  }

  function openBindModal(flag) {
    openToolModal(`Atalho: ${flag.name}`, `
      <div class="stack-form">
        <label class="muted-sm">Tecla de ativação (ex: F1, X, None)</label>
        <input id="bindKeyInput" class="input" value="${escapeHtml(flag.bind || "")}" placeholder="Ex: F6" />
        <label class="muted-sm">Tecla para desativar (opcional)</label>
        <input id="unbindKeyInput" class="input" value="${escapeHtml(flag.unapplyBind || "")}" placeholder="Ex: F7" />
        <label class="inline-check"><input type="checkbox" id="bindPulseChk" ${flag.pulseEnabled ? "checked" : ""} /> Modo Pulso (alterna e volta automaticamente)</label>
        <label class="muted-sm">Intervalo do pulso (ms)</label>
        <input type="number" id="bindPulseMs" class="input" value="${flag.pulseIntervalMs || 50}" min="1" max="5000" />
        <button class="btn btn-primary" id="btnSaveBindModal">Salvar Atalho</button>
      </div>
    `);
    document.getElementById("btnSaveBindModal").addEventListener("click", async () => {
      allFlags = await invoke("flags.updateBind", {
        name: flag.name,
        bind: document.getElementById("bindKeyInput").value,
        unapplyBind: document.getElementById("unbindKeyInput").value,
        pulseEnabled: document.getElementById("bindPulseChk").checked,
        pulseIntervalMs: Number(document.getElementById("bindPulseMs").value) || 50
      });
      renderFlags();
      closeToolModal();
      showToast("Atalho salvo.", "success");
    });
  }

  // --- COMMAND PALETTE ---
  const COMMANDS = [
    { name: "Ir para Dashboard", tag: "PÁGINA", run: () => switchPage("dashboard") },
    { name: "Ir para Contas", tag: "PÁGINA", run: () => switchPage("accounts") },
    { name: "Ir para Servidores", tag: "PÁGINA", run: () => switchPage("servers") },
    { name: "Ir para FastFlags", tag: "PÁGINA", run: () => switchPage("fastflags") },
    { name: "Ir para Presets", tag: "PÁGINA", run: () => switchPage("presets") },
    { name: "Ir para Tweaks", tag: "PÁGINA", run: () => switchPage("tweaks") },
    { name: "Ir para Versões", tag: "PÁGINA", run: () => switchPage("versions") },
    { name: "Ir para Integrações", tag: "PÁGINA", run: () => switchPage("integrations") },
    { name: "Ir para Logs", tag: "PÁGINA", run: () => switchPage("logs") },
    { name: "Ir para Configurações", tag: "PÁGINA", run: () => switchPage("settings") },
    { name: "Ir para Acessibilidade", tag: "PÁGINA", run: () => switchPage("accessibility") },
    { name: "Jogar Roblox (com Auto-Update)", tag: "AÇÃO", run: () => invoke("roblox.launch") },
    { name: "Aplicar FastFlags agora", tag: "AÇÃO", run: () => invoke("flags.apply").then((r) => showToast(r.message, r.success ? "success" : "error")) },
    { name: "Sincronizar Offsets (getvexor.fyi)", tag: "AÇÃO", run: () => invoke("flags.syncOffsets").then((r) => showToast(r.message, r.success ? "success" : "error")) },
    { name: "Alternar Sidebar / Dock Flutuante", tag: "VISUAL", run: () => toggleNavMode() },
    { name: "Alternar Modo PC Fraco / Liquid Glass", tag: "VISUAL", run: () => toggleLiteMode() },
    { name: "Alternar Tema de Natal (Decorações e Neve)", tag: "NATAL", run: () => toggleChristmasTheme() },
    { name: "Rever Tutorial Guiado (com Voz)", tag: "AJUDA", run: () => startTutorialTour(0) }
  ];

  function openCmdPalette() {
    document.getElementById("cmdOverlay").classList.remove("hidden");
    const input = document.getElementById("cmdSearchInput");
    input.value = "";
    cmdSelectedIndex = 0;
    renderCmdList("");
    setTimeout(() => input.focus(), 20);
  }

  function renderCmdList(q) {
    cmdFilteredItems = COMMANDS.filter((c) => !q || c.name.toLowerCase().includes(q.toLowerCase()));
    if (cmdSelectedIndex >= cmdFilteredItems.length) cmdSelectedIndex = 0;
    document.getElementById("cmdList").innerHTML = cmdFilteredItems.map((c, idx) => `
      <button type="button" class="list-row cmd-item${idx === cmdSelectedIndex ? " selected" : ""}" data-idx="${COMMANDS.indexOf(c)}" data-pos="${idx}">
        <span class="cmd-item-left"><strong>${escapeHtml(c.name)}</strong></span>
        <span class="cmd-item-tag">${escapeHtml(c.tag)}</span>
      </button>
    `).join("") || `<div class="empty-inline"><strong>Nenhum comando encontrado</strong></div>`;
  }

  function moveCmdSelection(delta) {
    if (cmdFilteredItems.length === 0) return;
    cmdSelectedIndex = (cmdSelectedIndex + delta + cmdFilteredItems.length) % cmdFilteredItems.length;
    document.querySelectorAll("#cmdList .cmd-item").forEach((el) => {
      const isSel = Number(el.dataset.pos) === cmdSelectedIndex;
      el.classList.toggle("selected", isSel);
      if (isSel) el.scrollIntoView({ block: "nearest" });
    });
  }

  function runSelectedCmd() {
    const cmd = cmdFilteredItems[cmdSelectedIndex];
    if (!cmd) return;
    document.getElementById("cmdOverlay").classList.add("hidden");
    cmd.run();
  }

  function initDockPhysics() {
    const dock = document.getElementById("floatingDock");
    if (!dock) return;
    const buttons = () => Array.from(dock.querySelectorAll(".dock-btn"));

    const resetDock = () => {
      buttons().forEach((b) => {
        b.style.transform = "";
        b.style.marginLeft = "";
        b.style.marginRight = "";
      });
    };

    dock.addEventListener("mousemove", (e) => {
      if (currentSettings.lowEndModeEnabled || currentSettings.reduceMotion) {
        resetDock();
        return;
      }
      const sigma = 54;
      buttons().forEach((btn) => {
        const rect = btn.getBoundingClientRect();
        const center = rect.left + rect.width / 2;
        const dist = Math.abs(e.clientX - center);
        const factor = Math.exp(-(dist * dist) / (2 * sigma * sigma));
        const scale = 1 + factor * 0.42;
        const lift = -(factor * 11);
        const push = Math.round(factor * 6);
        btn.style.transform = `translateY(${lift.toFixed(1)}px) scale(${scale.toFixed(3)})`;
        btn.style.marginLeft = `${push}px`;
        btn.style.marginRight = `${push}px`;
      });
    });

    dock.addEventListener("mouseleave", resetDock);
    dock.addEventListener("click", (e) => {
      const btn = e.target.closest(".dock-btn");
      if (!btn || currentSettings.lowEndModeEnabled || currentSettings.reduceMotion) return;
      btn.classList.remove("bouncing");
      void btn.offsetWidth;
      btn.classList.add("bouncing");
      setTimeout(() => btn.classList.remove("bouncing"), 460);
    });
  }

  async function toggleNavMode() {
    const next = currentSettings.navigationMode === "Top" ? "Sidebar" : "Top";
    applyVisualSettings(await invoke("settings.update", { navigationMode: next }));
  }

  async function toggleLiteMode() {
    const next = !currentSettings.lowEndModeEnabled;
    const updated = await invoke("settings.update", { lowEndModeEnabled: next });
    applyVisualSettings(updated);
    showToast(next ? "Modo PC Fraco ativado (sem blur)." : "Liquid Glass ativado.", "success");
  }

  function updateClock() {
    const el = document.getElementById("topbarClock");
    if (!el) return;
    const now = new Date();
    const str = now.toLocaleDateString("pt-BR", { weekday: "short", day: "2-digit", month: "short" }) +
      " • " + now.toLocaleTimeString("pt-BR");
    el.textContent = str;
  }

  function initLiquidGlassDisplacementMap() {
    const feImg = document.getElementById("lgDispMap");
    if (!feImg) return;
    const size = 128;
    const canvas = document.createElement("canvas");
    canvas.width = size;
    canvas.height = size;
    const ctx = canvas.getContext("2d");
    if (!ctx) return;

    const img = ctx.createImageData(size, size);
    const data = img.data;
    const bezel = 0.22;
    for (let y = 0; y < size; y++) {
      const ny = (y / (size - 1)) * 2 - 1;
      for (let x = 0; x < size; x++) {
        const nx = (x / (size - 1)) * 2 - 1;
        const dxEdge = 1 - Math.abs(nx);
        const dyEdge = 1 - Math.abs(ny);
        const distEdge = Math.min(dxEdge, dyEdge);
        let dispX = 0, dispY = 0;
        if (distEdge < bezel) {
          const t = 1 - distEdge / bezel;
          const curve = Math.sin(t * Math.PI * 0.5) * t;
          dispX = (nx >= 0 ? 1 : -1) * (dxEdge < bezel ? (1 - dxEdge / bezel) : 0) * curve;
          dispY = (ny >= 0 ? 1 : -1) * (dyEdge < bezel ? (1 - dyEdge / bezel) : 0) * curve;
        }
        const idx = (y * size + x) * 4;
        data[idx] = Math.round(128 + dispX * 115);
        data[idx + 1] = Math.round(128 + dispY * 115);
        data[idx + 2] = 128;
        data[idx + 3] = 255;
      }
    }
    ctx.putImageData(img, 0, 0);
    const url = canvas.toDataURL("image/png");
    feImg.setAttribute("href", url);
    feImg.setAttributeNS("http://www.w3.org/1999/xlink", "xlink:href", url);
  }

  function wireEvents() {
    // Window controls & drag (ignora cliques em botões/inputs internos)
    document.getElementById("dragRegion").addEventListener("mousedown", (e) => {
      if (e.button === 0 && !e.target.closest("button, input, a, kbd")) {
        invoke("window.action", { command: "drag" }).catch(() => {});
      }
    });
    document.getElementById("dragRegion").addEventListener("dblclick", (e) => {
      if (!e.target.closest("button, input, a, kbd")) {
        invoke("window.action", { command: "maximize" }).catch(() => {});
      }
    });
    document.getElementById("btnMin").addEventListener("click", () => invoke("window.action", { command: "minimize" }));
    document.getElementById("btnMax").addEventListener("click", () => invoke("window.action", { command: "maximize" }));
    document.getElementById("btnClose").addEventListener("click", () => invoke("window.action", { command: "close" }));

    document.getElementById("btnLiteMode").addEventListener("click", toggleLiteMode);
    document.getElementById("btnDisableXmasQuick")?.addEventListener("click", async () => {
      const updated = await invoke("settings.update", { christmasThemeEnabled: false, christmasOfferShown: true });
      applyVisualSettings(updated);
      showToast("Tema de Natal desativado.", "info");
    });
    document.getElementById("btnTopNavSwitch").addEventListener("click", toggleNavMode);
    document.getElementById("btnCmdPalette").addEventListener("click", openCmdPalette);
    document.getElementById("btnToggleNavMode").addEventListener("click", toggleNavMode);
    document.getElementById("btnDockToSidebar").addEventListener("click", toggleNavMode);
    document.getElementById("btnCollapseSidebar").addEventListener("click", async () => {
      const next = !currentSettings.sidebarCollapsed;
      applyVisualSettings(await invoke("settings.update", { sidebarCollapsed: next }));
    });
    document.getElementById("btnToggleSurface").addEventListener("click", async () => {
      const next = currentSettings.sidebarSurfaceMode === "Solid" ? "Glass" : "Solid";
      applyVisualSettings(await invoke("settings.update", { sidebarSurfaceMode: next }));
    });

    // Navigation clicks
    document.getElementById("sidebarNav").addEventListener("click", (e) => {
      const btn = e.target.closest(".nav-link");
      if (btn) switchPage(btn.dataset.page);
    });
    document.getElementById("floatingDock").addEventListener("click", (e) => {
      const btn = e.target.closest(".dock-btn[data-page]");
      if (btn) switchPage(btn.dataset.page);
    });

    // Keyboard shortcuts
    window.addEventListener("keydown", (e) => {
      if (e.ctrlKey && e.key.toLowerCase() === "k") {
        e.preventDefault();
        openCmdPalette();
      } else if (e.key === "Escape") {
        document.getElementById("cmdOverlay").classList.add("hidden");
        closeToolModal();
        if (tourActive) finishTutorialTour();
      }
    });

    document.getElementById("cmdOverlay").addEventListener("click", (e) => {
      if (e.target.id === "cmdOverlay") document.getElementById("cmdOverlay").classList.add("hidden");
    });
    document.getElementById("cmdSearchInput").addEventListener("input", (e) => {
      cmdSelectedIndex = 0;
      renderCmdList(e.target.value);
    });
    document.getElementById("cmdSearchInput").addEventListener("keydown", (e) => {
      if (e.key === "ArrowDown") { e.preventDefault(); moveCmdSelection(1); }
      else if (e.key === "ArrowUp") { e.preventDefault(); moveCmdSelection(-1); }
      else if (e.key === "Enter") { e.preventDefault(); runSelectedCmd(); }
    });
    document.getElementById("cmdList").addEventListener("click", (e) => {
      const item = e.target.closest(".cmd-item");
      if (!item) return;
      document.getElementById("cmdOverlay").classList.add("hidden");
      COMMANDS[Number(item.dataset.idx)]?.run();
    });
    window.addEventListener("resize", () => requestAnimationFrame(updateSidebarActivePill));
    initDockPhysics();
    document.getElementById("btnCloseToolModal").addEventListener("click", closeToolModal);
    document.getElementById("toolModalOverlay").addEventListener("click", (e) => {
      if (e.target.id === "toolModalOverlay") closeToolModal();
    });

    // Dashboard & Header Play
    const launchRoblox = async () => {
      showToast("Verificando Roblox e iniciando…");
      const r = await invoke("roblox.launch");
      showToast(r.message, r.success ? "success" : "error");
    };
    document.getElementById("btnHeaderPlay").addEventListener("click", launchRoblox);
    const dashPlayBtn = document.getElementById("btnDashPlay");
    if (dashPlayBtn) dashPlayBtn.addEventListener("click", launchRoblox);

    // Interactive Liquid Glass specular highlight tracking
    document.getElementById("pageScroll").addEventListener("mousemove", (e) => {
      if (currentSettings.lowEndModeEnabled || currentSettings.reduceMotion) return;
      const card = e.target.closest(".glass-sheen-card");
      if (!card) return;
      const rect = card.getBoundingClientRect();
      card.style.setProperty("--mx", `${e.clientX - rect.left}px`);
      card.style.setProperty("--my", `${e.clientY - rect.top}px`);
    });
    document.getElementById("btnOpenLogsFromDash")?.addEventListener("click", () => switchPage("logs"));
    document.getElementById("qaAutoTune")?.addEventListener("click", () => switchPage("noozy-ai"));
    document.getElementById("qaHopSp")?.addEventListener("click", () => {
      const pid = currentStatus.placeId || document.getElementById("serverPlaceInput").value || "2753915549";
      invoke("gamehub.hopSp", { placeId: pid }).then((r) => showToast(r.message, r.success ? "success" : "error"));
    });
    document.getElementById("qaApplyFlags")?.addEventListener("click", () => invoke("flags.apply").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("qaSyncOffsets")?.addEventListener("click", () => invoke("flags.syncOffsets").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("qaKillSwitch")?.addEventListener("click", () => invoke("flags.clear").then((r) => showToast(r.message, r.success ? "success" : "error")));

    document.getElementById("btnDashSyncVer").addEventListener("click", () => {
      showToast("Sincronizando versão do Roblox…", "info");
      invoke("deployment.syncAndClean").then((r) => { showToast(r.message, r.success ? "success" : "error"); loadDeploymentDashboard(); }).catch((e) => showToast(e?.message || "Erro ao sincronizar.", "error"));
    });
    document.getElementById("btnDashCleanVer").addEventListener("click", () => {
      invoke("deployment.cleanup").then((r) => { showToast(r.message, r.success ? "success" : "error"); loadDeploymentDashboard(); }).catch((e) => showToast(e?.message || "Erro ao limpar.", "error"));
    });

    // Game Hub
    document.getElementById("btnToggleAddGame").addEventListener("click", () => document.getElementById("addGameDrawer").classList.toggle("hidden"));
    document.getElementById("btnCancelAddGame").addEventListener("click", () => document.getElementById("addGameDrawer").classList.add("hidden"));
    document.getElementById("btnSaveGame").addEventListener("click", async () => {
      try {
        allGames = await invoke("gamehub.add", { placeIdOrUrl: document.getElementById("gamePlaceInput").value });
        document.getElementById("gamePlaceInput").value = "";
        document.getElementById("addGameDrawer").classList.add("hidden");
        renderGameHub();
        showToast("Jogo salvo nos favoritos.", "success");
      } catch (err) { showToast(err.message, "error"); }
    });
    document.getElementById("gameHubGrid").addEventListener("change", async (e) => {
      if (!e.target.classList.contains("game-acc-select")) return;
      const card = e.target.closest(".game-card");
      if (!card) return;
      allGames = await invoke("gamehub.setAccount", { placeId: card.dataset.place, accountId: e.target.value || null });
      showToast("Conta preferida atualizada.", "success");
    });

    // Auto-hide dock ao rolar para baixo
    let lastScrollTop = 0;
    document.getElementById("pageScroll").addEventListener("scroll", (e) => {
      const dockWrap = document.getElementById("floatingDockWrap");
      if (!dockWrap || currentSettings.navigationMode !== "Top") return;
      const st = e.target.scrollTop;
      dockWrap.classList.toggle("dock-hidden", st > lastScrollTop && st > 90);
      lastScrollTop = st;
    });

    document.getElementById("gameHubGrid").addEventListener("click", async (e) => {
      const card = e.target.closest(".game-card");
      if (!card) return;
      const placeId = card.dataset.place;
      if (e.target.classList.contains("game-play")) {
        const r = await invoke("gamehub.launch", { placeId });
        showToast(r.message, "success");
      } else if (e.target.classList.contains("game-hop")) {
        const r = await invoke("gamehub.hopSp", { placeId });
        showToast(r.message, r.success ? "success" : "error");
      } else if (e.target.classList.contains("game-del")) {
        allGames = await invoke("gamehub.remove", { placeId });
        renderGameHub();
      }
    });

    document.getElementById("ffQuickStatusFilter").addEventListener("click", (e) => {
      const pill = e.target.closest(".ff-status-pill");
      if (!pill) return;
      flagStatusFilter = pill.dataset.status;
      document.querySelectorAll(".ff-status-pill").forEach((b) => {
        b.classList.toggle("btn-primary", b === pill);
        b.classList.toggle("btn-glass", b !== pill);
      });
      visibleFlagsLimit = 80;
      renderFlags();
    });
    document.getElementById("btnFfRemoveMissing").addEventListener("click", async () => {
      const r = await invoke("flags.removeMissing");
      if (r.flags) { allFlags = r.flags; renderFlags(); }
      showToast(r.message, "info");
    });

    // Accounts
    document.getElementById("btnAddAccountChromium").addEventListener("click", () => invoke("accounts.loginWindow").then(loadAccounts));
    document.getElementById("btnToggleCookieDrawer").addEventListener("click", () => document.getElementById("cookieImportDrawer").classList.toggle("hidden"));
    document.getElementById("btnConfirmCookieImport").addEventListener("click", async () => {
      try {
        const r = await invoke("accounts.importCookie", {
          cookie: document.getElementById("cookieValueInput").value,
          alias: document.getElementById("cookieAliasInput").value
        });
        document.getElementById("cookieValueInput").value = "";
        document.getElementById("cookieImportDrawer").classList.add("hidden");
        showToast(r.message, "success");
        loadAccounts();
      } catch (err) { showToast(err.message, "error"); }
    });
    document.getElementById("accountsList").addEventListener("click", async (e) => {
      const row = e.target.closest("[data-acc]");
      if (!row) return;
      const id = row.dataset.acc;
      if (e.target.classList.contains("acc-launch")) {
        const r = await invoke("accounts.launch", { id });
        showToast(r.message, r.success ? "success" : "error");
      } else if (e.target.classList.contains("acc-validate")) {
        const r = await invoke("accounts.validate", { id });
        showToast(r.message, r.success ? "success" : "error");
      } else if (e.target.classList.contains("acc-remove")) {
        await invoke("accounts.remove", { id });
        loadAccounts();
      }
    });

    // Servers
    document.getElementById("btnServerRefresh").addEventListener("click", loadServers);
    document.getElementById("serverSortFilter").addEventListener("change", renderServers);
    document.getElementById("serverRegionFilter").addEventListener("change", renderServers);
    document.getElementById("btnServerHopSp").addEventListener("click", () => {
      const placeId = document.getElementById("serverPlaceInput").value.trim() || currentStatus.placeId || "2753915549";
      invoke("gamehub.hopSp", { placeId }).then((r) => showToast(r.message, r.success ? "success" : "error"));
    });
    document.getElementById("serversList").addEventListener("click", (e) => {
      const copyBtn = e.target.closest(".srv-copy");
      if (copyBtn) {
        navigator.clipboard.writeText(copyBtn.dataset.job).then(() => showToast("JobId copiado.", "success"));
        return;
      }
      const btn = e.target.closest(".srv-join");
      if (!btn) return;
      const placeId = document.getElementById("serverPlaceInput").value.trim() || currentStatus.placeId || "2753915549";
      invoke("servers.join", { placeId, jobId: btn.dataset.job }).then((r) => showToast(r.message, "success"));
    });

    // FastFlags
    document.querySelectorAll(".quick-game-preset").forEach((btn) => {
      btn.addEventListener("click", async () => {
        const r = await invoke("flags.quickPreset", { key: btn.dataset.preset });
        if (r.flags) { allFlags = r.flags; renderFlags(); }
        showToast(r.message, r.success ? "success" : "error");
      });
    });
    document.getElementById("btnOpenCatalogModal").addEventListener("click", openCatalogModal);

    document.getElementById("profileSelector").addEventListener("change", async (e) => {
      document.getElementById("btnDeleteProfile").classList.toggle("hidden", !e.target.value);
      if (e.target.value) {
        const r = await invoke("profiles.select", { id: e.target.value });
        if (r.flags) { allFlags = r.flags; renderFlags(); }
        showToast(r.message, "success");
      }
    });
    document.getElementById("btnDetectActiveGame").addEventListener("click", async () => {
      try {
        const r = await invoke("profiles.detectActive");
        await loadProfiles();
        showToast(r.message, "success");
      } catch (err) { showToast(err.message, "error"); }
    });
    document.getElementById("btnToggleNewProfile").addEventListener("click", () => document.getElementById("newProfileDrawer").classList.toggle("hidden"));
    document.getElementById("btnCancelNewProfile").addEventListener("click", () => document.getElementById("newProfileDrawer").classList.add("hidden"));
    document.getElementById("btnSaveNewProfile").addEventListener("click", async () => {
      try {
        const r = await invoke("profiles.save", {
          name: document.getElementById("newProfileName").value,
          placeId: document.getElementById("newProfilePlace").value
        });
        document.getElementById("newProfileDrawer").classList.add("hidden");
        await loadProfiles();
        showToast(r.message, "success");
      } catch (err) { showToast(err.message, "error"); }
    });
    document.getElementById("btnDeleteProfile").addEventListener("click", async () => {
      const id = document.getElementById("profileSelector").value;
      if (!id) return;
      await invoke("profiles.delete", { id });
      await loadProfiles();
      showToast("Perfil excluído.", "info");
    });

    document.getElementById("btnFfAdd").addEventListener("click", async () => {
      try {
        allFlags = await invoke("flags.add", {
          name: document.getElementById("ffNameInput").value,
          value: document.getElementById("ffValueInput").value,
          type: document.getElementById("ffTypeInput").value
        });
        document.getElementById("ffNameInput").value = "";
        document.getElementById("ffValueInput").value = "";
        renderFlags();
        showToast("FastFlag adicionada.", "success");
      } catch (err) { showToast(err.message, "error"); }
    });

    document.getElementById("ffSearchInput").addEventListener("input", () => { visibleFlagsLimit = 80; renderFlags(); });
    document.getElementById("ffTypeFilter").addEventListener("change", () => { visibleFlagsLimit = 80; renderFlags(); });
    document.getElementById("btnLoadMoreFlags").addEventListener("click", () => { visibleFlagsLimit += 100; renderFlags(); });

    document.getElementById("btnFfApply").addEventListener("click", () => invoke("flags.apply").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnFfImportJson").addEventListener("click", () => document.getElementById("ffImportJsonDrawer").classList.toggle("hidden"));
    document.getElementById("btnFfCancelImportJson").addEventListener("click", () => document.getElementById("ffImportJsonDrawer").classList.add("hidden"));
    document.getElementById("btnFfConfirmImportJson").addEventListener("click", async () => {
      try {
        allFlags = await invoke("flags.importJson", { json: document.getElementById("ffImportJsonArea").value });
        document.getElementById("ffImportJsonDrawer").classList.add("hidden");
        renderFlags();
        showToast("JSON importado.", "success");
      } catch (err) { showToast(err.message, "error"); }
    });
    document.getElementById("btnFfImportFile").addEventListener("click", async () => {
      const res = await invoke("flags.importFile");
      if (Array.isArray(res)) { allFlags = res; renderFlags(); showToast("Arquivo importado.", "success"); }
    });
    document.getElementById("btnFfExportFile").addEventListener("click", () => invoke("flags.exportFile").then((r) => { if (!r.cancelled) showToast(r.message, "success"); }));
    document.getElementById("btnFfToggleAll").addEventListener("click", async () => {
      const anyOff = allFlags.some((f) => !f.enabled);
      allFlags = await invoke("flags.selectAll", { enabled: anyOff });
      renderFlags();
    });
    document.getElementById("btnFfAutoFix").addEventListener("click", async () => {
      const r = await invoke("flags.autoFix");
      if (r.flags) { allFlags = r.flags; renderFlags(); }
      showToast(r.message, r.success ? "success" : "error");
    });
    document.getElementById("btnFfScanOffsets").addEventListener("click", () => invoke("flags.forceAob").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnFfRefreshLive").addEventListener("click", () => invoke("flags.refreshLiveMap").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnFfClearPlayer")?.addEventListener("click", () => invoke("flags.clearPlayer").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnFfClearStudio")?.addEventListener("click", () => invoke("flags.clearStudio").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnFfClearAll").addEventListener("click", async () => {
      allFlags = await invoke("flags.clearAll");
      renderFlags();
      showToast("Lista de flags limpa.", "info");
    });

    document.getElementById("flagsList").addEventListener("click", async (e) => {
      const row = e.target.closest(".ff-row");
      if (!row) return;
      const name = row.dataset.flag;
      if (e.target.classList.contains("ff-toggle")) {
        allFlags = await invoke("flags.toggle", { name, enabled: e.target.checked });
        renderFlags();
      } else if (e.target.classList.contains("ff-remove")) {
        allFlags = await invoke("flags.remove", { name });
        renderFlags();
      } else if (e.target.classList.contains("ff-bind-btn")) {
        const flag = allFlags.find((f) => f.name === name);
        if (flag) openBindModal(flag);
      }
    });
    document.getElementById("flagsList").addEventListener("change", async (e) => {
      if (!e.target.classList.contains("ff-val-input")) return;
      const row = e.target.closest(".ff-row");
      if (!row) return;
      try {
        allFlags = await invoke("flags.updateValue", { name: row.dataset.flag, value: e.target.value, type: row.dataset.type });
        showToast("Valor atualizado.", "success");
      } catch (err) {
        showToast(err.message, "error");
        renderFlags();
      }
    });

    // Presets
    document.getElementById("presetSearchInput").addEventListener("input", renderPresets);
    document.getElementById("presetsList").addEventListener("click", async (e) => {
      const row = e.target.closest(".preset-row");
      if (!row) return;
      const p = allPresets.find((x) => x.id === row.dataset.preset);
      if (e.target.classList.contains("preset-fav") && p) {
        await invoke("presets.toggleFavorite", { id: p.id });
        p.isFavorite = !p.isFavorite;
        renderPresets();
        return;
      }
      selectPreset(p);
    });
    document.getElementById("btnApplySelectedPreset").addEventListener("click", async () => {
      if (!selectedPreset) return;
      const r = await invoke("presets.apply", { id: selectedPreset.id });
      if (r.flags) allFlags = r.flags;
      showToast(r.message, r.success ? "success" : "error");
    });
    document.getElementById("btnExportSelectedPreset").addEventListener("click", () => {
      if (!selectedPreset) return;
      const blob = new Blob([JSON.stringify(selectedPreset.flags || {}, null, 2)], { type: "application/json" });
      const a = document.createElement("a");
      a.href = URL.createObjectURL(blob);
      a.download = `${(selectedPreset.name || "preset").replace(/[^\w\-]+/g, "_")}.json`;
      a.click();
      URL.revokeObjectURL(a.href);
      showToast("Preset exportado em .json.", "success");
    });
    document.getElementById("btnShareSelectedPreset").addEventListener("click", async () => {
      if (!selectedPreset) return;
      const r = await invoke("presets.share", { id: selectedPreset.id });
      if (r.link) await navigator.clipboard.writeText(r.link).catch(() => {});
      showToast(r.message, r.success ? "success" : "error");
    });
    document.getElementById("btnDeleteSelectedPreset").addEventListener("click", async () => {
      if (!selectedPreset) return;
      const r = await invoke("presets.deleteCustom", { id: selectedPreset.id });
      showToast(r.message, r.success ? "success" : "info");
      selectPreset(null);
      loadPresets();
    });
    document.getElementById("btnSaveCustomPreset").addEventListener("click", async () => {
      try {
        const r = await invoke("presets.saveCustom", {
          name: document.getElementById("customPresetName").value,
          description: document.getElementById("customPresetDesc").value,
          isPublic: document.getElementById("customPresetVis").value === "public"
        });
        document.getElementById("customPresetName").value = "";
        document.getElementById("customPresetDesc").value = "";
        showToast(r.message, "success");
        loadPresets();
      } catch (err) { showToast(err.message, "error"); }
    });

    // Tweaks
    document.getElementById("btnTwApplyEngine").addEventListener("click", () => invoke("tweaks.applyEngine", {
      preset: document.getElementById("twPreset").value,
      renderer: document.getElementById("twRenderer").value,
      textureQuality: Number(document.getElementById("twTexture").value),
      meshQuality: Number(document.getElementById("twMesh").value),
      msaa: Number(document.getElementById("twMsaa").value),
      preserveDpi: document.getElementById("twDpi").checked,
      reducePostFx: document.getElementById("twPostFx").checked,
      graySky: document.getElementById("twGraySky").checked
    }).then((r) => showToast(r.message, r.success ? "success" : "error")));

    document.getElementById("btnTwPotato").addEventListener("click", () => invoke("tweaks.potatoTextures").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnTwRestoreTex").addEventListener("click", () => invoke("tweaks.restoreTextures").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnTwApplyCursor").addEventListener("click", () => invoke("tweaks.applyCursor", {
      preset: document.getElementById("twCursorPreset").value,
      target: document.getElementById("twCursorTarget").value
    }).then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnTwRestoreCursor").addEventListener("click", () => invoke("tweaks.restoreCursor").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnTwPreviewSound").addEventListener("click", () => invoke("tweaks.previewDeathSound", { preset: document.getElementById("twSoundPreset").value }));
    document.getElementById("btnTwApplySound").addEventListener("click", () => invoke("tweaks.applyDeathSound", { preset: document.getElementById("twSoundPreset").value }).then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnTwRestoreSound").addEventListener("click", () => invoke("tweaks.restoreDeathSound").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnTwApplyFont").addEventListener("click", () => invoke("tweaks.applyFont").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnTwRestoreFont").addEventListener("click", () => invoke("tweaks.restoreFont").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnTwApplyFps").addEventListener("click", () => invoke("fps.apply", { targetFps: Number(document.getElementById("twFpsInput").value) || 240, enabled: true }).then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnTwRestoreFps").addEventListener("click", () => invoke("fps.restore").then((r) => showToast(r.message, r.success ? "success" : "error")));

    // Versions
    document.getElementById("btnVerVerify").addEventListener("click", loadVersions);
    document.getElementById("btnVerSyncClean").addEventListener("click", () => {
      showToast("Sincronizando versão do Roblox…", "info");
      invoke("deployment.syncAndClean").then((r) => { showToast(r.message, r.success ? "success" : "error"); loadVersions(); }).catch((e) => showToast(e?.message || "Erro ao sincronizar.", "error"));
    });
    document.getElementById("btnVerRepair").addEventListener("click", () => invoke("deployment.repair").then((r) => { showToast(r.message, r.success ? "success" : "error"); loadVersions(); }));
    document.getElementById("btnVerUnpin").addEventListener("click", () => invoke("deployment.pin", { versionGuid: null }).then(() => { showToast("Versão desafixada.", "info"); loadVersions(); }));
    document.getElementById("btnVerInstallSpecific").addEventListener("click", () => invoke("deployment.deploySpecific", { versionGuid: document.getElementById("verGuidInput").value }).then((r) => { showToast(r.message, r.success ? "success" : "error"); loadVersions(); }));
    document.getElementById("btnOpenStudio").addEventListener("click", () => invoke("deployment.openStudio").then((r) => showToast(r.message, "success")).catch((e) => showToast(e.message, "error")));
    document.getElementById("versionsInstalledList").addEventListener("click", (e) => {
      if (e.target.classList.contains("ver-open-folder")) invoke("deployment.openFolder", { path: e.target.dataset.path });
      else if (e.target.classList.contains("ver-pin")) invoke("deployment.pin", { versionGuid: e.target.dataset.guid }).then(() => { showToast("Versão fixada.", "success"); loadVersions(); });
      else if (e.target.classList.contains("ver-delete")) invoke("deployment.deleteVersion", { versionGuid: e.target.dataset.guid }).then((r) => { showToast(r.message, "success"); loadVersions(); }).catch((err) => showToast(err.message, "error"));
    });

    // Integrations
    document.getElementById("farmEnabledToggle").addEventListener("change", (e) => invoke("integrations.farmToggle", { enabled: e.target.checked }).then(renderFarm));
    document.getElementById("btnFarmRejoin").addEventListener("click", () => invoke("integrations.farmRejoin").then(renderFarm));
    document.getElementById("btnFarmReset").addEventListener("click", () => invoke("integrations.farmReset").then(renderFarm));
    document.getElementById("btnIntDiscordTest").addEventListener("click", () => invoke("integrations.discordTest").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("interceptToggle").addEventListener("change", (e) => invoke("integrations.interceptToggle", { enabled: e.target.checked }).then((r) => showToast(r.message, r.success ? "success" : "error")));

    // Logs
    document.getElementById("logLevelFilter").addEventListener("change", renderLogs);
    document.getElementById("logModuleFilter").addEventListener("change", renderLogs);
    document.getElementById("logSearchInput").addEventListener("input", renderLogs);
    document.getElementById("btnClearLogs").addEventListener("click", () => invoke("logs.clear").then(() => { allLogs = []; renderLogs(); }));
    document.getElementById("btnCopyLogs").addEventListener("click", () => navigator.clipboard.writeText(allLogs.map((l) => l.display || l.message).join("\n")).then(() => showToast("Logs copiados.", "success")));
    document.getElementById("btnExportLogs").addEventListener("click", () => {
      const text = allLogs.map((l) => `[${l.time}] [${l.level}] ${l.message}`).join("\n");
      const blob = new Blob([text], { type: "text/plain;charset=utf-8" });
      const a = document.createElement("a");
      a.href = URL.createObjectURL(blob);
      a.download = `rikeoware-logs-${new Date().toISOString().slice(0, 10)}.txt`;
      a.click();
      URL.revokeObjectURL(a.href);
      showToast("Logs exportados em .txt.", "success");
    });
    document.getElementById("btnOpenLogsFolder").addEventListener("click", () => invoke("logs.openFolder"));

    // Settings & Support
    document.querySelectorAll("[data-setting]").forEach((el) => {
      el.addEventListener("change", async () => {
        const key = el.dataset.setting;
        let val = el.type === "checkbox" ? el.checked : (el.type === "number" || key === "persistenceMode" || key === "watchdogInterval" || key === "backgroundTargetFps" || key === "uiScalePercent" || key === "textScalePercent" ? Number(el.value) : el.value);
        applyVisualSettings(await invoke("settings.update", { [key]: val }));
      });
    });

    document.getElementById("btnResetCustomAccent").addEventListener("click", async () => applyVisualSettings(await invoke("settings.update", { customAccentColor: "" })));
    document.getElementById("btnPickBgImage").addEventListener("click", async () => {
      const res = await invoke("settings.pickBackground");
      if (!res.cancelled) applyVisualSettings(res);
    });
    document.getElementById("btnRpcTestSettings").addEventListener("click", () => invoke("integrations.discordTest").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnRestoreLatestFlags").addEventListener("click", () => invoke("flags.restoreBackup").then((r) => showToast(r.message, r.success ? "success" : "error")));
    document.getElementById("btnExportFullBackup").addEventListener("click", () => invoke("support.exportBackup").then((r) => { if (!r.cancelled) showToast(r.message, r.success ? "success" : "error"); }));
    document.getElementById("btnImportFullBackup").addEventListener("click", () => invoke("support.importBackup").then((r) => { if (!r.cancelled) showToast(r.message, r.success ? "success" : "error"); }));
    document.getElementById("btnCheckAppUpdate")?.addEventListener("click", () => invoke("app.checkUpdate", { openBrowser: true }).then((r) => showToast(r.message, r.hasUpdate ? "info" : "success")).catch((e) => showToast(e.message, "error")));
    document.getElementById("btnCenterWindow").addEventListener("click", () => invoke("window.action", { command: "center" }));
    document.getElementById("btnReplayTutorial")?.addEventListener("click", () => startTutorialTour(0));
    document.getElementById("btnMigrateRikeoware")?.addEventListener("click", async () => {
      const res = await invoke("settings.migrateRikeoware");
      if (res.success) {
        if (res.settings) applyVisualSettings(res.settings);
        if (res.flags) { allFlags = res.flags; renderFlags(); }
        if (res.games) { allGames = res.games; renderGameHub(); }
        if (res.accounts) { allAccounts = res.accounts; renderGameHub(); }
      }
      showToast(res.message, res.success ? "success" : "info");
    });
    document.getElementById("btnResetAccessibility").addEventListener("click", async () => {
      applyVisualSettings(await invoke("settings.resetAccessibility"));
      showToast("Acessibilidade restaurada.", "success");
    });

    document.getElementById("btnOpenDiagnostics").addEventListener("click", async () => {
      const items = await invoke("support.diagnostics");
      openToolModal("Diagnóstico do Sistema", `<div class="stack-list">${(items || []).map((i) =>
        `<div class="list-row"><div><strong>${escapeHtml(i.name)}</strong><div class="muted-xs">${escapeHtml(i.detail)}</div></div><span class="tag-badge">${escapeHtml(i.status)}</span></div>`
      ).join("")}</div>`);
    });
    document.getElementById("btnOpenHistory").addEventListener("click", async () => {
      const items = await invoke("support.history");
      openToolModal("Histórico de Alterações", `<div class="stack-list">${(items || []).map((i) =>
        `<div class="list-row"><div><strong>${escapeHtml(i.action)}</strong><div class="muted-xs">${escapeHtml(i.detail)}</div></div><span class="muted-xs">${escapeHtml(i.time)}</span></div>`
      ).join("") || '<p class="muted-sm">Sem alterações registradas.</p>'}</div>`);
    });
    document.getElementById("btnOpenSessions").addEventListener("click", async () => {
      const items = await invoke("support.sessions");
      openToolModal("Central de Sessões", `<div class="stack-list">${(items || []).map((i) =>
        `<div class="list-row"><div><strong>${escapeHtml(i.game)}</strong><div class="muted-xs">${escapeHtml(i.server)} • ${escapeHtml(i.date)}</div></div><span class="tag-badge">${escapeHtml(i.duration)}</span></div>`
      ).join("") || '<p class="muted-sm">Nenhuma sessão registrada.</p>'}</div>`);
    });
    document.getElementById("btnOpenCleanup").addEventListener("click", async () => {
      const rep = await invoke("support.cleanupScan");
      openToolModal("Limpeza e Armazenamento", `
        <p class="muted-sm">Total encontrado: <strong>${escapeHtml(rep.sizeLabel)}</strong> (${rep.totalFiles} arquivos)</p>
        <div class="stack-list" style="margin:10px 0;">${(rep.items || []).map((i) =>
          `<div class="list-row"><div><strong>${escapeHtml(i.name)}</strong><div class="muted-xs">${escapeHtml(i.description)}</div></div><span>${i.files} arq.</span></div>`
        ).join("")}</div>
        <button class="btn btn-primary" id="btnRunCleanupNow">Limpar Logs e Cache</button>
      `);
      document.getElementById("btnRunCleanupNow").addEventListener("click", async () => {
        await invoke("support.cleanupRun", { robloxLogs: true, robloxCache: true, noozyLogs: true, backups: false });
        closeToolModal();
        showToast("Limpeza concluída.", "success");
      });
    });
  }

  let snowRaf = 0;
  let snowFlakes = [];
  function updateChristmasSnow(active) {
    const canvas = document.getElementById("christmasSnowCanvas");
    if (!canvas) return;
    if (!active) {
      if (snowRaf) { cancelAnimationFrame(snowRaf); snowRaf = 0; }
      const ctx = canvas.getContext("2d");
      ctx?.clearRect(0, 0, canvas.width, canvas.height);
      return;
    }
    if (snowRaf) return;
    const resize = () => {
      canvas.width = window.innerWidth;
      canvas.height = window.innerHeight;
    };
    resize();
    if (snowFlakes.length === 0) {
      snowFlakes = Array.from({ length: 95 }, () => {
        const crystal = Math.random() > 0.68;
        return {
          x: Math.random() * window.innerWidth,
          y: Math.random() * window.innerHeight,
          r: crystal ? (2.6 + Math.random() * 3.0) : (1.2 + Math.random() * 2.7),
          vy: 0.55 + Math.random() * 1.25,
          vx: (Math.random() - 0.5) * 0.42,
          phase: Math.random() * Math.PI * 2,
          rot: Math.random() * Math.PI * 2,
          rotSpeed: (Math.random() - 0.5) * 0.015,
          crystal,
          alpha: crystal ? (0.55 + Math.random() * 0.4) : (0.35 + Math.random() * 0.55)
        };
      });
    }
    const ctx = canvas.getContext("2d");
    const step = () => {
      if (!document.body.classList.contains("theme-christmas") || document.body.classList.contains("mode-lite") || document.body.classList.contains("reduce-motion")) {
        snowRaf = 0;
        return;
      }
      if (canvas.width !== window.innerWidth || canvas.height !== window.innerHeight) resize();
      ctx.clearRect(0, 0, canvas.width, canvas.height);
      for (const f of snowFlakes) {
        f.phase += 0.018;
        f.rot += f.rotSpeed;
        f.y += f.vy;
        f.x += f.vx + Math.sin(f.phase) * 0.42;
        if (f.y > canvas.height + 10) { f.y = -10; f.x = Math.random() * canvas.width; }
        if (f.x > canvas.width + 10) f.x = -10;
        if (f.x < -10) f.x = canvas.width + 10;
        ctx.save();
        ctx.globalAlpha = f.alpha;
        if (f.crystal) {
          ctx.strokeStyle = "#e0f2fe";
          ctx.lineWidth = 1.1;
          ctx.translate(f.x, f.y);
          ctx.rotate(f.rot);
          const arm = f.r * 1.7;
          const tip = arm * 0.62;
          const barb = arm * 0.28;
          for (let i = 0; i < 6; i++) {
            ctx.beginPath();
            ctx.moveTo(0, 0);
            ctx.lineTo(arm, 0);
            ctx.moveTo(tip, -barb);
            ctx.lineTo(tip + barb * 0.7, 0);
            ctx.lineTo(tip, barb);
            ctx.stroke();
            ctx.rotate(Math.PI / 3);
          }
        } else {
          ctx.fillStyle = "#ffffff";
          ctx.beginPath();
          ctx.arc(f.x, f.y, f.r, 0, Math.PI * 2);
          ctx.fill();
        }
        ctx.restore();
      }
      snowRaf = requestAnimationFrame(step);
    };
    snowRaf = requestAnimationFrame(step);
  }

  async function toggleChristmasTheme() {
    const next = !currentSettings.christmasThemeEnabled;
    const updated = await invoke("settings.update", { christmasThemeEnabled: next, christmasOfferShown: true });
    applyVisualSettings(updated);
    showToast(next ? "Tema de Natal ativado com decorações e neve!" : "Tema de Natal desativado.", "success");
  }

  // --- INTERACTIVE SPOTLIGHT TUTORIAL + FISH AUDIO ---
  const TOUR_COPY = {
    "pt-BR": {
      stepLabel: (i, n) => `PASSO ${i + 1} DE ${n}`,
      next: "Próximo",
      finish: "Concluir",
      prev: "Anterior",
      skip: "Pular",
      steps: [
        { page: "dashboard", target: ".hero-strip", title: "1 · Dashboard e Execução", text: "Bem-vindo ao Rikeoware. Aqui no Dashboard você inicia o Roblox, confere se as offsets estão sincronizadas e acompanha tudo em tempo real." },
        { page: "fastflags", target: ".nav-link[data-page='fastflags']", title: "2 · FastFlags ao Vivo", text: "Na aba FastFlags, você ajusta limites de FPS, gráficos e otimizações de memória com aplicação segura em tempo real." },
        { page: "presets", target: ".nav-link[data-page='presets']", title: "3 · Presets Prontos", text: "Em Presets, você aplica pacotes prontos para mais FPS ou melhor visual com um clique, sem precisar configurar tudo na mão." },
        { page: "servers", target: ".nav-link[data-page='servers']", title: "4 · Servidores e Contas", text: "Em Servidores e Contas, você escolhe a região ideal como São Paulo, encontra salas com menor ping e alterna perfis rapidinho." },
        { page: "dashboard", target: "#btnLiteMode", title: "5 · Modo PC Fraco e Atalhos", text: "Se o seu PC for mais simples, ative o modo Lite no topo para desligar efeitos pesados. Pressione Ctrl+K a qualquer hora para busca rápida!" }
      ]
    },
    "en-US": {
      stepLabel: (i, n) => `STEP ${i + 1} OF ${n}`,
      next: "Next",
      finish: "Finish",
      prev: "Back",
      skip: "Skip",
      steps: [
        { page: "dashboard", target: ".hero-strip", title: "1 · Dashboard & Launch", text: "Welcome to Rikeoware. Right here on the Dashboard you launch Roblox, check synced offsets, and monitor everything in real time." },
        { page: "fastflags", target: ".nav-link[data-page='fastflags']", title: "2 · Live FastFlags", text: "In the FastFlags tab, you tune FPS limits, graphics, and memory optimizations with safe real-time injection." },
        { page: "presets", target: ".nav-link[data-page='presets']", title: "3 · Ready Presets", text: "In Presets, you apply ready-made packs for higher FPS or cleaner visuals in one click, without manual setup." },
        { page: "servers", target: ".nav-link[data-page='servers']", title: "4 · Servers & Accounts", text: "In Servers and Accounts, you pick your best region, find low-ping lobbies, and switch profiles in seconds." },
        { page: "dashboard", target: "#btnLiteMode", title: "5 · Lite Mode & Shortcuts", text: "If you are on a lighter PC, toggle Lite mode at the top to disable heavy blur effects. Press Ctrl+K anytime for quick commands!" }
      ]
    },
    "es-ES": {
      stepLabel: (i, n) => `PASO ${i + 1} DE ${n}`,
      next: "Siguiente",
      finish: "Finalizar",
      prev: "Anterior",
      skip: "Saltar",
      steps: [
        { page: "dashboard", target: ".hero-strip", title: "1 · Dashboard y Ejecución", text: "Bienvenido a Rikeoware. Aquí en el Dashboard inicias Roblox, verificas los offsets sincronizados y monitoreas todo en tiempo real." },
        { page: "fastflags", target: ".nav-link[data-page='fastflags']", title: "2 · FastFlags en Vivo", text: "En la pestaña FastFlags, ajustas límites de FPS, gráficos y optimizaciones de memoria con aplicación segura en tiempo real." },
        { page: "presets", target: ".nav-link[data-page='presets']", title: "3 · Presets Listos", text: "En Presets, aplicas paquetes listos para más FPS o mejor calidad visual en un clic, sin configurar todo a mano." },
        { page: "servers", target: ".nav-link[data-page='servers']", title: "4 · Servidores y Cuentas", text: "En Servidores y Cuentas, eliges tu mejor región, encuentras salas con menor ping y cambias de perfil en segundos." },
        { page: "dashboard", target: "#btnLiteMode", title: "5 · Modo PC Ligero y Atajos", text: "Si usas una PC más ligera, activa el modo Lite arriba para quitar efectos pesados. Pulsa Ctrl+K en cualquier momento para búsqueda rápida!" }
      ]
    }
  };

  let tourIndex = 0;
  let tourMuted = false;
  let tourAudio = null;
  let tourActive = false;

  function getTourLocale() {
    const lang = currentSettings?.language || "pt-BR";
    return TOUR_COPY[lang] ? lang : "pt-BR";
  }

  function stopTourAudio() {
    if (tourAudio) {
      tourAudio.pause();
      tourAudio.currentTime = 0;
      tourAudio = null;
    }
    document.getElementById("tourWave")?.classList.remove("playing");
  }

  function playTourStepAudio(index) {
    stopTourAudio();
    if (tourMuted) return;
    const lang = getTourLocale();
    const audio = new Audio(`./audio/${lang}/step${index + 1}.mp3`);
    audio.volume = 1.0;
    tourAudio = audio;
    const wave = document.getElementById("tourWave");
    audio.addEventListener("playing", () => wave?.classList.add("playing"));
    audio.addEventListener("ended", () => wave?.classList.remove("playing"));
    audio.addEventListener("pause", () => wave?.classList.remove("playing"));
    audio.play().catch(() => wave?.classList.remove("playing"));
  }

  function positionTourStep(step) {
    const spot = document.getElementById("tourSpotlight");
    const card = document.getElementById("tourCard");
    if (!spot || !card) return;
    let el = document.querySelector(step.target);
    if (!el || el.offsetParent === null) {
      el = document.getElementById("page-" + step.page) || document.getElementById("topbarTitle");
    }
    const rect = el.getBoundingClientRect();
    const pad = 6;
    const top = Math.max(8, rect.top - pad);
    const left = Math.max(8, rect.left - pad);
    const width = Math.min(window.innerWidth - left - 8, rect.width + pad * 2);
    const height = Math.min(window.innerHeight - top - 8, rect.height + pad * 2);
    spot.style.top = `${top}px`;
    spot.style.left = `${left}px`;
    spot.style.width = `${Math.max(40, width)}px`;
    spot.style.height = `${Math.max(32, height)}px`;

    const cardW = Math.min(390, window.innerWidth - 28);
    const cardH = card.offsetHeight || 188;
    let cardTop = top + height + 14;
    if (cardTop + cardH > window.innerHeight - 14) {
      cardTop = Math.max(14, top - cardH - 14);
    }
    let cardLeft = left;
    if (cardLeft + cardW > window.innerWidth - 14) {
      cardLeft = Math.max(14, window.innerWidth - cardW - 14);
    }
    card.style.top = `${cardTop}px`;
    card.style.left = `${cardLeft}px`;
  }

  function renderTourStep() {
    const copy = TOUR_COPY[getTourLocale()];
    const steps = copy.steps;
    const step = steps[tourIndex];
    if (!step) return;
    switchPage(step.page);

    document.getElementById("tourStepCounter").textContent = copy.stepLabel(tourIndex, steps.length);
    document.getElementById("tourTitle").textContent = step.title;
    document.getElementById("tourText").textContent = step.text;
    document.getElementById("btnTourSkip").textContent = copy.skip;
    const prevBtn = document.getElementById("btnTourPrev");
    prevBtn.textContent = copy.prev;
    prevBtn.disabled = tourIndex === 0;
    document.getElementById("btnTourNext").textContent = tourIndex === steps.length - 1 ? copy.finish : copy.next;

    const dots = document.getElementById("tourDots");
    dots.innerHTML = steps.map((_, i) => `<span class="tour-dot ${i === tourIndex ? "active" : ""}"></span>`).join("");

    requestAnimationFrame(() => positionTourStep(step));
    playTourStepAudio(tourIndex);
  }

  function startTutorialTour(startAt = 0) {
    tourIndex = startAt;
    tourActive = true;
    document.getElementById("tourOverlay")?.classList.remove("hidden");
    renderTourStep();
  }

  async function finishTutorialTour() {
    tourActive = false;
    stopTourAudio();
    document.getElementById("tourOverlay")?.classList.add("hidden");
    try {
      const updated = await invoke("settings.update", { hasSeenOnboarding: true });
      applyVisualSettings(updated);
      if (updated && updated.christmasOfferShown === false) {
        document.getElementById("christmasOfferCard")?.classList.remove("hidden");
      }
    } catch {}
  }

  async function init() {
    initLiquidGlassDisplacementMap();
    updateClock();
    setInterval(updateClock, 1000);
    wireEvents();
    document.getElementById("btnTourNext")?.addEventListener("click", () => {
      const total = TOUR_COPY[getTourLocale()].steps.length;
      if (tourIndex < total - 1) {
        tourIndex += 1;
        renderTourStep();
      } else {
        finishTutorialTour();
      }
    });
    document.getElementById("btnTourPrev")?.addEventListener("click", () => {
      if (tourIndex > 0) {
        tourIndex -= 1;
        renderTourStep();
      }
    });
    document.getElementById("btnTourSkip")?.addEventListener("click", finishTutorialTour);
    document.getElementById("btnTourSkipX")?.addEventListener("click", finishTutorialTour);
    document.getElementById("btnTourReplayAudio")?.addEventListener("click", () => {
      tourMuted = false;
      document.getElementById("btnTourMute").innerHTML = "&#128266;";
      playTourStepAudio(tourIndex);
    });
    document.getElementById("btnTourMute")?.addEventListener("click", () => {
      tourMuted = !tourMuted;
      document.getElementById("btnTourMute").innerHTML = tourMuted ? "&#128263;" : "&#128266;";
      if (tourMuted) stopTourAudio();
      else playTourStepAudio(tourIndex);
    });
    window.addEventListener("resize", () => {
      if (!tourActive) return;
      const step = TOUR_COPY[getTourLocale()].steps[tourIndex];
      if (step) positionTourStep(step);
    });
    const offerCard = document.getElementById("christmasOfferCard");
    const closeOffer = async (enable) => {
      offerCard?.classList.add("hidden");
      try {
        const updated = await invoke("settings.update", {
          christmasOfferShown: true,
          ...(enable !== undefined ? { christmasThemeEnabled: enable } : {})
        });
        applyVisualSettings(updated);
        if (enable) showToast("Tema de Natal ativado com guirlanda, luzes e neve!", "success");
      } catch {}
    };
    document.getElementById("btnAcceptXmasTheme")?.addEventListener("click", () => closeOffer(true));
    document.getElementById("btnDeclineXmasTheme")?.addEventListener("click", () => closeOffer(false));
    document.getElementById("btnDismissXmasOfferX")?.addEventListener("click", () => closeOffer(undefined));

    try {
      const data = await invoke("app.bootstrap");
      applyVisualSettings(data.settings);
      if (data.settings && data.settings.hasSeenOnboarding === false) {
        const langOverlay = document.getElementById("langWelcomeOverlay");
        let chosenLang = data.settings.language || "pt-BR";
        document.querySelectorAll("#langWelcomeGrid .lang-option").forEach((btn) => {
          btn.classList.toggle("active", btn.dataset.lang === chosenLang);
          btn.addEventListener("click", () => {
            chosenLang = btn.dataset.lang;
            document.querySelectorAll("#langWelcomeGrid .lang-option").forEach((b) => b.classList.toggle("active", b === btn));
          });
        });
        document.getElementById("btnLangWelcomeContinue")?.addEventListener("click", async () => {
          langOverlay?.classList.add("hidden");
          try {
            const updated = await invoke("settings.update", { language: chosenLang });
            applyVisualSettings(updated);
          } catch {}
          startTutorialTour(0);
        }, { once: true });
        langOverlay?.classList.remove("hidden");
      } else if (data.settings && data.settings.christmasOfferShown === false) {
        offerCard?.classList.remove("hidden");
      }
      renderStatus(data.status);
      allGames = data.games || [];
      allAccounts = data.accounts || [];
      renderGameHub();
      renderFarm(data.farm);
      allFlags = data.flags || [];
      allLogs = data.logs || [];
      renderLogs();
      loadDeploymentDashboard();
      invoke("monitor.refresh").then(renderStatus).catch(() => {});
      setTimeout(() => invoke("app.checkUpdate", { openBrowser: false }).then((r) => { if (r?.hasUpdate) showToast(r.message, "info"); }).catch(() => {}), 3000);
      if (data.settings?.startPage && PAGE_TITLES[data.settings.startPage]) {
        switchPage(data.settings.startPage);
      } else {
        requestAnimationFrame(updateSidebarActivePill);
      }
    } catch (err) {
      showToast(err.message, "error");
    }
  }

  init();
})();
