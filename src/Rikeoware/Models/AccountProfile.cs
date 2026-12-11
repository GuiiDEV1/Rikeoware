using System;
using System.Security.Cryptography;
using System.Text;

namespace Rikeoware.Models;

public sealed class AccountProfile
{
    private static readonly byte[] Entropy = "RIKEOWARE_ROBLOX_ACCOUNT_SECURITY"u8.ToArray();

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Alias { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string AvatarUrl { get; set; } = string.Empty;
    public string EncryptedSecurityToken { get; set; } = string.Empty;
    public bool IsValid { get; set; } = true;
    public string BrowserKind { get; set; } = "Chromium";
    public string BrowserProfilePath { get; set; } = string.Empty;
    public DateTime? LastUsedAt { get; set; }
    public DateTime? LoginConfirmedAt { get; set; }
    public DateTime? LastValidatedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string Label => !string.IsNullOrWhiteSpace(Alias)
        ? Alias
        : !string.IsNullOrWhiteSpace(DisplayName)
        ? DisplayName
        : !string.IsNullOrWhiteSpace(Username) ? Username : "Conta Roblox";

    public string Detail
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Username) && !string.IsNullOrWhiteSpace(UserId))
                return $"@{Username} · ID {UserId}";
            if (!string.IsNullOrWhiteSpace(Username))
                return $"@{Username}";
            if (!string.IsNullOrWhiteSpace(UserId))
                return $"ID {UserId}";
            return "Conta Roblox vinculada";
        }
    }

    public string StatusText => IsValid
        ? (LoginConfirmedAt != null ? "Sessão verificada" : "Pronta para jogar")
        : "Sessão expirada · reconecte";

    public void SetSecurityToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            EncryptedSecurityToken = string.Empty;
            return;
        }

        token = token.Trim();
        try
        {
            var bytes = Encoding.UTF8.GetBytes(token);
            var encrypted = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser);
            EncryptedSecurityToken = Convert.ToBase64String(encrypted);
        }
        catch (Exception ex)
        {
            // Never fall back to plaintext: this value is a Roblox session
            // credential and must not be serialized without DPAPI protection.
            EncryptedSecurityToken = string.Empty;
            throw new CryptographicException("Não foi possível proteger a sessão da conta.", ex);
        }
    }

    public string GetSecurityToken()
    {
        if (string.IsNullOrWhiteSpace(EncryptedSecurityToken)) return string.Empty;
        try
        {
            var encrypted = Convert.FromBase64String(EncryptedSecurityToken);
            var decrypted = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(decrypted);
        }
        catch
        {
            // Legacy/plaintext values and tokens encrypted under another
            // Windows profile fail closed and require the user to sign in again.
            return string.Empty;
        }
    }
}
