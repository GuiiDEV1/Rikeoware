using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Rikeoware.Models;

namespace Rikeoware.Services;

public sealed record AccountIdentityResult(
    bool Success,
    string Message,
    string Username = "",
    string DisplayName = "",
    string UserId = "");

public interface IBrowserIdentityService
{
    Task<AccountIdentityResult> ReadAsync(AccountProfile account, CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads the identity rendered in the account's own browser profile through
/// the local DevTools protocol. It never reads browser cookies or credentials.
/// </summary>
public sealed class BrowserIdentityService(LogService log) : IBrowserIdentityService
{
    private static readonly HttpClient Client = CreateClient();
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);
    private const string IdentityScript = """
        (() => {
          const profile = Array.from(document.querySelectorAll('a[href*="/users/"]'))
            .find(a => /\/users\/\d+\/profile(?:[/?#]|$)/i.test(a.href));
          const userId = profile?.href.match(/\/users\/(\d+)\/profile/i)?.[1] || '';
          const links = Array.from(document.querySelectorAll('a[href*="/users/"]'))
            .filter(a => /\/users\/\d+\/profile(?:[/?#]|$)/i.test(a.href));
          const names = [
            profile?.innerText,
            document.querySelector('[data-testid="navbar-username"]')?.textContent,
            document.querySelector('.navbar-username')?.textContent,
            document.querySelector('h1')?.textContent,
            ...links.map(a => a.innerText)
          ].map(value => (value || '').trim()).filter(Boolean);
          return JSON.stringify({
            userId,
            names,
            title: document.title || '',
            url: location.href
          });
        })()
        """;

    public async Task<AccountIdentityResult> ReadAsync(AccountProfile account, CancellationToken cancellationToken = default)
    {
        if (account is null || string.IsNullOrWhiteSpace(account.Id))
            return new(false, "A conta não está configurada.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ProbeTimeout);
        try
        {
            var target = await FindRobloxTargetAsync(BrowserProfileLauncher.GetDebuggingPort(account.Id), timeout.Token).ConfigureAwait(false);
            if (target is null)
                return new(false, "Abra o login da conta pelo Rikeoware e deixe a página Roblox aberta.");

            var json = await EvaluateAsync(target.WebSocketDebuggerUrl, IdentityScript, timeout.Token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(json))
                return new(false, "A página Roblox ainda não informou a conta autenticada.");

            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var userId = root.TryGetProperty("userId", out var userIdValue) ? userIdValue.GetString() ?? "" : "";
            var names = root.TryGetProperty("names", out var namesValue) && namesValue.ValueKind == JsonValueKind.Array
                ? namesValue.EnumerateArray().Select(value => value.GetString() ?? "").Where(value => !string.IsNullOrWhiteSpace(value)).ToArray()
                : Array.Empty<string>();
            var title = root.TryGetProperty("title", out var titleValue) ? titleValue.GetString() ?? "" : "";
            var username = ExtractUsername(names, title);
            var displayName = names.FirstOrDefault(value => !LooksLikeNavigationText(value)) ?? username;

            if (string.IsNullOrWhiteSpace(userId))
                return new(false, "Nenhum perfil autenticado foi encontrado. Faça login neste perfil do navegador e tente novamente.");

            return new(true, "Conta confirmada pelo perfil isolado do navegador.", username, displayName, userId);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(false, "A página não respondeu a tempo. Deixe o Roblox aberto no perfil e tente confirmar novamente.");
        }
        catch (Exception ex) when (ex is HttpRequestException or WebSocketException or JsonException or IOException)
        {
            log.Warning($"Contas: não foi possível confirmar o login ({ex.Message}).");
            return new(false, "Não foi possível confirmar o login neste perfil agora.");
        }
    }

    private static async Task<DevToolsTarget?> FindRobloxTargetAsync(int port, CancellationToken cancellationToken)
    {
        using var response = await Client.GetAsync($"http://127.0.0.1:{port}/json/list", cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        foreach (var target in document.RootElement.EnumerateArray())
        {
            if (!target.TryGetProperty("type", out var type) || !string.Equals(type.GetString(), "page", StringComparison.OrdinalIgnoreCase)) continue;
            var url = target.TryGetProperty("url", out var urlValue) ? urlValue.GetString() ?? "" : "";
            var socket = target.TryGetProperty("webSocketDebuggerUrl", out var socketValue) ? socketValue.GetString() ?? "" : "";
            if (url.Contains("roblox.com", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(socket))
                return new DevToolsTarget(socket);
        }
        return null;
    }

    private static async Task<string?> EvaluateAsync(string webSocketUrl, string expression, CancellationToken cancellationToken)
    {
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri(webSocketUrl), cancellationToken).ConfigureAwait(false);
        var request = JsonSerializer.Serialize(new
        {
            id = 1,
            method = "Runtime.evaluate",
            @params = new { expression, returnByValue = true, awaitPromise = true }
        });
        var bytes = Encoding.UTF8.GetBytes(request);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, true, cancellationToken).ConfigureAwait(false);

        var buffer = new byte[16 * 1024];
        using var response = new MemoryStream();
        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close) break;
            response.Write(buffer, 0, result.Count);
            if (!result.EndOfMessage) continue;

            using var document = JsonDocument.Parse(response.ToArray());
            response.SetLength(0);
            var root = document.RootElement;
            if (!root.TryGetProperty("id", out var id) || id.GetInt32() != 1) continue;
            if (!root.TryGetProperty("result", out var resultValue)) return null;
            if (!resultValue.TryGetProperty("result", out var remoteObject)) return null;
            return remoteObject.TryGetProperty("value", out var value) ? value.GetString() : null;
        }
        return null;
    }

    private static string ExtractUsername(IReadOnlyList<string> names, string title)
    {
        var titleName = title.Split(" - Roblox", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(titleName) && !LooksLikeNavigationText(titleName)) return titleName;
        return names.FirstOrDefault(value => !LooksLikeNavigationText(value)) ?? string.Empty;
    }

    private static bool LooksLikeNavigationText(string value) => value.Equals("Home", StringComparison.OrdinalIgnoreCase)
        || value.Equals("Roblox", StringComparison.OrdinalIgnoreCase)
        || value.Equals("Avatar", StringComparison.OrdinalIgnoreCase)
        || value.Equals("Discover", StringComparison.OrdinalIgnoreCase);

    private static HttpClient CreateClient() => new() { Timeout = ProbeTimeout };

    private sealed record DevToolsTarget(string WebSocketDebuggerUrl);
}
