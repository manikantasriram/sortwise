using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using Sortwise.Core;

namespace Sortwise.Licensing;

public static class LicenseConfig
{
    /// <summary>Public half of the signing key (license-server/keys/public.txt). Safe to ship.</summary>
    public const string PublicKey =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEfbZSPYv2CyHDVtMVV5Tz2QEtlKFRwbxM+zrfU+BCqQPKGmm/GNo+ovLX9vyZsDxcEomPcgdzeCHcgGyYgwmULQ==";

    // TODO before launch: point at the deployed Cloudflare Worker, e.g. https://license.sortwise.app
    // Production licence server (Cloudflare Worker). Tests point SORTWISE_LICENSE_SERVER at the local dev server.
    private const string DefaultServer = "https://sortwise-license.sortwise-license-server.workers.dev";
    public static string Server => Environment.GetEnvironmentVariable("SORTWISE_LICENSE_SERVER") is { Length: > 0 } s ? s.TrimEnd('/') : DefaultServer;

    public const string BuyUrl = "https://sortwise.app/#pricing";
    public const string Price = "$12.99";
    public const string ProPrice = "$24.99";
    public const int TrialDays = 14;
    public const int RevalidateDays = 7;
}

public enum LicenseStatus { Trial, TrialExpired, Licensed }

public sealed class LicenseState
{
    public LicenseStatus Status { get; init; }
    public int TrialDaysLeft { get; init; }
    public string Key { get; init; } = "";
    public string Email { get; init; } = "";
    /// <summary>"pro" or "basic". The trial includes everything.</summary>
    public string Tier { get; init; } = "pro";
    public bool CanOrganize => Status != LicenseStatus.TrialExpired;
    public bool IsPro => Status == LicenseStatus.Trial || (Status == LicenseStatus.Licensed && Tier == "pro");
    public string MaskedKey => Key.Length > 8 ? Key[..8] + "•••••-•••••-" + Key[^5..] : Key;
}

/// <summary>
/// Trial + machine-bound activation. The server signs a token that names this PC's id; the token is
/// checked offline with the embedded public key, so a copied key or copied file fails on another PC.
/// </summary>
public sealed class LicenseManager
{
    private sealed class Stored
    {
        public string Key { get; set; } = "";
        public string Token { get; set; } = "";
        public DateTime LastValidatedUtc { get; set; }
    }

    private sealed record Payload(int v, string k, string m, string e, long iat, long exp, string? t = null);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly SettingsStore _settings;
    private Stored? _stored;
    // Microsoft Store version: the Store sells the app and the Pro add-on and runs the trial (see StoreLicensing).
    private StoreLicensing? _store;
    private StoreLicensing.Snapshot? _storeSnap;

    /// <summary>True for the Microsoft Store version: purchases go through the Store, no licence keys.</summary>
    public bool IsStore => _store != null;
    /// <summary>Store prices for the user's market once loaded; falls back to the website prices.</summary>
    public string AppPrice => _store?.AppPrice ?? LicenseConfig.Price;
    public string ProPrice => _store?.ProPrice ?? LicenseConfig.ProPrice;

    public event Action? Changed;
    public LicenseState State { get; private set; } = new() { Status = LicenseStatus.Trial, TrialDaysLeft = LicenseConfig.TrialDays };

    public LicenseManager(SettingsStore settings) => _settings = settings;

    public static string MachineId { get; } = ComputeMachineId();

