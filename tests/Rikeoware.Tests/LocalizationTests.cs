using System;
using System.Linq;
using System.Threading;
using System.Windows.Controls;
using Rikeoware.Controls;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class LocalizationTests
{
    [Fact]
    public void CatalogsHaveIdenticalKeys()
    {
        var english = LocalizationService.GetCatalogEnglish();
        var spanish = LocalizationService.GetCatalogSpanish();

        var missingInSpanish = english.Keys.Where(k => !spanish.ContainsKey(k)).ToList();
        var missingInEnglish = spanish.Keys.Where(k => !english.ContainsKey(k)).ToList();

        Assert.True(missingInSpanish.Count == 0, $"Missing in Spanish ({missingInSpanish.Count}): {string.Join(" | ", missingInSpanish)}");
        Assert.True(missingInEnglish.Count == 0, $"Missing in English ({missingInEnglish.Count}): {string.Join(" | ", missingInEnglish)}");
    }

    [Theory]
    [InlineData("Configurações", "en-US", "Settings")]
    [InlineData("Configurações", "es-ES", "Configuración")]
    [InlineData("Settings", "es-ES", "Configuración")]
    [InlineData("Configuración", "en-US", "Settings")]
    [InlineData("Settings", "pt-BR", "Configurações")]
    [InlineData("Configuración", "pt-BR", "Configurações")]
    [InlineData("Entrar", "en-US", "Join")]
    [InlineData("Entrar", "es-ES", "Unirse")]
    [InlineData("DESEMPENHO E FASTFLAGS", "en-US", "PERFORMANCE & FASTFLAGS")]
    [InlineData("DESEMPENHO E FASTFLAGS", "es-ES", "RENDIMIENTO Y FASTFLAGS")]
    [InlineData("PERFORMANCE & FASTFLAGS", "pt-BR", "DESEMPENHO E FASTFLAGS")]
    [InlineData("RENDIMIENTO Y FASTFLAGS", "pt-BR", "DESEMPENHO E FASTFLAGS")]
    [InlineData("Acessibilidade", "en-US", "Accessibility")]
    [InlineData("Acessibilidade", "es-ES", "Accesibilidad")]
    public void BiDirectionalTranslationsMapCorrectly(string source, string targetLang, string expected)
    {
        var actual = LocalizationService.Text(source, targetLang);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void SettingRowLocalizesTitleAndDescription()
    {
        RunInSta(() =>
        {
            var row = new SettingRow
            {
                Title = "Idioma da interface",
                Description = "Troque entre português, inglês e espanhol sem reiniciar o aplicativo."
            };

            LocalizationService.Apply(row, "en-US");
            Assert.Equal("Interface language", row.Title);
            Assert.Equal("Switch between Portuguese, English, and Spanish without restarting the app.", row.Description);

            LocalizationService.Apply(row, "es-ES");
            Assert.Equal("Idioma de la interfaz", row.Title);
            Assert.Equal("Cambia entre portugués, inglés y español sin reiniciar la aplicación.", row.Description);

            LocalizationService.Apply(row, "pt-BR");
            Assert.Equal("Idioma da interface", row.Title);
            Assert.Equal("Troque entre português, inglês e espanhol sem reiniciar o aplicativo.", row.Description);
        });
    }

    [Fact]
    public void StatusCardLocalizesTitleValueAndDescription()
    {
        RunInSta(() =>
        {
            var card = new StatusCard
            {
                Title = "JOGO",
                Value = "Não detectado",
                Description = "Aguardando processo"
            };

            LocalizationService.Apply(card, "en-US");
            Assert.Equal("GAME", card.Title);
            Assert.Equal("Not detected", card.Value);
            Assert.Equal("Waiting for process", card.Description);

            LocalizationService.Apply(card, "es-ES");
            Assert.Equal("JUEGO", card.Title);
            Assert.Equal("No detectado", card.Value);
            Assert.Equal("Esperando proceso", card.Description);
        });
    }

    [Fact]
    public void DataGridColumnHeadersLocalizeAcrossLanguages()
    {
        RunInSta(() =>
        {
            var grid = new DataGrid();
            grid.Columns.Add(new DataGridTextColumn { Header = "Ativo" });
            grid.Columns.Add(new DataGridTextColumn { Header = "Nome" });
            grid.Columns.Add(new DataGridTextColumn { Header = "Valor" });
            grid.Columns.Add(new DataGridTextColumn { Header = "Tipo" });
            grid.Columns.Add(new DataGridTextColumn { Header = "Atalho" });
            grid.Columns.Add(new DataGridTextColumn { Header = "Origem" });

            LocalizationService.Apply(grid, "en-US");
            Assert.Equal("Active", grid.Columns[0].Header);
            Assert.Equal("Name", grid.Columns[1].Header);
            Assert.Equal("Value", grid.Columns[2].Header);
            Assert.Equal("Type", grid.Columns[3].Header);
            Assert.Equal("Shortcut", grid.Columns[4].Header);
            Assert.Equal("Source", grid.Columns[5].Header);

            LocalizationService.Apply(grid, "es-ES");
            Assert.Equal("Activo", grid.Columns[0].Header);
            Assert.Equal("Nombre", grid.Columns[1].Header);
            Assert.Equal("Valor", grid.Columns[2].Header);
            Assert.Equal("Tipo", grid.Columns[3].Header);
            Assert.Equal("Atajo", grid.Columns[4].Header);
            Assert.Equal("Origen", grid.Columns[5].Header);
        });
    }

    [Theory]
    [InlineData("Rikeoware WPF iniciado com suporte a Memória e DF-Lock.", "en-US", "Rikeoware WPF started with Memory and DF-Lock support.")]
    [InlineData("Rikeoware WPF iniciado com suporte a Memória e DF-Lock.", "es-ES", "Rikeoware WPF iniciado con soporte para Memoria y DF-Lock.")]
    [InlineData("Rikeoware WPF iniciado com suporte a Memória e DF-Lock.", "pt-BR", "Rikeoware WPF iniciado com suporte a Memória e DF-Lock.")]
    [InlineData("Memória: Conectado ao Roblox (PID 1234, Base: 0x7FF700000000, Versão: version-123456)", "en-US", "Memory: Connected to Roblox (PID 1234, Base: 0x7FF700000000, Version: version-123456)")]
    [InlineData("Memória: Conectado ao Roblox (PID 1234, Base: 0x7FF700000000, Versão: version-123456)", "es-ES", "Memoria: Conectado a Roblox (PID 1234, Base: 0x7FF700000000, Versión: version-123456)")]
    [InlineData("[DF-Lock] 3 flags ativas imunizadas no Heap em 45ms (0x01 Patch).", "en-US", "[DF-Lock] 3 active flags immunized in Heap in 45ms (0x01 Patch).")]
    [InlineData("[DF-Lock] 3 flags ativas imunizadas no Heap em 45ms (0x01 Patch).", "es-ES", "[DF-Lock] 3 flags activas inmunizadas en Heap en 45ms (0x01 Patch).")]
    [InlineData("[DF-Lock] Quick Probe: 5 flags re-imunizadas instantaneamente no Heap em 12ms (0x01 Patch).", "en-US", "[DF-Lock] Quick Probe: 5 flags instantly re-immunized in Heap in 12ms (0x01 Patch).")]
    [InlineData("[DF-Lock] Quick Probe: 5 flags re-imunizadas instantaneamente no Heap em 12ms (0x01 Patch).", "es-ES", "[DF-Lock] Quick Probe: 5 flags re-inmunizadas instantáneamente en Heap en 12ms (0x01 Patch).")]
    [InlineData("[AOB Scanner] Sucesso: 7257 RVAs extraidos em 4061.9ms (FFlagList RVA: 0x88FC7C8, ToValue: 0x0).", "en-US", "[AOB Scanner] Success: 7257 RVAs extracted in 4061.9ms (FFlagList RVA: 0x88FC7C8, ToValue: 0x0).")]
    [InlineData("[AOB Scanner] Sucesso: 7257 RVAs extraidos em 4061.9ms (FFlagList RVA: 0x88FC7C8, ToValue: 0x0).", "es-ES", "[AOB Scanner] Éxito: 7257 RVAs extraídos en 4061.9ms (FFlagList RVA: 0x88FC7C8, ToValue: 0x0).")]
    [InlineData("Memória: 7259 RVAs carregados do cache local para version-4310300497aa4917 (0ms).", "en-US", "Memory: 7259 RVAs loaded from local cache for version-4310300497aa4917 (0ms).")]
    [InlineData("Memória: 7259 RVAs carregados do cache local para version-4310300497aa4917 (0ms).", "es-ES", "Memoria: 7259 RVAs cargados de la caché local para version-4310300497aa4917 (0ms).")]
    [InlineData("FastFlags ativas via ClientAppSettings.json (1 versão(ões)). Prontas para jogar com carregamento nativo.", "en-US", "Active FastFlags via ClientAppSettings.json (1 version(s)). Ready to play with native loading.")]
    [InlineData("FastFlags ativas via ClientAppSettings.json (1 versão(ões)). Prontas para jogar com carregamento nativo.", "es-ES", "FastFlags activas mediante ClientAppSettings.json (1 versión(es)). Listas para jugar con carga nativa.")]
    [InlineData("Roblox: Janela e fila de mensagens prontas em 120ms (PID 5678).", "en-US", "Roblox: Window and message queue ready in 120ms (PID 5678).")]
    [InlineData("Roblox: Janela e fila de mensagens prontas em 120ms (PID 5678).", "es-ES", "Roblox: Ventana y cola de mensajes listas en 120ms (PID 5678).")]
    [InlineData("Modo Fazenda ativado pelo usuário.", "en-US", "Farm Mode enabled by user.")]
    [InlineData("Modo Fazenda ativado pelo usuário.", "es-ES", "Modo Granja activado por el usuario.")]
    [InlineData("Conta teste: Roblox iniciado no processo 9999.", "en-US", "Account teste: Roblox started in process 9999.")]
    [InlineData("Conta teste: Roblox iniciado no processo 9999.", "es-ES", "Cuenta teste: Roblox iniciado en proceso 9999.")]
    public void LogTranslationsTranslateProperly(string input, string targetLang, string expected)
    {
        var result = LocalizationService.TranslateLog(input, targetLang);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("INFO", "en-US", "INFO")]
    [InlineData("WARN", "en-US", "WARN")]
    [InlineData("ERRO", "en-US", "ERROR")]
    [InlineData("INFO", "es-ES", "INFO")]
    [InlineData("WARN", "es-ES", "AVISO")]
    [InlineData("ERRO", "es-ES", "ERROR")]
    [InlineData("INFO", "pt-BR", "INFO")]
    [InlineData("WARN", "pt-BR", "WARN")]
    [InlineData("ERRO", "pt-BR", "ERRO")]
    public void LogLevelTranslatesProperly(string inputLevel, string targetLang, string expected)
    {
        var result = LocalizationService.TranslateLevel(inputLevel, targetLang);
        Assert.Equal(expected, result);
    }

    private static void RunInSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null) throw new AggregateException(error);
    }
}
