using System.Diagnostics;
using System.Net;
using System.Net.Http;
using Rikeoware.Models;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class FeatureTests
{
    [Theory]
    [InlineData("pt-BR", "Configurações", "Configurações")]
    [InlineData("en-US", "Configurações", "Settings")]
    [InlineData("es-ES", "Configurações", "Configuración")]
    [InlineData("es-ES", "PERSONALIZAÇÃO", "PERSONALIZACIÓN")]
    [InlineData("es-ES", "Espanhol (Espanha)", "Español (España)")]
    public void LocalizationSupportsPortugueseEnglishAndSpanish(string language, string source, string expected) =>
        Assert.Equal(expected, LocalizationService.Text(source, language));

    [Fact]
    public void LocalizationCanSwitchBetweenEnglishAndSpanishUsingTheSameSourceKeys()
    {
        Assert.True(LocalizationService.IsEnglish("en-US"));
        Assert.True(LocalizationService.IsSpanish("es-ES"));
        Assert.Equal("Settings", LocalizationService.Text("Configurações", "en-US"));
        Assert.Equal("Configuración", LocalizationService.Text("Settings", "es-ES"));
        Assert.Equal("Configurações", LocalizationService.Text("Configuración", "pt-BR"));
    }

    [Theory]
    [InlineData("SA", RegionCatalog.SouthAmerica)]
    [InlineData("South America", RegionCatalog.SouthAmerica)]
    [InlineData("EU", RegionCatalog.Europe)]
    [InlineData("NA", RegionCatalog.NorthAmerica)]
    [InlineData("unknown", RegionCatalog.Unknown)]
    public void RegionAliasesAreNormalizedWithoutPing(string raw, string expected) =>
        Assert.Equal(expected, RegionCatalog.Normalize(raw));

    [Fact]
    public void CountryConsensusRequiresAgreementForHighConfidence()
    {
        var result = RegionConsensus.Resolve(["BR", "BR", "AR"]);
        Assert.Equal(RegionCatalog.SouthAmerica, result.RegionKey);
        Assert.Equal(RegionConfidence.High, result.Confidence);
        Assert.True(result.IsConfirmed);
    }

    [Fact]
    public void ConflictingCountrySourcesBecomeUnknown()
    {
        var result = RegionConsensus.Resolve(["BR", "DE"]);
        Assert.Equal(RegionCatalog.Unknown, result.RegionKey);
        Assert.Equal(RegionConfidence.Low, result.Confidence);
        Assert.False(result.IsConfirmed);
    }

    [Fact]
    public void SingleGeolocationSourceIsEvidenceButNotConfirmation()
    {
        var result = RegionConsensus.Resolve(["BR", null, ""]);
        Assert.Equal(RegionCatalog.SouthAmerica, result.RegionKey);
        Assert.Equal(RegionConfidence.Medium, result.Confidence);
        Assert.False(result.IsConfirmed);
    }

    [Fact]
    public void ServerWithoutApiRegionNeverUsesPingAsRegion()
    {
        var server = new ServerInfo { PingMs = 22 };
        Assert.Equal(RegionCatalog.Unknown, server.RegionLabel);
        Assert.Equal(RegionConfidence.Unknown, server.Confidence);
        Assert.Contains("não confirmada", server.EvidenceLabel, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AccountLaunchUrlEscapesPlaceAndJob()
    {
        var url = AccountLaunchService.BuildLaunchUrl("123 456", "job/&id");
        Assert.Equal("https://www.roblox.com/games/start?placeId=123%20456&gameInstanceId=job%2F%26id", url);
    }

    [Fact]
    public void AccountWithoutGameOpensRobloxHome()
    {
        Assert.Equal("https://www.roblox.com/home", AccountLaunchService.BuildLaunchUrl(null, null));
    }

    [Theory]
    [InlineData("123456", "123456")]
    [InlineData("https://www.roblox.com/games/123456/example", "123456")]
    [InlineData("https://www.roblox.com/games/start?placeId=123456", "123456")]
    public void GameHubNormalizesPlaceIdsAndLinks(string input, string expected) =>
        Assert.Equal(expected, GameHubService.NormalizePlaceId(input));

    [Theory]
    [InlineData("https://www.roblox.com/games/10449761463/The-Strongest-Battlegrounds", "The Strongest Battlegrounds")]
    [InlineData("https://www.roblox.com/games/2753915549/Blox-Fruits", "Blox Fruits")]
    [InlineData("10449761463", "")]
    public void GameHubExtractsTitleHintFromUrl(string input, string expected) =>
        Assert.Equal(expected, GameHubService.ExtractTitleHint(input));

    [Fact]
    public async Task GameHubFetchesOfficialMetadataAndPersistsInAnIsolatedFile()
    {
        var root = Path.Combine(Path.GetTempPath(), "rikeoware-gamehub-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var log = new LogService();
            using var http = new HttpClient(new StubHttpMessageHandler(request =>
            {
                if (request.RequestUri?.AbsolutePath.Contains("multiget-place-details", StringComparison.OrdinalIgnoreCase) == true)
                    return JsonResponse("[{\"placeId\":123456,\"name\":\"Farm World\"}]");
                return JsonResponse("{\"data\":[{\"targetId\":123456,\"imageUrl\":\"https://tr.rbxcdn.com/game.png\"}]}");
            }));
            var file = Path.Combine(root, "quick_games.json");
            var service = new GameHubService(new JsonFileService(), log, file, http);

            var game = await service.AddOrUpdateGameAsync("https://www.roblox.com/games/123456/farm-world");
            var reloaded = new GameHubService(new JsonFileService(), log, file, http);

            Assert.Equal("123456", game.PlaceId);
            Assert.Equal("Farm World", game.Name);
            Assert.Equal("https://tr.rbxcdn.com/game.png", game.ThumbnailUrl);
            Assert.Single(reloaded.GetGames());
            Assert.Equal("123456", reloaded.GetGames()[0].PlaceId);

            reloaded.RemoveGame("123456");
            Assert.Empty(reloaded.GetGames());
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task GameHubPreferredAccountCanBeSetAndPersisted()
    {
        var root = Path.Combine(Path.GetTempPath(), "rikeoware-gamehub-acc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var log = new LogService();
            using var http = new HttpClient(new StubHttpMessageHandler(_ => JsonResponse("{}")));
            var file = Path.Combine(root, "quick_games.json");
            var service = new GameHubService(new JsonFileService(), log, file, http);

            await service.AddOrUpdateGameAsync("999", "Custom Game");
            service.SetPreferredAccount("999", "acc-alt-456");

            var reloaded = new GameHubService(new JsonFileService(), log, file, http);
            var game = reloaded.GetGames().FirstOrDefault(g => g.PlaceId == "999");
            Assert.NotNull(game);
            Assert.Equal("acc-alt-456", game!.PreferredAccountId);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task GameHubResolvesViaUniverseEndpointAndEnrichesMetadata()
    {
        var root = Path.Combine(Path.GetTempPath(), "rikeoware-gamehub-uni-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var log = new LogService();
            using var http = new HttpClient(new StubHttpMessageHandler(request =>
            {
                var path = request.RequestUri?.AbsolutePath ?? string.Empty;
                if (path.Contains("/places/10449761463/universe", StringComparison.OrdinalIgnoreCase))
                    return JsonResponse("{\"universeId\":3808081382}");
                if (path.Contains("/v1/games", StringComparison.OrdinalIgnoreCase))
                    return JsonResponse("{\"data\":[{\"name\":\"The Strongest Battlegrounds\"}]}");
                if (path.Contains("/v1/places/gameicons", StringComparison.OrdinalIgnoreCase))
                    return JsonResponse("{\"data\":[{\"imageUrl\":\"https://tr.rbxcdn.com/tsb.png\"}]}");
                return JsonResponse("{}");
            }));
            var file = Path.Combine(root, "quick_games.json");
            var service = new GameHubService(new JsonFileService(), log, file, http);

            var game = await service.AddOrUpdateGameAsync("10449761463");
            Assert.Equal("The Strongest Battlegrounds", game.Name);
            Assert.Equal("https://tr.rbxcdn.com/tsb.png", game.ThumbnailUrl);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ServerSelectionPrefersFreeSouthAmericaServerBelowTheConfiguredPing()
    {
        var best = ServerBrowserService.SelectBestLowPingServer(
        [
            new ServerInfo { Id = "full", Region = RegionCatalog.SouthAmerica, PingMs = 20, Playing = 10, MaxPlayers = 10 },
            new ServerInfo { Id = "br-slow", Region = RegionCatalog.SouthAmerica, PingMs = 70, Playing = 1, MaxPlayers = 10 },
            new ServerInfo { Id = "br-fast", Region = RegionCatalog.SouthAmerica, PingMs = 42, Playing = 8, MaxPlayers = 10 },
            new ServerInfo { Id = "eu", Region = RegionCatalog.Europe, PingMs = 18, Playing = 1, MaxPlayers = 10 }
        ], 85);

        Assert.NotNull(best);
        Assert.Equal("br-fast", best!.Id);
        Assert.Null(ServerBrowserService.SelectBestLowPingServer(
            [new ServerInfo { Id = "slow", Region = RegionCatalog.SouthAmerica, PingMs = 86, Playing = 1, MaxPlayers = 10 }], 85));
    }

    [Fact]
    public void FarmPingSettingsRoundTripThroughAnIsolatedSettingsFile()
    {
        var root = Path.Combine(Path.GetTempPath(), "rikeoware-farm-settings-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var log = new LogService();
            var path = Path.Combine(root, "settings.json");
            var service = new SettingsService(new JsonFileService(), log, path);
            service.Current.FarmPreferLowPingServers = false;
            service.Current.FarmMaxAcceptablePingMs = 63;
            service.Save();

            var loaded = new SettingsService(new JsonFileService(), log, path);
            loaded.Load();

            Assert.False(loaded.Current.FarmPreferLowPingServers);
            Assert.Equal(63, loaded.Current.FarmMaxAcceptablePingMs);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void SettingsServicePersistsDiscordRpcShowWhenRobloxClosed()
    {
        var root = Path.Combine(Path.GetTempPath(), "noozy-discord-rpc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var log = new LogService();
            var path = Path.Combine(root, "settings.json");
            var service = new SettingsService(new JsonFileService(), log, path);
            Assert.True(service.Current.DiscordRpcShowWhenRobloxClosed);

            service.Current.DiscordRpcShowWhenRobloxClosed = false;
            service.Save();

            var loaded = new SettingsService(new JsonFileService(), log, path);
            loaded.Load();

            Assert.False(loaded.Current.DiscordRpcShowWhenRobloxClosed);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void StreamingMaskHidesSensitiveIdentifiers()
    {
        var text = "PID 1234 Place 987654321 JobId 8405bebf-53bf-411c-93cb-232a142c3ec4 IP 192.168.1.4";
        var masked = PrivacyMaskService.Mask(text, true);
        Assert.DoesNotContain("192.168.1.4", masked);
        Assert.DoesNotContain("8405bebf-53bf-411c-93cb-232a142c3ec4", masked);
        Assert.DoesNotContain("987654321", masked);
        Assert.Contains("PID ••••", masked);
    }

    [Fact]
    public void StreamingMaskIsNoOpWhenDisabled()
    {
        const string text = "PID 1234 / 192.168.1.4";
        Assert.Equal(text, PrivacyMaskService.Mask(text, false));
    }

    [Fact]
    public void StreamingMaskHidesAccountReferencesAndAccountCardLabel()
    {
        var account = new AccountProfile { DisplayName = "Conta Principal", Username = "principal" };
        var masked = PrivacyMaskService.Mask("Conta Principal abriu o Player para @principal", true, [account.Label, account.Username]);
        Assert.DoesNotContain("Conta Principal", masked, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("principal", masked, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Conta protegida", PrivacyMaskService.MaskAccount(account.Label, true));
    }

    [Fact]
    public void AccountLaunchResultReportsPlayerValidation()
    {
        var account = new AccountProfile { DisplayName = "Teste" };
        var result = new AccountLaunchResult(true, "ok", account, AccountLaunchMode.Player, AccountValidationStatus.PlayerStarted, 1234, 5678);
        Assert.Equal(AccountLaunchMode.Player, result.Mode);
        Assert.Equal(AccountValidationStatus.PlayerStarted, result.ValidationStatus);
        Assert.Equal(1234, result.PlayerProcessId);
        Assert.Equal(5678, result.BrowserProcessId);
    }

    [Fact]
    public async Task ManualLoginOpensTheIsolatedProfileAndRecordsLastUse()
    {
        using var log = new LogService();
        using var multiInstance = new MultiInstanceService(log);
        var browser = new FakeBrowserLauncher();
        var account = new AccountProfile { Id = "manual", DisplayName = "Manual", BrowserProfilePath = "isolated-profile" };
        var service = new AccountLaunchService(new FakeAccountStore(), browser, new FakeProcessProbe([]), multiInstance, log);

        var result = await service.OpenLoginAsync(account);

        Assert.True(result.Success);
        Assert.Equal(["isolated-profile"], browser.Profiles);
        Assert.Equal(["https://www.roblox.com/home"], browser.Urls);
        Assert.NotNull(account.LastUsedAt);
    }

    [Fact]
    public void ManualLoginAccountCanBeCreatedWithoutIdentityFields()
    {
        var root = Path.Combine(Path.GetTempPath(), "rikeoware-manual-login-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var log = new LogService();
            var service = new AccountService(new JsonFileService(), log, Path.Combine(root, "accounts.json"), Path.Combine(root, "profiles"));

            var account = service.Create(service.GetSuggestedDisplayName(), string.Empty, string.Empty, "Chrome");

            Assert.Equal("Conta 1", account.Label);
            Assert.True(Directory.Exists(account.BrowserProfilePath));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ConfirmedIdentityKeepsAliasAndStoresRobloxProfileData()
    {
        var root = Path.Combine(Path.GetTempPath(), "rikeoware-identity-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var log = new LogService();
            var service = new AccountService(new JsonFileService(), log, Path.Combine(root, "accounts.json"), Path.Combine(root, "profiles"));
            var account = service.Create("Meu alt", string.Empty, string.Empty, "Chrome");

            service.ConfirmIdentity(account, new AccountIdentityResult(true, "ok", "player_name", "Player Display", "42"));

            Assert.Equal("Meu alt", account.Label);
            Assert.Equal("player_name", account.Username);
            Assert.Equal("Player Display", account.DisplayName);
            Assert.Equal("42", account.UserId);
            Assert.NotNull(account.LoginConfirmedAt);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task EachAccountUsesItsOwnBrowserProfileAndPlayerProcess()
    {
        using var log = new LogService();
        using var multiInstance = new MultiInstanceService(log, "NOOZY_testMutex_" + Guid.NewGuid().ToString("N"));
        multiInstance.SetEnabled(true, report: false);
        var browser = new FakeBrowserLauncher();
        var probe = new FakeProcessProbe([], [101], [101], [101, 202]);
        var service = new AccountLaunchService(new FakeAccountStore(), browser, probe, multiInstance, log);
        var accountA = new AccountProfile { Id = "a", DisplayName = "A", BrowserProfilePath = "profile-a" };
        var accountB = new AccountProfile { Id = "b", DisplayName = "B", BrowserProfilePath = "profile-b" };

        var resultA = await service.LaunchAsync(accountA, "100", mode: AccountLaunchMode.Player);
        var resultB = await service.LaunchAsync(accountB, "200", mode: AccountLaunchMode.Player);

        Assert.Equal(AccountValidationStatus.PlayerStarted, resultA.ValidationStatus);
        Assert.Equal(AccountValidationStatus.PlayerStarted, resultB.ValidationStatus);
        Assert.Equal(101, resultA.PlayerProcessId);
        Assert.Equal(202, resultB.PlayerProcessId);
        Assert.Equal(["profile-a", "profile-b"], browser.Profiles);
        Assert.Equal(["https://www.roblox.com/games/start?placeId=100", "https://www.roblox.com/games/start?placeId=200"], browser.Urls);
    }

    [Fact]
    public async Task ExistingPlayerIsReportedAsBlockedWhenParallelLaunchIsDisabled()
    {
        using var log = new LogService();
        using var multiInstance = new MultiInstanceService(log);
        var browser = new FakeBrowserLauncher();
        var service = new AccountLaunchService(new FakeAccountStore(), browser, new FakeProcessProbe([777]), multiInstance, log);
        var account = new AccountProfile { DisplayName = "Conta", BrowserProfilePath = "profile" };

        var result = await service.LaunchAsync(account, "100");

        Assert.False(result.Success);
        Assert.Equal(AccountValidationStatus.BlockedBySettings, result.ValidationStatus);
        Assert.Empty(browser.Profiles);
    }

    [Fact]
    public async Task RobloxRejectionIsReportedWhenNoNewPlayerProcessAppears()
    {
        using var log = new LogService();
        using var multiInstance = new MultiInstanceService(log);
        multiInstance.SetEnabled(true, report: false);
        var browser = new FakeBrowserLauncher();
        var service = new AccountLaunchService(new FakeAccountStore(), browser, new FakeProcessProbe([], []), multiInstance, log,
            TimeSpan.FromMilliseconds(15), TimeSpan.FromMilliseconds(1));
        var account = new AccountProfile { DisplayName = "Conta", BrowserProfilePath = "profile" };

        var result = await service.LaunchAsync(account, "100");

        Assert.False(result.Success);
        Assert.Equal(AccountValidationStatus.RobloxRejected, result.ValidationStatus);
        Assert.Contains("não criou uma nova instância", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RemovingAccountRemovesTheAssociationWithoutDeletingBrowserDataUnexpectedly()
    {
        var root = Path.Combine(Path.GetTempPath(), "rikeoware-account-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var log = new LogService();
            var service = new AccountService(new JsonFileService(), log, Path.Combine(root, "accounts.json"), Path.Combine(root, "profiles"));
            var account = service.Create("Conta", "usuario", "42", "Chrome");

            Assert.True(File.Exists(Path.Combine(root, "accounts.json")));
            Assert.True(Directory.Exists(account.BrowserProfilePath));
            var stored = File.ReadAllText(Path.Combine(root, "accounts.json"));
            Assert.DoesNotContain("ROBLOSECURITY", stored, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("cookie", stored, StringComparison.OrdinalIgnoreCase);
            Assert.True(service.Remove(account.Id));
            Assert.Empty(service.GetAll());
            Assert.True(Directory.Exists(account.BrowserProfilePath));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task RepairIsBlockedBeforeNetworkWorkWhenRobloxIsRunning()
    {
        using var log = new LogService();
        var deployment = new DeploymentService(log, () => true);

        var result = await deployment.RepairAsync();

        Assert.False(result.Success);
        Assert.Contains("Feche o Roblox", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RepairHonorsCancellationBeforeNetworkWork()
    {
        using var log = new LogService();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var deployment = new DeploymentService(log, () => false);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => deployment.RepairAsync(cancellationToken: cancellation.Token));
    }

    [Fact]
    public void DeploymentStatusOnlyMarksTheSupportedBuildAsInstalled()
    {
        Assert.False(DeploymentService.IsSupportedVersionInstalled("version-new", "version-old"));
        Assert.True(DeploymentService.IsSupportedVersionInstalled("version-new", "VERSION-NEW"));
        Assert.False(DeploymentService.IsSupportedVersionInstalled("version-new", null));
        Assert.False(DeploymentService.IsSupportedVersionInstalled(null, "version-old"));
    }

    [Fact]
    public void CleanupOnlyAcceptsSafeRobloxVersionDirectoryNames()
    {
        Assert.True(DeploymentService.IsSafeVersionGuid("version-c5aecda2245e4fae"));
        Assert.True(DeploymentService.IsSafeVersionGuid("version_123"));
        Assert.False(DeploymentService.IsSafeVersionGuid("..\\old-version"));
        Assert.False(DeploymentService.IsSafeVersionGuid("C:\\Roblox\\Versions\\version-new"));
        Assert.False(DeploymentService.IsSafeVersionGuid(""));
    }

    [Fact]
    public void TrackedInstanceCanBeStoppedIndividually()
    {
        using var log = new LogService();
        using var multiInstance = new MultiInstanceService(log);
        var command = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
        using var child = Process.Start(new ProcessStartInfo
        {
            FileName = command,
            UseShellExecute = false,
            CreateNoWindow = true,
            ArgumentList = { "/c", "ping 127.0.0.1 -n 30 > nul" }
        });
        Assert.NotNull(child);
        multiInstance.Track("account-a", child!.Id);

        var stopped = multiInstance.Stop(child.Id, out var message);

        Assert.True(stopped, message);
        Assert.True(child.HasExited);
        Assert.Empty(multiInstance.GetTrackedInstances());
    }

    [Fact]
    public void AccountProfileEncryptsAndDecryptsSecurityTokenUsingDpapi()
    {
        var account = new AccountProfile();
        const string rawCookie = "_|WARNING:-DO-NOT-SHARE-THIS.--Sharing-this-will-allow-someone-to-log-in-as-you-and-to-steal-your-ROBUX-and-items.|_TESTCOOKIEVALUE123456";

        account.SetSecurityToken(rawCookie);

        Assert.False(string.IsNullOrWhiteSpace(account.EncryptedSecurityToken));
        Assert.DoesNotContain(rawCookie, account.EncryptedSecurityToken);

        var retrieved = account.GetSecurityToken();
        Assert.Equal(rawCookie, retrieved);
    }

    [Fact]
    public void RobloxAuthServiceBuildsValidLaunchUriForAppMode()
    {
        const string ticket = "sample-auth-ticket-xyz";
        var uri = RobloxAuthService.BuildLaunchUri(ticket, null, null);

        Assert.StartsWith("roblox-player:1+", uri);
        Assert.Contains("launchmode:app", uri);
        Assert.Contains($"gameinfo:{ticket}", uri);
        Assert.Contains("robloxLocale:pt_br", uri);
    }

    [Fact]
    public void RobloxAuthServiceBuildsValidLaunchUriForPlaceAndJob()
    {
        const string ticket = "sample-auth-ticket-xyz";
        const string placeId = "189707";
        const string jobId = "server-job-uuid-1234";

        var uri = RobloxAuthService.BuildLaunchUri(ticket, placeId, jobId);

        Assert.StartsWith("roblox-player:1+", uri);
        Assert.Contains("launchmode:play", uri);
        Assert.Contains($"gameinfo:{ticket}", uri);
        Assert.Contains("placelauncherurl:", uri);
        Assert.Contains("placeId%3D189707", uri);
        Assert.Contains("gameId%3Dserver-job-uuid-1234", uri);
        Assert.Contains("request%3DRequestGameJob", uri);
    }

    [Fact]
    public void AccountServiceCreateOrUpdateCreatesAndUpdatesExistingProfile()
    {
        var root = Path.Combine(Path.GetTempPath(), "rikeoware-ram-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var log = new LogService();
            var service = new AccountService(new JsonFileService(), log, Path.Combine(root, "accounts.json"), Path.Combine(root, "profiles"));

            var created = service.CreateOrUpdate("cookie-1", "12345678", "CoolPlayer", "Cool Display", "https://roblox.com/avatar.png");
            Assert.Equal("12345678", created.UserId);
            Assert.Equal("CoolPlayer", created.Username);
            Assert.Equal("Cool Display", created.DisplayName);
            Assert.Equal("https://roblox.com/avatar.png", created.AvatarUrl);
            Assert.True(created.IsValid);

            // Update same user ID with new display name and avatar
            var updated = service.CreateOrUpdate("cookie-2", "12345678", "CoolPlayerUpdated", "New Display", "https://roblox.com/newavatar.png");
            Assert.Equal(created.Id, updated.Id);
            Assert.Equal("CoolPlayerUpdated", updated.Username);
            Assert.Equal("New Display", updated.DisplayName);
            Assert.Equal("https://roblox.com/newavatar.png", updated.AvatarUrl);
            Assert.Equal("cookie-2", updated.GetSecurityToken());
            Assert.Single(service.GetAll());
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public void MultiInstanceServiceAcquiresAndReleasesSingletonMutex()
    {
        using var log = new LogService();
        using var multiInstance = new MultiInstanceService(log, "NOOZY_testMutex_" + Guid.NewGuid().ToString("N"));

        Assert.False(multiInstance.IsEnabled);
        Assert.False(multiInstance.IsMutexAcquired);

        multiInstance.SetEnabled(true, report: false);
        Assert.True(multiInstance.IsEnabled);
        Assert.True(multiInstance.IsMutexAcquired);

        multiInstance.SetEnabled(false, report: false);
        Assert.False(multiInstance.IsEnabled);
        Assert.False(multiInstance.IsMutexAcquired);
    }

    [Fact]
    public void AppSettingsIncludesFarmModeAndOptimizationFields()
    {
        var settings = new AppSettings();
        Assert.False(settings.FarmModeEnabled);
        Assert.True(settings.FarmAutoRejoin);
        Assert.True(settings.FarmAntiAfk);
        Assert.True(settings.FarmSmartThrottling);
        Assert.Equal(5, settings.FarmRejoinDelaySeconds);
        Assert.True(settings.DfLock);
    }

    private sealed class FakeAccountStore : IAccountStore
    {
        public void Update(AccountProfile account) { }
    }

    private sealed class FakeBrowserLauncher : IBrowserProfileLauncher
    {
        public List<string> Profiles { get; } = [];
        public List<string> Urls { get; } = [];

        public Task<BrowserLaunchResult> OpenRobloxAsync(AccountProfile account, string url, CancellationToken cancellationToken = default)
        {
            Profiles.Add(account.BrowserProfilePath);
            Urls.Add(url);
            return Task.FromResult(new BrowserLaunchResult(true, "ok"));
        }
    }

    private sealed class FakeProcessProbe(params IReadOnlyList<int>[] snapshots) : IRobloxProcessProbe
    {
        private readonly Queue<IReadOnlyList<int>> _snapshots = new(snapshots);
        public IReadOnlyList<int> GetRunningProcessIds() => _snapshots.Count > 0 ? _snapshots.Dequeue() : [];
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json)
    };
}