    private static string ComputeMachineId()
    {
        string guid = "";
        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            guid = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography")?.GetValue("MachineGuid") as string ?? "";
        }
        catch { }
        if (guid.Length == 0) guid = Environment.MachineName + Environment.UserName;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("sortwise|" + guid))).ToLowerInvariant();
    }

    public void Load()
    {
        try
        {
            if (File.Exists(AppPaths.License))
                _stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(AppPaths.License));
        }
        catch { _stored = null; }
        if (Packaging.IsStore && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393))
        {
            _store = new StoreLicensing();
            _store.Changed += () => _ = RefreshStoreAsync();
            Recompute();
            _ = RefreshStoreAsync();
            return;
        }
        EnsureTrialStarted();
        Recompute();
    }

    private async Task RefreshStoreAsync()
    {
        if (_store == null || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393)) return;
        if (await _store.GetAsync() is { } snap) _storeSnap = snap;
        Recompute();
    }

    /// <summary>Store version: opens the Microsoft Store purchase dialog for the app or the Pro add-on.
    /// Returns null on success or cancel, otherwise a message for the user.</summary>
    public async Task<string?> BuyInStoreAsync(bool pro)
    {
        if (_store == null || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393)) return "Purchases through the Microsoft Store are only available in the Store version.";
        var error = await _store.BuyAsync(pro);
        await RefreshStoreAsync();
        return error;
    }

    // ---------- trial ----------

    private const string TrialRegKey = @"Software\Sortwise";

    private void EnsureTrialStarted()
    {
        var fromSettings = _settings.Current.TrialStartedUtc;
        DateTime? fromRegistry = null;
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(TrialRegKey);
            if (k.GetValue("i") is string s && long.TryParse(s, out var x)) fromRegistry = new DateTime(x ^ 0x5A17C0DE5A17L, DateTimeKind.Utc);
        }
        catch { }

        var start = new[] { fromSettings, fromRegistry }.Where(d => d.HasValue).Select(d => d!.Value).DefaultIfEmpty(DateTime.UtcNow).Min();
        if (fromSettings != start) { _settings.Current.TrialStartedUtc = start; _settings.Save(); }
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(TrialRegKey);
            k.SetValue("i", (start.Ticks ^ 0x5A17C0DE5A17L).ToString());
        }
        catch { }
    }

    private int TrialDaysLeft()
    {
        var start = _settings.Current.TrialStartedUtc ?? DateTime.UtcNow;
        var now = DateTime.UtcNow;
        if (now < _settings.Current.LastSeenUtc.AddDays(-2)) return 0; // clock was turned back
        var left = LicenseConfig.TrialDays - (int)Math.Floor((now - start).TotalDays);
        return Math.Clamp(left, 0, LicenseConfig.TrialDays);
    }

    // ---------- token ----------

    private static Payload? Verify(string token, string key)
    {
        var parts = token.Split('.');
        if (parts.Length != 2) return null;
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(LicenseConfig.PublicKey), out _);
            if (!ecdsa.VerifyData(Encoding.ASCII.GetBytes(parts[0]), FromB64Url(parts[1]), HashAlgorithmName.SHA256)) return null;
            var p = JsonSerializer.Deserialize<Payload>(FromB64Url(parts[0]));
            if (p == null || p.m != MachineId || !string.Equals(p.k, key, StringComparison.OrdinalIgnoreCase)) return null;
            if (DateTimeOffset.FromUnixTimeSeconds(p.exp) < DateTimeOffset.UtcNow) return null;
            return p;
        }
        catch { return null; }
    }

    private static byte[] FromB64Url(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }

    private void Recompute()
    {
        if (_store != null)
        {
            var s = _storeSnap;
            State = s == null
                ? new LicenseState { Status = LicenseStatus.Trial, TrialDaysLeft = LicenseConfig.TrialDays } // until the Store answers
                : !s.Active ? new LicenseState { Status = LicenseStatus.TrialExpired }
                : s.Trial ? new LicenseState { Status = LicenseStatus.Trial, TrialDaysLeft = Math.Max(1, s.TrialDaysLeft) }
                : new LicenseState { Status = LicenseStatus.Licensed, Tier = s.Pro ? "pro" : "basic" };
            Changed?.Invoke();
            return;
        }
        if (_stored is { } st && Verify(st.Token, st.Key) is { } p)
            State = new LicenseState { Status = LicenseStatus.Licensed, Key = st.Key, Email = p.e, Tier = p.t == "basic" ? "basic" : "pro" };
        else
        {
            var left = TrialDaysLeft();
            State = new LicenseState { Status = left > 0 ? LicenseStatus.Trial : LicenseStatus.TrialExpired, TrialDaysLeft = left, Key = _stored?.Key ?? "" };
        }
        Changed?.Invoke();
    }

    private void Persist()
    {
        if (_stored == null) { try { File.Delete(AppPaths.License); } catch { } return; }
        Json.WriteAtomic(AppPaths.License, JsonSerializer.Serialize(_stored));
    }

    // ---------- server calls ----------

    private sealed record ServerReply(string? token, string? email, string? error, string? message);

    private static async Task<(int status, ServerReply reply)> Post(string path, object body)
    {
        using var res = await Http.PostAsJsonAsync(LicenseConfig.Server + path, body);
        ServerReply reply;
        try { reply = await res.Content.ReadFromJsonAsync<ServerReply>() ?? new(null, null, "empty", "Empty reply from the licence server."); }
        catch { reply = new(null, null, "bad_reply", "The licence server sent an unexpected reply."); }
        return ((int)res.StatusCode, reply);
    }

    /// <summary>Returns null on success, otherwise a message for the user.</summary>
    public async Task<string?> ActivateAsync(string key)
    {
        key = key.Trim().ToUpperInvariant().Replace(" ", "");
        // Keys come from Dodo Payments (purchase email) or our own SW-… keys (giveaways); both are letters, digits and dashes.
        if (!System.Text.RegularExpressions.Regex.IsMatch(key, @"^[0-9A-Z][0-9A-Z_-]{7,99}$"))
            return "That doesn't look like a licence key. Copy the key from your purchase email and paste it here.";
        try
        {
            var (status, r) = await Post("/v1/activate", new { key, machineId = MachineId, machineName = Environment.MachineName });
            if (status != 200 || r.token == null) return r.message ?? $"Activation failed ({status}).";
            if (Verify(r.token, key) == null) return "The licence server's reply could not be verified.";
            _stored = new Stored { Key = key, Token = r.token, LastValidatedUtc = DateTime.UtcNow };
            Persist();
            Recompute();
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Couldn't reach the licence server. Check your internet connection and try again.";
        }
    }

    public async Task<string?> DeactivateAsync()
    {
        if (_stored == null) return null;
        try
        {
            var (status, r) = await Post("/v1/deactivate", new { key = _stored.Key, machineId = MachineId });
            if (status != 200) return r.message ?? $"Deactivation failed ({status}).";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Couldn't reach the licence server, so the key is still counted on this PC. Try again when online.";
        }
        _stored = null;
        Persist();
        Recompute();
        return null;
    }

    /// <summary>Background re-check: refreshes the token, and drops it if the key was refunded or moved.</summary>
    public async Task RevalidateIfDueAsync(bool force = false)
    {
        if (_store != null) { await RefreshStoreAsync(); return; }
        if (_stored == null) return;
        if (!force && DateTime.UtcNow - _stored.LastValidatedUtc < TimeSpan.FromDays(LicenseConfig.RevalidateDays)) { Recompute(); return; }
        try
        {
            var (status, r) = await Post("/v1/validate", new { key = _stored.Key, machineId = MachineId });
            if (status == 200 && r.token != null && Verify(r.token, _stored.Key) != null)
            {
                _stored.Token = r.token;
                _stored.LastValidatedUtc = DateTime.UtcNow;
                Persist();
            }
            else if (r.error is "revoked" or "not_activated" or "invalid_key")
            {
                _stored = null;
                Persist();
            }
        }
        catch { /* offline: the signed token keeps working until it expires */ }
        Recompute();
    }

    public void Tick() => Recompute();
}
