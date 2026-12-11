using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Rikeoware.Core.Abstractions;
using Rikeoware.Core.Services;

namespace Rikeoware.Platform.Linux;

public sealed class LinuxDiscordRpcService : IDiscordPlatform
{
    private readonly LogService _log;
    private Socket? _socket;
    private bool _disposed;

    public bool IsConnected => _socket?.Connected ?? false;

    public LinuxDiscordRpcService(LogService log)
    {
        _log = log;
    }

    public async Task<bool> ConnectAsync(string clientId)
    {
        if (IsConnected) return true;

        var runtimeDir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? "/tmp";
        var candidatePaths = new[]
        {
            Path.Combine(runtimeDir, "discord-ipc-0"),
            Path.Combine(runtimeDir, "app/com.discordapp.Discord/discord-ipc-0"),
            "/tmp/discord-ipc-0"
        };

        foreach (var path in candidatePaths)
        {
            if (File.Exists(path))
            {
                try
                {
                    _socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    var endpoint = new UnixDomainSocketEndPoint(path);
                    await _socket.ConnectAsync(endpoint);

                    // Handshake (Opcode 0)
                    var handshake = new { v = 1, client_id = clientId };
                    var payload = JsonSerializer.Serialize(bytesOrObject(handshake));
                    await SendFrameAsync(0, payload);

                    _log.Info("Discord RPC (Linux): Conectado via Unix Socket!");
                    return true;
                }
                catch (Exception ex)
                {
                    _log.Warning($"Discord RPC: Falha ao conectar em {path} ({ex.Message})");
                    _socket?.Dispose();
                    _socket = null;
                }
            }
        }
        return false;
    }

    public async Task UpdatePresenceAsync(string state, string details, string? largeImage = null, string? largeText = null)
    {
        if (!IsConnected) return;

        try
        {
            var presence = new
            {
                cmd = "SET_ACTIVITY",
                args = new
                {
                    pid = Environment.ProcessId,
                    activity = new
                    {
                        state,
                        details,
                        assets = new
                        {
                            large_image = largeImage ?? "rikeoware_logo",
                            large_text = largeText ?? "Rikeoware Linux"
                        }
                    }
                },
                nonce = Guid.NewGuid().ToString()
            };

            var json = JsonSerializer.Serialize(presence);
            await SendFrameAsync(1, json);
        }
        catch (Exception ex)
        {
            _log.Warning($"Discord RPC (Linux): Erro ao enviar presença: {ex.Message}");
        }
    }

    private async Task SendFrameAsync(int opcode, string json)
    {
        if (_socket is null || !_socket.Connected) return;

        var jsonBytes = Encoding.UTF8.GetBytes(json);
        var header = new byte[8];
        BitConverter.GetBytes(opcode).CopyTo(header, 0);
        BitConverter.GetBytes(jsonBytes.Length).CopyTo(header, 4);

        await _socket.SendAsync(header, SocketFlags.None);
        await _socket.SendAsync(jsonBytes, SocketFlags.None);
    }

    private static object bytesOrObject(object obj) => obj;

    public void Disconnect()
    {
        try { _socket?.Close(); _socket?.Dispose(); } catch { }
        _socket = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Disconnect();
    }
}
